using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace RiseOn.Paint {
    internal enum PaintProgressMode { Off, MaskCoverage, ColorMatch }

    public abstract partial class PaintSurface {
        [SerializeField, Sirenix.OdinInspector.HideIf(nameof(IsWipe))] private PaintProgressMode progressMode;
        [SerializeField] private bool measureErase;
        [SerializeField, Range(0, 1)] private float coverageCutoff = .95f;
        [SerializeField, Range(0, 1)] private float eraseCutoff = .05f;
        [SerializeField, Range(0, 1)] private float tolerance = 2f / 255;
        [SerializeField] private Color goalColor = Color.white;
        [SerializeField] private Texture2D goalTexture, progressRegion;
        [SerializeField] private bool autoFinish;
        [SerializeField, Range(0, 1)] private float threshold = .85f;
        [SerializeField, Min(0)] private float fadeDuration = .25f;

        private PaintProgressSettings progressSettings;
        private bool resultHasWeight;
        private float GenericThreshold => threshold;
        private float GenericFadeDuration => fadeDuration;

        private void ResetProgress(Vector2Int size) {
            if (wipePreset || progressMode is PaintProgressMode.Off) return;
            if ((progressMode is PaintProgressMode.MaskCoverage && format is not PaintFormat.Mask) ||
                (progressMode is PaintProgressMode.ColorMatch && format is not PaintFormat.Color) ||
                !Fits(goalTexture) || !Fits(progressRegion) ||
                !PaintMath.Finite(coverageCutoff, eraseCutoff, tolerance, threshold, fadeDuration))
                throw new System.InvalidOperationException("Progress mode, goal or region does not match the paint surface.");
            var goal = goalColor.linear;
            goal = new Color(goal.r * goal.a, goal.g * goal.a, goal.b * goal.a, goal.a);
            if (progressMode is PaintProgressMode.MaskCoverage)
                goal = measureErase ? Color.clear : Color.white;
            progressSettings = new PaintProgressSettings(progressMode, measureErase, coverageCutoff, eraseCutoff, tolerance,
                goal, progressMode is PaintProgressMode.ColorMatch ? goalTexture : null, progressRegion);
            if (!SystemInfo.IsFormatSupported(GraphicsFormat.R8G8B8A8_UNorm, GraphicsFormatUsage.ReadPixels))
                progressFailed = true;
            if (!progressFailed) gpu.PrepareReduction();
            dirty = true;

            bool Fits(Texture2D texture) => texture == null || (texture.width == size.x && texture.height == size.y);
        }

        private void RequestGenericProgress(ref PaintFrameBudget budget) {
            if (progressMode is PaintProgressMode.Off || progressFailed || !dirty ||
                progressInFlight || Time.unscaledTime < nextProgress) return;
            if (!ReserveProgressRead(gpu.ProgressResult, 0)) return;
            if (!budget.Take(gpu.ReductionCost, false)) {
                PaintScheduler.ReleaseReadback();
                ReleaseProgressStaging();
                return;
            }
            gpu.Reduce(progressSettings);
            StartProgressRead(gpu.ProgressResult, 0, false);
            dirty = false;
            nextProgress = Time.unscaledTime + .1f;
        }

        private void ReadGeneric(NativeArray<byte> bytes) {
            resultHasWeight = bytes.Length == 8 && ReadUInt(bytes, 4) != 0;
            result = resultHasWeight ? Mathf.Clamp01((float)((double)ReadUInt(bytes, 0) / ReadUInt(bytes, 4))) : 0;
        }

        private static uint ReadUInt(NativeArray<byte> bytes, int i) =>
            (uint)bytes[i] | (uint)bytes[i + 1] << 8 | (uint)bytes[i + 2] << 16 | (uint)bytes[i + 3] << 24;

        private void PublishGeneric() {
            if (!resultHasWeight) {
                HasProgress = false;
                return;
            }
            PublishProgress(result, autoFinish, false);
        }

        private void FadeGeneric(float fraction) => gpu.FadeGeneric(progressSettings, fraction);
    }

    internal readonly struct PaintProgressSettings {
        internal readonly Vector4 tests, goal;
        internal readonly Texture2D goalTexture, region;

        internal PaintProgressSettings(PaintProgressMode mode, bool erase, float coverCutoff, float eraseCutoff,
            float tolerance, Color goal, Texture2D goalTexture, Texture2D region) {
            tests = new Vector4((int)mode, erase ? 1 : 0, erase ? eraseCutoff : coverCutoff, tolerance);
            this.goal = goal;
            this.goalTexture = goalTexture;
            this.region = region;
        }
    }
}