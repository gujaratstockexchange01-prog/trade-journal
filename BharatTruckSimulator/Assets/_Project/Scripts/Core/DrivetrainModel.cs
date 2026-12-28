using System;

namespace BharatTruck.Core
{
    public enum DriveDirection { Forward, Reverse }

    public struct DrivetrainOutput
    {
        /// <summary>Signed torque for all driven wheels together (negative = backwards).</summary>
        public float DriveTorque;
        /// <summary>Unsigned foot-brake/hold torque for all wheels together.</summary>
        public float BrakeTorque;
        /// <summary>Unsigned engine-brake torque for the driven wheels together.</summary>
        public float EngineBrakeTorque;
    }

    /// <summary>
    /// Automatic gearbox, engine torque curve, speed limiter and brake logic.
    /// Pure C#: the vehicle layer feeds it speeds and applies the torques it returns.
    /// </summary>
    public sealed class DrivetrainModel
    {
        private readonly DrivetrainSpec spec;
        private float shiftTimer;

        public DrivetrainModel(DrivetrainSpec spec)
        {
            this.spec = spec ?? throw new ArgumentNullException(nameof(spec));
            if (spec.forwardRatios == null || spec.forwardRatios.Length == 0)
                throw new ArgumentException("At least one forward gear is required.", nameof(spec));
            Reset();
        }

        public DriveDirection Direction { get; private set; }
        /// <summary>1-based forward gear.</summary>
        public int ForwardGear { get; private set; }
        public float EngineRpm { get; private set; }
        public bool IsShifting => shiftTimer > 0f;
        public string GearLabel => Direction == DriveDirection.Reverse ? "R" : "D" + ForwardGear;

        public void Reset()
        {
            Direction = DriveDirection.Forward;
            ForwardGear = 1;
            EngineRpm = spec.idleRpm;
            shiftTimer = 0f;
        }

        /// <returns>False when the truck is moving too fast to change direction.</returns>
        public bool TrySetDirection(DriveDirection direction, float forwardSpeedMps)
        {
            if (direction == Direction) return true;
            if (Math.Abs(forwardSpeedMps) > spec.directionChangeSpeedMps) return false;
            Direction = direction;
            ForwardGear = 1;
            shiftTimer = spec.shiftDuration;
            return true;
        }

        /// <param name="forwardSpeedMps">Signed speed along the truck's nose.</param>
        public DrivetrainOutput Step(float throttle, float brake, float forwardSpeedMps, float dt)
        {
            throttle = MathUtil.Clamp01(throttle);
            brake = MathUtil.Clamp01(brake);
            shiftTimer = Math.Max(0f, shiftTimer - dt);

            // Road speed, not wheel speed, drives the shift logic so wheelspin cannot cause hunting.
            float directedSpeed = Direction == DriveDirection.Forward ? forwardSpeedMps : -forwardSpeedMps;
            float rollingSpeed = Math.Max(0f, directedSpeed);
            UpdateGear(rollingSpeed);

            float coupledRpm = RpmFor(rollingSpeed, CurrentRatio);
            // The clutch/converter slips at launch, letting revs rise with throttle.
            float launchRpm = MathUtil.Lerp(spec.idleRpm, spec.peakTorqueStartRpm, throttle);
            float targetRpm = MathUtil.Clamp(Math.Max(coupledRpm, launchRpm), spec.idleRpm, spec.maxRpm);
            EngineRpm = MathUtil.MoveTowards(EngineRpm, targetRpm, 4000f * dt);

            var output = new DrivetrainOutput { BrakeTorque = brake * spec.maxBrakeTorqueNm };

            // Foot brake cuts the throttle, as on any drive-by-wire truck.
            float drive = brake > 0.05f ? 0f : throttle;
            if (drive > 0.01f && !IsShifting)
            {
                float wheelTorque = TorqueAt(targetRpm) * drive * CurrentRatio * spec.finalDrive * spec.efficiency;
                wheelTorque *= LimiterFactor(rollingSpeed * MathUtil.MpsToKmh);
                output.DriveTorque = Direction == DriveDirection.Forward ? wheelTorque : -wheelTorque;
            }
            else if (drive <= 0.01f)
            {
                if (Math.Abs(forwardSpeedMps) < spec.holdSpeedMps)
                    output.BrakeTorque = Math.Max(output.BrakeTorque, spec.holdBrakeTorqueNm);
                else
                    output.EngineBrakeTorque = spec.engineBrakeTorqueNm * (coupledRpm / spec.maxRpm)
                                               * CurrentRatio * spec.finalDrive;
            }
            return output;
        }

        /// <summary>Full-throttle engine torque at the given revs.</summary>
        public float TorqueAt(float rpm)
        {
            if (rpm < spec.peakTorqueStartRpm)
                return spec.peakTorqueNm * MathUtil.Lerp(spec.idleTorqueFactor, 1f,
                    (rpm - spec.idleRpm) / (spec.peakTorqueStartRpm - spec.idleRpm));
            if (rpm <= spec.peakTorqueEndRpm) return spec.peakTorqueNm;
            return spec.peakTorqueNm * MathUtil.Lerp(1f, spec.maxRpmTorqueFactor,
                (rpm - spec.peakTorqueEndRpm) / (spec.maxRpm - spec.peakTorqueEndRpm));
        }

        private float CurrentRatio => Direction == DriveDirection.Reverse
            ? spec.reverseRatio
            : spec.forwardRatios[ForwardGear - 1];

        private float RpmFor(float speedMps, float ratio) =>
            speedMps / spec.wheelRadius * ratio * spec.finalDrive * MathUtil.RadPerSecToRpm;

        private float LimiterFactor(float speedKmh)
        {
            float limit = Direction == DriveDirection.Forward ? spec.maxForwardKmh : spec.maxReverseKmh;
            return MathUtil.Clamp01((limit - speedKmh) / spec.speedLimiterBandKmh);
        }

        private void UpdateGear(float speedMps)
        {
            if (Direction == DriveDirection.Reverse || IsShifting) return;
            float rpm = RpmFor(speedMps, CurrentRatio);
            if (rpm > spec.shiftUpRpm && ForwardGear < spec.forwardRatios.Length) ForwardGear++;
            else if (rpm < spec.shiftDownRpm && ForwardGear > 1) ForwardGear--;
            else return;
            shiftTimer = spec.shiftDuration;
        }
    }
}
