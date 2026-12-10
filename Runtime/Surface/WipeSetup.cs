using System;
using UnityEngine;
using Sirenix.OdinInspector;

namespace RiseOn.Paint {
    public enum WipeInitState { Visible, Hidden }
    public enum WipeMode { Erase, Reveal }

    [Serializable]
    public struct WipeSetup {
        public WipeInitState InitState;
        [Range(0, 1)] public float ProgressThreshold;
        [Min(0)] public float FadeDuration;
        [FoldoutGroup("Advanced"), Min(0)] public int MaxMaskSize;
        [FoldoutGroup("Advanced"), Min(0)] public float ReadbackInterval;
        [FoldoutGroup("Advanced"), Range(0, 5)] public int ReadbackMipOffset;

        public static WipeSetup Default => new() {
            ProgressThreshold = .85f, FadeDuration = .25f,
            ReadbackInterval = .1f, ReadbackMipOffset = 3
        };

        internal bool IsValid => (uint)InitState <= 1 && MaxMaskSize >= 0 &&
            ReadbackMipOffset is >= 0 and <= 5 && ProgressThreshold is >= 0 and <= 1 &&
            FadeDuration >= 0 && ReadbackInterval >= 0 &&
            PaintMath.Finite(FadeDuration) && PaintMath.Finite(ReadbackInterval);
    }
}