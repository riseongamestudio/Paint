using System;
using System.Runtime.CompilerServices;
using UnityEngine.Rendering;
using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    internal static class PaintMeshLayout {
        private const int Buckets = 32;
        private const float Epsilon = 1e-7f;
        private static readonly ConditionalWeakTable<Mesh, Dictionary<(SubMeshDescriptor, int, Vector2Int, int), string>> cache = new();

        internal static bool ValidateCached(Mesh mesh, int slot, int channel, Vector2Int size, bool refresh, out string error) {
            var entries = cache.GetOrCreateValue(mesh);
            var key = (mesh.GetSubMesh(slot), channel, size, mesh.vertexCount);
            if (!refresh && entries.TryGetValue(key, out error)) return error == null;
            var valid = Validate(mesh, slot, channel, size, out error);
            if (entries.Count >= 16) entries.Clear();
            entries[key] = error;
            return valid;
        }

        private readonly struct Triangle {
            internal readonly Vector2 a, b, c, min, max;
            internal Triangle(Vector2 a, Vector2 b, Vector2 c) {
                this.a = a;
                this.b = b;
                this.c = c;
                min = Vector2.Min(a, Vector2.Min(b, c));
                max = Vector2.Max(a, Vector2.Max(b, c));
            }
        }

        internal static bool Validate(Mesh mesh, int slot, int channel, Vector2Int size, out string error) {
            error = null;
            if (size.x is < 5 or > 2048 || size.y is < 5 or > 2048) {
                error = "Atlas resolution must leave room for a two-texel border.";
                return false;
            }
            var coords = new List<Vector2>();
            mesh.GetUVs(channel, coords);
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var indices = mesh.GetTriangles(slot);
            if (coords.Count != vertices.Length || normals.Length != vertices.Length || indices.Length == 0 ||
                !mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)) {
                error = $"Slot {slot} requires triangles, normals, UV0 and the selected UV channel.";
                return false;
            }
            var triangles = new Triangle[indices.Length / 3];
            var roots = new int[triangles.Length];
            var edges = new Dictionary<(Vector2, Vector2), int>();
            var buckets = new List<int>[Buckets * Buckets];
            var checkedAt = new int[triangles.Length];
            for (var i = 0; i < triangles.Length; i++) {
                var a = indices[i * 3]; var b = indices[i * 3 + 1]; var c = indices[i * 3 + 2];
                var triangle = new Triangle(coords[a], coords[b], coords[c]);
                if (!Valid(triangle.a, a) || !Valid(triangle.b, b) || !Valid(triangle.c, c) ||
                    Mathf.Abs(Cross(triangle.b - triangle.a, triangle.c - triangle.a)) < 1e-12f ||
                    Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude < 1e-20f) {
                    error = $"Slot {slot}, triangle {i}: degenerate geometry, normal or UV atlas border.";
                    return false;
                }
                triangles[i] = triangle;
                roots[i] = i;
                Edge(triangle.a, triangle.b, i);
                Edge(triangle.b, triangle.c, i);
                Edge(triangle.c, triangle.a, i);
                var min = Bucket(triangle.min);
                var max = Bucket(triangle.max);
                for (var y = min.y; y <= max.y; y++)
                for (var x = min.x; x <= max.x; x++) {
                    var bucket = buckets[y * Buckets + x] ??= new List<int>();
                    foreach (var candidate in bucket) {
                        if (checkedAt[candidate] == i + 1) continue;
                        checkedAt[candidate] = i + 1;
                        if (!Overlaps(triangle, triangles[candidate])) continue;
                        error = $"Slot {slot}, triangles {candidate} and {i}: UV interiors overlap.";
                        return false;
                    }
                    bucket.Add(i);
                }
            }

            var coverage = new int[size.x * size.y];
            var chart = new int[triangles.Length];
            for (var i = 0; i < triangles.Length; i++) {
                var root = Root(i);
                var t = triangles[i];
                var min = Vector2Int.Max(Vector2Int.zero, Vector2Int.FloorToInt(t.min * size));
                var max = Vector2Int.Min(size - Vector2Int.one, Vector2Int.CeilToInt(t.max * size));
                for (var y = min.y; y <= max.y; y++)
                for (var x = min.x; x <= max.x; x++) {
                    var p = new Vector2((x + .5f) / size.x, (y + .5f) / size.y);
                    if (!Contains(t, p)) continue;
                    coverage[y * size.x + x] = i + 1;
                    chart[i] = root + 1;
                }
            }
            for (var y = 2; y < size.y - 2; y++)
            for (var x = 2; x < size.x - 2; x++) {
                var index = y * size.x + x;
                var cell = coverage[index];
                if (cell == 0) continue;
                var island = chart[cell - 1];
                if (Same(index - 1) && Same(index + 1) && Same(index - size.x) && Same(index + size.x)) continue;
                for (var dy = -4; dy <= 4; dy++)
                for (var dx = -4; dx <= 4; dx++) {
                    if (dx * dx + dy * dy >= 25 || x + dx < 0 || x + dx >= size.x || y + dy < 0 || y + dy >= size.y)
                        continue;
                    var other = coverage[(y + dy) * size.x + x + dx];
                    if (other == 0 || chart[other - 1] == island) continue;
                    error = $"Slot {slot}, triangles {cell - 1} and {other - 1}: UV charts need five texels of gutter.";
                    return false;
                }
                bool Same(int location) => coverage[location] != 0 && chart[coverage[location] - 1] == island;
            }
            return true;

            bool Valid(Vector2 uv, int index) => PaintMath.Finite(uv) && PaintMath.Finite(vertices[index]) &&
                PaintMath.Finite(normals[index]) && normals[index].sqrMagnitude > 1e-8f &&
                uv.x * size.x >= 2 && uv.y * size.y >= 2 && (1 - uv.x) * size.x >= 2 && (1 - uv.y) * size.y >= 2;
            int Root(int i) {
                while (roots[i] != i) { roots[i] = roots[roots[i]]; i = roots[i]; }
                return i;
            }
            void Edge(Vector2 a, Vector2 b, int i) {
                var key = a.x < b.x || (a.x == b.x && a.y < b.y) ? (a, b) : (b, a);
                if (edges.TryGetValue(key, out var first)) roots[Root(i)] = Root(first);
                else edges[key] = i;
            }
        }

        private static Vector2Int Bucket(Vector2 uv) => Vector2Int.FloorToInt(uv * Buckets);
        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static bool Contains(in Triangle t, Vector2 p) {
            var a = Cross(t.b - t.a, p - t.a);
            var b = Cross(t.c - t.b, p - t.b);
            var c = Cross(t.a - t.c, p - t.c);
            return (a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0);
        }

        private static bool Overlaps(in Triangle t, in Triangle u) {
            if (t.max.x <= u.min.x || u.max.x <= t.min.x || t.max.y <= u.min.y || u.max.y <= t.min.y) return false;
            return !Separated(t, u, t.a, t.b) && !Separated(t, u, t.b, t.c) && !Separated(t, u, t.c, t.a) &&
                !Separated(t, u, u.a, u.b) && !Separated(t, u, u.b, u.c) && !Separated(t, u, u.c, u.a);
        }

        private static bool Separated(in Triangle t, in Triangle u, Vector2 from, Vector2 to) {
            var edge = (to - from).normalized;
            var a = Cross(edge, t.a - from); var b = Cross(edge, t.b - from); var c = Cross(edge, t.c - from);
            var d = Cross(edge, u.a - from); var e = Cross(edge, u.b - from); var f = Cross(edge, u.c - from);
            return Mathf.Max(a, Mathf.Max(b, c)) <= Mathf.Min(d, Mathf.Min(e, f)) + Epsilon ||
                Mathf.Max(d, Mathf.Max(e, f)) <= Mathf.Min(a, Mathf.Min(b, c)) + Epsilon;
        }
    }
}