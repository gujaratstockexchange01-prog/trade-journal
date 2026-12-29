namespace BharatTruck.Core
{
    public enum SurfaceType { Asphalt, Grass, Dirt, Sand }

    /// <summary>What a tyre feels: peak grip and rolling resistance as a share of wheel load.</summary>
    public readonly struct Surface
    {
        public readonly float Grip, Rolling;
        public Surface(float grip, float rolling) { Grip = grip; Rolling = rolling; }

        public static Surface Of(SurfaceType type) => type switch
        {
            SurfaceType.Asphalt => new Surface(0.85f, 0.008f),
            SurfaceType.Sand => new Surface(0.48f, 0.11f),
            SurfaceType.Dirt => new Surface(0.62f, 0.025f),
            _ => new Surface(0.6f, 0.03f)
        };
    }
}
