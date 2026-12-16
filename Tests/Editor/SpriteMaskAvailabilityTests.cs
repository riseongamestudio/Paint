using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Editor.Tests {
    public sealed class SpriteMaskAvailabilityTests {
        [Test]
        public void UnclippedSpriteAuthoringRetainsTargetAndWipe() {
            var go = new GameObject("Unclipped Paint"); go.SetActive(false);
            try {
                var renderer = go.AddComponent<SpriteRenderer>();
                var surface = go.AddComponent<PaintSurfaceSprite>();
                PaintAuthoring.ConfigureWipe(surface, renderer, WipeSetup.Default);
                using var data = new SerializedObject(surface);
                Assert.That(surface.WipeConfigured, Is.True);
                Assert.That(data.FindProperty("target").objectReferenceValue, Is.SameAs(renderer));
                Assert.That(data.FindProperty("clip").objectReferenceValue, Is.Null);
                Assert.That(data.FindProperty("clipConfigured").boolValue, Is.False);
            } finally { Object.DestroyImmediate(go); }
        }

#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
        [Test]
        public void TypedMaskReferenceAndAuthoredMarkerSurviveSerialization() {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/TypedPaintMask.prefab");
            var go = new GameObject("Typed Paint Mask"); go.SetActive(false);
            try {
                var clip = go.AddComponent<SpriteMask>();
                var renderer = go.AddComponent<SpriteRenderer>();
                var surface = go.AddComponent<PaintSurfaceSprite>();
                PaintAuthoring.SetTarget(surface, renderer);
                Assert.That(surface.ConfigureWipe(WipeSetup.Default, clip), Is.EqualTo(PaintStatus.Ready));
                PrefabUtility.SaveAsPrefabAsset(go, path);
                var loaded = PrefabUtility.LoadPrefabContents(path);
                try {
                    var reloaded = loaded.GetComponent<PaintSurfaceSprite>();
                    using var data = new SerializedObject(reloaded);
                    Assert.That(data.FindProperty("clip").objectReferenceValue, Is.SameAs(loaded.GetComponent<SpriteMask>()));
                    Assert.That(data.FindProperty("clipConfigured").boolValue, Is.True);
                    Assert.That(typeof(PaintSurfaceSprite).GetField("clip", BindingFlags.Instance | BindingFlags.NonPublic).FieldType, Is.EqualTo(typeof(SpriteMask)));
                    Assert.That(reloaded.ConfigureWipe(WipeSetup.Default, null), Is.EqualTo(PaintStatus.Ready));
                    using var cleared = new SerializedObject(reloaded);
                    Assert.That(cleared.FindProperty("clipConfigured").boolValue, Is.False);
                    PaintAuthoring.ConfigureWipe(reloaded, loaded.GetComponent<SpriteRenderer>(), loaded.GetComponent<SpriteMask>(), WipeSetup.Default);
                    PaintAuthoring.ConfigureWipe(reloaded, loaded.GetComponent<SpriteRenderer>(), null, WipeSetup.Default);
                    PrefabUtility.SaveAsPrefabAsset(loaded, path);
                } finally { PrefabUtility.UnloadPrefabContents(loaded); }
                loaded = PrefabUtility.LoadPrefabContents(path);
                try {
                    using var cleared = new SerializedObject(loaded.GetComponent<PaintSurfaceSprite>());
                    Assert.That(cleared.FindProperty("clip").objectReferenceValue, Is.Null);
                    Assert.That(cleared.FindProperty("clipConfigured").boolValue, Is.False);
                } finally { PrefabUtility.UnloadPrefabContents(loaded); }
            } finally { Object.DestroyImmediate(go); AssetDatabase.DeleteAsset(path); }
        }

        [UnityTest]
        public IEnumerator InspectorAssignClearAndUndoKeepAuthoredMarker() {
            var go = new GameObject("Inspector Paint Mask"); go.SetActive(false);
            try {
                var clip = go.AddComponent<SpriteMask>();
                var surface = go.AddComponent<PaintSurfaceSprite>();
                Undo.IncrementCurrentGroup();
                using (var data = new SerializedObject(surface)) {
                    data.FindProperty("clip").objectReferenceValue = clip; data.ApplyModifiedProperties();
                }
                yield return WaitMarker(surface, true);
                Undo.IncrementCurrentGroup();
                using (var data = new SerializedObject(surface)) {
                    data.FindProperty("clip").objectReferenceValue = null; data.ApplyModifiedProperties();
                }
                Undo.FlushUndoRecordObjects();
                yield return WaitMarker(surface, false);
                Undo.PerformUndo(); yield return WaitMarker(surface, true);
                Undo.PerformRedo(); yield return WaitMarker(surface, false);
            } finally { Object.DestroyImmediate(go); }
        }
        private static IEnumerator WaitMarker(PaintSurfaceSprite surface, bool expected) {
            var until = EditorApplication.timeSinceStartup + 2;
            while (true) {
                using var data = new SerializedObject(surface);
                if (data.FindProperty("clipConfigured").boolValue == expected) yield break;
                Assert.That(EditorApplication.timeSinceStartup, Is.LessThan(until), "Inspector marker did not follow its reference on editor updates.");
                yield return null;
            }
        }
#else
        [TestCase(false, false, false, PaintStatus.Ready)]
        [TestCase(true, false, false, PaintStatus.Unsupported)]
        [TestCase(false, true, false, PaintStatus.Unsupported)]
        [TestCase(false, false, true, PaintStatus.Unsupported)]
        public void MissingModuleRejectsAuthoredMaskWithoutDiscardingData(bool authored, bool reference, bool interaction, PaintStatus expected) {
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/UnloadedPaintMask.prefab");
            var texturePath = AssetDatabase.GenerateUniqueAssetPath("Assets/UnloadedPaintTexture.asset");
            var go = new GameObject("Paint Without Native Mask"); go.SetActive(false);
            var texture = new Texture2D(4, 4);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 4, 4), Vector2.one * .5f);
            try {
                AssetDatabase.CreateAsset(texture, texturePath); AssetDatabase.AddObjectToAsset(sprite, texture); AssetDatabase.SaveAssets();
                var renderer = go.AddComponent<SpriteRenderer>(); renderer.sprite = sprite;
                renderer.maskInteraction = interaction ? SpriteMaskInteraction.VisibleInsideMask : SpriteMaskInteraction.None;
                var surface = go.AddComponent<PaintSurfaceSprite>();
                PaintAuthoring.ConfigureWipe(surface, renderer, WipeSetup.Default);
                using (var data = new SerializedObject(surface)) {
                    data.FindProperty("clipConfigured").boolValue = authored;
                    data.FindProperty("clip").objectReferenceValue = reference ? renderer : null;
                    data.ApplyModifiedPropertiesWithoutUndo();
                }
                PrefabUtility.SaveAsPrefabAsset(go, path);
                var loaded = PrefabUtility.LoadPrefabContents(path);
                try {
                    var reloaded = loaded.GetComponent<PaintSurfaceSprite>();
                    if (expected == PaintStatus.Unsupported)
                        LogAssert.Expect(LogType.Warning, "Paint: Sprite Mask requires com.unity.modules.spritemask 1.0.0. Install the built-in package before using this authored mask.");
                    var validate = typeof(PaintSurfaceSprite).GetMethod("ValidateTarget", BindingFlags.Instance | BindingFlags.NonPublic);
                    Assert.That(validate.Invoke(reloaded, null), Is.EqualTo(expected));
                    using var check = new SerializedObject(reloaded);
                    Assert.That(check.FindProperty("clipConfigured").boolValue, Is.EqualTo(authored));
                    Assert.That(check.FindProperty("clip").objectReferenceValue, Is.EqualTo(reference ? loaded.GetComponent<SpriteRenderer>() : null));
                } finally { PrefabUtility.UnloadPrefabContents(loaded); }
            } finally { Object.DestroyImmediate(go); AssetDatabase.DeleteAsset(path); AssetDatabase.DeleteAsset(texturePath); }
        }
#endif
    }
}