using System;

namespace BharatTruck.Core
{
    /// <summary>Engine, gearbox and brake data for a two-axle medium truck.</summary>
    [Serializable]
    public sealed class DrivetrainSpec
    {
        public float idleRpm = 650f;
        public float maxRpm = 2600f;
        public float shiftUpRpm = 2200f;
        public float shiftDownRpm = 1150f;
        public float shiftDuration = 0.45f;

        public float peakTorqueNm = 700f;
        public float peakTorqueStartRpm = 1200f;
        public float peakTorqueEndRpm = 1700f;
        public float idleTorqueFactor = 0.6f;
        public float maxRpmTorqueFactor = 0.55f;
        public float engineBrakeTorqueNm = 110f;

        public float[] forwardRatios = { 6.5f, 3.8f, 2.4f, 1.55f, 1f, 0.78f };
        public float reverseRatio = 6.2f;
        public float finalDrive = 5.3f;
        public float efficiency = 0.88f;
        public float wheelRadius = 0.5f;

        public float maxForwardKmh = 80f;
        public float maxReverseKmh = 15f;
        public float speedLimiterBandKmh = 4f;

        /// <summary>Total brake torque shared by all wheels at full pedal.</summary>
        public float maxBrakeTorqueNm = 36000f;
        /// <summary>Brake torque that holds the truck when stopped with no throttle.</summary>
        public float holdBrakeTorqueNm = 14000f;
        public float holdSpeedMps = 0.35f;
        /// <summary>Drive and reverse can only be swapped below this speed.</summary>
        public float directionChangeSpeedMps = 1f;
    }
}
