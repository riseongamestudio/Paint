using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintWipeTests {
        // PlayMode fixtures configure serialized fields before activation, including fields on base classes.
        internal static void Set(object target, string name, object value) {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            for (var type = target.GetType(); type != null; type = type.BaseType) {
                var field = type.GetField(name, flags);
                if (field == null) continue;
                field.SetValue(target, value);
                return;
            }
            throw new MissingFieldException(target.GetType().FullName, name);
        }


        [UnityTest]
        public IEnumerator WipeLatchesAndRetiresAfterFade() {
            var source = Texture();
            var sprite = Sprite.Create(source, new Rect(0, 0, source.width, source.height),
                new Vector2(.5f, .5f), 10, 0, SpriteMeshType.FullRect);
            var obj = Target(false, sprite);
            var surface = obj.AddComponent<PaintSurfaceSprite>();
            var setup = WipeSetup.Default;
            setup.FadeDuration = .04f;
            var calls = 0;
            surface.ConfigureWipe(setup);
            surface.OnProgressThresholdReached.AddListener(() => calls++);
            try {
                obj.SetActive(true);
                yield return WaitReady(surface);
                surface.Stroke(Vector2.zero, Vector2.zero, 10, 1, WipeMode.Erase);
                var until = Time.realtimeSinceStartup + 3;
                while (surface.Status is not PaintStatus.Completed && Time.realtimeSinceStartup < until) yield return null;
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Completed));
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(surface.enabled, Is.False);
                Assert.That(surface.Progress, Is.EqualTo(1));
                foreach (var pixel in Read((RenderTexture)surface.Texture)) Assert.That(pixel.r, Is.Zero);
            } finally {
                Object.Destroy(obj); Object.Destroy(sprite); Object.Destroy(source);
            }
        }

        internal static IEnumerator WaitReady(IWipeTarget target) {
            var deadline = Time.realtimeSinceStartup + 5;
            while (target.Status is PaintStatus.Pending && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(target.Status, Is.EqualTo(PaintStatus.Ready));
            Assert.That(target.HasProgress, Is.True);
        }

        private static GameObject Target(bool image, Sprite sprite) {
            var go = new GameObject(image ? "Image" : "Sprite", image ? typeof(RectTransform) : typeof(Transform));
            go.SetActive(false);
            if (image) {
                ((RectTransform)go.transform).sizeDelta = new Vector2(4, 3);
                go.AddComponent<Image>().sprite = sprite;
            } else go.AddComponent<SpriteRenderer>().sprite = sprite;
            return go;
        }

        private static Texture2D Texture() {
            var texture = new Texture2D(43, 31, TextureFormat.RGBA32, false, true);
            var data = new Color32[texture.width * texture.height];
            for (var i = 0; i < data.Length; i++)
                data[i] = new Color32(190, 110, 80, (byte)((i * 31 + i / texture.width * 19) % 256));
            texture.SetPixels32(data);
            texture.Apply();
            return texture;
        }

        internal static Color32[] Read(RenderTexture source) {
            var current = RenderTexture.active;
            var read = new Texture2D(source.width, source.height, TextureFormat.RGBA32, false, true);
            try {
                RenderTexture.active = source;
                read.ReadPixels(new Rect(0, 0, source.width, source.height), 0, 0);
                return read.GetPixels32();
            } finally {
                RenderTexture.active = current;
                Object.Destroy(read);
            }
        }

        private static void Equal(RenderTexture expected, RenderTexture actual, string label) {
            Assert.That(actual.graphicsFormat, Is.EqualTo(expected.graphicsFormat));
            var a = Read(expected);
            var b = Read(actual);
            Assert.That(b.Length, Is.EqualTo(a.Length));
            var different = 0;
            var worst = 0;
            for (var i = 0; i < a.Length; i++) {
                var diff = Mathf.Abs(a[i].r - b[i].r);
                if (diff > 0) different++;
                worst = Mathf.Max(worst, diff);
            }
            TestContext.WriteLine($"{label}: {different}/{a.Length} texels differ; worst {worst} LSB");
            Assert.That(worst, Is.LessThanOrEqualTo(1), label);
        }
    }
}