using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintUiTests {
        [UnityTest]
        public IEnumerator StencilChildRebindsWhenPaintTextureChanges() => Rebind(false);

        [UnityTest]
        public IEnumerator StencilWriterRebindsWhenPaintTextureChanges() => Rebind(true);

        private static IEnumerator Rebind(bool ownsStencil) {
            var sprite = PaintGenericTests.SolidSprite(32, 32);
            var canvas = new GameObject("Paint stencil Canvas", typeof(RectTransform), typeof(Canvas));
            var outer = Graphic("Outer", canvas.transform, sprite);
            var inner = Graphic("Inner", outer.transform, sprite);
            outer.AddComponent<Mask>();
            var rectLayer = Graphic("Rect clip", inner.transform, sprite);
            rectLayer.AddComponent<RectMask2D>().softness = new Vector2Int(4, 4);
            var child = Graphic("Paint child", rectLayer.transform, sprite);
            var carrier = ownsStencil ? inner : child;
            if (ownsStencil) inner.AddComponent<Mask>();
            carrier.SetActive(false);
            var surface = carrier.AddComponent<PaintSurfaceImage>();
            PaintWipeTests.Set(surface, "resolution", 32);
            var image = carrier.GetComponent<Image>();
            var original = image.material;
            try {
                carrier.SetActive(true);
                yield return null;
                Canvas.ForceUpdateCanvases();
                var first = surface.Texture;
                Assert.That(first, Is.Not.Null);
                Assert.That(image.materialForRendering.GetTexture("_PaintTex"), Is.SameAs(first));
                var firstMaterial = image.materialForRendering;
                surface.ResetPaint();
                Canvas.ForceUpdateCanvases();
                Assert.That(surface.Texture, Is.Not.SameAs(first));
                Assert.That(image.materialForRendering, Is.Not.SameAs(firstMaterial));
                Assert.That(image.materialForRendering.GetTexture("_PaintTex"), Is.SameAs(surface.Texture));
                Object.Destroy(surface);
                yield return null;
                Canvas.ForceUpdateCanvases();
                Assert.That(image.material, Is.SameAs(original));
            } finally {
                Object.Destroy(canvas); Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        private static GameObject Graphic(string name, Transform parent, Sprite sprite) {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().sprite = sprite;
            return go;
        }
    }
}