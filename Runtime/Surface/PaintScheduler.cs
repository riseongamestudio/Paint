using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Profiling;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace RiseOn.Paint {
    internal static class PaintScheduler {
        private static readonly List<PaintSurface> Surfaces = new();
        private static int head;
        private static readonly ProfilerMarker FlushMarker = new(ProfilerCategory.Render, "RiseOn.Paint.Flush");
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
            if (!Surfaces.Contains(surface)) Surfaces.Add(surface);
        }

        internal static void Remove(PaintSurface surface) {
            var index = Surfaces.IndexOf(surface);
            if (index >= 0) Surfaces[index] = null;
        }

        internal static bool AcquireReadback(bool checkpoint = false) {
            if (progressReads + checkpointReads >= 2) return false;
            var same = checkpoint ? checkpointReads : progressReads;
            if (same == 1) {
                foreach (var surface in Surfaces) {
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

        private static void Tick() {
            PaintMaterialRetirement.Tick();
            var count = Surfaces.Count;
            if (count == 0) return;
            using var measurement = FlushMarker.Auto();
            head %= count;
            var budget = new PaintFrameBudget();
            for (var i = 0; i < count; i++) {
                var surface = Surfaces[(head + i) % count];
                if (surface != null) surface.Tick(ref budget);
            }
            head++;
            Surfaces.RemoveAll(surface => surface == null);
        }
    }

    internal struct PaintFrameBudget {
        private int dabs, world;
        private long pixels;

        internal bool CanTake(bool projected) => dabs < 128 && (!projected || world < 16);

        internal bool Take(long area, bool projected) {
            if (!CanTake(projected)) return false;
            if (dabs > 0 && pixels + area > 2100000) return false;
            dabs++;
            if (projected) world++;
            pixels += area;
            return true;
        }
    }
}