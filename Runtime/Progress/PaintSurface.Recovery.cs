namespace RiseOn.Paint {
    public abstract partial class PaintSurface {
        private void ResetRecovery() { }
        private bool CanRecordMutation() => true;
        private void RequestCheckpoint() { }
        private void RecordDab(in PaintDab dab, UnityEngine.RectInt bounds) { }
        private void RecordCapsule(UnityEngine.Vector2 from, UnityEngine.Vector2 to, float radius, float hardness, WipeMode mode) { }
        private void RecordFade(float fraction) { }
        private void Recover() {
            SetStatus(PaintStatus.Failed);
            ResetPaint();
        }
    }
}