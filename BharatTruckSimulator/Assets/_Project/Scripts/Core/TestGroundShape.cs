using System;

namespace BharatTruck.Core
{
    /// <summary>
    /// Shape of the prototype terrain: a level pad with an oval test road, surrounded by
    /// rolling hills. Coordinates are metres from the terrain centre.
    /// </summary>
    public static class TestGroundShape
    {
        public const float Size = 600f;
        public const float MaxHeight = 40f;
        public const float BaseHeight = 8f;
        public const float RoadHalfWidth = 6f;

        // Oval road = two straights along Z joined by half circles.
        public const float StraightHalfLength = 90f;
        public const float TurnRadius = 60f;

        private const float FlatRadius = 190f;
        private const float HillsFullRadius = 290f;

        /// <summary>Distance in metres from the road centre line.</summary>
        public static float DistanceToRoad(float x, float z)
        {
            float dz = Math.Max(0f, Math.Abs(z) - StraightHalfLength);
            float fromSpine = (float)Math.Sqrt(x * x + dz * dz);
            return Math.Abs(fromSpine - TurnRadius);
        }

        /// <summary>0 = grass, 1 = asphalt, with a soft half-metre edge.</summary>
        public static float RoadWeight(float x, float z) =>
            1f - MathUtil.SmoothStep(RoadHalfWidth - 0.5f, RoadHalfWidth + 0.5f, DistanceToRoad(x, z));

        public static float Height(float x, float z)
        {
            float r = (float)Math.Sqrt(x * x + z * z);
            float hills = MathUtil.SmoothStep(FlatRadius, HillsFullRadius, r);
            if (hills <= 0f) return BaseHeight;
            double wave = 0.5 + 0.28 * Math.Sin(x * 0.031 + 1.3) * Math.Cos(z * 0.027)
                              + 0.22 * Math.Sin((x + z) * 0.019 + 0.6);
            return MathUtil.Clamp(BaseHeight + hills * (4f + (float)wave * 24f), 0f, MaxHeight);
        }
    }
}
