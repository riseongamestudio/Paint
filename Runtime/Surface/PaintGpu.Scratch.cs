using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace RiseOn.Paint {
    internal sealed partial class PaintGpu {
        private sealed class Scratch : IDisposable {
            private static readonly Dictionary<(Vector2Int, GraphicsFormat), Scratch> pool = new();
            private readonly (Vector2Int, GraphicsFormat) key;
            private readonly long bytes;
            private int users = 1;
            internal readonly RenderTexture texture;

            private Scratch((Vector2Int, GraphicsFormat) key, long bytes) {
                this.key = key;
                this.bytes = bytes;
                if (allocated + bytes > TextureBudget) throw new PaintBudgetException();
                texture = Make(key.Item1, key.Item2, false, "Paint Scratch", FilterMode.Point);
                allocated += bytes;
            }

            internal static Scratch Acquire(Vector2Int size, GraphicsFormat format, long bytes) {
                var key = (size, format);
                if (pool.TryGetValue(key, out var slot) && slot.texture.IsCreated()) {
                    slot.users++;
                    return slot;
                }
                slot = new Scratch(key, bytes);
                pool[key] = slot;
                return slot;
            }

            public void Dispose() {
                if (--users != 0) return;
                if (pool.TryGetValue(key, out var current) && current == this) pool.Remove(key);
                allocated -= bytes;
                Destroy(texture);
            }
        }
    }
}