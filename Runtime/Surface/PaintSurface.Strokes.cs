using System;
using UnityEngine;

namespace RiseOn.Paint {
    public abstract partial class PaintSurface {
        private enum SpaceKind { None, UV, World, Screen, Capsule }

        private struct StrokeState {
            internal ulong token;
            internal Brush brush;
            internal SpaceKind space;
            internal Vector3 position, normal;
            internal float pressure, remainder;
            internal bool previous;
        }

        private struct SampleCommand {
            internal SpaceKind space;
            internal Brush brush;
            internal Vector3 from, to, fromNormal, toNormal;
            internal Camera camera;
            internal Matrix4x4 matrix;
            internal Vector3 worldU, worldV;
            internal float fromPressure, toPressure, length, cursor, spacing;
            internal WipeMode mode;
            internal bool finished;
        }

        public PaintStatus BeginStroke(in Brush brush, out PaintStroke stroke) {
            stroke = default;
            var status = WriteStatus();
            if (!Accepted(status)) return status;
            if (wipePreset || !brush.IsValid ||
                (!ReferenceEquals(brush.Stamp, null) && (!brush.Stamp || brush.Stamp.width < 1 || brush.Stamp.height < 1)))
                return PaintStatus.InvalidSetup;
            for (var i = 0; i < strokes.Length; i++) {
                if (strokes[i].token != 0) continue;
                stroke = new PaintStroke(this, ++nextToken);
                strokes[i] = new StrokeState { token = nextToken, brush = brush };
                return status;
            }
            return PaintStatus.BudgetExceeded;
        }

        public PaintStatus EndStroke(in PaintStroke stroke) {
            var index = Find(stroke);
            if (index < 0) return PaintStatus.InvalidSetup;
            strokes[index] = default;
            return WriteStatus();
        }

        public PaintStatus PaintUV(in PaintStroke stroke, in PaintSample2D point) =>
            Append(stroke, SpaceKind.UV, point.Position, default, point.Pressure, null);

        public PaintStatus PaintWorld(in PaintStroke stroke, in PaintSample3D point) =>
            Append(stroke, SpaceKind.World, point.Position, point.Normal, point.Pressure, null);

        public PaintStatus PaintScreen(in PaintStroke stroke, in PaintSample2D point, Camera camera) =>
            Append(stroke, SpaceKind.Screen, point.Position, default, point.Pressure, camera);

        private PaintStatus Append(in PaintStroke stroke, SpaceKind space, Vector3 position, Vector3 normal,
            float pressure, Camera camera) {
            var status = WriteStatus();
            if (!Accepted(status)) return status;
            var index = Find(stroke);
            if (index < 0 || !PaintMath.Finite(position) || !PaintMath.Finite(normal) || !PaintMath.Finite(pressure))
                return PaintStatus.InvalidSetup;
            ref var state = ref strokes[index];
            if (state.space != SpaceKind.None && state.space != space) return PaintStatus.InvalidSetup;
            if (space == SpaceKind.Screen && !CanMapScreen(camera)) return PaintStatus.InvalidSetup;
            if (space == SpaceKind.World && SourceMesh != null && normal.sqrMagnitude < 1e-8f) {
                state.previous = false;
                state.space = space;
                return status;
            }
            if (count == queue.Length || !CanRecordMutation()) return PaintStatus.BudgetExceeded;
            var from = state.previous ? state.position : position;
            var fromNormal = state.previous ? state.normal : normal;
            var connect = state.previous && (space != SpaceKind.World || SourceMesh == null ||
                Vector3.Dot(fromNormal.normalized, normal.normalized) >= .5f);
            if (!connect) {
                from = position;
                fromNormal = normal;
            }
            var minimum = .5f;
            var length = Vector3.Distance(from, position);
            if (space == SpaceKind.UV) {
                length = Vector2.Scale(position - from, TextureSize).magnitude;
            } else if (space == SpaceKind.World && SourceMesh == null) {
                var origin = UVToWorld(Vector2.zero);
                var u = (UVToWorld(Vector2.right) - origin).magnitude / TextureSize.x;
                var v = (UVToWorld(Vector2.up) - origin).magnitude / TextureSize.y;
                minimum *= Mathf.Min(u, v);
            } else if (space == SpaceKind.World) {
                minimum = 0;
            }
            var spacing = Mathf.Max(minimum, state.brush.Spacing * state.brush.Radius);
            if (!PaintMath.Finite(length) || spacing <= 0) return PaintStatus.InvalidSetup;
            var toPressure = Mathf.Clamp01(pressure);
            var cursor = connect ? state.remainder : 0;
            if (cursor <= length) {
                var next = new SampleCommand {
                    space = space, brush = state.brush, from = from, to = position,
                    camera = camera, matrix = PaintTransform.localToWorldMatrix, length = length,
                    cursor = cursor, spacing = spacing, fromNormal = fromNormal, toNormal = normal,
                    fromPressure = connect ? state.pressure : toPressure, toPressure = toPressure
                };
                if (space == SpaceKind.World && SourceMesh == null) {
                    next.from = WorldToUV(from);
                    next.to = WorldToUV(position);
                    PlaneBasis(out next.worldU, out next.worldV);
                }
                Push(next);
            }
            state.remainder = cursor > length ? cursor - length : spacing - (length - cursor) % spacing;
            state.space = space;
            state.position = position;
            state.normal = normal;
            state.pressure = toPressure;
            state.previous = true;
            return status;
        }

