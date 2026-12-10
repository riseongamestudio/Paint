using UnityEngine;

namespace RiseOn.Paint {
    internal sealed class PaintLimits : ScriptableObject {
        internal const string ResourcePath = "PaintLimits";
        internal const int DefaultTextureMiB = 48;
        internal const int DefaultCheckpointMiB = 24;
        internal const long MiB = 1024L * 1024;
        [SerializeField, Min(1)] private int textureMiB = DefaultTextureMiB;
        [SerializeField, Min(1)] private int checkpointMiB = DefaultCheckpointMiB;

        private static PaintLimits limits;
        private static bool loaded;

        internal static long TextureBytes => (long)(Current ? Mathf.Max(1, Current.textureMiB) : DefaultTextureMiB) * MiB;
        internal static long CheckpointBytes => (long)(Current ? Mathf.Max(1, Current.checkpointMiB) : DefaultCheckpointMiB) * MiB;

        private static PaintLimits Current {
            get {
                if (!loaded) Reload();
                return limits;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Reload() {
            limits = Resources.Load<PaintLimits>(ResourcePath);
            loaded = true;
        }
    }
}