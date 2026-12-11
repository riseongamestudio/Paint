using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace RiseOn.Paint {
    internal sealed partial class PaintGpu {
        private static readonly Queue<(int Frame, long Bytes)> retiredUploads = new();

        internal static void ReleaseRetiredUploads() {
            while (retiredUploads.Count > 0 && retiredUploads.Peek().Frame < Time.frameCount)
                ReleaseStaging(retiredUploads.Dequeue().Bytes);
        }

        internal void Restore(byte[] snapshot) {
            if (snapshot == null) return;
            var bytes = snapshot.LongLength;
            ReserveStaging(bytes);
            Texture2D upload = null;
            try {
                upload = new Texture2D(Texture.width, Texture.height, Texture.graphicsFormat, TextureCreationFlags.None) {
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                upload.LoadRawTextureData(snapshot);
                upload.Apply(false, true);
                props.Clear();
                props.SetTexture(Wipe ? "_Snapshot" : "_Previous", upload);
                Target(Texture, false);
                Draw(Wipe ? stamp : writer, Wipe ? 5 : 1, Matrix4x4.identity);
                meshDirty = mesh != null;
                Execute();
            } finally {
                Destroy(upload);
                if (upload != null && Application.isPlaying)
                    retiredUploads.Enqueue((Time.frameCount, bytes));
                else ReleaseStaging(bytes);
            }
        }
        internal void Restore(NativeArray<byte> snapshot) {
            if (!snapshot.IsCreated) return;
            var bytes = (long)snapshot.Length;
            ReserveStaging(bytes);
            Texture2D upload = null;
            try {
                upload = new Texture2D(Texture.width, Texture.height, Texture.graphicsFormat, TextureCreationFlags.None) {
                    filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
                };
                upload.LoadRawTextureData(snapshot);
                upload.Apply(false, true);
                props.Clear();
                props.SetTexture(Wipe ? "_Snapshot" : "_Previous", upload);
                Target(Texture, false);
                Draw(Wipe ? stamp : writer, Wipe ? 5 : 1, Matrix4x4.identity);
                meshDirty = mesh != null;
                Execute();
            } finally {
                Destroy(upload);
                if (upload != null && Application.isPlaying)
                    retiredUploads.Enqueue((Time.frameCount, bytes));
                else ReleaseStaging(bytes);
            }
        }

    }
}