using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace RiseOn.Paint {
    internal sealed partial class PaintGpu {
        internal void Restore(byte[] snapshot) {
            if (snapshot == null) return;
            var upload = new Texture2D(Texture.width, Texture.height, Texture.graphicsFormat, TextureCreationFlags.None) {
                filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
            };
            try {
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
            }
        }
    }
}