using System;
using UnityEngine;

namespace RiseOn.Paint {
    public enum PaintFormat { Mask, Color }
    public enum PaintBlend { Normal, Add, Multiply, Erase, Max, Min, Replace }
    public enum PressureMode { None, Radius, Opacity, Both }
    public enum PaintStatus {
        Ready, Pending, ProgressUnavailable, Recovering, Completed,
        Inactive, InvalidSetup, Unsupported, BudgetExceeded, Failed
    }

    public readonly struct Brush {
        public readonly float Radius, Hardness, Spacing, Opacity, AngleDegrees;
        public readonly Color Color;
        public readonly PaintBlend Blend;
        public readonly Texture2D Stamp;
        public readonly PressureMode PressureMode;

        public Brush(float radius = 1f, float hardness = .8f, float spacing = .5f,
            Color? color = null, float opacity = 1f, PaintBlend blend = PaintBlend.Normal,
            Texture2D stamp = null, float angleDegrees = 0f, PressureMode pressureMode = PressureMode.None) {
            Radius = radius;
            Hardness = Mathf.Clamp01(hardness);
            Spacing = spacing;
            var c = color ?? UnityEngine.Color.white;
            Color = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));
            Opacity = Mathf.Clamp01(opacity);
            Blend = blend;
            Stamp = stamp;
            AngleDegrees = angleDegrees;
            PressureMode = pressureMode;
            IsValid = PaintMath.Finite(radius, hardness, spacing, opacity, angleDegrees) &&
                PaintMath.Finite(c.r, c.g, c.b, c.a, 0) && radius > 0 && spacing is >= .1f and <= 1f &&
                (uint)blend <= (uint)PaintBlend.Replace && (uint)pressureMode <= (uint)PressureMode.Both;
        }

        internal bool IsValid { get; }
        internal float RadiusAt(float p) => (PressureMode & PressureMode.Radius) != 0 ? Radius * (.25f + .75f * p) : Radius;
        internal float OpacityAt(float p) => (PressureMode & PressureMode.Opacity) != 0 ? Opacity * p : Opacity;
    }

    public readonly struct PaintSample2D {
        public readonly Vector2 Position;
        public readonly float Pressure;

        public PaintSample2D(Vector2 position, float pressure = 1f) {
            Position = position;
            Pressure = pressure;
        }
    }

    public readonly struct PaintSample3D {
        public readonly Vector3 Position, Normal;
        public readonly float Pressure;

        public PaintSample3D(Vector3 position, Vector3 normal, float pressure = 1f) {
            Position = position;
            Normal = normal;
            Pressure = pressure;
        }
    }

    public readonly struct PaintStroke {
        internal readonly PaintSurface Owner;
        internal readonly ulong Token;

        internal PaintStroke(PaintSurface owner, ulong token) {
            Owner = owner;
            Token = token;
        }
    }

    internal static class PaintMath {
        internal static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        internal static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        internal static bool Finite(float a, float b, float c, float d, float e) =>
            Finite(a) && Finite(b) && Finite(c) && Finite(d) && Finite(e);
    }
}