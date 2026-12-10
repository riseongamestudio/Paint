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
        private readonly bool configured, valid;
        private readonly float radius, hardness, spacing, opacity;
        private readonly Color color;
        public float Radius => configured ? radius : 1;
        public float Hardness => configured ? hardness : .8f;
        public float Spacing => configured ? spacing : .5f;
        public Color Color => configured ? color : UnityEngine.Color.white;
        public float Opacity => configured ? opacity : 1;
        public readonly float AngleDegrees;
        public readonly PaintBlend Blend;
        public readonly Texture2D Stamp;
        public readonly PressureMode PressureMode;

        public Brush(float radius = 1f, float hardness = .8f, float spacing = .5f,
            Color? color = null, float opacity = 1f, PaintBlend blend = PaintBlend.Normal,
            Texture2D stamp = null, float angleDegrees = 0f, PressureMode pressureMode = PressureMode.None) {
            configured = true;
            this.radius = radius;
            this.hardness = Mathf.Clamp01(hardness);
            this.spacing = spacing;
            var c = color ?? UnityEngine.Color.white;
            this.color = new Color(Mathf.Clamp01(c.r), Mathf.Clamp01(c.g), Mathf.Clamp01(c.b), Mathf.Clamp01(c.a));
            this.opacity = Mathf.Clamp01(opacity);
            Blend = blend;
            Stamp = stamp;
            AngleDegrees = angleDegrees;
            PressureMode = pressureMode;
            valid = PaintMath.Finite(radius, hardness, spacing, opacity, angleDegrees) &&
                PaintMath.Finite(c.r, c.g, c.b, c.a, 0) && radius > 0 && spacing is >= .1f and <= 1f &&
                (uint)blend <= (uint)PaintBlend.Replace && (uint)pressureMode <= (uint)PressureMode.Both;
        }

        internal bool IsValid => !configured || valid;
        internal float RadiusAt(float p) => (PressureMode & PressureMode.Radius) != 0 ? Radius * (.25f + .75f * p) : Radius;
        internal float OpacityAt(float p) => (PressureMode & PressureMode.Opacity) != 0 ? Opacity * p : Opacity;
    }

    public readonly struct PaintSample2D {
        public readonly Vector2 Position;
        private readonly float pressure;
        private readonly bool supplied;
        public float Pressure => supplied ? pressure : 1;

        public PaintSample2D(Vector2 position, float pressure = 1f) {
            Position = position;
            supplied = true;
            this.pressure = pressure;
        }
    }

    public readonly struct PaintSample3D {
        public readonly Vector3 Position, Normal;
        private readonly float pressure;
        private readonly bool supplied;
        public float Pressure => supplied ? pressure : 1;

        public PaintSample3D(Vector3 position, Vector3 normal, float pressure = 1f) {
            Position = position;
            Normal = normal;
            supplied = true;
            this.pressure = pressure;
        }
    }

    public readonly struct PaintStroke {
        internal readonly PaintSurface owner;
        internal readonly ulong token;

        internal PaintStroke(PaintSurface owner, ulong token) {
            this.owner = owner;
            this.token = token;
        }
    }

    internal static class PaintMath {
        internal static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        internal static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
        internal static bool Finite(float a, float b, float c, float d, float e) =>
            Finite(a) && Finite(b) && Finite(c) && Finite(d) && Finite(e);
    }
}