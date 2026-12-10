using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintMeshTests {
        [UnityTest]
        public IEnumerator ProjectionWritesBothChartsAndPadsWithoutPaintingBack() {
            var obj = Create(out var mesh, out var surface, out var material);
            try {
                obj.SetActive(true);
                Assert.That(surface.BeginStroke(new Brush(.32f, 1, color: Color.red), out var handle), Is.EqualTo(PaintStatus.Ready));
                surface.PaintWorld(handle, new PaintSample3D(Vector3.zero, Vector3.back));
                surface.EndStroke(handle);
                yield return null;
                var rt = (RenderTexture)surface.Texture;
                Assert.That(rt, Is.Not.Null);
                var pixels = PaintWipeTests.Read(rt);
                byte R(int x, int y) => pixels[y * rt.width + x].r;
                Assert.That(R(23, 12), Is.EqualTo(255), "left chart near seam");
                Assert.That(R(40, 12), Is.EqualTo(255), "right chart near seam");
                Assert.That(R(25, 12), Is.EqualTo(255), "left chart padding");
                Assert.That(R(38, 12), Is.EqualTo(255), "right chart padding");
                Assert.That(R(27, 12), Is.Zero, "outside gutter");
                Assert.That(R(28, 43), Is.Zero, "back face");
                Assert.That(R(13, 12), Is.Zero, "outside footprint");
            } finally {
                Object.Destroy(obj); Object.Destroy(mesh); Object.Destroy(material);
            }
        }

        [Test]
        public void LayoutRejectsOverlapsAndMissingUv() {
            var mesh = Geometry();
            try {
                var uv = mesh.uv;
                for (var i = 0; i < 4; i++) uv[i + 4] = uv[i];
                mesh.uv = uv;
                Assert.That(PaintMeshLayout.Validate(mesh, 0, 0, new Vector2Int(64, 64), out var reason), Is.False);
                StringAssert.Contains("overlap", reason);
                Assert.That(PaintMeshLayout.Validate(mesh, 0, 1, new Vector2Int(64, 64), out reason), Is.False);
                StringAssert.Contains("UV", reason);
            } finally {
                Object.DestroyImmediate(mesh);
            }
        }

        internal static GameObject Create(out Mesh mesh, out PaintSurfaceMesh surface, out Material material) {
            var obj = new GameObject("UV seam fixture");
            obj.SetActive(false);
            mesh = Geometry();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", new Color(.8f, .73f, .55f));
            obj.AddComponent<MeshRenderer>().sharedMaterial = material;
            surface = obj.AddComponent<PaintSurfaceMesh>();
            PaintWipeTests.Set(surface, "resolution", 64);
            PaintWipeTests.Set(surface, "format", PaintFormat.Color);
            return obj;
        }

        private static Mesh Geometry() {
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var uv = new List<Vector2>();
            var triangles = new List<int>();
            Quad(-1, 0, 0, 4, 24, 4, 20, Vector3.back);
            Quad(0, 1, 0, 40, 60, 4, 20, Vector3.back);
            Quad(-1, 1, .02f, 10, 54, 31, 55, Vector3.forward);
            var mesh = new Mesh { name = "Three seam charts" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uv);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            return mesh;

            void Quad(float left, float right, float z, int u0, int u1, int v0, int v1, Vector3 normal) {
                var start = points.Count;
                points.AddRange(new[] { new Vector3(left, -.5f, z), new Vector3(right, -.5f, z),
                    new Vector3(right, .5f, z), new Vector3(left, .5f, z) });
                uv.AddRange(new[] { new Vector2(u0, v0) / 64, new Vector2(u1, v0) / 64,
                    new Vector2(u1, v1) / 64, new Vector2(u0, v1) / 64 });
                for (var i = 0; i < 4; i++) normals.Add(normal);
                if (normal.z < 0) triangles.AddRange(new[] { start, start + 2, start + 1, start, start + 3, start + 2 });
                else triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
            }
        }
    }
}