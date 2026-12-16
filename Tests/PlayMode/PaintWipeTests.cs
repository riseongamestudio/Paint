using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintWipeTests {
        [UnityTest]
        public IEnumerator SpriteMatchesLegacyVisible() => Golden(false, false);

        [UnityTest]
        public IEnumerator SpriteMatchesLegacyHidden() => Golden(false, true);

        [UnityTest]
        public IEnumerator ImageMatchesLegacyVisible() => Golden(true, false);

        [UnityTest]
        public IEnumerator ImageMatchesLegacyHidden() => Golden(true, true);

#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
        [UnityTest]
        public IEnumerator SpriteMatchesLegacyWithOutsideMaskAndFlip() => Golden(false, false, true);
#endif

        private static IEnumerator Golden(bool image, bool hidden, bool clipped = false) {
            Assert.That(SystemInfo.supportsAsyncGPUReadback, Is.True);
            var type = Type.GetType("RiseOn.Wipe2D.WipeTarget" + (image ? "Image" : "Sprite") + ", RiseOn.Wipe2D");
            if (type == null) Assert.Ignore("Archived Wipe2D reference fixture is absent; retired-package comparison skipped.");
            var source = Texture();
            var sprite = Sprite.Create(source, new Rect(0, 0, source.width, source.height),
                new Vector2(.5f, .5f), 10, 0, SpriteMeshType.FullRect);
            var now = Target(image, sprite);
            var old = Target(image, sprite);
            GameObject clipObject = null;
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
            SpriteMask clip = null;
            if (clipped) {
                clipObject = new GameObject("Wipe golden clip");
                clip = clipObject.AddComponent<SpriteMask>();
                clip.sprite = sprite;
                clip.alphaCutoff = .5f;
                clip.isCustomRangeActive = true;
                clip.frontSortingOrder = 3;
                clip.backSortingOrder = -3;
                clipObject.transform.position = new Vector3(.37f, .42f, 0);
                clipObject.transform.localScale = Vector3.one * .85f;
                foreach (var go in new[] { now, old }) {
                    var renderer = go.GetComponent<SpriteRenderer>();
                    renderer.flipX = true;
                    renderer.maskInteraction = SpriteMaskInteraction.VisibleOutsideMask;
                }
            }

#endif

            var setup = WipeSetup.Default;
            setup.InitState = hidden ? WipeInitState.Hidden : WipeInitState.Visible;
            setup.MaxMaskSize = 27;
            setup.ProgressThreshold = 1;
            var legacy = old.AddComponent(type);
            Set(legacy, "target", image ? (Component)old.GetComponent<Image>() : old.GetComponent<SpriteRenderer>());
            Set(legacy, "stampShader", Shader.Find("Hidden/RiseOn/Wipe2D/Stamp"));
            Set(legacy, "targetShader", Shader.Find("RiseOn/Wipe2D/" + (image ? "Image" : "Sprite")));
            Set(legacy, "maxMaskSize", 27);
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
            if (clip != null) Set(legacy, "mask", clip);
#endif
            Set(legacy, "progressThreshold", 1f);
            var initType = legacy.GetType().Assembly.GetType("RiseOn.Wipe2D.WipeInitState");
            Set(legacy, "initState", Enum.ToObject(initType, hidden ? 1 : 0));
            var modeType = legacy.GetType().Assembly.GetType("RiseOn.Wipe2D.WipeMode");
            var surface = image ? (PaintSurface)now.AddComponent<PaintSurfaceImage>() : now.AddComponent<PaintSurfaceSprite>();
            var wipe = (IWipeTarget)surface;
            if (image) ((PaintSurfaceImage)surface).ConfigureWipe(setup);
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
            else ((PaintSurfaceSprite)surface).ConfigureWipe(setup, clip);
#else
            else ((PaintSurfaceSprite)surface).ConfigureWipe(setup);
#endif
            try {
                old.SetActive(true);
                now.SetActive(true);
                yield return null;
                var oldMaterial = image ? old.GetComponent<Image>().material : old.GetComponent<SpriteRenderer>().sharedMaterial;
                var oldTexture = (RenderTexture)oldMaterial.GetTexture("_MaskTex");
                Assert.That(surface.Texture, Is.Not.Null, surface.Status.ToString());
                Equal(oldTexture, (RenderTexture)surface.Texture, "seed");

                yield return WaitReady(wipe);
                var method = type.GetMethod("Stroke");
                for (var i = 0; i < 7; i++) {
                    var a = new Vector2(i * .29f - .83f, i * -.18f + .43f);
                    var b = i % 3 == 0 ? a : new Vector2(-a.y, a.x);
                    var mode = (i % 4 == 3) != hidden ? WipeMode.Reveal : WipeMode.Erase;
                    var hardness = (i % 3) * .5f;
                    method.Invoke(legacy, new[] { (object)a, b, .33f, hardness, Enum.ToObject(modeType, mode) });
                    wipe.Stroke(a, b, .33f, hardness, mode);
                    yield return null;
                    Equal(oldTexture, (RenderTexture)surface.Texture, "stroke " + i);
                }
                var waitUntil = Time.realtimeSinceStartup + 3;
                var progress = type.GetProperty("Progress");
                while ((!surface.HasProgress || Mathf.Abs(surface.Progress - (float)progress.GetValue(legacy)) > .015f) &&
                    Time.realtimeSinceStartup < waitUntil) yield return null;
                Assert.That(surface.HasProgress, Is.True);
                Assert.That(surface.Progress, Is.EqualTo((float)progress.GetValue(legacy)).Within(.015f));
            } finally {
                Object.Destroy(now); Object.Destroy(old); Object.Destroy(sprite); Object.Destroy(source);
                if (clipObject != null) Object.Destroy(clipObject);
            }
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

        internal static void Set(Component obj, string name, object value) {
            for (var type = obj.GetType(); type != null; type = type.BaseType) {
                var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field == null) continue;
                field.SetValue(obj, value);
                return;
            }
            Assert.Fail("Missing field " + name);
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