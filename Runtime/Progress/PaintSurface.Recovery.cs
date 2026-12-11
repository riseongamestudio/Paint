using System;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Collections;

namespace RiseOn.Paint {
    public abstract partial class PaintSurface {
        private const int JournalLimit = 512;
        // Includes the brush reference, projected matrix and managed struct padding.
        private const int JournalBytes = JournalLimit * 256;
        private static long checkpointAllocated, progressStaging, incomingCheckpoints, retiredCheckpoints;
        internal static long ReservedCheckpointBytes => checkpointAllocated + progressStaging;

        private enum MutationKind { Dab, Capsule, Fade }

        private struct Mutation {
            internal MutationKind kind;
            internal uint revision;
            internal PaintDab dab;
            internal RectInt bounds;
            internal Vector2 a, b;
            internal float radius, strength;
            internal WipeMode mode;
        }

        // One history owns one session's journal, buffers and pending request lease.
        // Reset detaches it; a callback can only publish to the history it captured.
        private sealed class CheckpointHistory : IDisposable {
            internal readonly Mutation[] journal;
            internal int count;
            internal uint revision;
            internal bool Pending => source != null;
            internal NativeArray<byte> Snapshot => snapshots[active];
            private readonly PaintSurface owner;
            private readonly long reservation;
            private readonly Action<AsyncGPUReadbackRequest> callback;
            private readonly NativeArray<byte>[] snapshots = new NativeArray<byte>[2];
            private PaintGpu source;
            private int active, failures;
            private uint requestGeneration, requestRevision;
            private bool retired, disposed;

            internal CheckpointHistory(PaintSurface owner, int bytes) {
                this.owner = owner;
                reservation = checked(bytes * 2L + JournalBytes);
                callback = Complete;
                checkpointAllocated += reservation;
                try {
                    journal = new Mutation[JournalLimit];
                    for (var i = 0; i < snapshots.Length; i++)
                        snapshots[i] = new NativeArray<byte>(bytes, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
                } catch {
                    Dispose();
                    throw;
                }
            }

            internal void Request(PaintGpu gpu, uint generation, uint currentRevision) {
                requestGeneration = generation;
                requestRevision = currentRevision;
                source = gpu;
                source.Acquire();
                checkpointAllocated += Snapshot.Length;
                incomingCheckpoints += Snapshot.Length;
                try {
                    source.ReadbackInto(snapshots[1 - active], source.Texture, 0, callback);
                } catch (Exception e) {
                    Debug.LogWarning("Paint checkpoint: " + e.Message, owner);
                    Complete(true);
                }
            }

            private void Complete(AsyncGPUReadbackRequest request) {
                Complete(request.hasError);
            }

            private void Complete(bool error) {
                var bytes = Snapshot.Length;
                source.Release();
                source = null;
                checkpointAllocated -= bytes;
                incomingCheckpoints -= bytes;
                PaintScheduler.ReleaseReadback(true);
                if (retired) {
                    Release();
                    return;
                }
                if (owner.destroying || owner.generation != requestGeneration || !ReferenceEquals(owner.history, this)) return;
                if (!error) {
                    active = 1 - active;
                    failures = 0;
                    revision = requestRevision;
                    var skip = 0;
                    while (skip < count && journal[skip].revision <= revision) skip++;
                    Array.Copy(journal, skip, journal, 0, count - skip);
                    Array.Clear(journal, count - skip, skip);
                    count -= skip;
                } else if (++failures >= 2) {
                    owner.resetOnLoss = true;
                    owner.ClearHistory();
                    if (owner.isActiveAndEnabled && !owner.completed && !owner.mappingInvalid)
                        owner.SetStatus(PaintStatus.ProgressUnavailable);
                }
            }

            public void Dispose() {
                if (disposed || retired) return;
                if (Pending) {
                    retired = true;
                    retiredCheckpoints += reservation;
                    return;
                }
                Release();
            }

            private void Release() {
                for (var i = 0; i < snapshots.Length; i++)
                    if (snapshots[i].IsCreated) snapshots[i].Dispose();
                if (journal != null) Array.Clear(journal, 0, count);
                count = 0;
                checkpointAllocated -= reservation;
                if (retired) retiredCheckpoints -= reservation;
                disposed = true;
            }
        }

        private CheckpointHistory history;
        private int replayIndex;
        private bool recovering, recoveryPending, resetOnLoss;
        private float nextCheckpoint;

        private void ResetRecovery() {
            ClearHistory();
            recovering = false;
            resetOnLoss = false;
            nextCheckpoint = 0;
        }

        private void ClearHistory() {
            var previous = history;
            history = null;
            recoveryPending = false;
            previous?.Dispose();
        }

        private void PrepareRecovery() {
            if (!gpu.CanRead) {
                resetOnLoss = true;
                return;
            }
            var bytes = checked(gpu.Texture.width * gpu.Texture.height * gpu.Stride);
            var cost = checked(bytes * 2L + JournalBytes);
            // Include all live buffers and readbacks, including detached histories.
            // Transient reservations defer preparation instead of disabling recovery.
            if (cost + bytes + ReservedCheckpointBytes > PaintLimits.CheckpointBytes) {
                recoveryPending = cost + bytes + checkpointAllocated - retiredCheckpoints - incomingCheckpoints <= PaintLimits.CheckpointBytes;
                resetOnLoss = !recoveryPending;
                return;
            }
            history = new CheckpointHistory(this, bytes);
            recoveryPending = false;
        }

        private bool CanRecordMutation() => !recoveryPending && (history == null || history.count < JournalLimit);

        private void RecordDab(in PaintDab dab, RectInt bounds) {
            if (history == null) return;
            history.journal[history.count++] = new Mutation { revision = revision + 1, dab = dab, bounds = bounds };
        }

