#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RiseOn.Paint {
    /// <summary>Writes scene and prefab configuration with Unity Undo and prefab overrides.</summary>
    public static class PaintAuthoring {
        public static void SetTarget(PaintSurfaceSprite surface, SpriteRenderer target) => SetReference(surface, "target", target);
        public static void SetTarget(PaintSurfaceImage surface, Image target) => SetReference(surface, "target", target);
        public static void SetTarget(PaintDrag drag, PaintSurface surface) => SetReference(drag, "surface", surface);
        public static void SetProvider(Wiper wiper, IWipeTargetProvider provider) => SetInterface(wiper, "provider", provider);
        public static void SetWiper(WiperDrag drag, IWiper wiper) => SetInterface(drag, "wiper", wiper);

        public static void SetTarget(PaintSurfaceMesh surface, MeshRenderer target, MeshCollider collider) {
            using var data = new SerializedObject(surface);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("hitCollider").objectReferenceValue = collider;
            data.ApplyModifiedProperties();
        }

        public static void ConfigureWipe(PaintSurfaceSprite surface, SpriteRenderer target, in WipeSetup setup) => SetWipe(surface, target, null, setup);

#if !UNITY_6000_7_OR_NEWER || RISEON_SPRITEMASK
        public static void ConfigureWipe(PaintSurfaceSprite surface, SpriteRenderer target, SpriteMask clip, in WipeSetup setup) {
            SetWipe(surface, target, clip, setup);
        }

#endif

        public static void ConfigureWipe(PaintSurfaceImage surface, Image target, Mask clip, in WipeSetup setup) {
            SetWipe(surface, target, clip, setup);
        }

        public static void SetTargets(WipeTargetProviderRef provider, IReadOnlyList<IWipeTarget> targets) {
            if (targets == null) throw new ArgumentNullException(nameof(targets));
            using var data = new SerializedObject(provider);
            var items = data.FindProperty("targets").FindPropertyRelative("items");
            items.arraySize = targets.Count;
            for (var i = 0; i < targets.Count; i++)
                items.GetArrayElementAtIndex(i).FindPropertyRelative("value").objectReferenceValue = Reference(targets[i]);
            data.ApplyModifiedProperties();
        }

        private static void SetWipe(PaintSurface surface, Object target, Object clip, in WipeSetup setup) {
            if (!setup.IsValid) throw new ArgumentOutOfRangeException(nameof(setup));
            using var data = new SerializedObject(surface);
            data.FindProperty("target").objectReferenceValue = target;
            data.FindProperty("clip").objectReferenceValue = clip;
            if (surface is PaintSurfaceSprite) data.FindProperty("clipConfigured").boolValue = clip != null;
            data.FindProperty("wipePreset").boolValue = true;
            var wipe = data.FindProperty("wipe");
            wipe.FindPropertyRelative(nameof(WipeSetup.InitState)).enumValueIndex = (int)setup.InitState;
            wipe.FindPropertyRelative(nameof(WipeSetup.ProgressThreshold)).floatValue = setup.ProgressThreshold;
            wipe.FindPropertyRelative(nameof(WipeSetup.FadeDuration)).floatValue = setup.FadeDuration;
            wipe.FindPropertyRelative(nameof(WipeSetup.MaxMaskSize)).intValue = setup.MaxMaskSize;
            wipe.FindPropertyRelative(nameof(WipeSetup.ReadbackInterval)).floatValue = setup.ReadbackInterval;
            wipe.FindPropertyRelative(nameof(WipeSetup.ReadbackMipOffset)).intValue = setup.ReadbackMipOffset;
            data.ApplyModifiedProperties();
        }

        private static void SetReference(Object owner, string path, Object target) {
            using var data = new SerializedObject(owner);
            data.FindProperty(path).objectReferenceValue = target;
            data.ApplyModifiedProperties();
        }

        private static void SetInterface(Object owner, string path, object target) {
            using var data = new SerializedObject(owner);
            data.FindProperty(path).FindPropertyRelative("value").objectReferenceValue = Reference(target);
            data.ApplyModifiedProperties();
        }

        private static Object Reference(object target) {
            if (target == null) return null;
            if (target is Object reference && reference != null) return reference;
            throw new ArgumentException("Choose a live Unity object.", nameof(target));
        }
    }
}
#endif