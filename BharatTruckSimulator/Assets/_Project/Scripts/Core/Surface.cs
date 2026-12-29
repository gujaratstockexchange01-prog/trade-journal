using System;

namespace BharatTruck.Core
{
    // New kinds go at the end: the numbers are stored in scenes and in the baked off-road map.
    public enum SurfaceType { Asphalt, Grass, Dirt, Sand, Broken, Gravel, Mud, Rock }

    /// <summary>What a tyre feels. Grip and rolling resistance are shares of the wheel load.</summary>
    public readonly struct Surface
    {
        /// <summary>Peak grip, rolling resistance on the surface, and the share of grip left when sliding.</summary>
        public readonly float Grip, Rolling, Slide;
        /// <summary>How sharply grip builds up, 1 = tarmac.</summary>
        public readonly float Stiffness;
        /// <summary>How deep a tyre carrying 3 t settles, and how much deeper a spinning one digs, in metres.</summary>
        public readonly float Sink, Dig;
        /// <summary>Push-back of the soil per metre of sinkage (it also eats into traction), and resistance per m/s.</summary>
        public readonly float Drag, Thick;
        /// <summary>Height of the small bumps, in metres.</summary>
        public readonly float Rough;

        public Surface(float grip, float rolling, float slide = 0.78f, float stiffness = 1f, float sink = 0f, float drag = 0f,
            float dig = 0f, float thick = 0f, float rough = 0f)
        {
            Grip = grip; Rolling = rolling; Slide = slide; Stiffness = stiffness;
            Sink = sink; Drag = drag; Dig = dig; Thick = thick; Rough = rough;
        }

        public static Surface Of(SurfaceType type) => type switch
        {
            SurfaceType.Asphalt => new Surface(0.85f, 0.008f),
            SurfaceType.Broken => new Surface(0.74f, 0.014f, 0.8f, 0.95f, rough: 0.006f),
            SurfaceType.Dirt => new Surface(0.62f, 0.022f, 0.84f, 0.85f, 0.008f, 0.4f, rough: 0.005f),
            SurfaceType.Gravel => new Surface(0.58f, 0.026f, 0.88f, 0.75f, 0.012f, 0.4f, rough: 0.008f),
            SurfaceType.Rock => new Surface(0.7f, 0.02f, 0.82f, 0.95f, rough: 0.01f),
            SurfaceType.Sand => new Surface(0.48f, 0.03f, 0.92f, 0.55f, 0.05f, 1.5f, 0.05f),
            SurfaceType.Mud => new Surface(0.4f, 0.03f, 0.74f, 0.5f, 0.085f, 0.7f, 0.07f, 0.003f),
            _ => new Surface(0.6f, 0.026f, 0.84f, 0.85f, 0.008f, 0.4f, rough: 0.004f)
        };

        /// <summary>Small bumps, -1 to 1, repeating every metre or two.</summary>
        public static float Roughness(float x, float z) =>
            0.5f * (float)Math.Sin(x * 5.1f + z * 1.7f) + 0.5f * (float)Math.Sin(z * 4.3f - x * 2.2f);
    }
}
