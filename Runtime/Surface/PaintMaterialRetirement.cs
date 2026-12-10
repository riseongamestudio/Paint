using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    internal static class PaintMaterialRetirement {
        private static readonly List<Material> pending = new();
        private static int releaseFrame;

        internal static void Enqueue(Material material) {
            if (pending.Count == 0) Canvas.willRenderCanvases += Release;
            pending.Add(material);
            releaseFrame = Time.frameCount + 1;
        }

        internal static void Tick() {
            if (pending.Count != 0 && Time.frameCount > releaseFrame) Release();
        }

        private static void Release() {
            Canvas.willRenderCanvases -= Release;
            foreach (var material in pending) PaintGpu.Destroy(material);
            pending.Clear();
        }
    }
}