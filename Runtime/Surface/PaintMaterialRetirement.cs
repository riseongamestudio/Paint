using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    internal static class PaintMaterialRetirement {
        private static readonly List<Material> Pending = new();

        internal static void Enqueue(Material material) {
            if (Pending.Count == 0) Canvas.willRenderCanvases += Release;
            Pending.Add(material);
        }

        private static void Release() {
            Canvas.willRenderCanvases -= Release;
            foreach (var material in Pending) PaintGpu.Destroy(material);
            Pending.Clear();
        }
    }
}