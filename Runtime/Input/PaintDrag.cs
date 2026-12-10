using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Drag")]
    public class PaintDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler {
        private enum DragMode { DrawOnSurface, DragBrush }

        [SerializeField] private DragMode mode;
        [SerializeField, Required] private PaintSurface surface;
        [SerializeField, Min(.001f)] private float radius = 24;
        [SerializeField, Range(0, 1)] private float hardness = .8f;
        [SerializeField, Range(.1f, 1)] private float spacing = .5f;
        [SerializeField] private Color color = Color.white;
        [SerializeField, Range(0, 1)] private float opacity = 1;
        [SerializeField] private PaintBlend blend;
        [SerializeField] private Texture2D stamp;
        [SerializeField] private float angleDegrees;
        [SerializeField] private PressureMode pressureMode;

        private struct PendingSample {
            internal PaintSample2D point;
            internal bool split;
        }

        private sealed class Pointer {
            internal readonly PendingSample[] pending = new PendingSample[16];
            internal PaintStroke stroke;
            internal Camera camera;
            internal Vector2 offset;
            internal int id, head, count;
            internal bool active, released, splitNext;
        }

        private readonly Pointer[] pointers = { new(), new(), new(), new() };
        public PaintStatus InputStatus { get; private set; }

        public virtual void OnPointerDown(PointerEventData data) {
            if (surface == null) {
                InputStatus = PaintStatus.InvalidSetup;
                return;
            }
            if (FindPointer(data.pointerId) != null) return;
            Pointer pointer = null;
            var limit = mode is DragMode.DragBrush ? 1 : pointers.Length;
            for (var i = 0; i < limit; i++) {
                if (pointers[i].active) continue;
                pointer = pointers[i];
                break;
            }
            if (pointer == null) {
                InputStatus = PaintStatus.BudgetExceeded;
                return;
            }
            pointer.camera = data.pressEventCamera;
            if (mode is DragMode.DragBrush) {
                if (!PointerToWorld(data.position, pointer.camera, out var world)) {
                    InputStatus = PaintStatus.InvalidSetup;
                    return;
                }
                pointer.offset = (Vector2)transform.position - world;
            }
            var brush = new Brush(radius, hardness, spacing, color.linear, opacity, blend, stamp, angleDegrees, pressureMode);
            InputStatus = surface.BeginStroke(brush, out pointer.stroke);
            if (!Accepted(InputStatus)) return;
            pointer.id = data.pointerId;
            pointer.active = true;
            if (mode is DragMode.DrawOnSurface) Move(data);
        }

        public virtual void OnDrag(PointerEventData data) => Move(data);
        public virtual void OnEndDrag(PointerEventData data) => End(data.pointerId);
        public virtual void OnPointerUp(PointerEventData data) => End(data.pointerId);

        private void Move(PointerEventData data) {
            var pointer = FindPointer(data.pointerId);
            if (surface == null || pointer == null || pointer.released) return;
            var position = data.position;
            if (mode is DragMode.DragBrush) {
                if (!PointerToWorld(position, pointer.camera, out var world)) {
                    pointer.splitNext = true;
                    InputStatus = PaintStatus.InvalidSetup;
                    return;
                }
                var p = world + pointer.offset;
                transform.position = new Vector3(p.x, p.y, transform.position.z);
                position = RectTransformUtility.WorldToScreenPoint(pointer.camera, transform.position);
            }
            Drain(pointer);
            if (!pointer.active) return;
            var sample = new PendingSample {
                point = new PaintSample2D(position, data.pressure > 0 ? data.pressure : 1),
                split = pointer.splitNext
            };
            pointer.splitNext = false;
            if (pointer.count == pointer.pending.Length) {
                // Preserve the FIFO prefix. The newest point starts a new segment after the lost tail.
                sample.split = true;
                pointer.pending[(pointer.head + pointer.count - 1) % pointer.pending.Length] = sample;
                InputStatus = PaintStatus.BudgetExceeded;
                return;
            }
            pointer.pending[(pointer.head + pointer.count++) % pointer.pending.Length] = sample;
            Drain(pointer);
        }

        private void Drain(Pointer pointer) {
            while (pointer.count > 0) {
                var sample = pointer.pending[pointer.head];
                if (sample.split) surface.BreakStroke(pointer.stroke);
                InputStatus = surface.PaintScreen(pointer.stroke, sample.point, pointer.camera);
                if (InputStatus is PaintStatus.BudgetExceeded or PaintStatus.Recovering) return;
                if (!Accepted(InputStatus)) {
                    Release(pointer);
                    return;
                }
                pointer.head = (pointer.head + 1) % pointer.pending.Length;
                pointer.count--;
            }
            if (pointer.released) Release(pointer);
        }

        protected virtual void Update() {
            if (surface == null) {
                Cancel();
                return;
            }
            foreach (var pointer in pointers)
                if (pointer.active && pointer.count > 0) Drain(pointer);
        }

        private Pointer FindPointer(int id) {
            foreach (var pointer in pointers)
                if (pointer.active && pointer.id == id) return pointer;
            return null;
        }

        private void End(int id) {
            var pointer = FindPointer(id);
            if (pointer == null) return;
            pointer.released = true;
            if (pointer.count == 0 || surface == null) Release(pointer);
        }

        protected virtual void OnDisable() => Cancel();
        protected virtual void OnApplicationFocus(bool focus) { if (!focus) Cancel(); }
        protected virtual void OnApplicationPause(bool pause) { if (pause) Cancel(); }

        private void Cancel() {
            foreach (var pointer in pointers)
                if (pointer.active) Release(pointer);
        }

        private void Release(Pointer pointer) {
            if (surface != null) surface.EndStroke(pointer.stroke);
            pointer.stroke = default;
            pointer.camera = null;
            pointer.active = pointer.released = pointer.splitNext = false;
            pointer.count = pointer.head = 0;
        }

        protected virtual bool PointerToWorld(Vector2 position, Camera camera, out Vector2 world) =>
            PaintPointer.PlanePoint(transform, position, camera, out world);

        private static bool Accepted(PaintStatus status) => status is PaintStatus.Ready or PaintStatus.ProgressUnavailable;

        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() {
#if UNITY_EDITOR
            if (surface == null) PaintAuthoring.SetTarget(this, GetComponent<PaintSurface>());
#endif
        }
    }

    internal static class PaintPointer {
        internal static bool PlanePoint(Transform transform, Vector2 position, Camera camera, out Vector2 world) {
            world = default;
            if (transform is RectTransform rect) {
                var canvas = rect.GetComponentInParent<Canvas>();
                if (camera == null && (canvas == null || canvas.renderMode is not RenderMode.ScreenSpaceOverlay)) return false;
                if (!RectTransformUtility.ScreenPointToWorldPointInRectangle(rect.parent as RectTransform ?? rect,
                    position, camera, out var point)) return false;
                world = point;
                return true;
            }
            if (camera == null) return false;
            var ray = camera.ScreenPointToRay(position);
            if (!new Plane(Vector3.forward, transform.position).Raycast(ray, out var distance)) return false;
            world = ray.GetPoint(distance);
            return true;
        }
    }
}