        protected void StrokeWipe(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) {
            if (!wipePreset || !Accepted(WriteStatus(true)) || count == queue.Length ||
                !PaintMath.Finite(from) || !PaintMath.Finite(to) ||
                !PaintMath.Finite(radius) || !PaintMath.Finite(hardness) || radius <= 0 || (uint)mode > 1) return;
            var width = TextureSize.x;
            var scale = width / SourceSprite.rect.width;
            var a = WipeWorldToPixel(from) * scale;
            var b = WipeWorldToPixel(to) * scale;
            var r = radius * WipePixelsPerWorldUnit * scale;
            if (!PaintMath.Finite(a) || !PaintMath.Finite(b) || !PaintMath.Finite(r) || r <= 0) return;
            var ext = new Vector2(r, r);
            var low = Vector2.Min(a, b) - ext;
            var high = Vector2.Max(a, b) + ext;
            if (high.x < 0 || high.y < 0 || low.x > width || low.y > TextureSize.y) return;
            Push(new SampleCommand { space = SpaceKind.Capsule, from = a, to = b, length = r,
                spacing = Mathf.Clamp01(hardness), mode = mode });
        }

        private void Push(in SampleCommand command) {
            queue[(head + count) % queue.Length] = command;
            count++;
        }

        private void Flush(ref PaintFrameBudget budget) {
            submitted = false;
            while (count > 0 && CanRecordMutation()) {
                ref var command = ref queue[head];
                if (!Step(ref command, ref budget)) break;
                if (command.finished) {
                    command = default;
                    head = (head + 1) % queue.Length;
                    count--;
                }
            }
            if (submitted) gpu.Execute();
        }

        private bool Step(ref SampleCommand command, ref PaintFrameBudget budget) {
            if (command.space == SpaceKind.Capsule) {
                var area = Mathf.Min((Vector2.Distance(command.from, command.to) + 2 * command.length) * 2 * command.length,
                    (float)TextureSize.x * TextureSize.y);
                if (!budget.Take(Mathf.CeilToInt(area), false)) return false;
                gpu.Capsule(command.from, command.to, command.length, command.spacing, command.mode);
                RecordCapsule(command.from, command.to, command.length, command.spacing, command.mode);
                Mutated();
                command.finished = true;
                return true;
            }

            var projected = SourceMesh != null && (command.space is SpaceKind.World or SpaceKind.Screen);
            if (!budget.CanTake(projected)) return false;
            var t = command.length > 0 ? Mathf.Clamp01(command.cursor / command.length) : 1;
            var point = Vector3.Lerp(command.from, command.to, t);
            var normal = Vector3.Lerp(command.fromNormal, command.toNormal, t).normalized;
            var pressure = Mathf.Lerp(command.fromPressure, command.toPressure, t);
            var radius = command.brush.RadiusAt(pressure);
            var opacity = command.brush.OpacityAt(pressure);
            var mapped = Map(command, point, normal, radius, opacity, out var dab);
            var bounds = mapped ? gpu.Bounds(dab) : default;
            var areaDab = (long)bounds.width * bounds.height * 2;
            if (SourceMesh != null && areaDab > 0) areaDab += (long)TextureSize.x * TextureSize.y * 2;
            if (!budget.Take(areaDab, projected)) return false;
            if (bounds.width > 0 && bounds.height > 0) {
                gpu.Dab(dab, bounds);
                RecordDab(dab, bounds);
                Mutated();
            }
            var next = command.cursor + command.spacing;
            command.finished = next > command.length || next <= command.cursor;
            command.cursor = next;
            return true;
        }

