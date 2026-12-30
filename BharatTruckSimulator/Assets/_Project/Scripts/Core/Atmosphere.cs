using System;

namespace BharatTruck.Core
{
    public enum WeatherKind { Clear, Cloudy, Rain, Fog }
    /// <summary>What the player chose: a clock that runs, or a fixed time of day.</summary>
    public enum TimeChoice { Running, Morning, Noon, Evening, Night }
    /// <summary>What the player chose: weather that changes by itself, or one kind.</summary>
    public enum WeatherChoice { Changing, Clear, Cloudy, Rain, Fog }

    /// <summary>
    /// Time of day and weather, as numbers only. Weather is for the eyes and ears: the grip of the ground does not change.
    /// </summary>
    public sealed class Atmosphere
    {
        /// <summary>Seconds of play for one hour on the clock.</summary>
        public const float HourSeconds = 60f;
        private const float ChangeSeconds = 18f, SoakSeconds = 25f, DrySeconds = 120f;

        private static readonly float[] Cloud = { 0.12f, 0.78f, 1f, 0.55f }, Rain = { 0f, 0f, 1f, 0f }, Fog = { 0f, 0.12f, 0.42f, 1f };
        private static readonly float[] Fixed = { 0f, 7f, 12.5f, 17.6f, 22f };
        /// <summary>What may follow what when the weather runs by itself. Fog stays last: it is left out by day.</summary>
        private static readonly WeatherKind[][] Next =
        {
            new[] { WeatherKind.Clear, WeatherKind.Cloudy, WeatherKind.Cloudy, WeatherKind.Fog },
            new[] { WeatherKind.Clear, WeatherKind.Rain, WeatherKind.Rain, WeatherKind.Clear },
            new[] { WeatherKind.Cloudy, WeatherKind.Cloudy, WeatherKind.Clear },
            new[] { WeatherKind.Clear, WeatherKind.Cloudy }
        };

        private readonly Func<double> random;
        private float left = 240f;

        public Atmosphere(Func<double> random = null) => this.random = random ?? new Random().NextDouble;

        public float Hour { get; set; } = 9f;
        public WeatherKind Kind { get; private set; }
        public float Clouds { get; private set; } = Cloud[0];
        public float Raining { get; private set; }
        public float Foggy { get; private set; }
        /// <summary>How wet the ground looks, 0 to 1. It dries slowly.</summary>
        public float Wet { get; private set; }

        /// <summary>Height of the sun, -1 to 1. It rises at 6 and sets at 18.</summary>
        public float Sun => (float)Math.Sin((Hour - 6f) / 12f * Math.PI);
        public float Night => 1f - MathUtil.SmoothStep(-0.12f, 0.12f, Sun);

        public string Clock
        {
            get
            {
                int h = (int)Hour, m = (int)((Hour - h) * 60f);
                return (h % 12 == 0 ? 12 : h % 12) + ":" + m.ToString("00") + (h < 12 ? " AM" : " PM");
            }
        }

        public void Step(float dt, TimeChoice time, WeatherChoice weather)
        {
            Hour = time == TimeChoice.Running ? (Hour + dt / HourSeconds) % 24f : Fixed[(int)time];
            if (weather != WeatherChoice.Changing) Kind = (WeatherKind)((int)weather - 1);
            else if ((left -= dt) <= 0f)
            {
                WeatherKind[] next = Next[(int)Kind];
                bool fog = Hour < 9f || Hour > 20f;
                int count = next.Length - (!fog && next[next.Length - 1] == WeatherKind.Fog ? 1 : 0);
                Kind = next[Math.Min(count - 1, (int)(random() * count))];
                left = 150f + (float)random() * 210f;
            }
            float step = dt / ChangeSeconds;
            Clouds = MathUtil.MoveTowards(Clouds, Cloud[(int)Kind], step);
            Raining = MathUtil.MoveTowards(Raining, Rain[(int)Kind], step);
            Foggy = MathUtil.MoveTowards(Foggy, Fog[(int)Kind], step);
            Wet = MathUtil.Clamp01(Wet + (Raining > 0.05f ? Raining * dt / SoakSeconds : -dt / DrySeconds));
        }

        /// <summary>Without waiting, after a choice in the settings or a jump.</summary>
        public void Snap(TimeChoice time, WeatherChoice weather)
        {
            Step(0f, time, weather);
            Clouds = Cloud[(int)Kind];
            Raining = Wet = Rain[(int)Kind];
            Foggy = Fog[(int)Kind];
        }
    }

    /// <summary>Light, sky colours and distances for one moment. Colours are linear.</summary>
    public struct AirLook
    {
        /// <summary>Towards the sun, or towards the moon by night. X is east, Z is north.</summary>
        public Vec3 Direction;
        public bool Day;
        public Vec3 SunColour, SkyLight, GroundLight, Top, Edge;
        public float SunPower, Ambient, FogStart, FogEnd, Clouds, Light, Stars, Night, Rain, Wet, Lamps;

