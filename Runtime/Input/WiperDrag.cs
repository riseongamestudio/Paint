using RiseOn.Serializables;
using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Wiper Drag")]
    public class WiperDrag : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IBeginDragHandler, IDragHandler, IEndDragHandler {
        [SerializeField, Required] private SerObject<IWiper> wiper;
        private int pointerId;
        private bool captured, dragging, ended, warned;
        private Vector2 offset;

        public virtual void OnPointerDown(PointerEventData data) {
            if (captured) return;
            pointerId = data.pointerId;
            captured = true;
            ended = false;
        }

        public virtual void OnBeginDrag(PointerEventData data) {
            if (!Matches(data) || !TryMap(data, out var point)) return;
            offset = (Vector2)transform.position - point;
            dragging = true;
        }

        public virtual void OnDrag(PointerEventData data) {
            if (!Matches(data) || !dragging || !TryMap(data, out var point)) return;
            var xy = point + offset;
            transform.position = new Vector3(xy.x, xy.y, transform.position.z);
            wiper.Value?.Move(xy);
        }

        public virtual void OnEndDrag(PointerEventData data) {
            if (Matches(data)) EndStroke();
        }

        public virtual void OnPointerUp(PointerEventData data) { if (Matches(data)) Cancel(); }
        protected virtual void OnDisable() => Cancel();
        protected virtual void OnApplicationFocus(bool focus) { if (!focus) Cancel(); }
        protected virtual void OnApplicationPause(bool pause) { if (pause) Cancel(); }
        protected bool Matches(PointerEventData data) => captured && data.pointerId == pointerId;

        private void Cancel() {
            if (!captured) return;
            EndStroke();
            captured = false;
        }

        private void EndStroke() {
            if (ended) return;
            ended = true;
            dragging = false;
            wiper.Value?.EndMove();
        }

        private bool TryMap(PointerEventData data, out Vector2 point) {
            if (PointerToWorld(data, out point)) return true;
            if (!warned) {
                warned = true;
                Debug.LogWarning("Paint: WiperDrag needs an event camera that intersects its plane, or an Overlay Canvas.", this);
            }
            if (dragging) EndStroke();
            return false;
        }

        protected virtual bool PointerToWorld(PointerEventData data, out Vector2 world) =>
            PaintPointer.PlanePoint(transform, data.position, data.pressEventCamera, out world);

        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() {
            if (wiper.Value != null) return;
            this.RecordForUndo();
            var source = GetComponent<IWiper>() ?? gameObject.AddComponentUndo<Wiper>();
            wiper = new SerObject<IWiper>(source);
            this.MarkDirty();
        }
    }
}