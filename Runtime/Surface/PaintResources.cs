using UnityEngine;

namespace RiseOn.Paint {
    internal sealed class PaintResources : ScriptableObject {
        [SerializeField] internal Shader wipe;
        [SerializeField] internal Shader writer;
        [SerializeField] internal Shader sprite;
        [SerializeField] internal Shader image;
        [SerializeField] internal Shader mesh;

        internal static PaintResources Load() => Resources.Load<PaintResources>("RiseOn/Paint/DefaultResources");
    }
}