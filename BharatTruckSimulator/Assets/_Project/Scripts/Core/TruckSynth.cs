using System;

namespace BharatTruck.Core
{
    /// <summary>
    /// Makes all sound of the game by calculation, sample by sample; there are no recordings. The game thread calls Set, Play and Honk,
    /// the audio thread calls Render. Render allocates nothing and holds the lock only while it copies the wishes.
    /// </summary>
    public sealed class TruckSynth
    {
        public const int MaxShots = 14;
        private const int Cycles = 8, Block = 32;
        private const double Tau = Math.PI * 2;

        private enum Pass { Low, High, Band }

        /// <summary>Second-order filter. q is in decibels for low and high pass, as in Web Audio, and a plain figure for band pass.</summary>
        private struct Filter
        {
            private float b0, b1, b2, a1, a2, x1, x2, y1, y2;

            public void Tune(Pass pass, float hz, float q, float rate)
            {
                double w = Tau * MathUtil.Clamp(hz, 10f, rate * 0.45f) / rate, cos = Math.Cos(w), alpha = Math.Sin(w) / (2 * (pass == Pass.Band ? q : Math.Pow(10, q / 20))), a0 = 1 + alpha;
                double middle = pass == Pass.Low ? 1 - cos : pass == Pass.High ? -1 - cos : 0, side = pass == Pass.Band ? alpha : Math.Abs(middle) / 2;
                b0 = (float)(side / a0);
                b1 = (float)(middle / a0);
                b2 = pass == Pass.Band ? -b0 : b0;
                a1 = (float)(-2 * cos / a0);
                a2 = (float)((1 - alpha) / a0);
            }

            public float Run(float x)
            {
                float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
                x2 = x1; x1 = x; y2 = y1; y1 = y;
                return y;
            }

            /// <summary>Very small numbers are slow on some chips.</summary>
            public void Rest()
            {
                if (Math.Abs(y1) + Math.Abs(y2) < 1e-15f) y1 = y2 = 0f;
            }
        }

        /// <summary>One single sound: a burst of filtered noise, or a falling tone.</summary>
        private struct Voice
        {
            public bool On, Noise, Square, Steady;
            public Pass Pass;
            public float Wait, Time, Length, From, To, Q, Volume, Phase;
            public int At;
            public Filter Filter;
        }

        private readonly float rate, attack, release;
        private readonly float[] idle, pull, white, brown;
        private readonly Voice[] voices = new Voice[MaxShots];
        private readonly (Shot shot, float strength)[] asked = new (Shot, float)[16];
        private readonly object gate = new object();
        private int askedCount;

        // Wishes of the game thread.
        private SoundMix wish;
        private float wishVolume = 1f;
        private bool wishAwake, wishHorn, hornPressed;
        private HornKind wishKind;

        // State of the audio thread. gains and pitches follow the wishes smoothly.
        private const int Clatter = 0, Roar = 1, Low = 2, High = 3, Spray = 4, Skid = 5, Wind = 6, Rain = 7, Drum = 8, Turbo = 9, Gear = 10, Squeal = 11, Hydraulic = 12, Crickets = 13, Lasting = 14;
        private readonly float[] gains = new float[Lasting], goals = new float[Lasting];
        private readonly Filter[] filters = new Filter[Lasting];
        private float engineAt, engineRate = 1f, cut = 600f, lowHz = 90f, highHz = 900f, turboHz = 1500f, gearHz = 40f;
        private float world, volume = 1f, rough, squeeze;
        private double turboAt, gearAt, squealAt, waverAt, pumpAt, chirpAt, chirpGateAt;
        private int noiseAt, seed = 77;
        private float windAt, drumAt;
        private bool horn;
        private HornKind hornKind;
        private float hornTime, hornLevel, hornEnd;
        private readonly double[] hornAt = new double[3];
        private Filter hornFilter;