        private bool Map(in SampleCommand command, Vector3 point, Vector3 normal, float radius, float opacity, out PaintDab dab) {
            dab = default;
            if (command.space == SpaceKind.UV) {
                dab = MapUV(command.brush, opacity, point, new Vector3(TextureSize.x / radius, 0),
                    new Vector3(0, TextureSize.y / radius));
                return true;
            }
            var matrix = command.matrix;
            if (command.space == SpaceKind.Screen) {
                if (!ScreenToWorld(point, command.camera, radius, out point, out normal, out radius)) return false;
                matrix = PaintTransform.localToWorldMatrix;
            }
            if (SourceMesh != null) {
                dab = new PaintDab(command.brush, opacity, point, normal, radius, matrix);
                return true;
            }
            var center = command.space == SpaceKind.World ? (Vector2)point : WorldToUV(point);
            var u = command.worldU;
            var v = command.worldV;
            if (command.space == SpaceKind.Screen) PlaneBasis(out u, out v);
            var axis = u.normalized;
            var perpendicular = Vector3.ProjectOnPlane(v, axis).normalized;
            dab = MapUV(command.brush, opacity, center, new Vector3(u.magnitude, Vector3.Dot(axis, v)) / radius,
                new Vector3(0, Vector3.Dot(v, perpendicular)) / radius);
            return PaintMath.Finite(center) && PaintMath.Finite(dab.X) && PaintMath.Finite(dab.Y);
        }

        private void PlaneBasis(out Vector3 u, out Vector3 v) {
            var origin = UVToWorld(Vector2.zero);
            u = UVToWorld(Vector2.right) - origin;
            v = UVToWorld(Vector2.up) - origin;
        }

        private static PaintDab MapUV(in Brush brush, float opacity, Vector2 uv, Vector3 x, Vector3 y) {
            PaintGpu.Rotate(brush.AngleDegrees, ref x, ref y);
            return new PaintDab(brush, opacity, uv, x, y);
        }

        protected virtual bool CanMapScreen(Camera camera) => camera != null;

        protected virtual bool ScreenToWorld(Vector2 screen, Camera camera, float radius, out Vector3 world,
            out Vector3 normal, out float worldRadius) {
            world = default;
            worldRadius = 0;
            var origin = UVToWorld(Vector2.zero);
            normal = Vector3.Cross(UVToWorld(Vector2.right) - origin, UVToWorld(Vector2.up) - origin).normalized;
            if (camera == null || normal.sqrMagnitude == 0) return false;
            var plane = new Plane(normal, origin);
            var ray = camera.ScreenPointToRay(screen);
            var offset = camera.ScreenPointToRay(screen + Vector2.right * radius);
            if (!plane.Raycast(ray, out var distance) || !plane.Raycast(offset, out var other)) return false;
            world = ray.GetPoint(distance);
            worldRadius = Vector3.Distance(world, offset.GetPoint(other));
            return worldRadius > 0;
        }

        private void Mutated() {
            revision++;
            dirty = submitted = true;
        }

        private int Find(in PaintStroke stroke) {
            if (stroke.Owner != this || stroke.Token == 0) return -1;
            for (var i = 0; i < strokes.Length; i++)
                if (strokes[i].token == stroke.Token) return i;
            return -1;
        }

        private void CloseStrokes() => Array.Clear(strokes, 0, strokes.Length);

        private void DropQueue() {
            CloseStrokes();
            Array.Clear(queue, 0, queue.Length);
            head = count = 0;
        }
    }
}