        // Night, low sun, full day.
        private static readonly Vec3[] Tops = Colours(0x0b1428, 0x3f5f8c, 0x2b77b4), Edges = Colours(0x1c2840, 0xe8b088, 0xc6dce2),
            Suns = Colours(0xb4c6f4, 0xffa868, 0xfff0d6), Skies = Colours(0x7088b8, 0xc8bcc8, 0xcfe8f5), Grounds = Colours(0x3a3c40, 0x80664a, 0x8a7a52);
        private static readonly float[] SunPowers = { 0.95f, 2.1f, 3.3f }, SkyPowers = { 0.8f, 1.35f, 1.5f };

        public static AirLook Of(Atmosphere air)
        {
            float e = air.Sun, phase = e < 0f ? MathUtil.SmoothStep(-0.16f, 0f, e) : 1f + MathUtil.SmoothStep(0.05f, 0.42f, e);
            float light = MathUtil.Lerp(0.035f, 1f, MathUtil.SmoothStep(-0.14f, 0.3f, e)), cover = MathUtil.SmoothStep(0.3f, 1f, air.Clouds);
            var grey = new Vec3(0.4f, 0.46f, 0.5f) * light;
            Vec3 edge = Mix(Mix(At(Edges, phase), grey, cover * 0.8f), grey * 1.25f, air.Foggy * 0.7f);
            Vec3 top = Mix(Mix(At(Tops, phase), grey * 0.8f, cover * 0.92f), edge, air.Foggy * air.Foggy * 0.9f);

            // By day the light comes from the sun, by night from the moon on the other side. It is weakest while they change over.
            bool day = e > -0.04f;
            double turn = (air.Hour - 6f) / 12f * Math.PI + (day ? 0d : Math.PI);
            float change = MathUtil.SmoothStep(0f, 0.24f, Math.Abs(e + 0.04f));
            return new AirLook
            {
                Direction = new Vec3((float)Math.Cos(turn), Math.Max(0.16f, Math.Abs(e)) * 1.25f, -0.42f).Normalized, Day = day,
                SunColour = At(Suns, phase), SunPower = At(SunPowers, phase) * change * (1f - 0.86f * cover),
                SkyLight = Mix(At(Skies, phase), new Vec3(0.62f, 0.68f, 0.74f), cover * 0.6f), GroundLight = At(Grounds, phase),
                Ambient = At(SkyPowers, phase) * (1f + 0.12f * cover * (1f - air.Night) - 0.2f * air.Raining),
                Top = top, Edge = edge, FogStart = MathUtil.Lerp(130f, 5f, MathUtil.SmoothStep(0f, 1f, air.Foggy)),
                FogEnd = 620f * (float)Math.Pow(150.0 / 620.0, air.Foggy), Clouds = air.Clouds * (1f - 0.9f * air.Foggy * air.Foggy), Light = light,
                Stars = air.Night * (1f - MathUtil.SmoothStep(0.2f, 0.8f, air.Clouds)) * (1f - air.Foggy), Night = air.Night, Rain = air.Raining, Wet = air.Wet,
                Lamps = MathUtil.SmoothStep(0.35f, 0.8f, Math.Max(air.Night, air.Foggy * 0.6f))
            };
        }

        public static Vec3 Mix(Vec3 a, Vec3 b, float t) => a + (b - a) * t;
        private static Vec3 At(Vec3[] k, float phase) => phase < 1f ? Mix(k[0], k[1], phase) : Mix(k[1], k[2], phase - 1f);
        private static float At(float[] k, float phase) => phase < 1f ? MathUtil.Lerp(k[0], k[1], phase) : MathUtil.Lerp(k[1], k[2], phase - 1f);
        private static Vec3[] Colours(params int[] hex) => Array.ConvertAll(hex, h => new Vec3(Linear(h >> 16), Linear(h >> 8 & 255), Linear(h & 255)));

        private static float Linear(int value)
        {
            double v = value / 255.0;
            return (float)(v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4));
        }
    }

    /// <summary>Where the rain drops are. A box of drops that repeats in space, so it is always around the camera and never moves with it.</summary>
    public static class RainField
    {
        public const float Width = 26f, Height = 15f;
        private static readonly Vec3 Fall = new Vec3(-1.6f, -17f, 0.8f);

        /// <summary>Upper end of a drop relative to the eye. seed: three random numbers 0 to 1.</summary>
        public static Vec3 Drop(Vec3 seed, float clock, Vec3 eye)
        {
            float pace = clock * (0.85f + 0.3f * seed.X);
            return new Vec3(Wrap(seed.X * Width + Fall.X * pace - eye.X, Width), Wrap(seed.Y * Height + Fall.Y * pace - eye.Y, Height),
                Wrap(seed.Z * Width + Fall.Z * pace - eye.Z, Width));
        }

        /// <summary>From the upper to the lower end, as seen from something moving at this speed.</summary>
        public static Vec3 Streak(Vec3 velocity) => (Fall - velocity) * 0.028f;

        /// <summary>How visible a drop is: not right at the eye (open: metres kept free, more inside the cab) and not far away.</summary>
        public static float Strength(Vec3 drop, float open)
        {
            float away = (float)Math.Sqrt(drop.X * drop.X + drop.Z * drop.Z);
            return MathUtil.SmoothStep(open, open + 1.6f, away) * (1f - MathUtil.SmoothStep(9f, 13f, away));
        }

        private static float Wrap(float v, float size) => v - size * (float)Math.Floor(v / size) - size * 0.5f;
    }
}
