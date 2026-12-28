using System;

namespace BharatTruck.Core
{
    [Serializable]
    public sealed class SteeringSpec
    {
        public float maxAngleLowSpeed = 38f;
        public float maxAngleHighSpeed = 7f;
        public float highSpeedKmh = 70f;
        public float degreesPerSecond = 55f;
        public float wheelbase = 4.2f;
        public float trackWidth = 1.9f;
    }

    /// <summary>Speed-sensitive, rate-limited steering with Ackermann geometry.</summary>
    public sealed class SteeringModel
    {
        private readonly SteeringSpec spec;
        public SteeringModel(SteeringSpec spec) => this.spec = spec ?? throw new ArgumentNullException(nameof(spec));

        /// <summary>Current centre-line steer angle in degrees, positive = right.</summary>
        public float Angle { get; private set; }

        public void Reset() => Angle = 0f;

        public float MaxAngleAt(float speedMps) => MathUtil.Lerp(spec.maxAngleLowSpeed, spec.maxAngleHighSpeed,
            Math.Abs(speedMps) * MathUtil.MpsToKmh / spec.highSpeedKmh);

        public float Step(float input, float speedMps, float dt)
        {
            float target = MathUtil.Clamp(input, -1f, 1f) * MaxAngleAt(speedMps);
            Angle = MathUtil.MoveTowards(Angle, target, spec.degreesPerSecond * dt);
            return Angle;
        }

        /// <summary>Per-wheel angles; the inner wheel turns more than the outer one.</summary>
        public void GetWheelAngles(out float left, out float right)
        {
            if (Math.Abs(Angle) < 0.01f) { left = right = Angle; return; }
            double radius = spec.wheelbase / Math.Tan(Angle * Math.PI / 180.0);
            left = (float)(Math.Atan(spec.wheelbase / (radius + spec.trackWidth * 0.5)) * 180.0 / Math.PI);
            right = (float)(Math.Atan(spec.wheelbase / (radius - spec.trackWidth * 0.5)) * 180.0 / Math.PI);
        }
    }
}
