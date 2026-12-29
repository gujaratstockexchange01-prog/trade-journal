using System;

namespace BharatTruck.Core
{
    public enum DriveDirection { Forward, Reverse }
    public enum DifferentialMode { Open, LimitedSlip, Locked }

    [Serializable]
    public struct AxleSpec
    {
        public float z;
        public bool steers;
        public bool drives;
        public AxleSpec(float z, bool steers, bool drives) { this.z = z; this.steers = steers; this.drives = drives; }
    }

    [Serializable]
    public struct LoadPreset
    {
        public string label;
        public float cargoKg;
        public LoadPreset(string label, float cargoKg) { this.label = label; this.cargoKg = cargoKg; }
    }

    /// <summary>All physical data for one truck. Lengths in metres from the wheel-contact plane at normal ride height.</summary>
    [Serializable]
    public sealed class HeavyTruckSpec
    {
        // Weight
        public float tareKg = 6800f;
        public float ratedCargoKg = 9400f;
        public LoadPreset[] loads =
        {
            new LoadPreset("EMPTY 6.8T", 0f), new LoadPreset("HALF 11.5T", 4700f),
            new LoadPreset("FULL 16.2T", 9400f), new LoadPreset("OVER 20.5T", 13700f)
        };
        public float bodyComY = 1f, bodyComZ = 0.3f;
        public float cargoComY = 1.75f, cargoComZ = -1f;
        public CargoBay bay = new CargoBay(1.22f, -1.2f, 1.18f, 2.88f, 1.1f, 1.1f, -3.9f);

        // Axles and suspension
        public AxleSpec[] axles = { new AxleSpec(2.1f, true, false), new AxleSpec(-2.1f, false, true) };
        public float halfTrack = 0.95f;
        public float wheelRadius = 0.5f;
        public float suspensionTravel = 0.34f;
        public float wheelInertia = 14f, drivenWheelInertia = 26f;

        // Engine
        public float idleRpm = 650f, maxRpm = 2600f;
        public float peakTorqueNm = 850f, peakTorqueStartRpm = 1200f, peakTorqueEndRpm = 1700f;
        public float idleTorqueFactor = 0.6f, maxRpmTorqueFactor = 0.55f;
        public float engineFrictionNm = 110f, engineInertia = 2.6f;

        // Gearbox
        public float[] forwardRatios = { 6.5f, 3.8f, 2.4f, 1.55f, 1f, 0.78f };
        public float reverseRatio = 6.2f, finalDrive = 5.3f, efficiency = 0.88f;
        public float shiftUpRpm = 2100f, shiftDownRpm = 1150f, shiftDuration = 0.5f;

        // Limits
        public float maxForwardKmh = 80f, maxReverseKmh = 15f;
        public float dragArea = 5.5f;
        /// <summary>Braking the full-load service brakes are sized for, m/s².</summary>
        public float brakeDeceleration = 6.4f;
        /// <summary>Drive and reverse can only be swapped below this speed.</summary>
        public float directionChangeSpeedMps = 1f;

        // Workshop upgrades
        /// <summary>Tyre grip compared with the standard tyre, and the share of the usual cargo losses the springs let through.</summary>
        public float tyreGrip = 1f, cargoShake = 1f;

        /// <summary>A copy whose figures can be changed; the lists are shared.</summary>
        public HeavyTruckSpec Copy() => (HeavyTruckSpec)MemberwiseClone();
    }
}
