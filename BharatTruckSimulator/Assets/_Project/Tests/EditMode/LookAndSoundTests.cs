using System;
using System.Collections.Generic;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Clock, weather, light and sound. The long rows of figures come from the phone game, so both look and sound alike.</summary>
    public sealed class LookAndSoundTests
    {
        private const int Rate = 24000;

        private static Atmosphere At(float hour, WeatherChoice weather)
        {
            var air = new Atmosphere(() => 0.5);
            air.Snap(TimeChoice.Running, weather);
            air.Hour = hour;
            return air;
        }

        [TestCase(12.5f, WeatherChoice.Clear, new[] { -0.0992568f, 0.942413f, -0.319383f, 3.3f, 2.87551f, 2.21906f, 0.935941f, 1.21043f, 1.36965f, 0.254152f, 0.194618f, 0.0843762f, 0.0241576f, 0.184475f, 0.456411f, 0.564712f, 0.715694f, 0.760525f, 130f, 620f, 0.12f, 1f, 0f, 0f })]
        [TestCase(7f, WeatherChoice.Clear, new[] { 0.876638f, 0.293618f, -0.381176f, 2.81524f, 1.90745f, 1.28577f, 0.871163f, 0.984724f, 1.11922f, 0.238683f, 0.169673f, 0.0779539f, 0.0344786f, 0.156181f, 0.377976f, 0.662569f, 0.60196f, 0.552753f, 130f, 620f, 0.12f, 0.976223f, 0f, 0f })]
        [TestCase(17.6f, WeatherChoice.Cloudy, new[] { -0.905807f, 0.182159f, -0.382534f, 0.482587f, 0.202572f, 0.0819471f, 0.887153f, 0.8803f, 0.982484f, 0.21811f, 0.136496f, 0.0694123f, 0.152805f, 0.192014f, 0.249963f, 0.440602f, 0.343131f, 0.29722f, 125.032f, 522.92f, 0.769891f, 0.597859f, 0.0000342208f, 0f })]
        [TestCase(22f, WeatherChoice.Clear, new[] { 0.395498f, 0.856278f, -0.332218f, 0.43359f, 0.536476f, 0.859428f, 0.129624f, 0.196961f, 0.383456f, 0.0423114f, 0.0451862f, 0.0512695f, 0.00334654f, 0.00699541f, 0.021219f, 0.0116122f, 0.021219f, 0.0512695f, 130f, 620f, 0.12f, 0.035f, 1f, 1f })]
        [TestCase(2f, WeatherChoice.Rain, new[] { -0.395498f, 0.856278f, -0.332218f, 0.0607027f, 0.0751066f, 0.12032f, 0.27956f, 0.324148f, 0.406866f, 0.0423114f, 0.0451862f, 0.0512695f, 0.0112258f, 0.0132978f, 0.0160027f, 0.0146918f, 0.0180062f, 0.0235545f, 82.372f, 341.622f, 0.84124f, 0.035f, 0f, 1f })]
        [TestCase(6.1f, WeatherChoice.Fog, new[] { 0.906641f, 0.18139f, -0.38092f, 0.292923f, 0.114701f, 0.0405498f, 0.808015f, 0.73739f, 0.837008f, 0.215861f, 0.132868f, 0.0684782f, 0.290664f, 0.236217f, 0.220119f, 0.315638f, 0.249386f, 0.219153f, 5f, 150f, 0.055f, 0.343967f, 0f, 0.58299f })]
        [TestCase(18.3f, WeatherChoice.Rain, new[] { 0.906197f, 0.1818f, -0.38178f, 0.0109306f, 0.00706338f, 0.00758073f, 0.457914f, 0.490332f, 0.575061f, 0.131593f, 0.0902938f, 0.0601224f, 0.0377613f, 0.0399017f, 0.0462935f, 0.0916153f, 0.0700245f, 0.0616522f, 82.372f, 341.622f, 0.84124f, 0.0863525f, 0f, 1f })]
        [TestCase(10f, WeatherChoice.Fog, new[] { 0.395498f, 0.856278f, -0.332218f, 2.47259f, 2.15454f, 1.66268f, 0.967609f, 1.2183f, 1.37056f, 0.254152f, 0.194618f, 0.0843762f, 0.46745f, 0.562755f, 0.626813f, 0.507888f, 0.599317f, 0.647428f, 5f, 150f, 0.055f, 1f, 0f, 0.58299f })]
        [TestCase(17.8f, WeatherChoice.Clear, new[] { -0.906475f, 0.181544f, -0.381242f, 0.693389f, 0.271552f, 0.096031f, 0.779751f, 0.678955f, 0.779798f, 0.215865f, 0.132876f, 0.0684801f, 0.0497035f, 0.114444f, 0.262274f, 0.806923f, 0.434187f, 0.246263f, 130f, 620f, 0.12f, 0.426971f, 0.19364f, 0f })]
        public void Light_MatchesThePhoneGame(float hour, WeatherChoice weather, float[] expected)
        {
            AirLook l = AirLook.Of(At(hour, weather));
            var found = new List<float>();
            foreach (Vec3 v in new[] { l.Direction, l.SunColour * l.SunPower, l.SkyLight * l.Ambient, l.GroundLight, l.Top, l.Edge }) found.AddRange(new[] { v.X, v.Y, v.Z });
            found.AddRange(new[] { l.FogStart, l.FogEnd, l.Clouds, l.Light, l.Stars, l.Lamps });
            for (int i = 0; i < expected.Length; i++) Assert.That(found[i], Is.EqualTo(expected[i]).Within(0.002f + Math.Abs(expected[i]) * 0.001f), "figure " + i);
        }

        [Test]
        public void Clock_RunsAndWraps_AndFixedTimesStay()
        {
            Atmosphere air = At(23f, WeatherChoice.Clear);
            for (int i = 0; i < 60 * 120; i++) air.Step(1f / 60f, TimeChoice.Running, WeatherChoice.Clear);
            Assert.That(air.Hour, Is.EqualTo(1f).Within(0.05f));
            air.Step(5f, TimeChoice.Night, WeatherChoice.Clear);
            Assert.That(air.Hour, Is.EqualTo(22f));
            Assert.That(air.Clock, Is.EqualTo("10:00 PM"));
            air.Hour = 0.5f;
            Assert.That(air.Clock, Is.EqualTo("12:30 AM"));
        }

        [Test]
        public void Weather_ChangesByItself_Gently_AndFogComesOnlyInTheDark()
        {
            var random = new Random(3);
            var air = new Atmosphere(random.NextDouble);
            var seen = new HashSet<WeatherKind>();
            WeatherKind before = air.Kind;
            for (int i = 0; i < 160000; i++)
            {
                float clouds = air.Clouds, rain = air.Raining, fog = air.Foggy, wet = air.Wet;
                air.Step(0.25f, TimeChoice.Running, WeatherChoice.Changing);
                Assert.That(Math.Max(Math.Abs(air.Clouds - clouds), Math.Max(Math.Abs(air.Raining - rain), Math.Max(Math.Abs(air.Foggy - fog), Math.Abs(air.Wet - wet)))), Is.LessThan(0.02f));
                if (air.Kind != before && air.Kind == WeatherKind.Fog) Assert.That(air.Hour < 9f || air.Hour > 20f, "fog at " + air.Clock);
                before = air.Kind;
                seen.Add(air.Kind);
            }
            Assert.That(seen.Count, Is.EqualTo(4));
        }

        [Test]
        public void Rain_WetsTheGround_WhichDriesSlowly()
        {
            Atmosphere air = At(12f, WeatherChoice.Clear);
            for (int i = 0; i < 60; i++) air.Step(1f, TimeChoice.Noon, WeatherChoice.Rain);
            Assert.That(air.Wet, Is.EqualTo(1f));
            for (int i = 0; i < 30; i++) air.Step(1f, TimeChoice.Noon, WeatherChoice.Clear);
            Assert.That(air.Raining, Is.EqualTo(0f));
            Assert.That(air.Wet, Is.InRange(0.6f, 0.95f));
            for (int i = 0; i < 120; i++) air.Step(1f, TimeChoice.Noon, WeatherChoice.Clear);
            Assert.That(air.Wet, Is.EqualTo(0f));
        }

        [Test]
        public void Light_NeverJumps_AndIsNeverBlack()
        {
            foreach (WeatherChoice weather in new[] { WeatherChoice.Clear, WeatherChoice.Cloudy, WeatherChoice.Rain, WeatherChoice.Fog })
            {
                AirLook last = AirLook.Of(At(0f, weather));
                for (int i = 1; i <= 24 * 60; i++)
                {
                    AirLook now = AirLook.Of(At(i / 60f % 24f, weather));
                    Assert.That(Math.Abs(now.SunPower - last.SunPower) / 3.3f, Is.LessThan(0.04f));
                    Assert.That((now.Edge - last.Edge).Length, Is.LessThan(0.06f));
                    Assert.That(now.Ambient, Is.GreaterThan(0.5f));
                    Assert.That(now.Direction.Y, Is.GreaterThan(0.1f), "light from above");
                    // The light may change sides only while it is weak.
                    if (Vec3.Dot(now.Direction, last.Direction) < 0.9f) Assert.That(now.SunPower, Is.LessThan(0.3f));
                    last = now;
                }
            }
            Assert.That(AirLook.Of(At(7f, WeatherChoice.Clear)).Direction.X, Is.GreaterThan(0.5f), "the sun rises in the east");
            Assert.That(AirLook.Of(At(17f, WeatherChoice.Clear)).Direction.X, Is.LessThan(-0.5f));
        }

        [Test]
        public void RainDrops_StayInPlace_WhenTheCameraMoves_AndFall()
        {
            var random = new Random(8);
            for (int i = 0; i < 2000; i++)
            {
                var seed = new Vec3((float)random.NextDouble(), (float)random.NextDouble(), (float)random.NextDouble());
                var eye = new Vec3(100f, 20f, -50f);
                Vec3 a = RainField.Drop(seed, 10f, eye), b = RainField.Drop(seed, 10f, eye + new Vec3(0.5f, 0.2f, 0.3f)), c = RainField.Drop(seed, 10.02f, eye);
                Assert.That(Math.Abs(a.X), Is.LessThanOrEqualTo(RainField.Width / 2f + 0.01f));
                Assert.That(Math.Abs(a.Y), Is.LessThanOrEqualTo(RainField.Height / 2f + 0.01f));
                if (Math.Abs(a.X) > 12f || Math.Abs(a.Z) > 12f || Math.Abs(a.Y) > 6.5f) continue; // about to come back on the other side
                Assert.That((a - b - new Vec3(0.5f, 0.2f, 0.3f)).Length, Is.LessThan(0.002f), "the drop stays where it was in the world");
                Assert.That(c.Y, Is.LessThan(a.Y - 0.2f));
            }
            Assert.That(RainField.Strength(new Vec3(1f, 0f, 1f), 2.6f), Is.EqualTo(0f), "no rain inside the cab");
            Assert.That(RainField.Strength(new Vec3(5f, 0f, 2f), 2.6f), Is.EqualTo(1f));
        }

        [TestCase(new[] { 1500f, 0.8f, 850f, 12f, 2.1f, 0f, 0f, 0f, 0.6f, 0f, 0f }, 3, true, false, false, false, false, (int)SurfaceType.Asphalt, new[] { 1.65137f, 0.2628f, 0.5425f, 2042.61f, 0.018f, 3660f, 0.0198f, 821.454f, 0.174772f, 130.625f, 0.0975f, 1012.5f, 0f, 0f, 0f, 0f, 0.017668f, 0f, 0f, 0f, 0f })]
        [TestCase(new[] { 1500f, 0.8f, 850f, 12f, 2.1f, 1f, 0f, 0f, 0.6f, 1f, 0f }, 3, true, false, true, false, false, (int)SurfaceType.Gravel, new[] { 1.65137f, 0.2628f, 0.5425f, 1225.57f, 0.0099f, 3660f, 0.0198f, 821.454f, 0.243092f, 123.75f, 0.112613f, 2587.5f, 0.55f, 0.0561f, 0f, 0f, 0.00971742f, 0.2f, 0.16f, 0f, 0f })]
        [TestCase(new[] { 900f, 0.2f, 850f, -2f, 3f, 0f, 0f, 0.6f, 0.6f, 0f, 0f }, -1, true, true, false, false, false, (int)SurfaceType.Dirt, new[] { 0.990823f, 0.375067f, 0.15625f, 759.294f, 0.018f, 3660f, 0.0065f, 193.99f, 0.0757858f, 74.375f, 0.01625f, 341.25f, 0.25f, 0f, 0f, 0.035f, 0f, 0f, 0f, 0f, 0f })]
        [TestCase(new[] { 0f, 0f, 850f, 0f, 2.1f, 0f, 0f, 0f, 0f, 0f, 1f }, 3, false, false, false, false, false, (int)SurfaceType.Asphalt, new[] { 0f, 0f, 0f, 278.051f, 0f, 1500f, 0f, 40f, 0f, 95f, 0f, 675f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.02f, 0f })]
        [TestCase(new[] { 1500f, 0.8f, 1720f, 12f, 2.1f, 0.5f, 0.9f, 0f, 0.6f, 0f, 0f }, 3, true, false, false, false, true, (int)SurfaceType.Broken, new[] { 1.48731f, 0.2628f, 0.5425f, 1757.75f, 0.018f, 3660f, 0.0198f, 821.454f, 0.333656f, 110f, 0.099f, 787.5f, 0.45f, 0.375f, 0.06f, 0f, 0.017668f, 0f, 0f, 0f, 0f })]
        [TestCase(new[] { 1500f, 0.8f, 850f, 24f, 2.1f, 0f, 0f, 0f, 0.6f, 0f, 0f }, 3, true, false, false, true, false, (int)SurfaceType.Rock, new[] { 1.65137f, 0.2628f, 0.5425f, 2042.61f, 0.018f, 3660f, 0.0264f, 1642.91f, 0.55f, 93f, 0.26f, 1625f, 1f, 0f, 0f, 0f, 0.135199f, 0f, 0f, 0f, 0.07f })]
        [TestCase(new[] { 1500f, 0.8f, 850f, 15f, 2.1f, 0f, 0f, 0f, 0.6f, 0f, 0f }, 3, true, false, false, false, false, -1, new[] { 1.65137f, 0.2628f, 0.5425f, 2042.61f, 0.018f, 3660f, 0.02475f, 1026.82f, 0f, 80f, 0f, 800f, 0f, 0f, 0f, 0f, 0.0470508f, 0f, 0f, 0f, 0f })]
        public void Sound_MatchesThePhoneGame(float[] s, int gear, bool running, bool reverse, bool cab, bool tipping, bool puddle, int ground, float[] expected)
        {
            SoundMix m = SoundMix.Of(new SoundInput
            {
                Idle = 600f, Max = 2400f, Rpm = s[0], Load = s[1], Torque = s[2], Speed = s[3], Ratio = s[4], Wet = s[5], Slip = s[6], Brake = s[7], Boost = s[8], Rain = s[9], Night = s[10],
                Gear = gear, Running = running, Reverse = reverse, Cab = cab, Tipping = tipping, Puddle = puddle, Ground = ground < 0 ? (SurfaceType?)null : (SurfaceType)ground
            });
            float[] found = { m.Rate, m.Clatter, m.Roar, m.Cut, m.Turbo, m.TurboHz, m.Gear, m.GearHz, m.Low, m.LowHz, m.High, m.HighHz, m.Rough, m.Spray, m.Skid, m.Squeal, m.Wind, m.Rain, m.Drum, m.Crickets, m.Hydraulic };
            for (int i = 0; i < expected.Length; i++) Assert.That(found[i], Is.EqualTo(expected[i]).Within(0.0005f + Math.Abs(expected[i]) * 0.001f), "figure " + i);
        }

        [Test]
        public void StreetLamps_StandWhereThePhoneGameHasThem()
        {
            WorldMap map = WorldTests.Map;
            List<StreetLamps.Lamp> lamps = StreetLamps.Of(map);
            Assert.That(lamps.Count, Is.EqualTo(99));
            // The baked map has its origin at another place than the phone game.
            var shift = new Vec3(41.337f, 0.02f, -57.866f);
            foreach (Vec3 known in new[] { new Vec3(-1835.76f, 26.19f, 646.1f), new Vec3(1387.21f, 31.35f, 1076.74f), new Vec3(979.95f, 9.72f, -126.57f) })
                Assert.That(lamps.Min(l => (l.Bulb - known - shift).Length), Is.LessThan(0.05f));
            foreach (StreetLamps.Lamp lamp in lamps) Assert.That(lamp.Bulb.Y - lamp.Ground.Y, Is.InRange(5f, 10f));
        }

        [Test]
        public void WindowColour_IsInThePalette_SoWindowsCanLightUp()
        {
            WorldArt art = WorldArt.Read(System.IO.File.ReadAllBytes("Assets/_Project/Models/World/art.bytes"));
            int panes = Enumerable.Range(0, art.Colours).Count(c => Math.Abs(art.Palette[c * 3] - 0x2c) < 5 && Math.Abs(art.Palette[c * 3 + 1] - 0x5d) < 5 && Math.Abs(art.Palette[c * 3 + 2] - 0x73) < 5);
            Assert.That(panes, Is.EqualTo(1));
        }

        private static SoundInput Driving(float rpm, float load, float speed = 0f) => new SoundInput
        {
            Rpm = rpm, Load = load, Idle = 600f, Max = 2400f, Torque = 1235f, Running = true, Gear = 1, Ratio = 5f, Speed = speed, Ground = SurfaceType.Asphalt, Springs = new[] { 0.1f, 0.1f, 0.1f, 0.1f }, Full = 1f
        };

        private static float[] Record(TruckSynth synth, float seconds)
        {
            var all = new List<float>();
            var buffer = new float[1024];
            while (all.Count < seconds * Rate)
            {
                synth.Render(buffer, 1);
                all.AddRange(buffer);
            }
            return all.ToArray();
        }

        private static float Loudness(float[] sound) => (float)Math.Sqrt(sound.Sum(v => (double)v * v) / sound.Length);

        /// <summary>Strength of one frequency.</summary>
        private static double Tone(float[] sound, double hz)
        {
            double a = 0d, b = 0d;
            for (int i = 0; i < sound.Length; i++)
            {
                double w = 2d * Math.PI * hz * i / Rate, window = 0.5 - 0.5 * Math.Cos(2d * Math.PI * i / sound.Length);
                a += sound[i] * window * Math.Cos(w);
                b += sound[i] * window * Math.Sin(w);
            }
            return Math.Sqrt(a * a + b * b) / sound.Length;
        }

        [TestCase(700f)]
        [TestCase(1200f)]
        [TestCase(2000f)]
        public void Engine_PitchFollowsTheRpm(float rpm)
        {
            var synth = new TruckSynth(Rate);
            SoundMix mix = SoundMix.Of(Driving(rpm, 1f));
            synth.Set(mix, 1f, true);
            Record(synth, 1f);
            float[] sound = Record(synth, 2f);
            double expected = SoundMix.FiringHz(SoundMix.LoopRpm) * mix.Rate, best = 0d, loudest = 0d;
            for (double hz = expected * 0.75; hz < expected * 1.3; hz += 0.5)
            {
                double strength = Tone(sound, hz);
                if (strength > loudest) { loudest = strength; best = hz; }
            }
            Assert.That(best, Is.EqualTo(expected).Within(expected * 0.02));
        }

        [Test]
        public void Engine_IsLouderUnderLoad_AndSilentWhenOffOrInMenus()
        {
            float Level(float load, bool running, bool awake)
            {
                var synth = new TruckSynth(Rate);
                SoundInput input = Driving(1500f, load);
                input.Running = running;
                synth.Set(SoundMix.Of(input), 1f, awake);
                Record(synth, 1f);
                return Loudness(Record(synth, 1f));
            }
            Assert.That(Level(1f, true, true), Is.GreaterThan(Level(0f, true, true) * 1.4f));
            Assert.That(Level(0f, true, true), Is.GreaterThan(0.01f));
            Assert.That(Level(1f, false, true), Is.LessThan(0.001f));
            Assert.That(Level(1f, true, false), Is.LessThan(0.001f));
        }

        [Test]
        public void Everything_AtOnce_NeverClips_AndTheVolumeSettingWorks()
        {
            var synth = new TruckSynth(Rate);
            SoundInput input = Driving(2300f, 1f, 24f);
            input.Ground = SurfaceType.Rock;
            input.Rain = input.Wet = input.Slip = input.Boost = 1f;
            input.Puddle = true;
            float peak = 0f;
            synth.Set(SoundMix.Of(input), 1f, true);
            for (int i = 0; i < 12; i++)
            {
                foreach (Shot shot in Enum.GetValues(typeof(Shot))) synth.Play(shot, 1f);
                synth.Honk(i % 3 != 2, (HornKind)(i / 4));
                foreach (float v in Record(synth, 0.3f)) { Assert.That(float.IsNaN(v), Is.False); peak = Math.Max(peak, Math.Abs(v)); }
            }
            Assert.That(peak, Is.InRange(0.3f, 0.93f));
            synth.Honk(false, HornKind.TwoTone);
            synth.Set(SoundMix.Of(input), 0f, true);
            Record(synth, 1f);
            Assert.That(Loudness(Record(synth, 0.5f)), Is.LessThan(0.0005f));
        }

        [TestCase(HornKind.TwoTone, 311f)]
        [TestCase(HornKind.Pressure, 262f)]
        public void Horn_SoundsWhileHeld_AtItsNote(HornKind kind, float hz)
        {
            var synth = new TruckSynth(Rate);
            synth.Honk(true, kind);
            Record(synth, 0.3f);
            float[] sound = Record(synth, 1f);
            Assert.That(Loudness(sound), Is.GreaterThan(0.01f));
            Assert.That(Tone(sound, hz), Is.GreaterThan(Tone(sound, hz * 1.09f) * 8d));
            synth.Honk(false, kind);
            Record(synth, 0.3f);
            Assert.That(Loudness(Record(synth, 0.3f)), Is.LessThan(0.0005f));

            // A short tap between two buffers is still heard.
            synth.Honk(true, kind);
            synth.Honk(false, kind);
            Assert.That(Loudness(Record(synth, 0.15f)), Is.GreaterThan(0.01f));
        }

        [Test]
        public void SingleSounds_AreHeard_AndEnd()
        {
            foreach (Shot shot in Enum.GetValues(typeof(Shot)))
            {
                var synth = new TruckSynth(Rate);
                synth.Play(shot, 1f);
                Assert.That(Loudness(Record(synth, 0.3f)), Is.GreaterThan(0.0008f), shot.ToString());
                Record(synth, 3.2f);
                Assert.That(Loudness(Record(synth, 0.2f)), Is.LessThan(1e-4f), shot + " ends");
            }
        }

        [Test]
        public void Watcher_HearsGears_AirBrakes_Springs_AndStalling()
        {
            var heard = new List<Shot>();
            var watcher = new SoundWatcher(() => 0.5);
            SoundInput now = Driving(1800f, 1f, 8f);
            void Pass(float seconds) { for (float t = 0f; t < seconds; t += 0.02f) watcher.Step(now, 0.02f, (shot, _) => heard.Add(shot)); }
            void Expect(params Shot[] shots) { Assert.That(heard, Is.EqualTo(shots)); heard.Clear(); }

            Pass(0.3f);
            Assert.That(watcher.Boost, Is.InRange(0.1f, 0.6f), "the turbo needs time");
            Pass(3.7f);
            Expect();
            Assert.That(watcher.Boost, Is.GreaterThan(0.8f));
            now.Gear = 2;
            Pass(0.1f);
            Expect(Shot.Shift);
            now.Load = 0f;
            Pass(0.1f);
            Expect(Shot.Blow);
            now.Brake = 0.8f;
            Pass(0.5f);
            Expect(Shot.Press);
            now.Brake = 0f;
            Pass(0.1f);
            Expect(Shot.Hiss);
            now.Springs = new[] { 0.16f, 0.1f, 0.1f, 0.1f };
            Pass(0.3f);
            Expect(Shot.Thump);
            now.Full = 0f;
            now.Springs = new[] { 0.22f, 0.1f, 0.1f, 0.1f };
            Pass(0.3f);
            Expect(Shot.Thump, Shot.Rattle);
            now.Running = false;
            Pass(0.1f);
            Expect(Shot.Stall);
            now.Running = true;
            Pass(0.1f);
            Expect(Shot.Start);
            now.Reverse = true;
            Pass(2.5f);
            Expect(Shot.Beep, Shot.Beep, Shot.Beep);
            now.Reverse = false;
            now.Rain = 1f;
            Pass(20f);
            Expect(Shot.Thunder);

            // After a jump nothing sounds, although everything is different.
            watcher.Forget();
            now.Gear = 5;
            now.Springs = new[] { 0.3f, 0.3f, 0.3f, 0.3f };
            Pass(0.1f);
            Expect();
        }

        [Test]
        public void Render_IsFastEnough_ForAPhone()
        {
            var synth = new TruckSynth(48000);
            SoundInput input = Driving(2300f, 1f, 24f);
            input.Rain = input.Wet = input.Slip = input.Boost = 1f;
            synth.Set(SoundMix.Of(input), 1f, true);
            var buffer = new float[2048];
            synth.Render(buffer, 2);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < 48000 * 4 / 1024; i++) synth.Render(buffer, 2);
            double share = watch.Elapsed.TotalSeconds / 4d;
            Console.WriteLine($"     synth uses {share * 100d:F1}% of one core here");
            Assert.That(share, Is.LessThan(0.5));
        }
    }
}
