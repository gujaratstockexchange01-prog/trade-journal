using System;

namespace BharatTruck.Core
{
    public enum MeterLevel { Good, Watch, Bad }

    /// <summary>What the dashboard shows: the rev counter's needle, warning colours and the reach of the mini-map.</summary>
    public static class DashRules
    {
        /// <summary>Degrees the dial covers; it starts at the lower left.</summary>
        public const float Sweep = 240f;
        private const float DialTop = 1.12f, RedFrom = 0.92f;

        /// <summary>The needle's place on the dial, 0 to 1.</summary>
        public static float Needle(float rpm, float maxRpm) => MathUtil.Clamp01(rpm / (maxRpm * DialTop));
        /// <summary>Where the red part begins, 0 to 1.</summary>
        public static float RedStart => RedFrom / DialTop;

        public static MeterLevel Fuel(float percent) => percent < 15f ? MeterLevel.Bad : percent < 35f ? MeterLevel.Watch : MeterLevel.Good;
        public static MeterLevel Condition(float percent) => percent < TruckCare.Worn ? MeterLevel.Bad : percent < 65f ? MeterLevel.Watch : MeterLevel.Good;
        /// <summary>Red from the weight at which the weighbridge fines the driver.</summary>
        public static MeterLevel Cargo(float kg, float ratedKg) => kg > ratedKg * HaulJob.FreeOverload ? MeterLevel.Bad : kg > ratedKg * 1.005f ? MeterLevel.Watch : MeterLevel.Good;

        /// <summary>Metres across the mini-map: near in a yard, far on the highway.</summary>
        public static float MapReach(float speedKmh) => 420f + 780f * MathUtil.Clamp01(speedKmh / 70f);
    }

    /// <summary>Looking around with one finger; the view swings back when the finger is lifted.</summary>
    public sealed class LookAround
    {
        public const float Most = 150f;
        private const float PerUnit = 0.16f;

        /// <summary>Degrees to the right of straight ahead.</summary>
        public float Yaw { get; private set; }

        public void Drag(float units) => Yaw = MathUtil.Clamp(Yaw + units * PerUnit, -Most, Most);

        public void Step(float dt, bool held)
        {
            if (held) return;
            Yaw *= (float)Math.Exp(-4f * dt);
            if (Math.Abs(Yaw) < 0.05f) Yaw = 0f;
        }

        public void Reset() => Yaw = 0f;
    }
}
