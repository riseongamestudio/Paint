using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Surface Sprite")]
    public class PaintSurfaceSprite : PaintSurface, IWipeTarget {
        [SerializeField, Required] private SpriteRenderer target;
        [SerializeField, ShowIf(nameof(IsWipe))] private SpriteMask clip;

        private SpriteRenderer bound;
        private Material original;

        protected override Object Target => target;
        protected override Transform PaintTransform => target.transform;
        protected override Sprite SourceSprite => target != null ? target.sprite : null;
        protected override float WipePixelsPerWorldUnit => SourceSprite.pixelsPerUnit / Mathf.Abs(PaintTransform.lossyScale.x);
        internal override Shader DisplayShader(PaintResources resources) => resources.sprite;

        public virtual PaintStatus ConfigureWipe(in WipeSetup setup) => Configure(setup);

        public virtual PaintStatus ConfigureWipe(in WipeSetup setup, SpriteMask mask) {
            if (!setup.IsValid) return PaintStatus.InvalidSetup;
            clip = mask;
            return Configure(setup);
        }

        public virtual void Stroke(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) =>
            StrokeWipe(from, to, radius, hardness, mode);

        protected override PaintStatus ValidateTarget() {
            if (target == null) target = GetComponent<SpriteRenderer>();
            if (target == null || SourceSprite == null) return PaintStatus.InvalidSetup;
            return target.drawMode is SpriteDrawMode.Simple ? PaintStatus.Ready : PaintStatus.Unsupported;
        }

        protected override bool MappingValid() => base.MappingValid() && target.drawMode is SpriteDrawMode.Simple;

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