        private void RecordCapsule(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) {
            if (history == null) return;
            history.journal[history.count++] = new Mutation { kind = MutationKind.Capsule, revision = revision + 1,
                a = from, b = to, radius = radius, strength = hardness, mode = mode };
        }

        private void RecordFade(float fraction) {
            if (history == null) return;
            history.journal[history.count++] = new Mutation { kind = MutationKind.Fade, revision = revision + 1, strength = fraction };
        }

        private bool WantsCheckpoint => gpu != null && !recovering && !mappingInvalid && history != null && history.count > 0 && !history.Pending &&
            (paused || history.count is JournalLimit || Time.unscaledTime >= nextCheckpoint);

        private void RequestCheckpoint(ref PaintFrameBudget budget) {
            if (!WantsCheckpoint || incomingCheckpoints != 0 || !PaintScheduler.AcquireReadback(true)) return;
            var bytes = history.Snapshot.Length;
            if (bytes + ReservedCheckpointBytes > PaintLimits.CheckpointBytes) {
                PaintScheduler.ReleaseReadback(true);
                if (bytes * 3L + JournalBytes > PaintLimits.CheckpointBytes) {
                    resetOnLoss = true;
                    ClearHistory();
                    if (isActiveAndEnabled && !completed) SetStatus(PaintStatus.ProgressUnavailable);
                }
                return;
            }
            if (!budget.Take(gpu.SurfaceArea, false)) {
                PaintScheduler.ReleaseReadback(true);
                return;
            }
            nextCheckpoint = Time.unscaledTime + .5f;
            history.Request(gpu, generation, revision);
        }

        private void Recover(ref PaintFrameBudget budget) {
            if (!recovering) {
                var lostGeneration = generation;
                SetStatus(PaintStatus.Recovering);
                if (destroying || generation != lostGeneration || !budget.Take(gpu.RecreateCost, false)) return;
                BeginRecovery();
                return;
            }
            if (!gpu.IsValid) {
                FailRecovery(PaintStatus.Failed);
                return;
            }
            if (replayIndex < 0) {
                var finalWipe = completed && wipePreset;
                if (finalWipe || (history != null && history.revision > 0)) {
                    if (!budget.Take(finalWipe ? gpu.FadeCost : gpu.RestoreCost, false)) return;
                    try {
                        if (finalWipe) {
                            gpu.FadeWipe(wipe.InitState is WipeInitState.Hidden, 1);
                            gpu.Execute();
                        } else {
                            var bytes = (long)history.Snapshot.Length;
                            if (bytes + ReservedCheckpointBytes > PaintLimits.CheckpointBytes)
                                throw new PaintBudgetException();
                            checkpointAllocated += bytes;
                            try {
                                gpu.Restore(history.Snapshot);
                            } finally {
                                checkpointAllocated -= bytes;
                            }
                        }
                    } catch (PaintBudgetException) {
                        FailRecovery(PaintStatus.BudgetExceeded);
                        return;
                    }
                }
                replayIndex = 0;
            }
            var first = replayIndex;
            while (replayIndex < (history?.count ?? 0)) {
                ref var mutation = ref history.journal[replayIndex];
                if (!budget.Take(ReplayCost(mutation), mutation.dab.project)) break;
                Replay(mutation);
                replayIndex++;
            }
            if (replayIndex > first) gpu.Execute();
            if (replayIndex != (history?.count ?? 0)) return;

            var expected = generation;
            ReleaseBinding();
            if (!BindTexture(DisplayShader(PaintResources.Load()))) {
                FailRecovery(PaintStatus.InvalidSetup);
                return;
            }
            recovering = false;
            dirty = true;
            nextProgress = 0;
            SetStatus(completed ? PaintStatus.Completed : isActiveAndEnabled && !paused ? WriteStatus() : PaintStatus.Inactive);
            if (generation == expected && !destroying) OnTextureChanged?.Invoke();
        }

        private void BeginRecovery() {
            var expected = ++generation;
            recovering = true;
            if (resetOnLoss && !(completed && wipePreset)) {
                FailRecovery(PaintStatus.Failed);
                if (generation == expected && !destroying) ResetPaint();
                return;
            }
            gpu.Dispose();
            gpu = null;
            var status = Prepare(true);
            if (status is not (PaintStatus.Ready or PaintStatus.Pending or PaintStatus.ProgressUnavailable)) {
                FailRecovery(status);
                return;
            }
            replayIndex = -1;
        }

        private void FailRecovery(PaintStatus status) {
            var expected = generation;
            recovering = false;
            ReleaseBinding();
            gpu?.Dispose();
            gpu = null;
            SetStatus(status);
            if (generation == expected && !destroying) OnTextureChanged?.Invoke();
        }

        private long ReplayCost(in Mutation mutation) => mutation.kind switch {
            MutationKind.Capsule => gpu.CapsuleCost(mutation.a, mutation.b, mutation.radius),
            MutationKind.Fade => gpu.FadeCost,
            _ => gpu.DabCost(mutation.bounds)
        };

        private void Replay(in Mutation mutation) {
            switch (mutation.kind) {
                case MutationKind.Dab:
                    gpu.Dab(mutation.dab, mutation.bounds);
                    break;
                case MutationKind.Capsule:
                    gpu.Capsule(mutation.a, mutation.b, mutation.radius, mutation.strength, mutation.mode);
                    break;
                case MutationKind.Fade:
                    if (wipePreset) gpu.FadeWipe(wipe.InitState is WipeInitState.Hidden, mutation.strength);
                    else FadeGeneric(mutation.strength);
                    break;
            }
        }
    }
}