using RiseOn.Core;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Surface Sprite")]
    public class PaintSurfaceSprite : PaintSurface, IWipeTarget {
        [SerializeField, Required] private SpriteRenderer target;
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
        [SerializeField, ShowIf(nameof(IsWipe))] private SpriteMask clip;
#else
        // Keep the same serialized reference when the optional native module is absent.
        [SerializeField, HideInInspector] private Object clip;
#endif
        [SerializeField, HideInInspector] private bool clipConfigured;

#if UNITY_EDITOR && (!UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK)
        // OnValidate may run on Unity's loading thread. Inspect native references
        // only on the next main-thread editor update, never while serializing.
        private void OnValidate() {
            UnityEditor.EditorApplication.update -= RefreshClipMarker;
            UnityEditor.EditorApplication.update += RefreshClipMarker;
        }

        private void RefreshClipMarker() {
            UnityEditor.EditorApplication.update -= RefreshClipMarker;
            if (this == null) return;
            using var data = new UnityEditor.SerializedObject(this);
#if UNITY_6000_7_OR_NEWER
            var authored = data.FindProperty("clip").objectReferenceEntityIdValue != default;
#else
            var authored = data.FindProperty("clip").objectReferenceInstanceIDValue != 0;
#endif
            var marker = data.FindProperty("clipConfigured");
            if (marker.boolValue == authored) return;
            marker.boolValue = authored;
            data.ApplyModifiedPropertiesWithoutUndo();
        }
#endif

        private SpriteRenderer bound;
        private Material original;

        protected override Object Target => target;
        protected override Transform PaintTransform => target.transform;
        protected override Sprite SourceSprite => target != null ? target.sprite : null;
        protected override float WipePixelsPerWorldUnit => SourceSprite.pixelsPerUnit / Mathf.Abs(PaintTransform.lossyScale.x);
        internal override Shader DisplayShader(PaintResources resources) => resources.sprite;

        public virtual PaintStatus ConfigureWipe(in WipeSetup setup) => Configure(setup);

#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
        public virtual PaintStatus ConfigureWipe(in WipeSetup setup, SpriteMask mask) {
            if (!setup.IsValid) return PaintStatus.InvalidSetup;
            clip = mask;
            clipConfigured = mask != null;
            return Configure(setup);
        }
#endif

        public virtual void Stroke(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) =>
            StrokeWipe(from, to, radius, hardness, mode);

        protected override PaintStatus ValidateTarget() {
            if (target == null) target = GetComponent<SpriteRenderer>();
            if (target == null || SourceSprite == null) return PaintStatus.InvalidSetup;
#if UNITY_6000_7_OR_NEWER && !RISEON_SPRITEMASK
            if (MissingSpriteMask) {
                Debug.LogWarning("Paint: Sprite Mask requires com.unity.modules.spritemask 1.0.0. Install the built-in package before using this authored mask.", this);
                return PaintStatus.Unsupported;
            }
#endif
            return target.drawMode is SpriteDrawMode.Simple ? PaintStatus.Ready : PaintStatus.Unsupported;
        }

#if UNITY_6000_7_OR_NEWER && !RISEON_SPRITEMASK
        private bool MissingSpriteMask => clipConfigured || clip != null || target.maskInteraction is not SpriteMaskInteraction.None;
        protected override bool MappingValid() => base.MappingValid() && target.drawMode is SpriteDrawMode.Simple && !MissingSpriteMask;
#else
        protected override bool MappingValid() => base.MappingValid() && target.drawMode is SpriteDrawMode.Simple;
#endif

        protected override Vector2 WorldToUV(Vector3 world) => LocalPixel(world) / SourceSprite.rect.size;
        protected override Vector2 WipeWorldToPixel(Vector2 world) => LocalPixel(world);

        private Vector2 LocalPixel(Vector3 world) {
            Vector2 local = PaintTransform.InverseTransformPoint(world);
            if (target.flipX) local.x = -local.x;
            if (target.flipY) local.y = -local.y;
            return local * SourceSprite.pixelsPerUnit + SourceSprite.pivot;
        }

        protected override Vector3 UVToWorld(Vector2 uv) {
            var local = (uv * SourceSprite.rect.size - SourceSprite.pivot) / SourceSprite.pixelsPerUnit;
            if (target.flipX) local.x = -local.x;
            if (target.flipY) local.y = -local.y;
            return PaintTransform.TransformPoint(local);
        }

        internal override WipeClip GetClip() {
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
            if (clip == null || (!clip.enabled || !clip.gameObject.activeInHierarchy) || target.maskInteraction is SpriteMaskInteraction.None) return WipeClip.None;
            if (clip.isCustomRangeActive) {
                var value = Key(target.sortingLayerID, target.sortingOrder);
                if (value < Key(clip.backSortingLayerID, clip.backSortingOrder) ||
                    value > Key(clip.frontSortingLayerID, clip.frontSortingOrder)) return WipeClip.None;
            }
            var renderer = clip.maskSource is SpriteMask.MaskSource.Sprite ? null : clip.GetComponent<SpriteRenderer>();
            var sprite = clip.maskSource is SpriteMask.MaskSource.Sprite ? clip.sprite : renderer?.sprite;
            if (sprite == null) return WipeClip.None;
            return new WipeClip(sprite, ClipMatrix(Map(UVToWorld(Vector2.zero)),
                Map(UVToWorld(Vector2.right)), Map(UVToWorld(Vector2.up))), clip.alphaCutoff,
                target.maskInteraction is SpriteMaskInteraction.VisibleInsideMask);

            Vector2 Map(Vector3 point) {
                Vector2 local = clip.transform.InverseTransformPoint(point);
                if (renderer != null && renderer.flipX) local.x = -local.x;
                if (renderer != null && renderer.flipY) local.y = -local.y;
                return (local * sprite.pixelsPerUnit + sprite.pivot) / sprite.rect.size;
            }

            static long Key(int layer, int order) => (long)SortingLayer.GetLayerValueFromID(layer) * 4294967296L + order;
#else
            if (MissingSpriteMask) throw new System.NotSupportedException("Install com.unity.modules.spritemask 1.0.0 to use this authored mask.");
            return WipeClip.None;
#endif
        }

        protected override bool Bind(Texture texture, Material material) {
            bound = target;
            original = bound.sharedMaterial;
            bound.sharedMaterial = material;
            return true;
        }

        protected override bool OwnsBinding(Material material) => bound != null && bound.sharedMaterial == material;

        protected override void Unbind(Material material) {
            if (OwnsBinding(material)) bound.sharedMaterial = original;
            bound = null;
        }

        protected override void SetupEditor() {
#if UNITY_EDITOR
            base.SetupEditor();
            if (target != null) return;
            var renderer = GetComponent<SpriteRenderer>();
            if (renderer == null) renderer = gameObject.AddComponentUndo<SpriteRenderer>();
            PaintAuthoring.SetTarget(this, renderer);
#endif
        }
    }
}