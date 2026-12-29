using System;

namespace BharatTruck.Core
{
    /// <summary>
    /// Shape of the prototype terrain: a level pad with an oval test road, a sand pit and an uneven
    /// track beside it, surrounded by rolling hills. Coordinates are metres from the terrain centre.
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

        // Test strips east of the road, both running along Z.
        public const float SandX = 95f, UnevenX = 135f;
        public const float StripHalfWidth = 14f, StripHalfLength = 65f;
        /// <summary>Highest bump on the uneven track.</summary>
        public const float BumpHeight = 0.24f;

        private const float FlatRadius = 190f;
        private const float HillsFullRadius = 290f;

        /// <summary>Distance in metres from the road centre line.</summary>
        public static float DistanceToRoad(float x, float z)
        {
            float dz = Math.Max(0f, Math.Abs(z) - StraightHalfLength);
            float fromSpine = (float)Math.Sqrt(x * x + dz * dz);
            return Math.Abs(fromSpine - TurnRadius);
        }

        /// <summary>0 = not road, 1 = asphalt, with a soft half-metre edge.</summary>
        public static float RoadWeight(float x, float z) =>
            1f - MathUtil.SmoothStep(RoadHalfWidth - 0.5f, RoadHalfWidth + 0.5f, DistanceToRoad(x, z));

        public static float SandWeight(float x, float z) => StripWeight(x - SandX, z);
        public static float UnevenWeight(float x, float z) => StripWeight(x - UnevenX, z);

        public static SurfaceType SurfaceAt(float x, float z)
        {
            if (RoadWeight(x, z) > 0.5f) return SurfaceType.Asphalt;
            if (SandWeight(x, z) > 0.3f) return SurfaceType.Sand;
            return UnevenWeight(x, z) > 0.3f ? SurfaceType.Dirt : SurfaceType.Grass;
        }

        public static float Height(float x, float z)
        {
            float r = (float)Math.Sqrt(x * x + z * z);
            float hills = MathUtil.SmoothStep(FlatRadius, HillsFullRadius, r);
            if (hills <= 0f) return BaseHeight + StripHeight(x, z);
            double wave = 0.5 + 0.28 * Math.Sin(x * 0.031 + 1.3) * Math.Cos(z * 0.027)
                              + 0.22 * Math.Sin((x + z) * 0.019 + 0.6);
            return MathUtil.Clamp(BaseHeight + hills * (4f + (float)wave * 24f), 0f, MaxHeight);
        }

        private static float StripHeight(float x, float z)
        {
            float sand = SandWeight(x, z), uneven = UnevenWeight(x, z);
            float height = 0f;
            if (sand > 0f) height += sand * 0.05f * (1f + (float)(Math.Sin(z * 0.35 + x * 0.2) * Math.Cos(x * 0.3)));
            // Bumps are offset left to right, so the axles twist against each other.
            if (uneven > 0f)
                height += uneven * BumpHeight * 0.25f * (float)((1.0 - Math.Cos(z * 0.75)) * (1.0 + Math.Sin(x * 1.1 + z * 0.3)));
            return height;
        }

        private static float StripWeight(float dx, float z) =>
            (1f - MathUtil.SmoothStep(StripHalfWidth - 3f, StripHalfWidth, Math.Abs(dx)))
            * (1f - MathUtil.SmoothStep(StripHalfLength - 4f, StripHalfLength, Math.Abs(z)));
    }
}
