using System.Collections.Generic;
using RiseOn.Serializables;
using RiseOn.Utils;
using Sirenix.OdinInspector;
using UnityEngine;

namespace RiseOn.Paint {
    [AddComponentMenu("RiseOn/Paint/Wiper")]
    public class Wiper : MonoBehaviour, IWiper {
        [SerializeField] private WipeMode mode;
        [SerializeField, Min(.001f)] private float radius = 1;
        [SerializeField, Range(0, 1)] private float hardness = .8f;
        [SerializeField] private SerObject<IWipeTargetProvider> provider;

        private readonly Dictionary<IWipeTarget, TargetState> targetsByIdentity = new();
        private bool warnedTarget, warnedProvider;
        private IWipeTargetProvider lastProvider;
        private ulong move, gesture = 1;

        private sealed class TargetState {
            internal ulong move, gesture;
            internal Vector2 world;
            internal PaintSurface.WipePoint previous, from, to;
            internal bool connected, mapped;
            internal int head, count;
            internal readonly DeferredPoint[] pending = new DeferredPoint[16];
        }

        private struct DeferredPoint {
            internal PaintSurface.WipePoint point;
            internal float hardness;
            internal WipeMode mode;
            internal ulong gesture;
        }

        public float Radius => radius;
        public PaintStatus InputStatus { get; private set; } = PaintStatus.Pending;

        public virtual void Move(Vector2 world) {
            move++;
            InputStatus = PaintStatus.Ready;
            var source = provider.Value ?? GetComponent<IWipeTargetProvider>();
            if (!ReferenceEquals(lastProvider, source)) {
                warnedProvider = warnedTarget = false;
                lastProvider = source;
                gesture++;
            }
            var targets = source is Object obj && obj == null ? null : source?.WipeTargets;
            if (targets == null) {
                InputStatus = PaintStatus.InvalidSetup;
                if (!warnedProvider) {
                    Debug.LogWarning("Paint: Wiper needs a live target provider with a target list.", this);
                    warnedProvider = true;
                }
                return;
            }
            warnedProvider = false;
            for (var i = 0; i < targets.Count; i++) {
                var target = targets[i];
                if (target == null || (target is Object component && component == null) ||
                    (target is PaintSurface surface && !surface.WipeConfigured)) {
                    if (!warnedTarget) {
                        Debug.LogWarning("Paint: Wiper has an invalid target entry.", this);
                        warnedTarget = true;
                    }
                    InputStatus = PaintStatus.InvalidSetup;
                    continue;
                }
                if (!targetsByIdentity.TryGetValue(target, out var state))
                    targetsByIdentity.Add(target, state = new TargetState());
                var first = state.move != move;
                var connect = state.connected && state.move + 1 == move && state.gesture == gesture;
                if (first) {
                    state.move = move;
                    state.gesture = gesture;
                }
                if (target is PaintSurface paint) {
                    MovePaint(paint, state, world, first, connect);
                } else {
                    if (first) state.mapped = connect;
                    // Custom targets own their own admission policy.
                    target.Stroke(state.mapped ? state.world : world, world, radius, hardness, mode);
                    state.connected = true;
                }
            }
            // Repeated custom entries must see the same start every time within one Move.
            foreach (var state in targetsByIdentity.Values)
                if (state.move == move) state.world = world;
        }

        private void MovePaint(PaintSurface surface, TargetState state, Vector2 world, bool first, bool connect) {
            if (first) {
                Retry(surface, state);
                var mapped = surface.MapWipe(world, radius, out state.to);
                state.mapped = Accepted(mapped);
                state.from = connect ? state.previous : state.to;
                state.connected = false;
                if (!state.mapped) InputStatus = mapped;
            }
            if (!state.mapped) return;
            var status = state.count == 0
                ? surface.QueueWipe(state.from, state.to, hardness, mode)
                : PaintStatus.BudgetExceeded;
            if (status is PaintStatus.BudgetExceeded) {
                Defer(state);
                PaintScheduler.RetryWiper(this);
            } else if (Accepted(status)) {
                state.previous = state.to;
                state.connected = true;
            }
            if (status is not PaintStatus.Ready) InputStatus = status;
        }

        private void Defer(TargetState state) {
            // A sample refused by the surface can be retried as a dab. It cannot connect two accepted segments.
            state.connected = false;
            var pending = new DeferredPoint { point = state.to, hardness = hardness, mode = mode, gesture = gesture };
            if (state.count < state.pending.Length) {
                state.pending[(state.head + state.count++) % state.pending.Length] = pending;
                return;
            }
            // Keep the newest endpoint when one gesture produces more input than can be buffered.
            // Keep earlier releases intact while there is a tail from this gesture to replace.
            var tail = (state.head + state.count - 1) % state.pending.Length;
            if (state.pending[tail].gesture == gesture) state.pending[tail] = pending;
        }

        internal bool RetryDeferred() {
            var waiting = false;
            foreach (var entry in targetsByIdentity) {
                if (entry.Key is not PaintSurface surface || surface == null) {
                    entry.Value.count = 0;
                    continue;
                }
                Retry(surface, entry.Value);
                waiting |= entry.Value.count > 0;
            }
            return waiting;
        }

        private static void Retry(PaintSurface surface, TargetState state) {
            while (state.count > 0) {
                var pending = state.pending[state.head];
                var status = surface.QueueWipe(pending.point, pending.point, pending.hardness, pending.mode);
                if (status is PaintStatus.BudgetExceeded or PaintStatus.Recovering) return;
                state.head = (state.head + 1) % state.pending.Length;
                state.count--;
            }
        }

        private static bool Accepted(PaintStatus status) => status is PaintStatus.Ready or PaintStatus.ProgressUnavailable;

        public virtual void EndMove() {
            gesture++;
        }

        protected virtual void OnDisable() => EndMove();
        protected virtual void OnApplicationPause(bool pause) { if (pause) EndMove(); }
        protected virtual void OnApplicationFocus(bool focus) { if (!focus) EndMove(); }
        protected virtual void Reset() => SetupEditor();

        [Button("Setup Editor")]
        protected virtual void SetupEditor() {
#if UNITY_EDITOR
            if (provider.Value != null) return;
            var source = GetComponent<IWipeTargetProvider>() ?? gameObject.AddComponentUndo<WipeTargetProviderRef>();
            PaintAuthoring.SetProvider(this, source);
#endif
        }
    }
}