        private static readonly float[][] HornNotes = { new[] { 311f, 392f }, new[] { 208f, 262f, 312f }, new[] { 392f, 494f, 587f, 784f, 587f, 784f } };
        private static readonly float[] TuneLengths = { 0.13f, 0.13f, 0.13f, 0.26f, 0.13f, 0.36f };
        private const float TuneLength = 1.14f;

        public TruckSynth(int sampleRate)
        {
            rate = sampleRate;
            attack = Share(1f / rate, 0.004f);
            release = Share(1f / rate, 0.18f);
            (idle, pull) = EngineLoops(sampleRate);
            white = new float[sampleRate * 2];
            brown = new float[white.Length];
            float b = 0f;
            for (int i = 0; i < white.Length; i++)
            {
                white[i] = Noise();
                b = b * 0.985f + white[i] * 0.15f;
                brown[i] = b;
            }
            for (int i = 0; i < 2000; i++) brown[brown.Length - 2000 + i] = MathUtil.Lerp(brown[brown.Length - 2000 + i], brown[0], i / 2000f); // no click where it repeats

            filters[Spray].Tune(Pass.High, 2100f, 0.4f, rate);
            filters[Skid].Tune(Pass.Band, 1150f, 9f, rate);
            filters[Wind].Tune(Pass.Band, 420f, 0.5f, rate);
            filters[Rain].Tune(Pass.High, 1500f, 0.3f, rate);
            filters[Drum].Tune(Pass.Band, 520f, 0.9f, rate);
            hornFilter.Tune(Pass.Low, 2600f, 1f, rate);
        }

        // ---------- game thread ----------

        /// <summary>The lasting sounds from now on. awake: false in menus, when only single sounds are heard.</summary>
        public void Set(in SoundMix mix, float loudness, bool awake)
        {
            lock (gate)
            {
                wish = mix;
                wishVolume = loudness;
                wishAwake = awake;
            }
        }

        public void Play(Shot shot, float strength)
        {
            lock (gate)
                if (askedCount < asked.Length) asked[askedCount++] = (shot, MathUtil.Clamp01(strength));
        }

        /// <summary>The horn sounds as long as it is held, at least a quarter of a second.</summary>
        public void Honk(bool on, HornKind kind)
        {
            lock (gate)
            {
                if (on && !wishHorn) hornPressed = true;
                wishHorn = on;
                wishKind = kind;
            }
        }

        // ---------- audio thread ----------

        /// <summary>Fills an interleaved buffer; all channels get the same sound.</summary>
        public void Render(float[] data, int channels)
        {
            SoundMix mix;
            bool awake, held, pressed;
            float loud;
            lock (gate)
            {
                mix = wish;
                awake = wishAwake;
                loud = wishVolume;
                held = wishHorn;
                pressed = hornPressed;
                hornPressed = false;
                for (int i = 0; i < askedCount; i++) Begin(asked[i].shot, asked[i].strength);
                askedCount = 0;
                if (pressed && !horn)
                {
                    horn = true;
                    hornKind = wishKind;
                    hornTime = hornLevel = 0f;
                }
            }
            if (horn && !held && !pressed) hornEnd = hornKind == HornKind.Musical ? 1.2f : 0.25f;
            else hornEnd = float.MaxValue;
            SetGoals(mix);

            int frames = data.Length / channels;
            for (int start = 0; start < frames; start += Block)
            {
                int count = Math.Min(Block, frames - start);
                Prepare(mix, count / rate);
                for (int i = 0; i < count; i++)
                {
                    float value = Finish(NextWorld() * world + NextVoices() + NextHorn());
                    for (int c = 0; c < channels; c++) data[(start + i) * channels + c] = value;
                }
                world += ((awake ? 1f : 0f) - world) * Share(count / rate, 0.09f);
                volume += (loud - volume) * Share(count / rate, 0.05f);
            }
        }

