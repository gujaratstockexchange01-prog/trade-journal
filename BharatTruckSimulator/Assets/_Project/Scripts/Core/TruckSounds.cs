using System;

namespace BharatTruck.Core
{
    public enum Shot { Shift, Grind, Blow, Hiss, Press, Thump, Rattle, Creak, Crash, Dump, Stall, Start, Thunder, Beep }
    public enum HornKind { TwoTone, Pressure, Musical }

    /// <summary>What the ears need to know about the truck in one moment.</summary>
    public struct SoundInput
    {
        /// <summary>Load is the share of full engine torque, 0 to 1. Torque is the engine's peak.</summary>
        public float Rpm, Idle, Max, Torque, Load, Boost;
        public bool Running, Reverse, Cab, Tipping;
        /// <summary>0 is neutral.</summary>
        public int Gear;
        public float Ratio, Speed, Slip, Brake, Wet, Rain, Night;
        /// <summary>Ground under the driven wheels; null in the air.</summary>
        public SurfaceType? Ground;
        public bool Puddle;
        /// <summary>Spring lengths in metres, and cargo as a share of the payload.</summary>
        public float[] Springs;
        public float Full;
    }

    /// <summary>Loudness 0 to 1, or a frequency in Hz, for every lasting sound.</summary>
    public struct SoundMix
    {
        public float Rate, Clatter, Roar, Cut, Turbo, TurboHz, Gear, GearHz, Low, LowHz, High, HighHz, Rough, Spray, Skid, Squeal, Wind, Rain, Drum, Crickets, Hydraulic, Speed;

        /// <summary>The engine loops are made for this speed and played faster or slower.</summary>
        public const float LoopRpm = 1000f;
        public const int Cylinders = 6;

        private struct Tyre { public float LowHz, Low, HighHz, High, Rough; }

        private static Tyre TyreOn(SurfaceType ground) => ground switch
        {
            SurfaceType.Asphalt => Make(95f, 0.22f, 900f, 0.13f, 0f),
            SurfaceType.Broken => Make(80f, 0.42f, 700f, 0.16f, 0.45f),
            SurfaceType.Gravel => Make(90f, 0.34f, 2300f, 0.42f, 0.55f),
            SurfaceType.Rock => Make(62f, 0.55f, 1300f, 0.26f, 1f),
            SurfaceType.Sand => Make(60f, 0.22f, 1700f, 0.3f, 0.08f),
            SurfaceType.Mud => Make(55f, 0.32f, 330f, 0.36f, 0.15f),
            SurfaceType.Grass => Make(66f, 0.34f, 560f, 0.17f, 0.2f),
            _ => Make(70f, 0.4f, 420f, 0.13f, 0.25f)
        };

        private static Tyre Make(float lowHz, float low, float highHz, float high, float rough) => new Tyre { LowHz = lowHz, Low = low, HighHz = highHz, High = high, Rough = rough };

        /// <summary>Power strokes per second: the pitch of the engine.</summary>
        public static float FiringHz(float rpm) => rpm / 60f * Cylinders / 2f;

        public static SoundMix Of(in SoundInput s)
        {
            float on = s.Running ? 1f : 0f, rev = MathUtil.Clamp((s.Rpm - s.Idle) / (s.Max - s.Idle), 0f, 1.1f), v = Math.Abs(s.Speed);
            float big = MathUtil.Clamp01((s.Torque - 380f) / 1750f), go = MathUtil.Clamp01(v / 16f), muffle = s.Cab ? 0.55f : 1f, pull = on * MathUtil.Clamp01(s.Load);
            var mix = new SoundMix
            {
                Rate = s.Rpm / LoopRpm * MathUtil.Lerp(1.16f, 0.94f, big),
                Clatter = on * MathUtil.Lerp(0.42f, 0.26f, pull) * MathUtil.Lerp(1f, 0.8f, rev),
                Roar = on * (0.1f + 0.75f * pull) * MathUtil.Lerp(0.55f, 1f, rev),
                Cut = (260f + 900f * rev + 1500f * pull) * (s.Cab ? 0.6f : 1f) * MathUtil.Lerp(1.15f, 0.85f, big),
                Turbo = on * s.Boost * s.Boost * 0.05f * muffle, TurboHz = 1500f + 3600f * s.Boost,
                Gear = s.Gear != 0 ? go * (s.Reverse ? 0.1f : 0.03f) * (0.4f + 0.6f * pull) : 0f,
                GearHz = MathUtil.Clamp(v * (s.Reverse ? 105f : 62f) / (float)Math.Sqrt(Math.Max(0.8f, s.Ratio)) * 1.6f, 40f, 1900f),
                LowHz = 80f, HighHz = 800f, Speed = v,
                Squeal = s.Brake > 0.15f && v > 0.4f && v < 6f
                    ? 0.035f * MathUtil.SmoothStep(0.15f, 0.6f, s.Brake) * MathUtil.SmoothStep(0.4f, 1.4f, v) * (1f - MathUtil.SmoothStep(3.5f, 6f, v)) * (1f - 0.6f * s.Wet) : 0f,
                Wind = MathUtil.SmoothStep(8f, 26f, v) * 0.14f * muffle, Rain = s.Rain * (s.Cab ? 0.2f : 0.15f), Drum = s.Cab ? s.Rain * 0.16f : 0f,
                Crickets = s.Night * (1f - s.Rain) * (1f - MathUtil.SmoothStep(2f, 10f, v)) * 0.02f, Hydraulic = s.Tipping ? 0.07f : 0f
            };
            if (s.Ground == null) return mix;

            SurfaceType ground = s.Ground.Value;
            Tyre t = TyreOn(ground);
            mix.Low = t.Low * (float)Math.Pow(go, 0.8) * (s.Cab ? 0.9f : 1f);
            mix.LowHz = t.LowHz * (1f + go * 0.5f);
            mix.High = t.High * go * muffle * (1f - 0.35f * s.Wet);
            mix.HighHz = t.HighHz * (0.75f + 0.5f * go);
            mix.Rough = t.Rough;
            bool paved = ground == SurfaceType.Asphalt || ground == SurfaceType.Broken;
            mix.Spray = Math.Max(s.Puddle ? 0.5f : 0f, s.Wet * 0.34f * (paved ? 1f : 0.4f)) * go * muffle;
            if (ground != SurfaceType.Mud && ground != SurfaceType.Sand)
                mix.Skid = MathUtil.SmoothStep(0.28f, 0.8f, s.Slip) * (ground == SurfaceType.Asphalt ? 0.24f * (1f - 0.7f * s.Wet) : 0.06f) * MathUtil.SmoothStep(0.8f, 3f, v + s.Slip);
            return mix;
        }
    }

