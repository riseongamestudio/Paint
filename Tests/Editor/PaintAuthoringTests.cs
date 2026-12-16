using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Editor.Tests {
    public sealed class PaintAuthoringTests {
        [Test]
        public void WipeSetupAndProviderSurviveUndoRedoAndPrefabReload() {
            var go = new GameObject("Paint Authoring");
            var prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/PaintAuthoringProbe.prefab");
            try {
                var sprite = go.AddComponent<SpriteRenderer>();
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
                var clip = go.AddComponent<SpriteMask>();
#endif
                var surface = go.AddComponent<PaintSurfaceSprite>();
                var imageObject = new GameObject("Image", typeof(RectTransform), typeof(Image), typeof(Mask));
                imageObject.transform.SetParent(go.transform, false);
                var image = imageObject.GetComponent<Image>();
                var imageClip = imageObject.GetComponent<Mask>();
                var ui = imageObject.AddComponent<PaintSurfaceImage>();
                var wiper = go.AddComponent<Wiper>();
                var provider = go.GetComponent<WipeTargetProviderRef>();
                var drag = go.AddComponent<PaintDrag>();
                var setup = WipeSetup.Default;
                setup.MaxMaskSize = 273;
                setup.InitState = WipeInitState.Hidden;
                Undo.IncrementCurrentGroup();
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
                PaintAuthoring.ConfigureWipe(surface, sprite, clip, setup);
#else
                PaintAuthoring.ConfigureWipe(surface, sprite, setup);
#endif
                PaintAuthoring.ConfigureWipe(ui, image, imageClip, setup);
                PaintAuthoring.SetTargets(provider, new IWipeTarget[] { surface, ui });
                PaintAuthoring.SetProvider(wiper, provider);
                PaintAuthoring.SetTarget(drag, ui);
                Undo.FlushUndoRecordObjects();
                Assert.That(surface.WipeConfigured, Is.True);
                Assert.That(ui.WipeConfigured, Is.True);
                Undo.PerformUndo();
                Assert.That(surface.WipeConfigured, Is.False);
                Assert.That(ui.WipeConfigured, Is.False);
                Assert.That(provider.WipeTargets, Is.Empty);
                Undo.PerformRedo();
                Assert.That(provider.WipeTargets, Has.Count.EqualTo(2));
                Assert.That(ui.WipeConfigured, Is.True);

                UnityEditor.PrefabUtility.SaveAsPrefabAsset(go, prefabPath);
                var contents = UnityEditor.PrefabUtility.LoadPrefabContents(prefabPath);
                try {
                    var reload = contents.GetComponent<PaintSurfaceSprite>();
                    var reloadUi = contents.GetComponentInChildren<PaintSurfaceImage>();
#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
                    AssertConfig(reload, contents.GetComponent<SpriteRenderer>(), contents.GetComponent<SpriteMask>());
#else
                    AssertConfig(reload, contents.GetComponent<SpriteRenderer>(), null);
#endif
                    AssertConfig(reloadUi, reloadUi.GetComponent<Image>(), reloadUi.GetComponent<Mask>());
                    var refs = contents.GetComponent<WipeTargetProviderRef>();
                    Assert.That(refs.WipeTargets[0], Is.SameAs(reload));
                    Assert.That(refs.WipeTargets[1], Is.SameAs(reloadUi));
                    using var data = new SerializedObject(contents.GetComponent<Wiper>());
                    Assert.That(data.FindProperty("provider.value").objectReferenceValue, Is.SameAs(refs));
                    using var dragData = new SerializedObject(contents.GetComponent<PaintDrag>());
                    Assert.That(dragData.FindProperty("surface").objectReferenceValue, Is.SameAs(reloadUi));
                } finally {
                    UnityEditor.PrefabUtility.UnloadPrefabContents(contents);
                }
            } finally {
                Object.DestroyImmediate(go);
                AssetDatabase.DeleteAsset(prefabPath);
            }
        }

        private static void AssertConfig(PaintSurface surface, Object target, Object clip) {
            using var data = new SerializedObject(surface);
            Assert.That(surface.WipeConfigured, Is.True);
            Assert.That(data.FindProperty("target").objectReferenceValue, Is.SameAs(target));
            Assert.That(data.FindProperty("clip").objectReferenceValue, Is.SameAs(clip));
            Assert.That(data.FindProperty("wipe.MaxMaskSize").intValue, Is.EqualTo(273));
            Assert.That(data.FindProperty("wipe.InitState").enumValueIndex, Is.EqualTo((int)WipeInitState.Hidden));
        }
    }
}