        private void SetGoals(in SoundMix m)
        {
            goals[Clatter] = m.Clatter; goals[Roar] = m.Roar; goals[Spray] = m.Spray; goals[Skid] = m.Skid; goals[Wind] = m.Wind; goals[Rain] = m.Rain; goals[Drum] = m.Drum;
            goals[Turbo] = m.Turbo; goals[Gear] = m.Gear; goals[Squeal] = m.Squeal; goals[Hydraulic] = m.Hydraulic; goals[Crickets] = m.Crickets;
        }

        private static float Share(float seconds, float slowness) => 1f - (float)Math.Exp(-seconds / slowness);

        private void Prepare(in SoundMix m, float seconds)
        {
            // Uneven ground comes and goes.
            rough += seconds * (4f + m.Speed * 1.7f);
            float shake = 1f + m.Rough * 0.7f * (float)(Math.Sin(rough) * Math.Sin(rough * 0.37f + 1f));
            goals[Low] = m.Low * shake;
            goals[High] = m.High * (0.8f + 0.2f * shake);
            float share = Share(seconds, 0.06f), quick = Share(seconds, 0.035f);
            for (int i = 0; i < Lasting; i++)
            {
                gains[i] += (goals[i] - gains[i]) * share;
                if (gains[i] < 1e-5f && goals[i] <= 0f) gains[i] = 0f;
                filters[i].Rest();
            }
            engineRate += (m.Rate - engineRate) * quick;
            cut += (m.Cut - cut) * share;
            lowHz += (m.LowHz - lowHz) * share;
            highHz += (m.HighHz - highHz) * share;
            turboHz += (m.TurboHz - turboHz) * share;
            gearHz += (m.GearHz - gearHz) * share;
            filters[Clatter].Tune(Pass.Low, cut, 0.6f, rate);
            filters[Low].Tune(Pass.Low, lowHz, 0.9f, rate);
            filters[High].Tune(Pass.Band, highHz, 0.8f, rate);

            for (int i = 0; i < voices.Length; i++)
            {
                if (!voices[i].On || !voices[i].Noise) continue;
                float share01 = MathUtil.Clamp01(voices[i].Time / voices[i].Length);
                voices[i].Filter.Tune(voices[i].Pass, voices[i].From * (float)Math.Pow(voices[i].To / voices[i].From, share01), voices[i].Q, rate);
            }
        }

        private float NextWorld()
        {
            if (world < 1e-4f && gains[Clatter] <= 0f) return 0f;
            // Engine: both loops run together, so they stay in step.
            engineAt += engineRate;
            while (engineAt >= idle.Length) engineAt -= idle.Length;
            int a = (int)engineAt, b = a + 1 == idle.Length ? 0 : a + 1;
            float t = engineAt - a;
            float sum = filters[Clatter].Run((idle[a] + (idle[b] - idle[a]) * t) * gains[Clatter] + (pull[a] + (pull[b] - pull[a]) * t) * gains[Roar]);

            if (++noiseAt == white.Length) noiseAt = 0;
            sum += filters[Low].Run(brown[noiseAt]) * gains[Low];
            if (gains[High] > 0f) sum += filters[High].Run(From(0.3f)) * gains[High];
            if (gains[Spray] > 0f) sum += filters[Spray].Run(From(0.7f)) * gains[Spray];
            if (gains[Skid] > 0f) sum += filters[Skid].Run(From(0.1f)) * gains[Skid];
            if (gains[Rain] > 0f) sum += filters[Rain].Run(From(1.5f)) * gains[Rain];
            if (gains[Wind] > 0f) sum += filters[Wind].Run(Slow(ref windAt, 0.6f)) * gains[Wind];
            if (gains[Drum] > 0f) sum += filters[Drum].Run(Slow(ref drumAt, 0.35f)) * gains[Drum];

            if (gains[Turbo] > 0f) sum += (float)Math.Sin(Tau * Turn(ref turboAt, turboHz)) * gains[Turbo];
            if (gains[Gear] > 0f) sum += Triangle(Turn(ref gearAt, gearHz)) * gains[Gear];
            if (gains[Squeal] > 0f) sum += (float)Math.Sin(Tau * Turn(ref squealAt, 2050f + 60f * (float)Math.Sin(Tau * Turn(ref waverAt, 7f)))) * gains[Squeal];
            if (gains[Hydraulic] > 0f) sum += Triangle(Turn(ref pumpAt, 176f)) * gains[Hydraulic];
            if (gains[Crickets] > 0f) sum += (float)Math.Sin(Tau * Turn(ref chirpAt, 4300f)) * (Turn(ref chirpGateAt, 2.3f) < 0.5 ? 1f : -1f) * gains[Crickets];
            return sum;
        }

