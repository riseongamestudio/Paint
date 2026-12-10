#if PAINT_SUPPORT_IMAGECONVERSION
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintCaptureTests {
        [UnityTest]
        public IEnumerator CaptureAndSampleEditorWorkload() {
            var root = Environment.GetEnvironmentVariable("RISEON_PAINT_ARTIFACTS");
            if (string.IsNullOrEmpty(root)) Assert.Ignore("Set RISEON_PAINT_ARTIFACTS to capture the fixture.");
            Directory.CreateDirectory(root);
            var art = PaintGenericTests.SolidSprite(512, 512);
            var left = PaintGenericTests.SpriteTarget(art, out var wipe);
            var right = PaintGenericTests.SpriteTarget(art, out var reveal);
            var canvasObject = new GameObject("Fixture Canvas", typeof(Canvas));
            var imageObject = new GameObject("Fixture Paint Image", typeof(RectTransform));
            imageObject.SetActive(false);
            var meshObject = PaintMeshTests.Create(out var mesh, out var surface, out var original);
            var cameraObject = new GameObject("Paint capture camera");
            var camera = cameraObject.AddComponent<Camera>();
            var rt = new RenderTexture(960, 640, 24, GraphicsFormat.R8G8B8A8_SRGB);
            try {
                var wipeSettings = WipeSetup.Default;
                wipeSettings.ProgressThreshold = 1;
                wipe.ConfigureWipe(wipeSettings);
                wipeSettings.InitState = WipeInitState.Hidden;
                reveal.ConfigureWipe(wipeSettings);
                left.transform.position = new Vector3(-2.7f, 1.5f, 0);
                right.transform.position = new Vector3(2.7f, 1.5f, 0);
                left.transform.localScale = right.transform.localScale = Vector3.one * .13f;
                PaintWipeTests.Set(surface, "resolution", 512);
                meshObject.transform.localScale = Vector3.one * 2;
                meshObject.transform.position = new Vector3(0, -1, 0);
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.orthographic = true;
                camera.orthographicSize = 3.7f;
                camera.transform.position = new Vector3(0, 0, -12);
                camera.targetTexture = rt;
                rt.Create();
                var canvas = canvasObject.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                var imageRect = (RectTransform)imageObject.transform;
                imageRect.SetParent(canvas.transform, false);
                imageRect.sizeDelta = new Vector2(225, 180);
                imageRect.anchoredPosition = new Vector2(310, -142);
                var image = imageObject.AddComponent<Image>();
                image.sprite = art;
                image.preserveAspect = true;
                var ui = imageObject.AddComponent<PaintSurfaceImage>();
                PaintWipeTests.Set(ui, "format", PaintFormat.Color);
                PaintWipeTests.Set(ui, "resolution", 512);
                left.SetActive(true);
                right.SetActive(true);
                meshObject.SetActive(true);
                imageObject.SetActive(true);
                var render2D = Environment.GetEnvironmentVariable("RISEON_PAINT_RENDERER") == "2D";
                Assert.That(wipe.Texture, Is.Not.Null);
                Assert.That(reveal.Texture, Is.Not.Null);
                Assert.That(ui.Texture, Is.Not.Null);
                Assert.That(surface.Texture, Is.Not.Null);
                yield return PaintWipeTests.WaitReady(wipe);
                yield return PaintWipeTests.WaitReady(reveal);
                using var marker = ProfilerRecorder.StartNew(ProfilerCategory.Render, "RiseOn.Paint.Flush", 120);
                var times = new double[90];
                var clock = Stopwatch.StartNew();
                var timings = new FrameTiming[1];
                var gpuTimings = new double[times.Length];
                for (var i = -30; i < times.Length; i++) {
                    var t = Mathf.Clamp01(i / (times.Length - 1f));
                    var x = Mathf.Lerp(-.7f, .7f, t);
                    wipe.Stroke(new Vector2(-3.45f, .7f), new Vector2(-2.4f + x * .4f, 2.55f), .23f, .4f, WipeMode.Erase);
                    reveal.Stroke(new Vector2(2, .7f), new Vector2(3.1f + x * .4f, 2.48f), .25f, .5f, WipeMode.Reveal);
                    Dab(ui, new Brush(34, .8f, color: new Color(.75f, .07f, .02f, .75f)), new Vector2(t, .54f + .21f * Mathf.Sin(t * 10)));
                    if (surface.BeginStroke(new Brush(.26f, .8f, color: new Color(.03f, .38f, .8f)), out var stroke) is PaintStatus.Ready) {
                        surface.PaintWorld(stroke, new PaintSample3D(new Vector3(x, -1 + Mathf.Sin(t * 9) * .17f, 0), Vector3.back));
                        surface.EndStroke(stroke);
                    }
                    if (i == 0 && marker.Valid) {
                        marker.Stop();
                        marker.Reset();
                        marker.Start();
                    }
                    FrameTimingManager.CaptureFrameTimings();
                    clock.Restart();
                    yield return null;
                    if (i < 0) continue;
                    times[i] = clock.Elapsed.TotalMilliseconds;
                    if (FrameTimingManager.GetLatestTimings(1, timings) == 1)
                        gpuTimings[i] = timings[0].gpuFrameTime;
                }

                var rtPixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
                Assert.That(Array.Exists(rtPixels, pixel => pixel.b > 0), Is.True, "Offscreen mesh paint");
                Save(root, "mesh-atlas", (RenderTexture)surface.Texture);
                Capture("sprite-ui-" + (render2D ? "2d" : "universal"));
                if (!render2D) {
                    camera.orthographicSize = 1.4f;
                    camera.transform.position = new Vector3(0, -1, -12);
                    canvas.enabled = false;
                    Capture("mesh-seam-front");
                    camera.transform.position = new Vector3(1.2f, -.55f, -7);
                    camera.transform.LookAt(new Vector3(0, -1, 0));
                    Capture("mesh-seam-oblique");
                }
                var frames = string.Join(",", Array.ConvertAll(times, value => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture)));
                var samples = marker.Valid ? marker.ToArray() : Array.Empty<ProfilerRecorderSample>();
                using var report = new StreamWriter(Path.Combine(root, "editor-perf.txt"));
                report.WriteLine($"GPU={SystemInfo.graphicsDeviceName}; API={SystemInfo.graphicsDeviceType}; color={QualitySettings.activeColorSpace}");
                report.WriteLine("frame_ms=" + frames);
                report.WriteLine("gpu_ms=" + string.Join(",", Array.ConvertAll(gpuTimings,
                    value => value.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))));
                foreach (var sample in samples) report.WriteLine($"paint_cpu_ns={sample.Value}; count={sample.Count}");
                report.WriteLine("paint_owned_texture_bytes=" + PaintGpu.AllocatedTextureBytes);
                report.WriteLine("paint_checkpoint_reserved_bytes=" + PaintSurface.ReservedCheckpointBytes);

                void Capture(string label) {
                    var request = new RenderPipeline.StandardRequest { destination = rt };
                    foreach (var light in new[] { true, false }) {
                        camera.backgroundColor = light ? new Color(.91f, .9f, .85f) : new Color(.07f, .09f, .12f);
                        Canvas.ForceUpdateCanvases();
                        Assert.That(RenderPipeline.SupportsRenderRequest(camera, request), Is.True);
                        RenderPipeline.SubmitRenderRequest(camera, request);
                        Save(root, label + (light ? "-light" : "-dark"), rt);
                    }
                }
            } finally {
                Object.Destroy(cameraObject); Object.Destroy(rt); Object.Destroy(canvasObject);
                Object.Destroy(left); Object.Destroy(right); Object.Destroy(meshObject);
                Object.Destroy(mesh); Object.Destroy(original); Object.Destroy(art.texture); Object.Destroy(art);
            }
        }

        private static void Dab(PaintSurface surface, Brush brush, Vector2 position) {
            if (surface.BeginStroke(brush, out var stroke) is not PaintStatus.Ready) return;
            surface.PaintUV(stroke, new PaintSample2D(position));
            surface.EndStroke(stroke);
        }

        private static void Save(string root, string name, RenderTexture target) {
            var pixels = PaintWipeTests.Read(target);
            var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, false);
            try {
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(root, name + ".png"), texture.EncodeToPNG());
            } finally {
                Object.Destroy(texture);
            }
        }
    }
}
#endif