using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintReviewTests {
        private readonly List<Object> created = new();

        [UnityTearDown]
        public IEnumerator Release() {
            foreach (var item in created) Object.Destroy(item);
            created.Clear();
            yield return null;
        }

        [UnityTest]
        public IEnumerator WipeStatusWaitsForCurrentBaseline() {
            var surface = Wipe(out var renderer);
            IWipeTarget target = surface;
            var changes = new List<PaintStatus>();
            target.OnStatusChanged += changes.Add;
            Assert.That(target.Status, Is.EqualTo(PaintStatus.Pending));
            var frame = new PaintFrameBudget();
            surface.Tick(ref frame); // Submit the first capture before changing generation.
            var empty = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            empty.SetPixels32(new Color32[64 * 64]);
            empty.Apply();
            created.Add(empty);
            renderer.sprite = Sprite.Create(empty, new Rect(0, 0, 64, 64), new Vector2(.5f, .5f), 64, 0, SpriteMeshType.FullRect);
            created.Add(renderer.sprite);
            Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Pending));
            yield return Wait(() => target.Status is PaintStatus.ProgressUnavailable);
            CollectionAssert.DoesNotContain(changes, PaintStatus.Ready);
            Assert.That(target.HasProgress, Is.False);

            renderer.sprite = Solid();
            Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Pending));
            yield return PaintWipeTests.WaitReady(target);
            CollectionAssert.AreEqual(new[] { PaintStatus.ProgressUnavailable, PaintStatus.Pending, PaintStatus.Ready }, changes);
        }

        [UnityTest]
        public IEnumerator ResetRestartsOnlyAnAutomaticallyRetiredSurface() {
            var setup = WipeSetup.Default;
            setup.FadeDuration = .15f;
            var surface = Wipe(out _, setup);
            yield return PaintWipeTests.WaitReady(surface);
            var finished = 0;
            surface.OnProgressThresholdReached.AddListener(() => {
                finished++;
                surface.enabled = false;
                surface.enabled = true;
                Assert.That(surface.Status, Is.Not.EqualTo(PaintStatus.Completed));
            });
            surface.Stroke(Vector2.zero, Vector2.zero, 5, 1, WipeMode.Erase);
            yield return Wait(() => surface.Status is PaintStatus.Completed);
            Assert.That(surface.enabled, Is.False);
            Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Pending));
            Assert.That(surface.enabled, Is.True);
            yield return PaintWipeTests.WaitReady(surface);
            surface.Stroke(Vector2.zero, Vector2.zero, 5, 1, WipeMode.Erase);
            yield return Wait(() => surface.Status is PaintStatus.Completed);
            Assert.That(finished, Is.EqualTo(2));
            surface.enabled = true;
            surface.enabled = false;
            surface.ResetPaint();
            Assert.That(surface.enabled, Is.False);
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.Inactive));
            surface.enabled = true;
            yield return PaintWipeTests.WaitReady(surface);
        }

        [UnityTest]
        public IEnumerator WiperPreservesReleaseTailAndRepeatedTargetEntries() {
            var a = Wipe(out _);
            var b = Wipe(out _);
            var input = New("Wiper provider");
            var provider = input.AddComponent<WipeTestProvider>();
            provider.targets = new IWipeTarget[] { a, b, b };
            var wiper = input.AddComponent<Wiper>();
            PaintWipeTests.Set(wiper, "radius", .04f);
            yield return PaintWipeTests.WaitReady(a);
            yield return PaintWipeTests.WaitReady(b);
            var fill = new Vector2(0, -.4f);
            for (var i = 0; i < 254; i++) {
                a.Stroke(fill, fill, .02f, 1, WipeMode.Erase);
                b.Stroke(fill, fill, .02f, 1, WipeMode.Erase);
            }
            var accepted = new Vector2(-.35f, .2f);
            var discardedBridge = new Vector2(.35f, .2f);
            var last = new Vector2(.35f, -.2f);
            wiper.Move(accepted);
            var queued = typeof(PaintSurface).GetField("count",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(queued.GetValue(a), Is.EqualTo(255));
            Assert.That(queued.GetValue(b), Is.EqualTo(256));
            wiper.Move(new Vector2(-.35f, .3f));
            wiper.Move(discardedBridge);
            wiper.EndMove(); // Both surfaces are saturated here.
            wiper.Move(last); // The next gesture must not reuse the previous endpoint.
            wiper.EndMove();
            wiper.enabled = false; // The scheduler owns the release tail.
            for (var i = 0; i < 7; i++) yield return null;
            foreach (var target in new[] { a, b }) {
                var pixels = PaintWipeTests.Read((RenderTexture)target.Texture);
                Assert.That(R(pixels, accepted), Is.Zero);
                Assert.That(R(pixels, discardedBridge), Is.Zero);
                Assert.That(R(pixels, last), Is.Zero);
                Assert.That(R(pixels, new Vector2(0, .25f)), Is.EqualTo(255));
                Assert.That(R(pixels, new Vector2(.35f, 0)), Is.EqualTo(255));
            }
        }

        [UnityTest]
        public IEnumerator WiperMapsEachEndpointBeforeReparentScaleAndFlip() {
            var surface = Wipe(out var renderer);
            var input = New("Wiper provider");
            input.AddComponent<WipeTestProvider>().surface = surface;
            var wiper = input.AddComponent<Wiper>();
            PaintWipeTests.Set(wiper, "radius", .06f);
            yield return PaintWipeTests.WaitReady(surface);
            wiper.Move(new Vector2(-.3f, 0));
            var parent = New("New parent");
            surface.transform.SetParent(parent.transform, false);
            parent.transform.position = new Vector3(10, 0);
            parent.transform.localScale = Vector3.one * 2;
            renderer.flipX = true;
            wiper.Move(new Vector2(9.4f, 0));
            wiper.EndMove();
            yield return null;
            var pixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
            Assert.That(R(pixels, Vector2.zero), Is.Zero, "The stamped capsule keeps both original texel endpoints.");
            Assert.That(R(pixels, new Vector2(.46f, 0)), Is.EqualTo(255), "The old world point must not be remapped through the new pose.");
        }

        [UnityTest]
        public IEnumerator WorldCanvasClipTracksRelativeMapping() {
            var sprite = Solid();
            var root = New("World canvas", typeof(RectTransform), typeof(Canvas));
            root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var mask = New("Mask", typeof(RectTransform), typeof(Image), typeof(Mask));
            var image = New("Dirt", typeof(RectTransform), typeof(Image));
            mask.transform.SetParent(root.transform, false);
            image.transform.SetParent(mask.transform, false);
            mask.GetComponent<Image>().sprite = image.GetComponent<Image>().sprite = sprite;
            image.SetActive(false);
            var surface = image.AddComponent<PaintSurfaceImage>();
            surface.ConfigureWipe(WipeSetup.Default, mask.GetComponent<Mask>());
            image.SetActive(true);
            yield return PaintWipeTests.WaitReady(surface);
            root.transform.SetPositionAndRotation(new Vector3(0, 0, 20), Quaternion.Euler(0, 60, 0));
            yield return null;
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
            image.transform.localPosition += Vector3.right * 5;
            yield return null;
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.InvalidSetup));
        }

        [Test]
        public void MissingProviderDiffersFromAnEmptyProvider() {
            var input = New("Wiper");
            var wiper = input.AddComponent<Wiper>();
            LogAssert.Expect(LogType.Warning, "Paint: Wiper needs a live target provider with a target list.");
            wiper.Move(Vector2.zero);
            Assert.That(wiper.InputStatus, Is.EqualTo(PaintStatus.InvalidSetup));
            var provider = input.AddComponent<WipeTestProvider>();
            provider.targets = Array.Empty<IWipeTarget>();
            wiper.Move(Vector2.zero);
            Assert.That(wiper.InputStatus, Is.EqualTo(PaintStatus.Ready));
            Object.DestroyImmediate(provider);
            LogAssert.Expect(LogType.Warning, "Paint: Wiper needs a live target provider with a target list.");
            wiper.Move(Vector2.zero);
            Assert.That(wiper.InputStatus, Is.EqualTo(PaintStatus.InvalidSetup));
        }

        [UnityTest]
        public IEnumerator DragZigzagDropsAnOverloadedTailWithoutBridging() {
            var sprite = Solid();
            var surfaceObject = PaintGenericTests.SpriteTarget(sprite, out var surface);
            created.Add(surfaceObject);
            surfaceObject.SetActive(true);
            var camera = New("Drag camera", typeof(Camera)).GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = .5f;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.pixelRect = new Rect(0, 0, 640, 640);
            var drag = New("Paint drag").AddComponent<PaintDrag>();
            PaintWipeTests.Set(drag, "surface", surface);
            PaintWipeTests.Set(drag, "radius", 15f);
            Assert.That(surface.BeginStroke(new Brush(1), out var busy), Is.EqualTo(PaintStatus.Ready));
            for (var i = 0; i < 256; i++) {
                surface.BreakStroke(busy);
                Assert.That(surface.PaintUV(busy, new PaintSample2D(new Vector2(.5f, .08f))), Is.EqualTo(PaintStatus.Ready));
            }
            surface.EndStroke(busy);
            var eventData = new PointerEventData(null) { pointerId = 10 };
            var raycaster = camera.gameObject.AddComponent<PhysicsRaycaster>();
            eventData.pointerPressRaycast = new RaycastResult { module = raycaster };
            Position(new Vector2(-.25f, .2f));
            drag.OnPointerDown(eventData);
            for (var i = 0; i < 20; i++) {
                Position(new Vector2(-.25f - i % 2 * .05f, .2f + i % 2 * .05f));
                drag.OnDrag(eventData);
            }
            Position(new Vector2(.25f, .2f));
            drag.OnDrag(eventData);
            Assert.That(drag.InputStatus, Is.EqualTo(PaintStatus.BudgetExceeded));
            drag.OnPointerUp(eventData);
            for (var i = 0; i < 9; i++) yield return null;
            var pixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
            Assert.That(R(pixels, new Vector2(.25f, .2f)), Is.GreaterThan(0));
            Assert.That(R(pixels, new Vector2(0, .2f)), Is.Zero);

            void Position(Vector2 world) => eventData.position = camera.WorldToScreenPoint(world);
        }

        private Sprite Solid() {
            var texture = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            var pixels = new Color32[64 * 64];
            Array.Fill(pixels, new Color32(255, 255, 255, 255));
            texture.SetPixels32(pixels);
            texture.Apply();
            created.Add(texture);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 64, 64), new Vector2(.5f, .5f), 64);
            created.Add(sprite);
            return sprite;
        }

        private PaintSurfaceSprite Wipe(out SpriteRenderer renderer, WipeSetup? setup = null) {
            var target = PaintGenericTests.SpriteTarget(Solid(), out var surface);
            created.Add(target);
            renderer = target.GetComponent<SpriteRenderer>();
            surface.ConfigureWipe(setup ?? WipeSetup.Default);
            target.SetActive(true);
            return surface;
        }

        private GameObject New(string name, params Type[] types) {
            var go = new GameObject(name, types);
            created.Add(go);
            return go;
        }

        private static byte R(Color32[] pixels, Vector2 uv) =>
            pixels[Mathf.FloorToInt((uv.y + .5f) * 64) * 64 + Mathf.FloorToInt((uv.x + .5f) * 64)].r;

        private static IEnumerator Wait(Func<bool> predicate) {
            var deadline = Time.realtimeSinceStartup + 5;
            while (!predicate() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(predicate(), Is.True);
        }
    }
}