using System;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    public abstract partial class PaintSurface : MonoBehaviour {
        [SerializeField, HideIf(nameof(IsWipe))] private PaintFormat format;
        [SerializeField, Min(1), HideIf(nameof(IsWipe))] private int resolution = 512;
        [SerializeField] private Texture2D initial;
        [SerializeField, PropertyOrder(-10), LabelText("Wipe Preset")] private bool wipePreset;
        [SerializeField, ShowIf(nameof(IsWipe)), HideLabel, InlineProperty] private WipeSetup wipe = WipeSetup.Default;
        [SerializeField] private UnityEvent onProgressThresholdReached = new();

        private readonly SampleCommand[] queue = new SampleCommand[256];
        private readonly StrokeState[] strokes = new StrokeState[4];
        private int head, count;
        private ulong nextToken;
        private uint generation, revision;
        private PaintGpu gpu;
        private Material binding;
        private Object boundTarget;
        private Sprite boundSprite;
        private WipeClip boundClip;
        private bool latched, completed, paused, destroying, mappingInvalid;
        private float fade;
        private bool submitted;
        private float baseline, nextProgress;
        private bool dirty, progressFailed, progressInFlight;
        private bool resultReady, resultBaseline, resultError;
        private uint resultGeneration, resultRevision, measuredRevision;
        private float result;
        private PaintGpu readSource;
        private Action<AsyncGPUReadbackRequest> progressCallback;

        [ShowInInspector, ReadOnly]
        public PaintStatus Status { get; private set; } = PaintStatus.Pending;
        public Texture Texture => gpu?.Texture;
        [ShowInInspector, ReadOnly]
        public Vector2Int TextureSize => gpu == null ? Vector2Int.zero : new Vector2Int(gpu.Texture.width, gpu.Texture.height);
        [ShowInInspector, ReadOnly]
        private string EffectiveFormat => gpu?.Texture.graphicsFormat.ToString() ?? string.Empty;
        public bool HasProgress { get; private set; }
        [ShowInInspector, ReadOnly, ProgressBar(0, 1)]
        public float Progress { get; private set; }
        public event Action<float> OnProgressChanged;
        public UnityEvent OnProgressThresholdReached => onProgressThresholdReached;
        public event Action<PaintStatus> OnStatusChanged;
        public event Action OnTextureChanged;

        protected abstract Object Target { get; }
        protected virtual Transform PaintTransform => transform;
        protected virtual Sprite SourceSprite => null;
        protected virtual PaintStatus ValidateTarget() => Target != null ? PaintStatus.Ready : PaintStatus.InvalidSetup;
        protected virtual Vector2 WorldToUV(Vector3 world) => default;
        protected virtual Vector3 UVToWorld(Vector2 uv) => default;
        protected virtual float WipePixelsPerWorldUnit => 0;
        protected virtual Vector2 WipeWorldToPixel(Vector2 world) => WorldToUV(world) * SourceSprite.rect.size;
        protected abstract bool Bind(Texture texture, Material material);
        protected abstract bool OwnsBinding(Material material);
        protected abstract void Unbind(Material material);
        protected static Matrix4x4 ClipMatrix(Vector2 origin, Vector2 right, Vector2 up) {
            var x = right - origin;
            var y = up - origin;
            var matrix = Matrix4x4.identity;
            matrix.SetColumn(0, new Vector4(x.x, x.y, 0, 0));
            matrix.SetColumn(1, new Vector4(y.x, y.y, 0, 0));
            matrix.SetColumn(3, new Vector4(origin.x, origin.y, 0, 1));
            return matrix;
        }

        protected bool IsWipe => wipePreset;
        protected PaintFormat Format => format;
        internal bool WipeConfigured => wipePreset;
        internal virtual Vector2Int GetSize() => SourceSprite == null
            ? new Vector2Int(resolution, resolution)
            : PaintGpu.Fit(SourceSprite.rect.size, wipePreset ? wipe.MaxMaskSize : resolution, !wipePreset);
        internal virtual WipeClip GetClip() => WipeClip.None;
        internal virtual Mesh SourceMesh => null;
        internal virtual int MaterialSlot => 0;
        internal virtual int UVChannel => 0;
        internal virtual Shader DisplayShader(PaintResources resources) => resources.sprite;

        protected virtual void Awake() {
            progressCallback = ReceiveProgress;
            PaintScheduler.Register(this);
            ResetPaint();
        }

        protected virtual void OnEnable() {
            if (gpu != null) SetStatus(WriteStatus());
        }

        protected virtual void OnDisable() {
            CloseStrokes();
            if (gpu != null && !completed) SetStatus(PaintStatus.Inactive);
        }

        protected virtual void OnApplicationPause(bool pause) {
            paused = pause;
            if (pause) {
                CloseStrokes();
                var budget = new PaintFrameBudget();
                Tick(ref budget);
            }
        }

        protected virtual void OnDestroy() {
            destroying = true;
            generation++;
            PaintScheduler.Remove(this);
            DropQueue();
            ReleaseBinding();
            gpu?.Dispose();
            gpu = null;
            ClearHistory();
        }

        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() { }

        protected PaintStatus Configure(in WipeSetup setup) {
            if (!setup.IsValid) return PaintStatus.InvalidSetup;
            wipe = setup;
            wipePreset = true;
            if (gpu != null) return ResetPaint();
            return PaintStatus.Ready;
        }

        public PaintStatus ResetPaint() {
            if (destroying || !gameObject.activeInHierarchy || !Application.isPlaying) return PaintStatus.Inactive;
            generation++;
            revision = measuredRevision = 0;
            DropQueue();
            ReleaseBinding();
            gpu?.Dispose();
            gpu = null;
            ResetRecovery();
            latched = completed = mappingInvalid = false;
            fade = Progress = baseline = 0;
            HasProgress = false;
            nextProgress = 0;
            progressFailed = false;
            dirty = false;

            var status = ValidateTarget();
            if (status == PaintStatus.Ready) status = Prepare();
            if (status is not (PaintStatus.Ready or PaintStatus.ProgressUnavailable)) {
                if (binding != null) ReleaseBinding();
                gpu?.Dispose();
                gpu = null;
            }
            var expected = generation;
            SetStatus(status);
            if (generation == expected && !destroying) OnTextureChanged?.Invoke();
            return Status;
        }

        private PaintStatus Prepare(bool recovering = false) {
            boundTarget = Target;
            if (Owners.TryGetValue(boundTarget, out var current) && current != this) return PaintStatus.InvalidSetup;
            var size = GetSize();
            if (size.x < 1 || size.y < 1 || (!wipePreset && resolution is < 1 or > 2048))
                return PaintStatus.InvalidSetup;
            if (size.x > SystemInfo.maxTextureSize || size.y > SystemInfo.maxTextureSize) return PaintStatus.BudgetExceeded;
            if (wipePreset && (!wipe.IsValid || SourceSprite == null)) return PaintStatus.InvalidSetup;
            if (!wipePreset && initial != null && (initial.width != size.x || initial.height != size.y)) return PaintStatus.InvalidSetup;
            try {
                var resources = PaintResources.Load();
                if (resources == null) throw new InvalidOperationException("DefaultResources is missing.");
                var shader = DisplayShader(resources);
                PaintGpu.CheckShader(shader);
                boundSprite = SourceSprite;
                boundClip = wipePreset ? GetClip() : WipeClip.None;
                gpu = new PaintGpu(resources, format, size, boundSprite, wipePreset, wipe, boundClip, initial, SourceMesh, MaterialSlot, UVChannel);
                binding = MakeBinding(shader);
                binding.SetTexture("_PaintTex", gpu.Texture);
                binding.SetFloat("_PaintMode", wipePreset ? 0 : format == PaintFormat.Mask ? 1 : 2);
                binding.SetVector("_MaskUVX", gpu.UVMap.GetRow(0));
                binding.SetVector("_MaskUVY", gpu.UVMap.GetRow(1));
                if (!Bind(gpu.Texture, binding)) return PaintStatus.InvalidSetup;
                Owners[boundTarget] = this;
                progressFailed = !gpu.CanRead;
                ResetProgress(size);
                if (!recovering) PrepareRecovery();
                if (progressFailed || resetOnLoss) return PaintStatus.ProgressUnavailable;
                return PaintStatus.Ready;
            } catch (PaintBudgetException) {
                return PaintStatus.BudgetExceeded;
            } catch (NotSupportedException e) {
                Debug.LogWarning("Paint: " + e.Message, this);
                return PaintStatus.Unsupported;
            } catch (InvalidOperationException e) {
                Debug.LogWarning("Paint: " + e.Message, this);
                return PaintStatus.InvalidSetup;
            }
        }

        protected virtual Material MakeBinding(Shader shader) => PaintGpu.Material(shader);

        private static readonly System.Collections.Generic.Dictionary<Object, PaintSurface> Owners = new();

        private void ReleaseBinding() {
            if (binding != null) {
                Unbind(binding);
                RetireBinding(binding);
                binding = null;
            }
            if (!ReferenceEquals(boundTarget, null) && Owners.TryGetValue(boundTarget, out var current) && current == this)
                Owners.Remove(boundTarget);
        }

        protected virtual void RetireBinding(Material material) => PaintGpu.Destroy(material);

        protected virtual bool MappingValid() => Target == boundTarget && SourceSprite == boundSprite;

        private bool ValidMapping() {
            if (mappingInvalid) return false;
            if (!MappingValid() || !OwnsBinding(binding) || !ClipMatches()) {
                mappingInvalid = true;
                DropQueue();
                SetStatus(PaintStatus.InvalidSetup);
            }
            return !mappingInvalid;
        }

        private bool ClipMatches() {
            if (!wipePreset) return true;
            var clip = GetClip();
            if (clip.Sprite != boundClip.Sprite || clip.Inside != boundClip.Inside || clip.Cutoff != boundClip.Cutoff) return false;
            for (var i = 0; i < 16; i++)
                if (Mathf.Abs(clip.Matrix[i] - boundClip.Matrix[i]) > 1e-4f) return false;
            return true;
        }

        private PaintStatus WriteStatus(bool directWipe = false) {
            if (destroying || !gameObject.activeInHierarchy || paused) return PaintStatus.Inactive;
            if (latched) return PaintStatus.Completed;
            if (!directWipe && !isActiveAndEnabled) return PaintStatus.Inactive;
            if (gpu == null) return Status;
            if (!ValidMapping()) return PaintStatus.InvalidSetup;
            if (!gpu.IsValid) return PaintStatus.Recovering;
            return progressFailed || resetOnLoss ? PaintStatus.ProgressUnavailable : PaintStatus.Ready;
        }

        private static bool Accepted(PaintStatus status) => status is PaintStatus.Ready or PaintStatus.ProgressUnavailable;

        private void SetStatus(PaintStatus status) {
            if (Status == status) return;
            Status = status;
            OnStatusChanged?.Invoke(status);
        }

        internal void Tick(ref PaintFrameBudget budget) {
            if (destroying || !gameObject.activeInHierarchy || gpu == null || !ValidMapping()) return;
            if (!gpu.IsValid) {
                Recover();
                return;
            }
            var currentGeneration = generation;
            ConsumeProgress();
            if (generation != currentGeneration || destroying || gpu == null) return;
            var active = isActiveAndEnabled && !paused;
            if (latched && !completed && active) {
                AdvanceFade(ref budget, currentGeneration);
                return;
            }
            if (!completed) Flush(ref budget);
            if (active && !completed) RequestProgress();
            RequestCheckpoint();
        }

        private void AdvanceFade(ref PaintFrameBudget budget, uint expected) {
            if (!CanRecordMutation()) {
                RequestCheckpoint();
                return;
            }
            if (!budget.Take((long)TextureSize.x * TextureSize.y, false)) return;
            var duration = wipePreset ? wipe.FadeDuration : GenericFadeDuration;
            var next = duration == 0 ? 1 : Mathf.Clamp01(fade + Time.deltaTime / duration);
            var fraction = (next - fade) / (1 - fade);
            if (fraction <= 0) return;
            if (wipePreset) gpu.FadeWipe(wipe.InitState == WipeInitState.Hidden, fraction);
            else FadeGeneric(fraction);
            RecordFade(fraction);
            gpu.Execute();
            fade = next;
            revision++;
            if (next < 1) {
                RequestCheckpoint();
                return;
            }
            completed = true;
            if (wipePreset) ClearHistory();
            else RequestCheckpoint();
            if (!Mathf.Approximately(Progress, 1)) {
                Progress = 1;
                OnProgressChanged?.Invoke(1);
            }
            if (generation != expected || destroying) return;
            SetStatus(PaintStatus.Completed);
            if (generation == expected && wipePreset && !destroying) enabled = false;
        }

        internal bool WaitingForCheckpoint => WantsCheckpoint;
        internal bool WaitingForProgress =>
            gpu != null && !latched && !progressInFlight && !progressFailed && isActiveAndEnabled && !paused &&
            (wipePreset ? baseline <= 0 || (dirty && Time.time >= nextProgress) :
             progressMode != PaintProgressMode.Off && dirty && Time.unscaledTime >= nextProgress);

        private void RequestProgress() {
            if (!wipePreset) {
                RequestGenericProgress();
                return;
            }
            var isBaseline = baseline <= 0;
            if (progressFailed || progressInFlight || (!isBaseline && (!dirty || Time.time < nextProgress))) return;
            if (!PaintScheduler.AcquireReadback()) return;
            if (!isBaseline) gpu.Texture.GenerateMips();
            StartProgressRead(isBaseline ? gpu.Shape : gpu.Texture, gpu.Mip, isBaseline);
            if (!isBaseline) {
                dirty = false;
                nextProgress = Time.time + wipe.ReadbackInterval;
            }
        }

        private void StartProgressRead(RenderTexture texture, int mip, bool isBaseline) {
            readSource = gpu;
            readSource.Acquire();
            progressInFlight = true;
            resultBaseline = isBaseline;
            resultGeneration = generation;
            resultRevision = revision;
            try {
                AsyncGPUReadback.Request(texture, mip, progressCallback);
            } catch (Exception e) {
                Debug.LogWarning("Paint: " + e.Message, this);
                CompleteProgressRead(true);
            }
        }

        private void ReceiveProgress(AsyncGPUReadbackRequest request) {
            if (!request.hasError && resultGeneration == generation && !destroying) {
                var data = request.GetData<byte>();
                if (wipePreset) {
                    long sum = 0;
                    var stride = readSource.Stride;
                    for (var i = 0; i < data.Length; i += stride) sum += data[i];
                    result = data.Length == 0 ? 0 : sum / (255f * (data.Length / stride));
                } else ReadGeneric(data);
            }
            CompleteProgressRead(request.hasError);
        }

        private void CompleteProgressRead(bool error) {
            readSource.Release();
            readSource = null;
            PaintScheduler.ReleaseReadback();
            progressInFlight = false;
            resultError = error;
            resultReady = !destroying;
        }

        private void ConsumeProgress() {
            if (!resultReady) return;
            resultReady = false;
            if (resultGeneration != generation || latched || resultRevision < measuredRevision) return;
            if (resultError || (wipePreset && resultBaseline && result <= 0)) {
                progressFailed = true;
                HasProgress = false;
                SetStatus(PaintStatus.ProgressUnavailable);
                return;
            }
            if (!isActiveAndEnabled || paused) {
                resultReady = true;
                return;
            }
            if (wipePreset && resultBaseline) {
                baseline = result;
                HasProgress = true;
                if (wipe.InitState == WipeInitState.Hidden && wipe.ProgressThreshold == 0)
                    PublishProgress(0, true, true);
                return;
            }
            measuredRevision = resultRevision;
            if (!wipePreset) {
                PublishGeneric();
                return;
            }
            var visible = Mathf.Clamp01(result / baseline);
            PublishProgress(wipe.InitState == WipeInitState.Visible ? 1 - visible : visible, true, false);
        }

        private void PublishProgress(float value, bool finish, bool force) {
            HasProgress = true;
            var expected = generation;
            var changed = !Mathf.Approximately(value, Progress);
            if (changed || force) {
                Progress = value;
                OnProgressChanged?.Invoke(value);
            }
            var threshold = wipePreset ? wipe.ProgressThreshold : GenericThreshold;
            if (generation != expected || destroying || !finish || latched || value < threshold ||
                (wipePreset && !changed && !force && threshold == 0)) return;
            latched = true;
            DropQueue();
            onProgressThresholdReached.Invoke();
        }
    }
}