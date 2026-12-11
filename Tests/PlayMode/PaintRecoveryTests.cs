using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintRecoveryTests {
        private const BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private readonly List<Object> created = new();
        private object previousLimits;
        private bool previousLoaded;
        private long initialReservation;

        [UnitySetUp]
        public IEnumerator SetUp() {
            yield return Drain();
            initialReservation = PaintSurface.ReservedCheckpointBytes;
            previousLimits = StaticField(typeof(PaintLimits), "limits").GetValue(null);
            previousLoaded = (bool)StaticField(typeof(PaintLimits), "loaded").GetValue(null);
        }

        [UnityTearDown]
        public IEnumerator TearDown() {
            StaticField(typeof(PaintLimits), "limits").SetValue(null, previousLimits);
            StaticField(typeof(PaintLimits), "loaded").SetValue(null, previousLoaded);
            foreach (var item in created) if (item != null) Object.Destroy(item);
            created.Clear();
            yield return null;
            yield return Drain();
            Assert.That(PaintSurface.ReservedCheckpointBytes, Is.EqualTo(initialReservation), "All session and request reservations retire");
        }

        [UnityTest]
        public IEnumerator PendingCheckpointCannotChangeReplacementSessions() {
            var surface = Surface(32, out _);
            PaintGenericTests.Dot(surface, new Brush(6, 1));
            Submit(surface);
            var retired = History(surface);
            Assert.That(Pending(retired), Is.True, "Submit a real request without waiting for the GPU");
            var before = PaintSurface.ReservedCheckpointBytes;
            var persistent = (long)Field(retired, "reservation");
            for (var i = 0; i < 3; i++) {
                Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Ready));
                Assert.That(History(surface), Is.Not.SameAs(retired));
                Assert.That(PaintSurface.ReservedCheckpointBytes, Is.EqualTo(before + persistent), "Old native buffers remain charged");
                PaintGenericTests.Dot(surface, new Brush(3 + i, 1));
                Submit(surface);
            }
            var current = History(surface);
            yield return Wait(() => !Pending(retired));
            Assert.That(History(surface), Is.SameAs(current));
            Assert.That(Field(retired, "disposed"), Is.True);
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
            Assert.That(Field(surface, "resetOnLoss"), Is.False);
            yield return AssertRecovery(surface);
        }

        [UnityTest]
        public IEnumerator RetiredBuffersDeferPreparationUntilTheirActualRelease() {
            var limits = ScriptableObject.CreateInstance<PaintLimits>();
            created.Add(limits);
            typeof(PaintLimits).GetField("checkpointMiB", Fields).SetValue(limits, 1);
            StaticField(typeof(PaintLimits), "limits").SetValue(null, limits);
            StaticField(typeof(PaintLimits), "loaded").SetValue(null, true);
            var surface = Surface(256, out _);
            PaintGenericTests.Dot(surface, new Brush(12, 1));
            Submit(surface);
            var retired = History(surface);
            Assert.That(Pending(retired), Is.True);
            var before = PaintSurface.ReservedCheckpointBytes;
            var changes = new List<PaintStatus>();
            surface.OnStatusChanged += changes.Add;
            Assert.That(surface.ResetPaint(), Is.EqualTo(PaintStatus.Pending));
            Assert.That(History(surface), Is.Null);
            Assert.That(Field(surface, "resetOnLoss"), Is.False);
            Assert.That(PaintSurface.ReservedCheckpointBytes, Is.EqualTo(before), "Reservation stays until native disposal");
            Assert.That(surface.BeginStroke(new Brush(), out _), Is.EqualTo(PaintStatus.Pending));
            yield return Wait(() => surface.Status is PaintStatus.Ready);
            CollectionAssert.AreEqual(new[] { PaintStatus.Pending, PaintStatus.Ready }, changes);
            Assert.That(Field(retired, "disposed"), Is.True);
            Assert.That(History(surface), Is.Not.Null);
            Assert.That(PaintSurface.ReservedCheckpointBytes, Is.LessThanOrEqualTo(PaintLimits.CheckpointBytes));
            PaintGenericTests.Dot(surface, new Brush(8, 1));
            Submit(surface);
            yield return Drain();
            yield return AssertRecovery(surface);
        }

        [UnityTest]
        public IEnumerator DestroyDuringCheckpointReleasesOnlyItsOwnSession() {
            var surface = Surface(32, out var carrier);
            PaintGenericTests.Dot(surface, new Brush(6, 1));
            Submit(surface);
            var retired = History(surface);
            Assert.That(Pending(retired), Is.True);
            var before = PaintSurface.ReservedCheckpointBytes;
            Object.DestroyImmediate(carrier);
            Assert.That(PaintSurface.ReservedCheckpointBytes, Is.EqualTo(before));
            var peer = Surface(32, out _);
            PaintGenericTests.Dot(peer, new Brush(4, 1));
            Submit(peer);
            var current = History(peer);
            yield return Wait(() => !Pending(retired));
            Assert.That(Field(retired, "disposed"), Is.True);
            Assert.That(History(peer), Is.SameAs(current));
            Assert.That(peer.Status, Is.EqualTo(PaintStatus.Ready));
            yield return AssertRecovery(peer);
        }

        [UnityTest]
        public IEnumerator TextureLossDuringCheckpointKeepsTheReplayJournal() {
            var surface = Surface(32, out _);
            PaintGenericTests.Dot(surface, new Brush(6, 1));
            Submit(surface);
            var current = History(surface);
            Assert.That(Pending(current), Is.True);
            // Start a new GPU generation before the callback can publish its snapshot.
            var old = (RenderTexture)surface.Texture;
            old.Release();
            Submit(surface);
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.Recovering));
            yield return Wait(() => surface.Status is PaintStatus.Ready);
            Assert.That(History(surface), Is.SameAs(current));
            var pixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
            Assert.That(pixels[16 * 32 + 16].r, Is.EqualTo(255));
            yield return Drain();
            yield return AssertRecovery(surface);
        }

        private PaintSurfaceSprite Surface(int size, out GameObject carrier) {
            var sprite = PaintGenericTests.SolidSprite(size, size);
            created.Add(sprite.texture);
            created.Add(sprite);
            carrier = PaintGenericTests.SpriteTarget(sprite, out var surface);
            created.Add(carrier);
            // Force RGBA so the tight-budget case is independent of R8 support.
            PaintWipeTests.Set(surface, "format", PaintFormat.Color);
            carrier.SetActive(true);
            Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
            return surface;
        }

        private static IEnumerator AssertRecovery(PaintSurface surface) {
            var old = (RenderTexture)surface.Texture;
            var expected = PaintWipeTests.Read(old);
            Assert.That(Array.Exists(expected, pixel => pixel.r > 0), Is.True, "Artwork must exist before loss");
            old.Release();
            yield return Wait(() => surface.Status is PaintStatus.Ready && surface.Texture != old);
            CollectionAssert.AreEqual(expected, PaintWipeTests.Read((RenderTexture)surface.Texture), "Every texel survives texture loss");
        }

        private static void Submit(PaintSurface surface) {
            var budget = new PaintFrameBudget();
            PaintGpu.BeginFrame();
            try { surface.Tick(ref budget); }
            finally { PaintGpu.EndFrame(); }
        }

        private static IEnumerator Wait(Func<bool> condition) {
            var deadline = Time.realtimeSinceStartup + 8;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, "Asynchronous lifecycle completed before deadline");
        }

        private static IEnumerator Drain() {
            return Wait(() => (long)StaticField(typeof(PaintSurface), "incomingCheckpoints").GetValue(null) == 0 &&
                (long)StaticField(typeof(PaintSurface), "progressStaging").GetValue(null) == 0);
        }

        private static FieldInfo StaticField(Type type, string name) => type.GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
        private static object History(PaintSurface surface) => Field(surface, "history");
        private static bool Pending(object history) => (bool)history.GetType().GetProperty("Pending", Fields).GetValue(history);
        private static object Field(object value, string name) =>
            (value is PaintSurface ? typeof(PaintSurface) : value.GetType()).GetField(name, Fields).GetValue(value);
    }
}