        /// <summary>The same noise, read from another place, so that two hisses are not alike.</summary>
        private float From(float secondsAhead) => white[(noiseAt + (int)(secondsAhead * rate)) % white.Length];

        private float Slow(ref float at, float speed)
        {
            at += speed;
            if (at >= white.Length) at -= white.Length;
            int i = (int)at;
            return white[i] + (white[i + 1 == white.Length ? 0 : i + 1] - white[i]) * (at - i);
        }

        private double Turn(ref double phase, float hz)
        {
            phase += hz / rate;
            if (phase >= 1d) phase -= 1d;
            return phase;
        }

        private static float Triangle(double phase) => (float)(4d * Math.Abs(phase - 0.5d) - 1d);

        private float NextVoices()
        {
            float sum = 0f, step = 1f / rate;
            for (int i = 0; i < voices.Length; i++)
            {
                ref Voice v = ref voices[i];
                if (!v.On) continue;
                if (v.Wait > 0f) { v.Wait -= step; continue; }
                v.Time += step;
                if (v.Time >= v.Length) { v.On = false; continue; }
                if (v.Noise)
                {
                    float rise = Math.Min(0.02f, v.Length * 0.2f);
                    float level = v.Time < rise ? v.Volume * v.Time / rise : v.Volume * Falling(v.Volume, (v.Time - rise) / (v.Length - rise));
                    if (++v.At >= white.Length) v.At = 0;
                    sum += v.Filter.Run(white[v.At]) * level;
                }
                else
                {
                    float share = v.Time / v.Length;
                    v.Phase += v.From * (v.Steady ? 1f : (float)Math.Pow(v.To / v.From, share)) * step;
                    v.Phase -= (int)v.Phase;
                    float wave = v.Square ? v.Phase < 0.5f ? 1f : -1f : (float)Math.Sin(Tau * v.Phase);
                    sum += wave * v.Volume * (v.Steady ? Math.Min(1f, (v.Length - v.Time) * 40f) : Falling(v.Volume, share));
                }
            }
            return sum;
        }

        /// <summary>Falls evenly in decibels to silence.</summary>
        private static float Falling(float volume, float share) => (float)Math.Pow(0.0004f / Math.Max(volume, 0.0005f), share);

        private float NextHorn()
        {
            if (!horn) return 0f;
            float step = 1f / rate;
            hornTime += step;
            hornLevel = hornTime > hornEnd ? hornLevel * (1f - step / 0.025f) : Math.Min(1f, hornLevel + step / 0.03f);
            if (hornTime > hornEnd && hornLevel < 0.002f)
            {
                horn = false;
                return 0f;
            }
            float[] notes = HornNotes[(int)hornKind];
            float sum = 0f;
            if (hornKind == HornKind.Musical)
            {
                float at = hornTime % TuneLength;
                int note = 0;
                while (note < TuneLengths.Length - 1 && at >= TuneLengths[note]) at -= TuneLengths[note++];
                sum = Turn(ref hornAt[0], notes[note]) < 0.5 ? 1f : -1f;
                return hornFilter.Run(sum) * hornLevel * 0.05f;
            }
            // Compressed air reaches its note from below.
            float bend = hornKind == HornKind.Pressure ? 0.9f + 0.1f * Math.Min(1f, hornTime / 0.09f) : 1f;
            for (int i = 0; i < notes.Length; i++)
            {
                double phase = Turn(ref hornAt[i], notes[i] * bend);
                sum += hornKind == HornKind.Pressure ? (float)(phase * 2d - 1d) : phase < 0.5 ? 1f : -1f;
            }
            return hornFilter.Run(sum) * hornLevel * (hornKind == HornKind.Pressure ? 0.085f : 0.06f);
        }

