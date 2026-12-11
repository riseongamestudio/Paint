using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseOn.Paint {
    public abstract partial class PaintSurface {
        private const int JournalLimit = 512;
        // Includes the brush reference, projected matrix and managed struct padding.
        private const int JournalBytes = JournalLimit * 256;
        private static long checkpointAllocated, progressStaging, incomingCheckpoints;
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

        private Mutation[] journal;
        private int journalCount, checkpointFailures;
        private long memoryReservation, checkpointStaging;
        private int replayIndex;
        private bool recovering;
        private byte[] snapshot;
        private uint snapshotRevision, checkpointGeneration, checkpointRevision;
        private float nextCheckpoint;
        private bool resetOnLoss, checkpointInFlight;
        private PaintGpu checkpointSource;
        private Action<AsyncGPUReadbackRequest> checkpointCallback;

        private void ResetRecovery() {
            ClearHistory();
            recovering = false;
            resetOnLoss = false;
            checkpointFailures = 0;
            nextCheckpoint = 0;
        }

        private void ClearHistory() {
            checkpointAllocated -= memoryReservation;
            memoryReservation = 0;
            if (journal != null) Array.Clear(journal, 0, journalCount);
            journal = null;
            journalCount = 0;
            snapshot = null;
            snapshotRevision = 0;
        }

        private void PrepareRecovery() {
            if (!gpu.CanRead) {
                resetOnLoss = true;
                return;
            }
            var bytes = checked(gpu.Texture.width * gpu.Texture.height * gpu.Stride);
            var cost = bytes + JournalBytes;
            long staging = bytes;
            foreach (var surface in PaintScheduler.SurfacesForBudget)
                if (surface != null && surface.snapshot != null)
                    staging = Math.Max(staging, surface.snapshot.LongLength);
            if (cost + staging + checkpointAllocated > PaintLimits.CheckpointBytes) {
                resetOnLoss = true;
                return;
            }
            checkpointAllocated += cost;
            memoryReservation = cost;
            snapshot = new byte[bytes];
            journal = new Mutation[JournalLimit];
            checkpointCallback ??= CompleteCheckpoint;
        }

        private bool CanRecordMutation() => journal == null || journalCount < journal.Length;

        private void RecordDab(in PaintDab dab, RectInt bounds) {
            if (journal == null) return;
            journal[journalCount++] = new Mutation { revision = revision + 1, dab = dab, bounds = bounds };
        }

        private void RecordCapsule(Vector2 from, Vector2 to, float radius, float hardness, WipeMode mode) {
            if (journal == null) return;
            journal[journalCount++] = new Mutation { kind = MutationKind.Capsule, revision = revision + 1,
                a = from, b = to, radius = radius, strength = hardness, mode = mode };
        }

        private void RecordFade(float fraction) {
            if (journal == null) return;
            journal[journalCount++] = new Mutation { kind = MutationKind.Fade, revision = revision + 1, strength = fraction };
        }

        private bool WantsCheckpoint => gpu != null && !recovering && !mappingInvalid && journalCount > 0 && !checkpointInFlight &&
            (paused || journalCount is JournalLimit || Time.unscaledTime >= nextCheckpoint);

        private void RequestCheckpoint(ref PaintFrameBudget budget) {
            if (!WantsCheckpoint || incomingCheckpoints != 0 || !PaintScheduler.AcquireReadback(true)) return;
            checkpointStaging = snapshot.LongLength;
            if (checkpointStaging + checkpointAllocated > PaintLimits.CheckpointBytes) {
                PaintScheduler.ReleaseReadback(true);
                if (checkpointStaging + memoryReservation > PaintLimits.CheckpointBytes) {
                    resetOnLoss = true;
                    ClearHistory();
                    if (isActiveAndEnabled && !completed) SetStatus(PaintStatus.ProgressUnavailable);
                }
                checkpointStaging = 0;
                return;
            }
            if (!budget.Take(gpu.SurfaceArea, false)) {
                PaintScheduler.ReleaseReadback(true);
                checkpointStaging = 0;
                return;
            }
            checkpointAllocated += checkpointStaging;
            incomingCheckpoints += checkpointStaging;
            checkpointInFlight = true;
            checkpointGeneration = generation;
            checkpointRevision = revision;
            checkpointSource = gpu;
            checkpointSource.Acquire();
            nextCheckpoint = Time.unscaledTime + .5f;
            try {
                checkpointSource.Readback(checkpointSource.Texture, 0, checkpointCallback);
            } catch (Exception e) {
                Debug.LogWarning("Paint checkpoint: " + e.Message, this);
                CompleteCheckpoint(default, true);
            }
        }

        private void CompleteCheckpoint(AsyncGPUReadbackRequest request) => CompleteCheckpoint(request, request.hasError);

        private void CompleteCheckpoint(AsyncGPUReadbackRequest request, bool error) {
            checkpointSource.Release();
            checkpointSource = null;
            checkpointInFlight = false;
            checkpointAllocated -= checkpointStaging;
            incomingCheckpoints -= checkpointStaging;
            checkpointStaging = 0;
            PaintScheduler.ReleaseReadback(true);
            if (destroying || checkpointGeneration != generation || snapshot == null) return;
            if (!error) {
                var data = request.GetData<byte>();
                error = data.Length != snapshot.Length;
                if (!error) {
                    checkpointFailures = 0;
                    data.CopyTo(snapshot);
                    snapshotRevision = checkpointRevision;
                    var skip = 0;
                    while (skip < journalCount && journal[skip].revision <= snapshotRevision) skip++;
                    Array.Copy(journal, skip, journal, 0, journalCount - skip);
                    Array.Clear(journal, journalCount - skip, skip);
                    journalCount -= skip;
                }
            }
            if (!error || ++checkpointFailures < 2) return;
            resetOnLoss = true;
            ClearHistory();
            if (isActiveAndEnabled && !completed && !mappingInvalid) SetStatus(PaintStatus.ProgressUnavailable);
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
                if (finalWipe || snapshotRevision > 0) {
                    if (!budget.Take(finalWipe ? gpu.FadeCost : gpu.RestoreCost, false)) return;
                    try {
                        if (finalWipe) {
                            gpu.FadeWipe(wipe.InitState is WipeInitState.Hidden, 1);
                            gpu.Execute();
                        } else {
                            var bytes = snapshot.LongLength;
                            if (bytes + ReservedCheckpointBytes > PaintLimits.CheckpointBytes)
                                throw new PaintBudgetException();
                            checkpointAllocated += bytes;
                            try {
                                gpu.Restore(snapshot);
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
            while (replayIndex < journalCount) {
                ref var mutation = ref journal[replayIndex];
                if (!budget.Take(ReplayCost(mutation), mutation.dab.project)) break;
                Replay(mutation);
                replayIndex++;
            }
            if (replayIndex > first) gpu.Execute();
            if (replayIndex != journalCount) return;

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