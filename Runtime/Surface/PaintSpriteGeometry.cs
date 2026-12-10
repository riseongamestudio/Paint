using System;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace RiseOn.Paint {
    /// <summary>Sprite geometry baked into its logical rect, independent of atlas packing.</summary>
    internal sealed class PaintSpriteGeometry {
        public RenderTexture Alpha { get; }
        public Matrix4x4 Map { get; }

        public PaintSpriteGeometry(Sprite sprite, Material material, GraphicsFormat format, Vector2Int resolution) {
            var vertices = sprite.vertices;
            var uv = sprite.uv;
            var indices = sprite.triangles;
            var size = sprite.rect.size;
            var positions = new Vector3[vertices.Length];

            for (var i = 0; i < vertices.Length; i++) {
                positions[i] = (vertices[i] * sprite.pixelsPerUnit + sprite.pivot) / size;
            }

            Map = FindMap(uv, positions, indices);

            Alpha = PaintGpu.Make(resolution, format, false, "Paint Sprite Alpha");

            var mesh = new Mesh { name = "Paint Sprite Geometry", hideFlags = HideFlags.HideAndDontSave };

            try {
                if (!Alpha.Create()) throw new InvalidOperationException("Paint: could not create the sprite alpha texture.");

                var triangles = new int[indices.Length];
                for (var i = 0; i < indices.Length; i++) triangles[i] = indices[i];

                mesh.vertices = positions;
                mesh.uv = uv;
                mesh.triangles = triangles;

                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_SpriteTex", sprite.texture);
                var alpha = sprite.associatedAlphaSplitTexture;
                properties.SetFloat("_UseExternalAlpha", alpha != null ? 1 : 0);
                properties.SetTexture("_ExternalAlpha", alpha != null ? alpha : Texture2D.whiteTexture);

                using var cmd = new CommandBuffer { name = "Paint Sprite Alpha" };
                cmd.SetRenderTarget(Alpha);
                cmd.ClearRenderTarget(false, true, Color.clear);
                cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.Ortho(0, 1, 0, 1, -1, 1));
                cmd.DrawMesh(mesh, Matrix4x4.identity, material, 0, 4, properties);
                Graphics.ExecuteCommandBuffer(cmd);
            } catch {
                Release();
                throw;
            } finally {
                PaintGpu.Destroy(mesh);
            }

            static Matrix4x4 FindMap(Vector2[] uv, Vector3[] positions, ushort[] indices) {
                for (var i = 0; i < indices.Length; i += 3) {
                    var a = indices[i];
                    var b = indices[i + 1];
                    var c = indices[i + 2];
                    var u = Basis(uv[a], uv[b], uv[c]);
                    if (Mathf.Abs(u.determinant) < 1e-12f) continue;

                    var map = Basis(positions[a], positions[b], positions[c]) * u.inverse;
                    for (var vertex = 0; vertex < uv.Length; vertex++) {
                        if ((map.MultiplyPoint3x4(uv[vertex]) - positions[vertex]).sqrMagnitude > 1e-8f)
                            throw new InvalidOperationException("Paint: sprite UVs are not affine.");
                    }

                    return map;
                }

                throw new InvalidOperationException("Paint: sprite has no nondegenerate UV triangle.");

                static Matrix4x4 Basis(Vector2 a, Vector2 b, Vector2 c) {
                    var matrix = Matrix4x4.identity;
                    matrix.SetColumn(0, new Vector4(b.x - a.x, b.y - a.y, 0, 0));
                    matrix.SetColumn(1, new Vector4(c.x - a.x, c.y - a.y, 0, 0));
                    matrix.SetColumn(3, new Vector4(a.x, a.y, 0, 1));
                    return matrix;
                }
            }
        }

        public void Release() {
            Alpha.Release();
            PaintGpu.Destroy(Alpha);
        }
    }
}