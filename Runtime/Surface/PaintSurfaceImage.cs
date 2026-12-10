using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Surface Image")]
    public class PaintSurfaceImage : PaintSurface, IWipeTarget {
        [SerializeField, Required] private Image target;
        [SerializeField, ShowIf(nameof(IsWipe))] private Mask clip;
        private Image bound;
        private Material original;
        private bool aspect, spriteMesh;

        protected override Object Target => target;
        protected override Transform PaintTransform => target.rectTransform;
        protected override Sprite SourceSprite => target != null ? target.overrideSprite : null;
        protected override float WipePixelsPerWorldUnit =>
            SourceSprite.rect.width / DrawingRect().width / Mathf.Abs(PaintTransform.lossyScale.x);
        internal override Shader DisplayShader(PaintResources resources) => resources.image;

        public virtual PaintStatus ConfigureWipe(in WipeSetup setup) => Configure(setup);

        public virtual PaintStatus ConfigureWipe(in WipeSetup setup, Mask mask) {
            if (!setup.IsValid) return PaintStatus.InvalidSetup;
            clip = mask;
            return Configure(setup);
        }

        public virtual void Stroke(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) =>
            StrokeWipe(from, to, radius, hardness, mode);

        protected override PaintStatus ValidateTarget() {
            if (target == null) target = GetComponent<Image>();
            if (target == null || SourceSprite == null) return PaintStatus.InvalidSetup;
            if (target.type is not Image.Type.Simple || (SourceSprite.packed && SourceSprite.packingRotation is not SpritePackingRotation.None))
                return PaintStatus.Unsupported;
            return PaintStatus.Ready;
        }

        protected override bool MappingValid() => base.MappingValid() && target.type is Image.Type.Simple &&
            target.preserveAspect == aspect && target.useSpriteMesh == spriteMesh;

        protected override Vector2 WorldToUV(Vector3 world) {
            Vector2 local = PaintTransform.InverseTransformPoint(world);
            var rect = DrawingRect();
            return (local - rect.min) / rect.size;
        }

        protected override Vector3 UVToWorld(Vector2 uv) {
            var rect = DrawingRect();
            return PaintTransform.TransformPoint(rect.min + uv * rect.size);
        }

        private Rect DrawingRect() {
            if (IsWipe && !target.preserveAspect && !target.useSpriteMesh) return target.rectTransform.rect;
            var rect = target.GetPixelAdjustedRect();
            var spriteSize = SourceSprite.rect.size;
            var pivot = target.rectTransform.pivot;
            if (target.preserveAspect && rect.width > 0 && rect.height > 0) {
                var ratio = spriteSize.x / spriteSize.y;
                if (ratio > rect.width / rect.height) {
                    var h = rect.width / ratio;
                    rect.y += (rect.height - h) * pivot.y;
                    rect.height = h;
                } else {
                    var w = rect.height * ratio;
                    rect.x += (rect.width - w) * pivot.x;
                    rect.width = w;
                }
            }
            if (target.useSpriteMesh) {
                var bounds = SourceSprite.bounds.size;
                var spritePivot = SourceSprite.pivot / spriteSize;
                var size = rect.size * spriteSize / ((Vector2)bounds * SourceSprite.pixelsPerUnit);
                rect = new Rect((spritePivot - pivot) * rect.size - spritePivot * size, size);
            }
            return rect;
        }

        internal override WipeClip GetClip() {
            if (clip == null || !clip.MaskEnabled()) return WipeClip.None;
            var sprite = (clip.graphic as Image)?.overrideSprite;
            return new WipeClip(sprite, ClipMatrix(Map(UVToWorld(Vector2.zero)),
                Map(UVToWorld(Vector2.right)), Map(UVToWorld(Vector2.up))), .001f, true);

            Vector2 Map(Vector3 point) {
                Vector2 local = clip.rectTransform.InverseTransformPoint(point);
                var rect = clip.rectTransform.rect;
                return (local - rect.min) / rect.size;
            }
        }

        protected override bool CanMapScreen(Camera camera) =>
            camera != null || (target.canvas != null && target.canvas.renderMode is RenderMode.ScreenSpaceOverlay);

        protected override bool ScreenToWorld(Vector2 screen, Camera camera, float radius, out Vector3 world,
            out Vector3 normal, out float worldRadius) {
            normal = target.rectTransform.forward;
            var ok = RectTransformUtility.ScreenPointToWorldPointInRectangle(target.rectTransform, screen, camera, out world);
            ok &= RectTransformUtility.ScreenPointToWorldPointInRectangle(target.rectTransform,
                screen + Vector2.right * radius, camera, out var other);
            worldRadius = Vector3.Distance(world, other);
            return ok && worldRadius > 0;
        }

        protected override bool Bind(Texture texture, Material material) {
            bound = target;
            aspect = target.preserveAspect;
            spriteMesh = target.useSpriteMesh;
            original = bound.material;
            SetMaterial(material);
            return true;
        }

        private void SetMaterial(Material material) {
            bound.material = material;
            bound.SetMaterialDirty();
            if (bound.TryGetComponent<Mask>(out var mask)) MaskUtilities.NotifyStencilStateChanged(mask);
        }

        protected override bool OwnsBinding(Material material) => bound != null && bound.material == material;

        protected override void Unbind(Material material) {
            if (OwnsBinding(material)) SetMaterial(original);
            bound = null;
        }

        protected override void RetireBinding(Material material) => PaintMaterialRetirement.Enqueue(material);

        protected override void SetupEditor() {
#if UNITY_EDITOR
            base.SetupEditor();
            if (target != null) return;
            var renderer = GetComponent<Image>();
            if (renderer == null) renderer = gameObject.AddComponentUndo<Image>();
            PaintAuthoring.SetTarget(this, renderer);
#endif
        }
    }
}