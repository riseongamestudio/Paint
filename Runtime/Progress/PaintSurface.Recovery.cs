using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace RiseOn.Paint {
    public abstract partial class PaintSurface {
        private const int JournalLimit = 512;
        private const int JournalBytes = JournalLimit * 160;
        private const long CheckpointBudget = 24L * 1024 * 1024;
        private static long checkpointAllocated;
        internal static long ReservedCheckpointBytes => checkpointAllocated;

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
        private long memoryReservation;
        private byte[] snapshot;
        private uint snapshotRevision, checkpointGeneration, checkpointRevision;
        private float nextCheckpoint;
        private bool resetOnLoss, checkpointInFlight;
        private PaintGpu checkpointSource;
        private Action<AsyncGPUReadbackRequest> checkpointCallback;

        private void ResetRecovery() {
            ClearHistory();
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
            if (cost + checkpointAllocated > CheckpointBudget) {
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

        private bool WantsCheckpoint => journalCount > 0 && !checkpointInFlight &&
            (paused || journalCount == JournalLimit || Time.unscaledTime >= nextCheckpoint);

        private void RequestCheckpoint() {
            if (!WantsCheckpoint || !PaintScheduler.AcquireReadback(true)) return;
            checkpointInFlight = true;
            checkpointGeneration = generation;
            checkpointRevision = revision;
            checkpointSource = gpu;
            checkpointSource.Acquire();
            nextCheckpoint = Time.unscaledTime + .5f;
            try {
                AsyncGPUReadback.Request(checkpointSource.Texture, 0, checkpointCallback);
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
            SetStatus(PaintStatus.ProgressUnavailable);
        }

        private void Recover() {
            var expected = generation;
            if (resetOnLoss && !(completed && wipePreset)) {
                SetStatus(PaintStatus.Failed);
                if (generation == expected && !destroying) ResetPaint();
                return;
            }
            SetStatus(PaintStatus.Recovering);
            if (generation != expected || destroying) return;
            generation++;
            expected = generation;
            ReleaseBinding();
            gpu.Dispose();
            gpu = null;
            var status = Prepare(true);
            if (status is not (PaintStatus.Ready or PaintStatus.ProgressUnavailable)) {
                ReleaseBinding();
                gpu?.Dispose();
                gpu = null;
                SetStatus(status);
                if (generation == expected && !destroying) OnTextureChanged?.Invoke();
                return;
            }
            if (completed && wipePreset) gpu.FadeWipe(wipe.InitState == WipeInitState.Hidden, 1);
            else {
                gpu.Restore(snapshotRevision > 0 ? snapshot : null);
                for (var i = 0; i < journalCount; i++) Replay(journal[i]);
            }
            gpu.Execute();
            dirty = true;
            nextProgress = 0;
            SetStatus(completed ? PaintStatus.Completed : isActiveAndEnabled ? status : PaintStatus.Inactive);
            if (generation == expected && !destroying) OnTextureChanged?.Invoke();
        }

        private void Replay(in Mutation mutation) {
            switch (mutation.kind) {
                case MutationKind.Dab:
                    gpu.Dab(mutation.dab, mutation.bounds);
                    break;
                case MutationKind.Capsule:
                    gpu.Capsule(mutation.a, mutation.b, mutation.radius, mutation.strength, mutation.mode);
                    break;
                case MutationKind.Fade:
                    if (wipePreset) gpu.FadeWipe(wipe.InitState == WipeInitState.Hidden, mutation.strength);
                    else FadeGeneric(mutation.strength);
                    break;
            }
        }
    }
}