using System;
using BharatTruck.Core;
using BharatTruck.Settings;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    public sealed class SteeringAndTerrainTests
    {
        private const float Dt = 0.02f;

        private static SteeringModel Steered(float input, float speed)
        {
            var model = new SteeringModel(new SteeringSpec());
            for (int i = 0; i < 200; i++) model.Step(input, speed, Dt);
            return model;
        }

        [Test]
        public void Steering_IsRateLimited_AndReachesFullLock()
        {
            var spec = new SteeringSpec();
            var model = new SteeringModel(spec);
            Assert.That(model.Step(1f, 0f, Dt), Is.EqualTo(spec.degreesPerSecond * Dt).Within(0.001f));
            Assert.That(Steered(1f, 0f).Angle, Is.EqualTo(spec.maxAngleLowSpeed).Within(0.001f));
            Assert.That(Steered(-1f, 0f).Angle, Is.EqualTo(-spec.maxAngleLowSpeed).Within(0.001f));
        }

        [Test]
        public void Steering_IsReducedAtSpeed_ForwardsAndBackwards()
        {
            var spec = new SteeringSpec();
            Assert.That(Steered(1f, 25f).Angle, Is.EqualTo(spec.maxAngleHighSpeed).Within(0.001f));
            Assert.That(Steered(1f, -4f).Angle, Is.EqualTo(Steered(1f, 4f).Angle).Within(0.001f));
        }

        [Test]
        public void Ackermann_InnerWheelTurnsMore()
        {
            Steered(1f, 0f).GetWheelAngles(out float left, out float right);
            Assert.That(right, Is.GreaterThan(left));
            Assert.That(left, Is.GreaterThan(0f));

            Steered(-1f, 0f).GetWheelAngles(out float left2, out float right2);
            Assert.That(left2, Is.EqualTo(-right).Within(0.01f));
            Assert.That(right2, Is.EqualTo(-left).Within(0.01f));
        }

        [Test]
        public void Terrain_RoadIsLevel_AndHeightsFitTheTerrain()
        {
            bool hasHills = false;
            for (float x = -300f; x <= 300f; x += 5f)
            for (float z = -300f; z <= 300f; z += 5f)
            {
                float height = TestGroundShape.Height(x, z);
                Assert.That(height, Is.InRange(0f, TestGroundShape.MaxHeight));
                if (TestGroundShape.RoadWeight(x, z) > 0f)
                    Assert.That(height, Is.EqualTo(TestGroundShape.BaseHeight), $"road at {x},{z}");
                hasHills |= height > TestGroundShape.BaseHeight + 10f;
            }
            Assert.That(hasHills, Is.True);
        }

        [Test]
        public void Terrain_SpawnPointIsOnTheRoad()
        {
            Assert.That(TestGroundShape.RoadWeight(TestGroundShape.TurnRadius, -60f), Is.EqualTo(1f));
            Assert.That(TestGroundShape.RoadWeight(0f, 0f), Is.EqualTo(0f));
        }

        [TestCase(2048, 512, 8, GraphicsTier.Low)]
        [TestCase(8192, 4096, 4, GraphicsTier.Low)]
        [TestCase(6000, 2048, 8, GraphicsTier.Medium)]
        [TestCase(12000, 4096, 8, GraphicsTier.High)]
        public void GraphicsTier_MatchesDevice(int ramMb, int vramMb, int cores, GraphicsTier expected)
        {
            Assert.That(GraphicsQualityManager.Detect(ramMb, vramMb, cores), Is.EqualTo(expected));
        }
    }
}