        /// <summary>Evens out loud and quiet, then rounds off the peaks, so nothing ever clips.</summary>
        private float Finish(float x)
        {
            float level = Math.Abs(x);
            squeeze += (level - squeeze) * (level > squeeze ? attack : release);
            const float threshold = 0.4f, makeUp = 1.6f; // -8 dB, 3 to 1
            float gain = squeeze > threshold ? (float)Math.Pow(squeeze / threshold, -0.67) : 1f;
            return 0.92f * (float)Math.Tanh(x * gain * volume * makeUp * 0.34f * 2.2f);
        }

        // ---------- single sounds ----------

        private void Begin(Shot shot, float k)
        {
            switch (shot)
            {
                case Shot.Shift:
                    Knock(150f, 70f, 0.16f * k, 0.09f);
                    Burst(Pass.Band, 1900f, 3f, 0.07f * k, 0.05f);
                    Knock(95f, 60f, 0.14f * k, 0.1f, 0.13f);
                    Burst(Pass.Band, 1300f, 3f, 0.06f * k, 0.06f, 0.13f);
                    break;
                case Shot.Grind: Burst(Pass.Band, 1500f, 6f, 0.14f * k, 0.35f, 0f, 1100f); break;
                case Shot.Blow: Burst(Pass.High, 2600f, 0.5f, 0.07f * k, 0.4f, 0f, 1200f); break;
                case Shot.Hiss: Burst(Pass.High, 3000f, 0.4f, 0.13f * k, 0.3f + 0.45f * k, 0.03f, 1700f); break;
                case Shot.Press: Burst(Pass.Band, 1700f, 1f, 0.05f * k, 0.14f); break;
                case Shot.Thump:
                    Knock(92f, 38f, 0.34f * k, 0.19f);
                    Burst(Pass.Low, 480f, 0.8f, 0.2f * k, 0.12f);
                    break;
                case Shot.Rattle:
                    for (int i = 0; i < 3; i++) Knock(620f + i * 270f, 560f + i * 240f, 0.028f * k, 0.07f, i * 0.035f, true);
                    break;
                case Shot.Creak: Knock(330f + (Noise() + 1f) * 65f, 250f + (Noise() + 1f) * 80f, 0.022f * k, 0.2f, 0f, true); break;
                case Shot.Crash:
                    Knock(80f, 34f, 0.42f * k, 0.3f);
                    Burst(Pass.Band, 900f, 0.7f, 0.34f * k, 0.3f, 0f, 380f);
                    Burst(Pass.High, 3200f, 0.6f, 0.08f * k, 0.35f, 0.05f);
                    break;
                case Shot.Dump:
                    Burst(Pass.Low, 700f, 0.7f, 0.26f * k, 0.5f, 0f, 260f);
                    Knock(64f, 40f, 0.2f * k, 0.2f);
                    break;
                case Shot.Stall:
                    Knock(60f, 28f, 0.3f, 0.3f);
                    Burst(Pass.Low, 300f, 0.8f, 0.16f, 0.25f);
                    break;
                case Shot.Start:
                    for (int i = 0; i < 4; i++) Burst(Pass.Band, 420f, 2f, 0.11f, 0.09f, i * 0.11f);
                    break;
                case Shot.Thunder:
                    Burst(Pass.Low, 190f, 0.5f, 0.32f * k, 2.6f, 0f, 60f);
                    Burst(Pass.Low, 120f, 0.5f, 0.24f * k, 2.2f, 0.7f, 50f);
                    break;
                case Shot.Beep:
                    Add(new Voice { Square = true, Steady = true, From = 1180f, To = 1180f, Volume = 0.02f, Length = 0.4f });
                    break;
            }
        }

