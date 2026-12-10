using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    internal static class PaintMaterialRetirement {
        private static readonly List<Material> Pending = new();
        private static int releaseFrame;

        internal static void Enqueue(Material material) {
            if (Pending.Count == 0) Canvas.willRenderCanvases += Release;
            Pending.Add(material);
            releaseFrame = Time.frameCount + 1;
        }

        internal static void Tick() {
            if (Pending.Count != 0 && Time.frameCount > releaseFrame) Release();
        }

        private static void Release() {
            Canvas.willRenderCanvases -= Release;
            foreach (var material in Pending) PaintGpu.Destroy(material);
            Pending.Clear();
        }
    }
}