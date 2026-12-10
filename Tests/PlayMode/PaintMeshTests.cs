using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RiseOn.Paint.Tests {
    public sealed class PaintMeshTests {
        [UnityTest]
        public IEnumerator TwoWorldDabsShareDilationWithinTheFrameBudget() {
            var obj = Create(out var mesh, out var surface, out var material);
            try {
                PaintWipeTests.Set(surface, "resolution", 512);
                obj.SetActive(true);
                yield return null;
                var brush = new Brush(.12f, 1, color: Color.red);
                foreach (var x in new[] { -.6f, .6f }) {
                    Assert.That(surface.BeginStroke(brush, out var stroke), Is.EqualTo(PaintStatus.Ready));
                    Assert.That(surface.PaintWorld(stroke, new PaintSample3D(new Vector3(x, 0, 0), Vector3.back)), Is.EqualTo(PaintStatus.Ready));
                    surface.EndStroke(stroke);
                }
                var budget = new PaintFrameBudget();
                Assert.That(budget.Take(200000, false), Is.True);
                surface.Tick(ref budget);
                var pixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
                Assert.That(pixels[96 * 512 + 96].r, Is.GreaterThan(0), "first world dab");
                Assert.That(pixels[96 * 512 + 416].r, Is.GreaterThan(0), "second world dab in the same flush");
            } finally {
                Object.Destroy(obj); Object.Destroy(mesh); Object.Destroy(material);
            }
        }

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

        [UnityTest]
        public IEnumerator ScreenOcclusionDropsTheBlockedDabsAndStampsOnReentry() {
            var obj = Create(out var mesh, out var surface, out var material);
            var cameraObject = new GameObject("Occlusion camera");
            var blocker = new GameObject("Occluder");
            try {
                var collider = obj.AddComponent<MeshCollider>();
                collider.sharedMesh = mesh;
                PaintWipeTests.Set(surface, "hitCollider", collider);
                var camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.pixelRect = new Rect(0, 0, 400, 400);
                camera.transform.position = new Vector3(0, 0, -3);
                blocker.transform.position = new Vector3(0, 0, -1);
                blocker.AddComponent<BoxCollider>().size = new Vector3(.55f, 1, .1f);
                obj.SetActive(true);
                Physics.SyncTransforms();
                Assert.That(surface.BeginStroke(new Brush(10, 1, spacing: 1, color: Color.red), out var stroke),
                    Is.EqualTo(PaintStatus.Ready));
                Submit(-.735f);
                Submit(0);
                Submit(.283f); // Reentry lies between regularly spaced stamps.
                surface.EndStroke(stroke);
                for (var i = 0; i < 6; i++) yield return null;
                var pixels = PaintWipeTests.Read((RenderTexture)surface.Texture);
                Assert.That(pixels[12 * 64 + 9].r, Is.GreaterThan(0), "initial hit");
                Assert.That(pixels[12 * 64 + 23].r, Is.Zero, "occluded left chart");
                Assert.That(pixels[12 * 64 + 42].r, Is.Zero, "occluded right chart");
                Assert.That(pixels[12 * 64 + 45].r, Is.GreaterThan(0), "first hit after the miss");

                void Submit(float x) {
                    var screen = camera.WorldToScreenPoint(new Vector3(x, 0, 0));
                    Assert.That(surface.PaintScreen(stroke, new PaintSample2D(screen), camera), Is.EqualTo(PaintStatus.Ready));
                }
            } finally {
                Object.Destroy(blocker); Object.Destroy(cameraObject);
                Object.Destroy(obj); Object.Destroy(mesh); Object.Destroy(material);
            }
        }

        [UnityTest]
        public IEnumerator MeshJournalReplaysAcrossFramesAndPublishesOnce() {
            var obj = Create(out var mesh, out var surface, out var material);
            try {
                PaintWipeTests.Set(surface, "resolution", 512);
                obj.SetActive(true);
                PaintWipeTests.Set(surface, "nextCheckpoint", float.PositiveInfinity);
                var brush = new Brush(.12f, 1, color: Color.red);
                for (var i = 0; i < 12; i++) {
                    Assert.That(surface.BeginStroke(brush, out var handle), Is.EqualTo(PaintStatus.Ready));
                    var point = new Vector3(-.8f + i * .14f, 0, 0);
                    surface.PaintWorld(handle, new PaintSample3D(point, Vector3.back));
                    surface.EndStroke(handle);
                }
                for (var i = 0; i < 9; i++) yield return null;
                var old = (RenderTexture)surface.Texture;
                var expected = PaintWipeTests.Read(old);
                var textures = 0;
                surface.OnTextureChanged += () => textures++;
                old.Release();
                var recoveryFrames = 0;
                var quit = Time.realtimeSinceStartup + 8;
                do {
                    yield return null;
                    if (surface.Status is PaintStatus.Recovering) {
                        recoveryFrames++;
                        Assert.That(surface.Texture, Is.Null);
                    }
                } while ((surface.Status is PaintStatus.Recovering || surface.Texture == old) &&
                    Time.realtimeSinceStartup < quit);
                Assert.That(recoveryFrames, Is.GreaterThanOrEqualTo(4));
                Assert.That(surface.Status, Is.EqualTo(PaintStatus.Ready));
                Assert.That(textures, Is.EqualTo(1));
                CollectionAssert.AreEqual(expected, PaintWipeTests.Read((RenderTexture)surface.Texture));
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