using System.Collections.Generic;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Paint Drag")]
    public class PaintDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler {
        public enum DragMode { DrawOnSurface, DragBrush }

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

        private struct Pointer {
            internal PaintStroke stroke;
            internal Brush brush;
            internal int retryFrame;
            internal Camera camera;
            internal PaintSample2D pending;
            internal bool retry, released;
            internal Vector2 offset;
        }

        private readonly Dictionary<int, Pointer> pointers = new(4);
        private readonly int[] ids = new int[4];
        public PaintStatus InputStatus { get; private set; }

        public virtual void OnPointerDown(PointerEventData data) {
            if (surface == null) {
                InputStatus = PaintStatus.InvalidSetup;
                return;
            }
            if (pointers.ContainsKey(data.pointerId)) return;
            if (pointers.Count >= (mode == DragMode.DragBrush ? 1 : 4)) {
                InputStatus = PaintStatus.BudgetExceeded;
                return;
            }
            var pointer = new Pointer { camera = data.pressEventCamera };
            if (mode == DragMode.DragBrush) {
                if (!PointerToWorld(data.position, pointer.camera, out var world)) {
                    InputStatus = PaintStatus.InvalidSetup;
                    return;
                }
                pointer.offset = (Vector2)transform.position - world;
            }
            var brush = new Brush(radius, hardness, spacing, color.linear, opacity, blend, stamp, angleDegrees, pressureMode);
            pointer.brush = brush;
            InputStatus = surface.BeginStroke(brush, out pointer.stroke);
            if (!Accepted(InputStatus)) return;
            pointers.Add(data.pointerId, pointer);
            if (mode == DragMode.DrawOnSurface) Move(data);
        }

        public virtual void OnDrag(PointerEventData data) => Move(data);
        public virtual void OnEndDrag(PointerEventData data) => End(data.pointerId);
        public virtual void OnPointerUp(PointerEventData data) => End(data.pointerId);

        private void Move(PointerEventData data) {
            if (surface == null || !pointers.TryGetValue(data.pointerId, out var pointer) || pointer.released) return;
            if (pointer.retry && !Retry(ref pointer)) {
                pointers[data.pointerId] = pointer;
                return;
            }
            var position = data.position;
            if (mode == DragMode.DragBrush) {
                if (!PointerToWorld(position, pointer.camera, out var world)) {
                    InputStatus = PaintStatus.InvalidSetup;
                    return;
                }
                var p = world + pointer.offset;
                transform.position = new Vector3(p.x, p.y, transform.position.z);
                position = RectTransformUtility.WorldToScreenPoint(pointer.camera, transform.position);
            }
            var pressure = data.pressure > 0 ? data.pressure : 1;
            pointer.pending = new PaintSample2D(position, pressure);
            Retry(ref pointer);
            pointers[data.pointerId] = pointer;
        }

        private bool Retry(ref Pointer pointer) {
            if (pointer.retry && Time.frameCount - pointer.retryFrame > 8) {
                surface.EndStroke(pointer.stroke);
                pointer.stroke = default;
            }
            if (pointer.stroke.Owner == null) {
                InputStatus = surface.BeginStroke(pointer.brush, out pointer.stroke);
                if (!Accepted(InputStatus)) return false;
            }
            var waited = pointer.retry;
            InputStatus = surface.PaintScreen(pointer.stroke, pointer.pending, pointer.camera);
            pointer.retry = InputStatus == PaintStatus.BudgetExceeded;
            if (pointer.retry && !waited) pointer.retryFrame = Time.frameCount;
            return Accepted(InputStatus);
        }

        protected virtual void Update() {
            if (surface == null) return;
            var count = CopyIds();
            for (var i = 0; i < count; i++) {
                var id = ids[i];
                var pointer = pointers[id];
                if (!pointer.retry) continue;
                Retry(ref pointer);
                if (pointer.released && !pointer.retry) {
                    surface.EndStroke(pointer.stroke);
                    pointers.Remove(id);
                } else pointers[id] = pointer;
            }
        }

        private void End(int id) {
            if (!pointers.TryGetValue(id, out var pointer)) return;
            if (pointer.retry) {
                pointer.released = true;
                pointers[id] = pointer;
                return;
            }
            if (surface != null) surface.EndStroke(pointer.stroke);
            pointers.Remove(id);
        }

        protected virtual void OnDisable() => Cancel();
        protected virtual void OnApplicationFocus(bool focus) { if (!focus) Cancel(); }
        protected virtual void OnApplicationPause(bool pause) { if (pause) Cancel(); }

        private int CopyIds() {
            var count = 0;
            foreach (var id in pointers.Keys) ids[count++] = id;
            return count;
        }

        private void Cancel() {
            if (surface != null)
                foreach (var pointer in pointers.Values) surface.EndStroke(pointer.stroke);
            pointers.Clear();
        }

        protected virtual bool PointerToWorld(Vector2 position, Camera camera, out Vector2 world) =>
            PaintPointer.PlanePoint(transform, position, camera, out world);

        private static bool Accepted(PaintStatus status) => status is PaintStatus.Ready or PaintStatus.ProgressUnavailable;

        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() {
            if (surface == null) surface = GetComponent<PaintSurface>();
        }
    }

    internal static class PaintPointer {
        internal static bool PlanePoint(Transform transform, Vector2 position, Camera camera, out Vector2 world) {
            world = default;
            if (transform is RectTransform rect) {
                var canvas = rect.GetComponentInParent<Canvas>();
                if (camera == null && (canvas == null || canvas.renderMode != RenderMode.ScreenSpaceOverlay)) return false;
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