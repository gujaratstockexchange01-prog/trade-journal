using System;
using System.Collections.Generic;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Drives the drivetrain against a simple point-mass truck (no wheel slip).</summary>
    public sealed class DrivetrainModelTests
    {
        private const float Dt = 0.02f;
        private const float Mass = 12000f;

        private DrivetrainSpec spec;
        private DrivetrainModel model;
        private float speed;
        private float distance;

        [SetUp]
        public void SetUp()
        {
            spec = new DrivetrainSpec();
            model = new DrivetrainModel(spec);
            speed = 0f;
            distance = 0f;
        }

        private void Simulate(float seconds, float throttle, float brake, Action onStep = null)
        {
            for (int i = 0; i < seconds / Dt; i++)
            {
                DrivetrainOutput o = model.Step(throttle, brake, speed, Dt);
                float drag = 0.5f * 1.2f * 5.5f * speed * Math.Abs(speed);
                speed += (o.DriveTorque / spec.wheelRadius - drag) / Mass * Dt;
                // Brakes can only remove speed, never add it.
                float brakeDelta = (o.BrakeTorque + o.EngineBrakeTorque) / spec.wheelRadius / Mass * Dt;
                speed = MathUtil.MoveTowards(speed, 0f, brakeDelta);
                distance += speed * Dt;
                onStep?.Invoke();
            }
        }

        [Test]
        public void FullThrottle_ReachesHighwaySpeed_InTruckLikeTime()
        {
            float timeTo60 = -1f, time = 0f;
            Simulate(60f, 1f, 0f, () =>
            {
                time += Dt;
                if (timeTo60 < 0f && speed * MathUtil.MpsToKmh >= 60f) timeTo60 = time;
            });
            Assert.That(timeTo60, Is.InRange(8f, 35f), "0-60 km/h time in seconds");
            Assert.That(speed * MathUtil.MpsToKmh, Is.InRange(72f, 80.5f), "limited top speed");
        }

        [Test]
        public void Gearbox_ShiftsUpInOrder_WithoutHunting()
        {
            var gears = new List<int> { model.ForwardGear };
            Simulate(60f, 1f, 0f, () =>
            {
                if (model.ForwardGear != gears[gears.Count - 1]) gears.Add(model.ForwardGear);
            });
            Assert.That(gears, Is.EqualTo(new[] { 1, 2, 3, 4, 5, 6 }));
        }

        [Test]
        public void FullBrake_StopsFrom60_InReasonableDistance_AndReturnsToFirst()
        {
            speed = 60f / MathUtil.MpsToKmh;
            Simulate(8f, 0f, 1f);
            Assert.That(speed, Is.EqualTo(0f).Within(0.001f));
            Assert.That(distance, Is.InRange(15f, 45f));
            Assert.That(model.ForwardGear, Is.EqualTo(1));
        }

        [Test]
        public void Brake_OverridesThrottle()
        {
            // Crawl speed: fast enough to roll, too slow to trigger a shift that would cut torque anyway.
            Assert.That(model.Step(1f, 0f, 1f, Dt).DriveTorque, Is.GreaterThan(0f));
            DrivetrainOutput o = model.Step(1f, 1f, 1f, Dt);
            Assert.That(o.DriveTorque, Is.Zero);
            Assert.That(o.BrakeTorque, Is.EqualTo(spec.maxBrakeTorqueNm));
        }

        [Test]
        public void Reverse_DrivesBackwards_AndIsSpeedLimited()
        {
            Assert.That(model.TrySetDirection(DriveDirection.Reverse, 0f), Is.True);
            Simulate(20f, 1f, 0f);
            Assert.That(speed, Is.LessThan(-1f));
            Assert.That(-speed * MathUtil.MpsToKmh, Is.LessThanOrEqualTo(spec.maxReverseKmh + 0.5f));
            Assert.That(model.GearLabel, Is.EqualTo("R"));
        }

        [Test]
        public void Reverse_IsRefusedAtSpeed_ThenAllowedAfterStopping()
        {
            Simulate(5f, 1f, 0f);
            Assert.That(model.TrySetDirection(DriveDirection.Reverse, speed), Is.False);
            Assert.That(model.Direction, Is.EqualTo(DriveDirection.Forward));
            Simulate(8f, 0f, 1f);
            Assert.That(model.TrySetDirection(DriveDirection.Reverse, speed), Is.True);
        }

        [Test]
        public void ReleasingThrottle_SlowsTruck_ThenHoldsIt()
        {
            Simulate(10f, 1f, 0f);
            float before = speed;
            Simulate(3f, 0f, 0f);
            Assert.That(speed, Is.LessThan(before));

            DrivetrainOutput stopped = model.Step(0f, 0f, 0f, Dt);
            Assert.That(stopped.BrakeTorque, Is.EqualTo(spec.holdBrakeTorqueNm));
            Assert.That(model.Step(1f, 0f, 0f, Dt).BrakeTorque, Is.Zero, "throttle releases the hold");
        }

        [Test]
        public void HoldBrake_IsStrongEnoughForTheTestRamp()
        {
            float slopeTorque = Mass * 9.81f * (float)Math.Sin(7 * Math.PI / 180) * spec.wheelRadius;
            Assert.That(spec.holdBrakeTorqueNm, Is.GreaterThan(slopeTorque));
        }

        [Test]
        public void EngineRpm_StaysInsideLimits()
        {
            Simulate(60f, 1f, 0f, () => Assert.That(model.EngineRpm, Is.InRange(spec.idleRpm, spec.maxRpm)));
        }

        [Test]
        public void Constructor_RejectsMissingGears()
        {
            Assert.Throws<ArgumentException>(() => new DrivetrainModel(new DrivetrainSpec { forwardRatios = new float[0] }));
        }
    }
}
