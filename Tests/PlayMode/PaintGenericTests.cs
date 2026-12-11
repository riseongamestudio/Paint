using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintGenericTests {
        [TestCase(WipeMode.Erase)]
        [TestCase(WipeMode.Reveal)]
        public void CapsuleBatchPreservesDestinationAcrossTheWholeMask(WipeMode mode) {
            var sprite = SolidSprite(32, 32);
            try {
                using var gpu = new PaintGpu(PaintResources.Load(), PaintFormat.Mask, new Vector2Int(32, 32),
                    sprite, true, WipeSetup.Default, WipeClip.None, null, null, 0, 0);
                var snapshot = new byte[32 * 32 * gpu.Stride];
                for (var i = 0; i < snapshot.Length; i++) snapshot[i] = (byte)(64 + i / gpu.Stride % 128);
                gpu.Restore(snapshot);
                var before = PaintWipeTests.Read(gpu.Texture);
                PaintGpu.BeginFrame();
                try {
                    gpu.Capsule(new Vector2(8.5f, 16.5f), new Vector2(8.5f, 16.5f), 3, 1, mode);
                    gpu.Capsule(new Vector2(24.5f, 16.5f), new Vector2(24.5f, 16.5f), 3, 1, mode);
                    gpu.Execute();
                } finally {
                    PaintGpu.EndFrame();
                }
                var after = PaintWipeTests.Read(gpu.Texture);
                for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++) {
                    var point = new Vector2(x + .5f, y + .5f);
                    var inside = Vector2.Distance(point, new Vector2(8.5f, 16.5f)) < 3 ||
                        Vector2.Distance(point, new Vector2(24.5f, 16.5f)) < 3;
                    var expected = inside ? mode is WipeMode.Erase ? 0 : 255 : before[y * 32 + x].r;
                    Assert.That(after[y * 32 + x].r, Is.EqualTo(expected).Within(1), $"{mode} ({x}, {y})");
                }
            } finally {
                Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        [Test]
        public void DabBatchPreservesUnoccupiedAndUntouchedTexels() {
            var sprite = SolidSprite(32, 32);
            var pixels = sprite.texture.GetPixels32();
            for (var y = 0; y < 32; y++)
            for (var x = 0; x < 16; x++) pixels[y * 32 + x].a = 0;
            sprite.texture.SetPixels32(pixels);
            sprite.texture.Apply();
            try {
                using var gpu = new PaintGpu(PaintResources.Load(), PaintFormat.Color, new Vector2Int(32, 32),
                    sprite, false, WipeSetup.Default, WipeClip.None, null, null, 0, 0);
                var snapshot = new byte[32 * 32 * gpu.Stride];
                for (var i = 0; i < snapshot.Length; i++) snapshot[i] = 93;
                gpu.Restore(snapshot); // Nonzero pixels outside occupancy make discarded-fragment preservation observable.
                var before = PaintWipeTests.Read(gpu.Texture);
                var brush = new Brush(4, 1, color: Color.red, blend: PaintBlend.Replace);
                var left = new PaintDab(brush, 1, new Vector2(.25f, .5f), new Vector2(4, 0), new Vector2(0, 4));
                var right = new PaintDab(brush, 1, new Vector2(.75f, .5f), new Vector2(4, 0), new Vector2(0, 4));
                PaintGpu.BeginFrame();
                try {
                    gpu.Dab(left, gpu.Bounds(left));
                    gpu.Dab(right, gpu.Bounds(right));
                    gpu.Execute();
                } finally {
                    PaintGpu.EndFrame();
                }
                var after = PaintWipeTests.Read(gpu.Texture);
                for (var y = 0; y < 32; y++)
                for (var x = 0; x < 32; x++) {
                    if (x < 16 || Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(24, 16)) > 8)
                        Assert.That(after[y * 32 + x], Is.EqualTo(before[y * 32 + x]), $"Preserved ({x}, {y})");
                }
                Assert.That(after[16 * 32 + 24], Is.EqualTo(new Color32(255, 0, 0, 255)));
            } finally {
                Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        [UnityTest]
        public IEnumerator FrameBatchKeepsSharedScratchAndReadbacksInOrder() {
            var sprite = SolidSprite(32, 32);
            var first = SpriteTarget(sprite, out var a);
            var second = SpriteTarget(sprite, out var b);
            PaintWipeTests.Set(a, "format", PaintFormat.Color);
            PaintWipeTests.Set(b, "format", PaintFormat.Color);
            try {
                first.SetActive(true);
                second.SetActive(true);
                Dot(a, new Brush(8, 1, color: Color.red, blend: PaintBlend.Replace));
                Dot(b, new Brush(8, 1, color: Color.green, blend: PaintBlend.Replace));
                var budget = new PaintFrameBudget();
                var received = 0;
                PaintGpu.BeginFrame();
                try {
                    a.Tick(ref budget);
                    b.Tick(ref budget);
                    foreach (var surface in new[] { a, b }) {
                        var gpu = (PaintGpu)typeof(PaintSurface).GetField("gpu",
                            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(surface);
                        var expected = surface == a ? new Color32(255, 0, 0, 255) : new Color32(0, 255, 0, 255);
                        gpu.Readback((RenderTexture)surface.Texture, 0, request => {
                            Assert.That(request.hasError, Is.False);
                            Assert.That(request.GetData<Color32>()[16 * 32 + 16], Is.EqualTo(expected));
                            received++;
                        });
                    }
                } finally {
                    PaintGpu.EndFrame();
                }
                var deadline = Time.realtimeSinceStartup + 4;
                while (received < 2 && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(received, Is.EqualTo(2));
            } finally {
                Object.Destroy(first); Object.Destroy(second); Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        [UnityTest]
        public IEnumerator BlendMatchesPremultipliedByteOracle() {
            var sprite = SolidSprite(31, 27);
            var carrier = SpriteTarget(sprite, out var surface);
            PaintWipeTests.Set(surface, "format", PaintFormat.Color);
            try {
                carrier.SetActive(true);
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
                var src = new Color(.85f, .41f, .22f, .48f);
                var seed = new Color(.28f, .72f, .51f, .61f);
                foreach (PaintBlend operation in Enum.GetValues(typeof(PaintBlend))) {
                    // Reset each oracle case after the previous checkpoint releases its buffers.
                    UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                    Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Ready));
                    Dot(surface, new Brush(6, 1, color: seed));
                    yield return null;
                    Dot(surface, new Brush(6, 1, color: src, opacity: .5f, blend: operation));
                    yield return null;
                    var size = surface.TextureSize;
                    var actual = PaintWipeTests.Read((RenderTexture)surface.Texture)[size.y / 2 * size.x + size.x / 2];
                    var expected = (Color32)Blend(operation, (Color)(Color32)Premultiply(seed), src, .5f);
                    AssertPixel(expected, actual, operation.ToString());
                }
            } finally {
                Object.Destroy(carrier); Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        [UnityTest]
        public IEnumerator ProgressWeightsAndRecoveryPreserveRevision() {
            var sprite = SolidSprite(29, 17);
            var carrier = SpriteTarget(sprite, out var surface);
            PaintWipeTests.Set(surface, "progressMode", PaintProgressMode.MaskCoverage);
            try {
                carrier.SetActive(true);
                var deadline = Time.realtimeSinceStartup + 4;
                while (!surface.HasProgress && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(surface.HasProgress, Is.True);
                Assert.That(surface.Progress, Is.Zero);
                Dot(surface, new Brush(6, 1));
                yield return null;
                while (surface.Progress == 0 && Time.realtimeSinceStartup < deadline) yield return null;
                var before = PaintWipeTests.Read((RenderTexture)surface.Texture);
                var covered = Array.FindAll(before, pixel => pixel.r >= .95f * 255).Length;
                Assert.That(covered, Is.GreaterThan(0));
                Assert.That(surface.Progress, Is.EqualTo((float)covered / before.Length).Within(1e-6));
                yield return new WaitForSecondsRealtime(.65f);
                Dot(surface, new Brush(2, 1, blend: PaintBlend.Erase));
                yield return null;
                var old = (RenderTexture)surface.Texture;
                var after = PaintWipeTests.Read(old);
                old.Release();
                var recoveryDeadline = Time.realtimeSinceStartup + 5;
                do {
                    yield return null;
                } while ((surface.Status is PaintStatus.Recovering || surface.Texture == old) &&
                    Time.realtimeSinceStartup < recoveryDeadline);
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
                Assert.That(surface.Texture, Is.Not.SameAs(old));
                var recovered = PaintWipeTests.Read((RenderTexture)surface.Texture);
                CollectionAssert.AreEqual(after, recovered);
            } finally {
                Object.Destroy(carrier); Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        [UnityTest]
        public IEnumerator OwnerConflictAndFourHandles() {
            var sprite = SolidSprite(29, 17);
            var carrier = SpriteTarget(sprite, out var surface);
            var target = carrier.GetComponent<SpriteRenderer>();
            var original = target.sharedMaterial;
            var duplicate = carrier.AddComponent<PaintSurfaceSprite>();
            try {
                carrier.SetActive(true);
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
                Assert.That(duplicate.Status, Is.EqualTo(PaintStatus.InvalidSetup));
                for (var i = 0; i < 4; i++) Assert.That(surface.BeginStroke(new Brush(), out _), Is.EqualTo(PaintStatus.Ready));
                Assert.That(surface.BeginStroke(new Brush(), out _), Is.EqualTo(PaintStatus.BudgetExceeded));
                target.sharedMaterial = original;
                yield return null;
                yield return null;
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.InvalidSetup));
                Assert.That(target.sharedMaterial, Is.SameAs(original));
            } finally {
                Object.Destroy(carrier); Object.Destroy(sprite.texture); Object.Destroy(sprite);
            }
        }

        internal static void Dot(PaintSurface surface, Brush brush) {
            Assert.That(surface.BeginStroke(brush, out var stroke), Is.EqualTo(PaintStatus.Ready));
            Assert.That(surface.PaintUV(stroke, new PaintSample2D(new Vector2(.5f, .5f))), Is.EqualTo(PaintStatus.Ready));
            Assert.That(surface.EndStroke(stroke), Is.EqualTo(PaintStatus.Ready));
        }

        internal static Sprite SolidSprite(int width, int height) {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false);
            var pixels = new Color32[width * height];
            Array.Fill(pixels, new Color32(214, 199, 176, 255));
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 20, 0, SpriteMeshType.FullRect);
        }

        internal static GameObject SpriteTarget(Sprite sprite, out PaintSurfaceSprite surface) {
            var carrier = new GameObject("Paint sprite fixture");
            carrier.SetActive(false);
            carrier.AddComponent<SpriteRenderer>().sprite = sprite;
            surface = carrier.AddComponent<PaintSurfaceSprite>();
            PaintWipeTests.Set(surface, "resolution", (int)Mathf.Max(sprite.rect.width, sprite.rect.height));
            return carrier;
        }

        private static Color Premultiply(Color s) => new(s.r * s.a, s.g * s.a, s.b * s.a, s.a);

        private static Color Blend(PaintBlend blend, Color d, Color source, float m) {
            var s = Premultiply(source);
            var a = m * s.a;
            return blend switch {
                PaintBlend.Normal => s * m + (1 - a) * d,
                PaintBlend.Add => d + m * s,
                PaintBlend.Multiply => new Color(Mathf.Lerp(d.r, d.r * source.r, a),
                    Mathf.Lerp(d.g, d.g * source.g, a), Mathf.Lerp(d.b, d.b * source.b, a), d.a),
                PaintBlend.Erase => d * (1 - a),
                PaintBlend.Max => new Color(Mathf.Max(d.r, m * s.r), Mathf.Max(d.g, m * s.g),
                    Mathf.Max(d.b, m * s.b), Mathf.Max(d.a, m * s.a)),
                PaintBlend.Min => new Color(Mathf.Min(d.r, Mathf.Lerp(1, s.r, m)), Mathf.Min(d.g, Mathf.Lerp(1, s.g, m)),
                    Mathf.Min(d.b, Mathf.Lerp(1, s.b, m)), Mathf.Min(d.a, Mathf.Lerp(1, s.a, m))),
                PaintBlend.Replace => Color.Lerp(d, s, m),
                _ => throw new ArgumentOutOfRangeException(nameof(blend))
            };
        }

        private static void AssertPixel(Color32 expected, Color32 actual, string label) {
            TestContext.WriteLine($"{label}: expected {expected}, actual {actual}");
            Assert.That(actual.r, Is.EqualTo(expected.r).Within(1), label + " R");
            Assert.That(actual.g, Is.EqualTo(expected.g).Within(1), label + " G");
            Assert.That(actual.b, Is.EqualTo(expected.b).Within(1), label + " B");
            Assert.That(actual.a, Is.EqualTo(expected.a).Within(1), label + " A");
        }
    }
}