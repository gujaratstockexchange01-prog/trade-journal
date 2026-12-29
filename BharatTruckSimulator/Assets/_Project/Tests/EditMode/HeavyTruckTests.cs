using System;
using System.Collections.Generic;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Drives the full truck physics on flat road, slopes, sand and uneven ground at every weight.</summary>
    public sealed class HeavyTruckTests
    {
        private const float Empty = 0f, Half = 4700f, Full = 9400f, Over = 13700f;
        private static readonly float[] Loads = { Empty, Half, Full, Over };

        private static Func<float, float, float> Slope(float grade) => (x, z) => grade * z;
        private static Func<float, float, Surface> Ground(SurfaceType type) => (x, z) => Surface.Of(type);

        private static void Report(string text) => Console.WriteLine("     " + text);

        private static void AssertStable(TruckRig rig, int wheels = 4)
        {
            Assert.That(rig.FewestWheels, Is.GreaterThanOrEqualTo(wheels), "wheels on the ground");
            Assert.That(rig.LowestUp, Is.GreaterThan(0.93f), "truck stays upright");
            Assert.That(rig.DeepestSink, Is.LessThan(0.03f), "wheels do not sink into the ground");
        }

        private static float TimeTo(TruckRig rig, float kmh, float limit = 75f)
        {
            float start = rig.Time;
            rig.Controls.Throttle = 1f;
            while (rig.Kmh < kmh && rig.Time - start < limit) rig.Run(TruckRig.Dt);
            return rig.Time - start;
        }

        private static float BrakeToStop(TruckRig rig)
        {
            float from = rig.Position.Z;
            rig.Controls.Throttle = 0f;
            rig.Controls.Brake = 1f;
            for (int i = 0; i < 1000 && rig.Truck.Speed > 0.02f; i++) rig.Run(TruckRig.Dt);
            return rig.Position.Z - from;
        }

        // ----- Stage 1 behaviour, now on the full physics -----

        [Test]
        public void FullThrottle_ReachesHighwaySpeed_InTruckLikeTime()
        {
            var rig = new TruckRig(Half).Settle();
            Assert.That(TimeTo(rig, 60f), Is.InRange(8f, 35f), "0-60 km/h time in seconds");
            rig.Run(40f);
            Assert.That(rig.Kmh, Is.InRange(72f, 80.5f), "limited top speed");
        }

        [TestCase(Empty)]
        [TestCase(Over)]
        public void AutomaticGearbox_ShiftsUpInOrder_WithoutHunting(float cargo)
        {
            var rig = new TruckRig(cargo).Settle();
            var gears = new List<int> { rig.Truck.Gear };
            rig.Controls.Throttle = 1f;
            rig.Run(75f, () => { if (rig.Truck.Gear != gears[gears.Count - 1]) gears.Add(rig.Truck.Gear); });
            Assert.That(gears, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
        }

        [Test]
        public void Brake_OverridesThrottle()
        {
            var rig = new TruckRig(Half).Settle();
            TimeTo(rig, 30f);
            rig.Controls.Brake = 1f; // throttle still pressed
            rig.Run(5f);
            Assert.That(rig.Truck.Speed, Is.EqualTo(0f).Within(0.02f));
            rig.Run(0.6f);
            Assert.That(rig.Truck.Gear, Is.EqualTo(1));
        }

        [Test]
        public void Reverse_DrivesBackwards_AndIsSpeedLimited()
        {
            var rig = new TruckRig(Half).Settle();
            Assert.That(rig.Truck.TrySetDirection(DriveDirection.Reverse), Is.True);
            rig.Controls.Throttle = 1f;
            rig.Run(20f);
            Assert.That(rig.Kmh, Is.InRange(-15.5f, -8f));
            Assert.That(rig.Truck.GearLabel, Is.EqualTo("R"));
            AssertStable(rig);
        }

        [Test]
        public void Reverse_IsRefusedAtSpeed_ThenAllowedAfterStopping()
        {
            var rig = new TruckRig(Half).Settle();
            TimeTo(rig, 25f);
            Assert.That(rig.Truck.TrySetDirection(DriveDirection.Reverse), Is.False);
            Assert.That(rig.Truck.Direction, Is.EqualTo(DriveDirection.Forward));
            BrakeToStop(rig);
            Assert.That(rig.Truck.TrySetDirection(DriveDirection.Reverse), Is.True);
        }

        [Test]
        public void ReleasingThrottle_SlowsTruck()
        {
            var rig = new TruckRig(Half).Settle();
            TimeTo(rig, 40f);
            float before = rig.Kmh;
            rig.Controls.Throttle = 0f;
            rig.Run(3f);
            Assert.That(rig.Kmh, Is.LessThan(before - 1f));
        }

        [Test]
        public void Steering_IsRateLimited_Symmetric_AndReducedAtSpeed()
        {
            var right = new TruckRig(Half).Settle();
            right.Controls.Steer = 1f;
            right.Run(TruckRig.Dt);
            Assert.That(right.Truck.SteerAngle, Is.EqualTo(0.95f * TruckRig.Dt).Within(0.0001f));
            right.Run(2f);
            Assert.That(right.Truck.SteerAngle, Is.EqualTo(0.66f).Within(0.001f), "full lock at rest");
            Assert.That(right.Truck.Wheels[1].Steer, Is.GreaterThan(right.Truck.Wheels[0].Steer), "inner wheel turns more");

            var left = new TruckRig(Half).Settle();
            left.Controls.Steer = -1f;
            left.Run(2f);
            Assert.That(left.Truck.Wheels[0].Steer, Is.EqualTo(-right.Truck.Wheels[1].Steer).Within(0.001f));
            Assert.That(right.Truck.SteerLimit(20f, 0.85f), Is.LessThan(right.Truck.SteerLimit(8f, 0.85f)));
            Assert.That(right.Truck.SteerLimit(-4f, 0.85f), Is.EqualTo(right.Truck.SteerLimit(4f, 0.85f)));
        }

        [Test]
        public void SteeringRight_TurnsRight()
        {
            var rig = new TruckRig(Half).Settle();
            rig.Controls.Steer = 0.5f;
            rig.Controls.Throttle = 0.6f;
            rig.Run(5f);
            Assert.That(rig.Forward.X, Is.GreaterThan(0.1f));
            Assert.That(rig.Position.X, Is.GreaterThan(0.5f));
        }

        [Test]
        public void Constructor_RejectsBadSpecs()
        {
            Assert.Throws<ArgumentException>(() => new HeavyTruck(new HeavyTruckSpec { forwardRatios = new float[0] }));
            Assert.Throws<ArgumentException>(() => new HeavyTruck(new HeavyTruckSpec { axles = new AxleSpec[1] }));
        }

        // ----- Stage 2: suspension and stability -----

        [TestCase(Empty)]
        [TestCase(Half)]
        [TestCase(Full)]
        [TestCase(Over)]
        public void AtRest_WheelsCarryTheWeight_WithoutFloatingJitterOrCreep(float cargo)
        {
            var rig = new TruckRig(cargo);
            rig.Run(8f);
            rig.ClearStats();
            Vec3 start = rig.Position;
            float moved = 0f;
            rig.Run(10f, () => moved = Math.Max(moved, (rig.Position - start).Length));
            float carried = rig.Truck.Wheels.Sum(w => w.Load) / HeavyTruck.Gravity;
            Report($"{rig.Truck.Mass.Mass:0} kg: moved {moved * 1000f:0.000} mm in 10 s, springs {rig.Truck.Wheels[0].Compression * 100f:0.0} / {rig.Truck.Wheels[2].Compression * 100f:0.0} cm");
            Assert.That(moved, Is.LessThan(0.001f));
            Assert.That(carried, Is.EqualTo(rig.Truck.Mass.Mass).Within(rig.Truck.Mass.Mass * 0.01f));
            AssertStable(rig);
        }

        [Test]
        public void WheelCentres_StayWithinSuspensionTravel()
        {
            var spec = new HeavyTruckSpec();
            var rig = new TruckRig(Over, Bumps, Ground(SurfaceType.Dirt)).Settle();
            rig.Controls.Throttle = 0.7f;
            rig.Run(20f, () =>
            {
                foreach (WheelState w in rig.Truck.Wheels)
                    Assert.That(rig.Truck.HardPointY - rig.Truck.WheelCentre(w).Y, Is.InRange(-0.0001f, spec.suspensionTravel + 0.0001f));
            });
        }

        private static float Bumps(float x, float z) =>
            z < 6f ? 0f : 0.05f * (float)((1.0 - Math.Cos((z - 6f) * 1.1)) * (1.0 + Math.Sin(x * 1.6 + z * 0.35)));

        [TestCase(Empty)]
        [TestCase(Half)]
        [TestCase(Full)]
        [TestCase(Over)]
        public void UnevenGround_20CmBumps_ArticulatesWithoutFlipping(float cargo)
        {
            var rig = new TruckRig(cargo, Bumps, Ground(SurfaceType.Dirt)).Settle();
            rig.Run(24f, () => rig.Controls.Throttle = rig.Truck.Speed < 3.3f ? 0.7f : 0f);
            Report($"{rig.Truck.Mass.Mass:0} kg: one wheel light for {rig.WheelLiftSeconds:0.00} of 24 s, peak {rig.PeakVerticalG:0.00} g");
            AssertStable(rig, 3);
            Assert.That(rig.WheelLiftSeconds, Is.LessThan(2.5f));
            Assert.That(rig.PeakVerticalG, Is.LessThan(1f));
            Assert.That(rig.Position.Z, Is.GreaterThan(40f));
        }

        [TestCase(Empty)]
        [TestCase(Over)]
        public void UnityTestTrack_UnevenStrip_IsDrivable(float cargo)
        {
            var rig = new TruckRig(cargo, TestGroundShape.Height, (x, z) => Surface.Of(TestGroundShape.SurfaceAt(x, z)), null, TestGroundShape.UnevenX, -72f).Settle();
            rig.Run(30f, () => rig.Controls.Throttle = rig.Truck.Speed < 4f ? 0.7f : 0f);
            Report($"{rig.Truck.Mass.Mass:0} kg: drove {rig.Position.Z + 72f:0} m, one wheel light for {rig.WheelLiftSeconds:0.00} of 30 s");
            AssertStable(rig, 3);
            Assert.That(rig.Position.Z, Is.GreaterThan(0f));
        }

        [TestCase(Empty)]
        [TestCase(Half)]
        [TestCase(Full)]
        [TestCase(Over)]
        public void FullLockAtSpeed_AndPanicSwerve_DoNotRollTheTruck(float cargo)
        {
            var turn = new TruckRig(cargo).Settle();
            TimeTo(turn, 54f);
            turn.Controls.Steer = 1f;
            turn.Run(12f);
            AssertStable(turn);

            var swerve = new TruckRig(cargo).Settle();
            TimeTo(swerve, 57f);
            swerve.Controls.Throttle = 0f;
            swerve.Run(6f, () => swerve.Controls.Steer = Math.Sin(swerve.Time * 2.5f) > 0 ? 1f : -1f);
            swerve.Controls.Brake = 1f;
            swerve.Run(4f);
            AssertStable(swerve);
        }

        // ----- Stage 2: weight, brakes, slopes, sand -----

        [Test]
        public void HeavierTruck_AcceleratesSlower_AndSpringsSagMore()
        {
            float lastTime = 0f, lastSag = 0f;
            foreach (float cargo in Loads)
            {
                var rig = new TruckRig(cargo).Settle();
                float sag = rig.Truck.Wheels[2].Compression, time = TimeTo(rig, 60f);
                Report($"{rig.Truck.Mass.Mass:0} kg: 0-60 in {time:0.0} s, rear springs {sag * 100f:0.0} cm");
                Assert.That(time, Is.GreaterThan(lastTime + 2f));
                Assert.That(sag, Is.GreaterThan(lastSag + 0.02f));
                lastTime = time;
                lastSag = sag;
            }
        }

        [TestCase(Empty)]
        [TestCase(Half)]
        [TestCase(Full)]
        [TestCase(Over)]
        public void FullBrake_StopsFrom60_WithoutLockingOrStalling(float cargo)
        {
            var rig = new TruckRig(cargo).Settle();
            TimeTo(rig, 60f);
            rig.ClearStats();
            float distance = BrakeToStop(rig);
            Report($"{rig.Truck.Mass.Mass:0} kg: 60-0 in {distance:0.0} m");
            Assert.That(distance, Is.InRange(14f, 45f));
            Assert.That(rig.LowestRpm, Is.GreaterThan(450f));
            AssertStable(rig);
        }

        [Test]
        public void Overload_NeedsMoreRoadToStop()
        {
            TruckRig full = new TruckRig(Full).Settle(), over = new TruckRig(Over).Settle();
            TimeTo(full, 60f);
            TimeTo(over, 60f);
            Assert.That(BrakeToStop(over), Is.GreaterThan(BrakeToStop(full) + 3f));
        }

        [TestCase(Empty, 0.12f)]
        [TestCase(Half, 0.12f)]
        [TestCase(Full, 0.12f)]
        [TestCase(Over, 0.12f)]
        [TestCase(Empty, 0.18f)]
        [TestCase(Half, 0.18f)]
        [TestCase(Full, 0.18f)]
        [TestCase(Over, 0.18f)]
        public void Slope_HoldsParked_StartsWithoutRollback_AndClimbs(float cargo, float grade)
        {
            var rig = new TruckRig(cargo, Slope(grade)).Settle();
            float start = rig.Position.Z, moved = 0f, back = 0f;
            rig.Run(3f, () => moved = Math.Max(moved, Math.Abs(rig.Position.Z - start)));
            Assert.That(moved, Is.LessThan(0.01f), "hill hold");
            rig.Controls.Throttle = 1f;
            rig.Run(20f, () => back = Math.Max(back, start - rig.Position.Z));
            Report($"{rig.Truck.Mass.Mass:0} kg on {grade * 100f:0}%: rollback {back * 100f:0.0} cm, climbs at {rig.Kmh:0} km/h in {rig.Truck.GearLabel}");
            Assert.That(back, Is.LessThan(0.1f));
            Assert.That(rig.Kmh, Is.GreaterThan(6f));
            AssertStable(rig);
        }

        [TestCase(Empty)]
        [TestCase(Over)]
        public void Downhill12Percent_StaysInControl_AndStops(float cargo)
        {
            var rig = new TruckRig(cargo, Slope(-0.12f)).Settle();
            rig.Controls.Throttle = 0.5f;
            rig.Run(2f);
            rig.Controls.Throttle = 0f;
            float fastest = 0f;
            rig.Run(20f, () =>
            {
                rig.Controls.Brake = rig.Truck.Speed > 9f ? 0.4f : 0f;
                fastest = Math.Max(fastest, rig.Kmh);
            });
            Assert.That(fastest, Is.LessThan(40f));
            BrakeToStop(rig);
            rig.Run(1f);
            Assert.That(rig.Kmh, Is.EqualTo(0f).Within(0.1f));
            AssertStable(rig);
        }

        [TestCase(Empty)]
        [TestCase(Half)]
        [TestCase(Full)]
        [TestCase(Over)]
        public void Sand_SlowsTheTruck_ButItKeepsMoving(float cargo)
        {
            TruckRig sand = new TruckRig(cargo, null, Ground(SurfaceType.Sand)).Settle(), road = new TruckRig(cargo).Settle();
            sand.Controls.Throttle = road.Controls.Throttle = 1f;
            sand.Run(20f);
            road.Run(20f);
            Report($"{sand.Truck.Mass.Mass:0} kg after 20 s: sand {sand.Kmh:0} km/h, road {road.Kmh:0} km/h, peak slip {sand.PeakSlip:0.00}");
            Assert.That(sand.Kmh, Is.InRange(5f, road.Kmh * 0.75f));
            AssertStable(sand);
        }

        [Test]
        public void EmptyTruck_SpinsItsWheelsOnSand_NotOnRoad()
        {
            TruckRig sand = new TruckRig(Empty, null, Ground(SurfaceType.Sand)).Settle(), road = new TruckRig(Full).Settle();
            sand.Controls.Throttle = road.Controls.Throttle = 1f;
            sand.Run(5f);
            road.Run(5f);
            Assert.That(sand.PeakSlip, Is.GreaterThan(0.3f));
            Assert.That(road.PeakSlip, Is.LessThan(0.2f));
        }

        // ----- Stage 2: drivetrain -----

        [Test]
        public void EngineTorque_PeaksMidRange_AndRevsStayInsideLimits()
        {
            var truck = new HeavyTruck(new HeavyTruckSpec());
            Assert.That(truck.TorqueAt(1400f), Is.EqualTo(850f));
            Assert.That(truck.TorqueAt(700f), Is.LessThan(truck.TorqueAt(1400f)));
            Assert.That(truck.TorqueAt(2500f), Is.LessThan(truck.TorqueAt(1400f)));
            var rig = new TruckRig(Half).Settle();
            rig.Controls.Throttle = 1f;
            rig.Run(60f);
            Assert.That(rig.LowestRpm, Is.GreaterThan(500f));
            Assert.That(rig.HighestRpm, Is.LessThan(2650f));
        }

        [Test]
        public void Differential_LockedPullsBestOnSplitGrip()
        {
            Func<float, float, Surface> split = (x, z) => x < 0f ? new Surface(0.08f, 0.01f) : Surface.Of(SurfaceType.Asphalt);
            var distance = new Dictionary<DifferentialMode, float>();
            foreach (DifferentialMode mode in Enum.GetValues(typeof(DifferentialMode)))
            {
                var rig = new TruckRig(Empty, Slope(0.03f), split) { Truck = { Differential = mode } }.Settle();
                float start = rig.Position.Z;
                rig.Controls.Throttle = 0.5f;
                rig.Run(8f);
                distance[mode] = rig.Position.Z - start;
            }
            Report($"open {distance[DifferentialMode.Open]:0.0} m, limited slip {distance[DifferentialMode.LimitedSlip]:0.0} m, locked {distance[DifferentialMode.Locked]:0.0} m");
            Assert.That(distance[DifferentialMode.LimitedSlip], Is.GreaterThan(distance[DifferentialMode.Open] + 5f));
            Assert.That(distance[DifferentialMode.Locked], Is.GreaterThan(distance[DifferentialMode.LimitedSlip]));
        }

        [Test]
        public void Manual_ClutchLaunchAndShifts_ReachRoadSpeed()
        {
            var rig = new TruckRig(Full).Settle();
            rig.Truck.SetAutomatic(false);
            Assert.That(rig.Truck.TryShift(1, 1f), Is.True);
            float pedal = 1f, shiftFor = 0f;
            rig.Run(30f, () =>
            {
                rig.Controls.Throttle = 0.8f;
                if (shiftFor > 0f)
                {
                    shiftFor -= TruckRig.Dt;
                    pedal = 1f;
                    rig.Controls.Throttle = 0f;
                    if (shiftFor <= 0f) Assert.That(rig.Truck.TryShift(1, 1f), Is.True);
                }
                else if (rig.Time > 2.5f)
                {
                    pedal = Math.Max(0f, pedal - TruckRig.Dt);
                    if (pedal <= 0f && rig.Truck.EngineRpm > 2050f && rig.Truck.Gear < 6) shiftFor = 0.3f;
                }
                rig.Controls.Clutch = pedal;
            });
            Assert.That(rig.Truck.EngineRunning, Is.True);
            Assert.That(rig.Truck.Gear, Is.GreaterThanOrEqualTo(4));
            Assert.That(rig.Kmh, Is.GreaterThan(40f));
        }

        [Test]
        public void Manual_DumpingTheClutchStalls_AndPressingItRestarts()
        {
            var rig = new TruckRig(Full).Settle();
            rig.Truck.SetAutomatic(false);
            rig.Run(3f);
            Assert.That(rig.Truck.EngineRunning, Is.True, "waits in neutral");
            Assert.That(rig.Truck.TryShift(1, 0f), Is.False, "clutch is up");
            Assert.That(rig.Truck.TryShift(1, 1f), Is.True);
            rig.Run(3f); // clutch up, no throttle
            Assert.That(rig.Truck.EngineRunning, Is.False);
            rig.Controls.Clutch = 1f;
            rig.Run(1.5f);
            Assert.That(rig.Truck.EngineRunning, Is.True);
            Assert.That(rig.Truck.EngineRpm, Is.GreaterThan(550f));
        }

        [Test]
        public void Manual_RefusesShiftWithoutClutch_AndMoneyShift()
        {
            var rig = new TruckRig(Half).Settle();
            TimeTo(rig, 65f);
            Assert.That(rig.Truck.TryShift(-1, 1f), Is.False, "automatic ignores the lever");
            rig.Truck.SetAutomatic(false);
            Assert.That(rig.Truck.TryShift(-3, 1f), Is.False, "would over-rev");
            Assert.That(rig.Truck.TryShift(1 - rig.Truck.Gear, 1f), Is.False, "first gear at speed");
        }

        [Test]
        public void Neutral_RevsWithoutMoving()
        {
            var rig = new TruckRig(Half).Settle();
            rig.Truck.SetAutomatic(false);
            Assert.That(rig.Truck.GearLabel, Is.EqualTo("N"));
            rig.Controls.Throttle = 1f;
            rig.Run(4f);
            Assert.That(rig.HighestRpm, Is.GreaterThan(2300f));
            Assert.That(rig.Kmh, Is.EqualTo(0f).Within(0.05f));
        }
    }
}