    /// <summary>Follows the truck from moment to moment and finds the single sounds: gears, air brakes, springs, stalling, thunder.</summary>
    public sealed class SoundWatcher
    {
        private readonly Func<double> random;
        private bool started, running;
        private int gear;
        private float brake, held, load, thumpWait, creak, beepWait, thunderWait;
        private float[] springs = Array.Empty<float>();

        public SoundWatcher(Func<double> random = null) => this.random = random ?? new Random().NextDouble;

        /// <summary>Turbo pressure, 0 to 1. It follows the load with a delay.</summary>
        public float Boost { get; private set; }

        /// <summary>Forgets the last moment, after a pause or a jump, so that nothing sounds because of it.</summary>
        public void Forget() => started = false;

        /// <summary>play is called with every sound that starts now and its strength, 0 to 1.</summary>
        public void Step(in SoundInput s, float dt, Action<Shot, float> play)
        {
            float wanted = s.Running ? MathUtil.Clamp01(s.Load) * MathUtil.SmoothStep(0.12f, 0.6f, (s.Rpm - s.Idle) / (s.Max - s.Idle)) : 0f, before = Boost;
            Boost += (wanted - Boost) * (1f - (float)Math.Exp(-dt * (wanted > Boost ? 1.3f : 2.6f)));
            if (!started || springs.Length != s.Springs.Length)
            {
                started = true;
                held = creak = thumpWait = 0f;
                beepWait = 0.3f;
                thunderWait = 12f;
                springs = (float[])s.Springs.Clone();
                Remember(s);
                return;
            }

            if (s.Gear != gear) play(Shot.Shift, 0.5f + 0.5f * MathUtil.Clamp01(s.Load));
            if (load - s.Load > 0.45f && before > 0.45f) play(Shot.Blow, before);
            if (brake > 0.12f && s.Brake <= 0.05f) play(Shot.Hiss, 0.35f + held * 0.65f);
            else if (s.Brake > 0.3f && brake <= 0.12f) play(Shot.Press, s.Brake);
            held = s.Brake > 0.12f ? Math.Max(held, s.Brake) : 0f;
            if (running != s.Running) play(s.Running ? Shot.Start : Shot.Stall, 1f);

            // Springs: a fast change of length is a thump, slow twisting creaks, an empty body rattles.
            float worst = 0f, twist = 0f;
            for (int i = 0; i < springs.Length; i++)
            {
                float pace = (s.Springs[i] - springs[i]) / Math.Max(dt, 0.004f);
                worst = Math.Max(worst, pace);
                twist += Math.Abs(pace);
                springs[i] = s.Springs[i];
            }
            thumpWait -= dt;
            if (worst > 0.75f && thumpWait <= 0f)
            {
                play(Shot.Thump, MathUtil.Clamp01((worst - 0.75f) / 1.8f + 0.15f));
                if (s.Full < 0.15f) play(Shot.Rattle, MathUtil.Clamp01(worst / 3f));
                thumpWait = 0.16f;
            }
            creak += Math.Min(1f, twist / springs.Length) * dt * (0.5f + s.Full);
            if (creak > 0.11f)
            {
                creak = 0f;
                play(Shot.Creak, 0.25f + 0.5f * MathUtil.Clamp01(s.Full));
            }

            if (!s.Reverse || !s.Running) beepWait = 0.3f;
            else if ((beepWait -= dt) <= 0f)
            {
                beepWait = 1f;
                play(Shot.Beep, 1f);
            }
            if (s.Rain > 0.7f && (thunderWait -= dt) <= 0f)
            {
                thunderWait = 25f + (float)random() * 40f;
                play(Shot.Thunder, 0.4f + (float)random() * 0.6f);
            }
            Remember(s);
        }

        private void Remember(in SoundInput s)
        {
            gear = s.Gear;
            brake = s.Brake;
            load = s.Load;
            running = s.Running;
        }
    }
}
