using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace RiseOn.Paint {
    internal static class PaintScheduler {
        private static readonly List<PaintSurface> surfaces = new();
        private static readonly List<Wiper> retryWipers = new();
        internal static IReadOnlyList<PaintSurface> SurfacesForBudget => surfaces;
        private static int head;
        private static readonly ProfilerMarker flushMarker = new(ProfilerCategory.Render, "RiseOn.Paint.Flush");
        private static int progressReads, checkpointReads;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install() {
            var loop = PlayerLoop.GetCurrentPlayerLoop();
            var phases = loop.subSystemList;
            for (var i = 0; i < phases.Length; i++) {
                if (phases[i].type != typeof(PreLateUpdate)) continue;
                var old = phases[i].subSystemList;
                if (Array.Exists(old, item => item.type == typeof(PaintScheduler))) return;
                var tail = new PlayerLoopSystem { type = typeof(PaintScheduler), updateDelegate = Tick };
                var after = Array.FindIndex(old, item => item.type == typeof(PreLateUpdate.ScriptRunBehaviourLateUpdate)) + 1;
                var next = new List<PlayerLoopSystem>(old);
                next.Insert(after, tail);
                phases[i].subSystemList = next.ToArray();
                PlayerLoop.SetPlayerLoop(loop);
                return;
            }
        }

        internal static void Register(PaintSurface surface) {
            if (!surfaces.Contains(surface)) surfaces.Add(surface);
        }

        internal static void Remove(PaintSurface surface) {
            var index = surfaces.IndexOf(surface);
            if (index >= 0) surfaces[index] = null;
        }

        internal static bool AcquireReadback(bool checkpoint = false) {
            if (progressReads + checkpointReads >= 2) return false;
            var same = checkpoint ? checkpointReads : progressReads;
            if (same == 1) {
                foreach (var surface in surfaces) {
                    if (surface == null) continue;
                    if (checkpoint ? surface.WaitingForProgress : surface.WaitingForCheckpoint) return false;
                }
            }
            if (checkpoint) checkpointReads++;
            else progressReads++;
            return true;
        }

        internal static void ReleaseReadback(bool checkpoint = false) {
            if (checkpoint) checkpointReads--;
            else progressReads--;
        }

        internal static void RetryWiper(Wiper wiper) {
            if (!retryWipers.Contains(wiper)) retryWipers.Add(wiper);
        }

        private static void Tick() {
            PaintGpu.ReleaseRetiredUploads();
            for (var i = retryWipers.Count - 1; i >= 0; i--) {
                var wiper = retryWipers[i];
                if (wiper == null || !wiper.RetryDeferred()) retryWipers.RemoveAt(i);
            }
            PaintMaterialRetirement.Tick();
            var count = surfaces.Count;
            if (count == 0) return;
            using var measurement = flushMarker.Auto();
            head %= count;
            var budget = new PaintFrameBudget();
            PaintGpu.BeginFrame();
            try {
                for (var i = 0; i < count; i++) {
                    var surface = surfaces[(head + i) % count];
                    if (surface != null) surface.Tick(ref budget);
                }
            } finally {
                PaintGpu.EndFrame();
            }
            head++;
            surfaces.RemoveAll(surface => surface == null);
        }
    }

    internal struct PaintFrameBudget {
        private const long PixelLimit = 2100000;
        private static readonly ProfilerMarker overloadMarker = new(ProfilerCategory.Render, "RiseOn.Paint.Overload");
        private int dabs, world;
        private long pixels;

        internal bool CanTake(bool projected) => pixels < PixelLimit && dabs < 128 && (!projected || world < 16);

        internal bool Probe() {
            if (!CanTake(true)) return false;
            world++;
            return true;
        }

        internal bool Take(long area, bool projected) {
            if (!CanTake(projected)) return false;
            if (dabs > 0 && pixels + area > PixelLimit) return false;
            if (area > PixelLimit) {
                using var marker = overloadMarker.Auto();
            }
            dabs++;
            if (projected) world++;
            pixels += area;
            return true;
        }
    }
}