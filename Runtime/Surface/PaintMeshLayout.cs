using System;
using System.Runtime.CompilerServices;
using UnityEngine.Rendering;
using System.Collections.Generic;
using UnityEngine;

namespace RiseOn.Paint {
    internal static class PaintMeshLayout {
        private const int Buckets = 32;
        private const float Epsilon = 1e-7f;
        private static readonly ConditionalWeakTable<Mesh, Dictionary<(SubMeshDescriptor, int, Vector2Int, int), string>> Cache = new();

        internal static bool ValidateCached(Mesh mesh, int slot, int channel, Vector2Int size, bool refresh, out string error) {
            var entries = Cache.GetOrCreateValue(mesh);
            var key = (mesh.GetSubMesh(slot), channel, size, mesh.vertexCount);
            if (!refresh && entries.TryGetValue(key, out error)) return error == null;
            var valid = Validate(mesh, slot, channel, size, out error);
            if (entries.Count >= 16) entries.Clear();
            entries[key] = error;
            return valid;
        }

        private readonly struct Triangle {
            internal readonly Vector2 A, B, C, Min, Max;
            internal Triangle(Vector2 a, Vector2 b, Vector2 c) {
                A = a; B = b; C = c;
                Min = Vector2.Min(a, Vector2.Min(b, c));
                Max = Vector2.Max(a, Vector2.Max(b, c));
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
                if (!Valid(triangle.A, a) || !Valid(triangle.B, b) || !Valid(triangle.C, c) ||
                    Mathf.Abs(Cross(triangle.B - triangle.A, triangle.C - triangle.A)) < 1e-12f ||
                    Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).sqrMagnitude < 1e-20f) {
                    error = $"Slot {slot}, triangle {i}: degenerate geometry, normal or UV atlas border.";
                    return false;
                }
                triangles[i] = triangle;
                roots[i] = i;
                Edge(triangle.A, triangle.B, i);
                Edge(triangle.B, triangle.C, i);
                Edge(triangle.C, triangle.A, i);
                var min = Bucket(triangle.Min);
                var max = Bucket(triangle.Max);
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
                var min = Vector2Int.Max(Vector2Int.zero, Vector2Int.FloorToInt(t.Min * size));
                var max = Vector2Int.Min(size - Vector2Int.one, Vector2Int.CeilToInt(t.Max * size));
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
            var a = Cross(t.B - t.A, p - t.A);
            var b = Cross(t.C - t.B, p - t.B);
            var c = Cross(t.A - t.C, p - t.C);
            return (a >= 0 && b >= 0 && c >= 0) || (a <= 0 && b <= 0 && c <= 0);
        }

        private static bool Overlaps(in Triangle t, in Triangle u) {
            if (t.Max.x <= u.Min.x || u.Max.x <= t.Min.x || t.Max.y <= u.Min.y || u.Max.y <= t.Min.y) return false;
            return !Separated(t, u, t.A, t.B) && !Separated(t, u, t.B, t.C) && !Separated(t, u, t.C, t.A) &&
                !Separated(t, u, u.A, u.B) && !Separated(t, u, u.B, u.C) && !Separated(t, u, u.C, u.A);
        }

        private static bool Separated(in Triangle t, in Triangle u, Vector2 from, Vector2 to) {
            var edge = (to - from).normalized;
            var a = Cross(edge, t.A - from); var b = Cross(edge, t.B - from); var c = Cross(edge, t.C - from);
            var d = Cross(edge, u.A - from); var e = Cross(edge, u.B - from); var f = Cross(edge, u.C - from);
            return Mathf.Max(a, Mathf.Max(b, c)) <= Mathf.Min(d, Mathf.Min(e, f)) + Epsilon ||
                Mathf.Max(d, Mathf.Max(e, f)) <= Mathf.Min(a, Mathf.Min(b, c)) + Epsilon;
        }
    }
}