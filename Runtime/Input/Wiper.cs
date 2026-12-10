using RiseOn.Serializables;
using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Wiper")]
    public class Wiper : MonoBehaviour, IWiper {
        [SerializeField] private WipeMode mode;
        [SerializeField, Min(.001f)] private float radius = 1;
        [SerializeField, Range(0, 1)] private float hardness = .8f;
        [SerializeField] private SerObject<IWipeTargetProvider> provider;

        private Vector2 lastWorld;
        private bool hasLast, warned;
        private IWipeTargetProvider lastProvider;

        public float Radius => radius;

        public virtual void Move(Vector2 world) {
            var source = provider.Value ?? GetComponent<IWipeTargetProvider>();
            if (!ReferenceEquals(lastProvider, source)) {
                warned = false;
                lastProvider = source;
            }
            var targets = source is Object obj && obj == null ? null : source?.WipeTargets;
            var from = hasLast ? lastWorld : world;
            if (targets != null) {
                for (var i = 0; i < targets.Count; i++) {
                    var target = targets[i];
                    if (target == null || (target is Object component && component == null) ||
                        (target is PaintSurface surface && !surface.WipeConfigured)) {
                        if (!warned) {
                            Debug.LogWarning("Paint: Wiper has an invalid target entry.", this);
                            warned = true;
                        }
                        continue;
                    }
                    target.Stroke(from, world, radius, hardness, mode);
                }
            }
            lastWorld = world;
            hasLast = true;
        }

        public virtual void EndMove() => hasLast = false;
        protected virtual void OnDisable() => EndMove();
        protected virtual void OnApplicationPause(bool pause) { if (pause) EndMove(); }
        protected virtual void OnApplicationFocus(bool focus) { if (!focus) EndMove(); }
        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() {
            if (provider.Value != null) return;
            this.RecordForUndo();
            var source = GetComponent<IWipeTargetProvider>() ?? gameObject.AddComponentUndo<WipeTargetProviderRef>();
            provider = new SerObject<IWipeTargetProvider>(source);
            this.MarkDirty();
        }
    }
}