        private void Knock(float from, float to, float volume, float length, float wait = 0f, bool square = false) =>
            Add(new Voice { From = from, To = to, Volume = volume, Length = length, Wait = wait, Square = square });

        private void Burst(Pass pass, float from, float q, float volume, float length, float wait = 0f, float to = 0f)
        {
            var voice = new Voice { Noise = true, Pass = pass, From = from, To = to > 0f ? to : from, Q = q, Volume = volume, Length = length, Wait = wait, At = (int)((Noise() + 1f) * 0.499f * white.Length) };
            voice.Filter.Tune(pass, from, q, rate);
            Add(voice);
        }

        /// <summary>When all places are taken the new sound is left out.</summary>
        private void Add(in Voice voice)
        {
            for (int i = 0; i < voices.Length; i++)
            {
                if (voices[i].On) continue;
                voices[i] = voice;
                voices[i].On = true;
                return;
            }
        }

        private float Noise()
        {
            seed = unchecked(seed * 1103515245 + 12345);
            return ((seed >> 8) & 0xffff) / 32767.5f - 1f;
        }

        // ---------- engine ----------

        /// <summary>
        /// Two seamless loops of whole engine cycles at <see cref="SoundMix.LoopRpm"/>: the clatter of a diesel at rest and its roar under load.
        /// Every power stroke is a pressure pulse through a pipe; the cylinders differ a little, as in a real engine.
        /// </summary>
        public static (float[] idle, float[] pull) EngineLoops(int sampleRate)
        {
            const int cylinders = SoundMix.Cylinders;
            int length = (int)Math.Round(sampleRate * 120d / SoundMix.LoopRpm) * Cycles;
            float[] idle = new float[length], pull = new float[length];
            double step = (double)length / Cycles / cylinders;
            long seed = 11;
            double Random() => (seed = seed * 16807 % 2147483647) / 2147483647d * 2d - 1d;
            var own = new double[cylinders];
            for (int i = 0; i < cylinders; i++) own[i] = 1d + Random() * 0.16;

            for (int k = 0; k < Cycles * cylinders; k++)
            {
                double g = own[k % cylinders] * (1d + Random() * 0.07);
                int at = (int)Math.Round(k * step + Random() * step * 0.015);
                double p = 1d + Random() * 0.03;
                Add(pull, at, t => g * (Ring(t, 55, 62 * p) + 0.55 * Math.Exp(-t * 85) * Math.Sin(Tau * 138 * t + 0.6) + 0.34 * Ring(t, 150, 320 * p) + 0.2 * Math.Exp(-t * 210) * Random()));
                Add(idle, at, t => g * (0.55 * Ring(t, 60, 58) + 0.3 * Ring(t, 420, 1450 * p) + 0.2 * Ring(t, 520, 2600 * p) + 0.24 * Math.Exp(-t * 330) * Random()));
                if (k % 2 == 1) Add(idle, at + (int)Math.Round(step * 0.5), t => 0.1 * Ring(t, 600, 3300)); // valves
            }
            Level(idle);
            Level(pull);
            return (idle, pull);

            double Ring(double t, double fade, double hz) => Math.Exp(-t * fade) * Math.Sin(Tau * hz * t);

            void Add(float[] loop, int at, Func<double, double> pulse)
            {
                for (int i = 0; i < step * 4; i++) loop[(at + i + length) % length] += (float)pulse((double)i / sampleRate);
            }

            void Level(float[] loop)
            {
                double mean = 0d, most = 0d;
                foreach (float v in loop) mean += v;
                mean /= length;
                for (int i = 0; i < length; i++) most = Math.Max(most, Math.Abs(loop[i] -= (float)mean));
                for (int i = 0; i < length; i++) loop[i] *= (float)(0.9 / most);
            }
        }
    }
}
