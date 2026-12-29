using System;
using BharatTruck.Core;
using BharatTruck.Settings;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    public sealed class TerrainAndQualityTests
    {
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

        [Test]
        public void Terrain_HasSandAndUnevenZones_ThatNeverOverlapTheRoad()
        {
            Assert.That(TestGroundShape.SurfaceAt(TestGroundShape.SandX, 0f), Is.EqualTo(SurfaceType.Sand));
            Assert.That(TestGroundShape.SurfaceAt(TestGroundShape.UnevenX, 0f), Is.EqualTo(SurfaceType.Dirt));
            Assert.That(TestGroundShape.SurfaceAt(TestGroundShape.TurnRadius, 0f), Is.EqualTo(SurfaceType.Asphalt));
            Assert.That(TestGroundShape.SurfaceAt(20f, 0f), Is.EqualTo(SurfaceType.Grass));
            float highest = 0f;
            for (float x = -300f; x <= 300f; x += 1f)
            for (float z = -300f; z <= 300f; z += 1f)
            {
                float road = TestGroundShape.RoadWeight(x, z), sand = TestGroundShape.SandWeight(x, z), dirt = TestGroundShape.UnevenWeight(x, z);
                Assert.That(road + sand + dirt, Is.InRange(0f, 1.0001f));
                if (dirt > 0f) highest = Math.Max(highest, TestGroundShape.Height(x, z) - TestGroundShape.BaseHeight);
            }
            Assert.That(highest, Is.InRange(0.15f, TestGroundShape.BumpHeight + 0.001f));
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
