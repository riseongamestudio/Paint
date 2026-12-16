#if PAINT_SUPPORT_IMAGECONVERSION && (!UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK)
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using RiseOn.Serialization;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintWashArtTests {
        [UnityTest]
        public IEnumerator ScrubLevelTwoPlateAtThirtyAndSixtyFps() {
            var plate = Resources.Load<Sprite>("PaintWashArt/plate");
            var dirt = Resources.Load<Sprite>("PaintWashArt/dirt");
            if (plate == null || dirt == null) Assert.Ignore("Load the separate Level 2 art fixture to run this test.");
            var originalFrameRate = Time.captureFramerate;
            try {
                foreach (var fps in new[] { 30, 60 }) {
                    Time.captureFramerate = fps;
                    yield return Scrub(plate, dirt, fps);
                }
            } finally {
                Time.captureFramerate = originalFrameRate;
            }
        }

        private static IEnumerator Scrub(Sprite plate, Sprite artDirt, int fps) {
            var dish = new GameObject("Level 2 plate fixture");
            var cameraObject = new GameObject("Wash fixture camera");
            var camera = cameraObject.AddComponent<Camera>();
            var rt = new RenderTexture(560, 400, 24, GraphicsFormat.R8G8B8A8_SRGB);
            var dirt = new GameObject("Wash target");
            dirt.SetActive(false);
            dirt.transform.SetParent(dish.transform, false);
            var art = dish.AddComponent<SpriteRenderer>();
            art.sprite = plate;
            var clip = dish.AddComponent<SpriteMask>();
            clip.sprite = plate;
            var dirtRenderer = dirt.AddComponent<SpriteRenderer>();
            dirtRenderer.sprite = artDirt;
            dirtRenderer.sortingOrder = 50;
            dirtRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
            var surface = dirt.AddComponent<PaintSurfaceSprite>();
            surface.ConfigureWipe(WipeSetup.Default, clip);
            var wiper = dirt.AddComponent<Wiper>();
            var provider = dirt.AddComponent<WipeTestProvider>();
            provider.surface = surface;
            PaintWipeTests.Set(wiper, "radius", 3f);
            PaintWipeTests.Set(wiper, "provider", new SerObject<IWipeTargetProvider>(provider));
            camera.transform.position = Vector3.back * 10;
            camera.orthographic = true;
            camera.orthographicSize = plate.bounds.extents.y * 1.45f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.23f, .28f, .34f);
            camera.targetTexture = rt;
            rt.Create();
            var input = true;
            var done = 0;
            var changed = 0;
            var at = 0f;
            var root = Environment.GetEnvironmentVariable("RISEON_PAINT_ARTIFACTS");
            surface.OnProgressChanged += _ => changed++;
            surface.OnProgressThresholdReached.AddListener(() => {
                input = false;
                wiper.EndMove();
                at = Time.time;
                done++;
                Shot("threshold");
            });
            try {
                dirt.SetActive(true);
                yield return PaintWipeTests.WaitReady(surface);
                Assert.That(surface.Texture, Is.Not.Null, surface.Status.ToString());
                Shot("before");
                var x = plate.bounds.extents.x;
                var y = plate.bounds.extents.y;
                wiper.Move(new Vector2(-x * .85f, -y * .65f));
                wiper.Move(new Vector2(-x * .1f, -y * .65f));
                wiper.EndMove();
                for (var frame = 0; frame < 10; frame++) yield return null;
                Shot("mid");
                for (var pass = 0; pass < 3 && input; pass++) {
                    var sign = pass % 2 == 0 ? 1 : -1;
                    for (var row = 0; row < 7 && input; row++) {
                        var line = Mathf.Lerp(-y, y, row / 6f);
                        wiper.Move(new Vector2(-x * sign, line));
                        yield return null;
                        if (input) wiper.Move(new Vector2(x * sign, line));
                        yield return null;
                        wiper.EndMove();
                    }
                }
                var timeout = Time.realtimeSinceStartup + 4;
                while (surface.Status is not PaintStatus.Completed && Time.realtimeSinceStartup < timeout) yield return null;
                Assert.That(done, Is.EqualTo(1));
                Assert.That(changed, Is.Positive);
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Completed));
                Assert.That(Time.time - at, Is.InRange(.25f - 1f / fps, .25f + 2f / fps));
                Shot("complete");
            } finally {
                Object.Destroy(dish); Object.Destroy(cameraObject); Object.Destroy(rt);
            }

            void Shot(string tag) {
                if (string.IsNullOrEmpty(root)) return;
                Directory.CreateDirectory(root);
                var request = new RenderPipeline.StandardRequest { destination = rt };
                if (!RenderPipeline.SupportsRenderRequest(camera, request)) return;
                RenderPipeline.SubmitRenderRequest(camera, request);
                var copy = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
                try {
                    copy.SetPixels32(PaintWipeTests.Read(rt));
                    copy.Apply();
                    File.WriteAllBytes(Path.Combine(root, $"wash-{fps}-{tag}.png"), copy.EncodeToPNG());
                } finally { Object.Destroy(copy); }
            }
        }
    }
}
#endif