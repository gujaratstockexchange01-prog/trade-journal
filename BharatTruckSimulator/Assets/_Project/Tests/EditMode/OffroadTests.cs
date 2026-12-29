using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Checks the off-road map, how the ground kinds differ, and drives every truck over the whole trail.</summary>
    public sealed class OffroadTests
    {
        private const string MapFile = "Assets/_Project/Models/Terrain/offroad.bytes", Trucks = "Assets/_Project/Models/Trucks/";
        private const string Deccan = "deccan-hauler-1615", Vindhya = "vindhya-titan-2520", Surya = "surya-quarry-2825";
        private const string Kaveri = "kaveri-samrat-3528", Sahyadri = "sahyadri-ghat-3723", Indus = "indus-colossal-4230";
        private static readonly SurfaceType[] Kinds =
            { SurfaceType.Asphalt, SurfaceType.Broken, SurfaceType.Dirt, SurfaceType.Gravel, SurfaceType.Rock, SurfaceType.Sand, SurfaceType.Mud };
        private static OffroadMap map;

        private static OffroadMap Map => map ??= OffroadMap.Read(File.ReadAllBytes(MapFile));
        private static HeavyTruckSpec Spec(string truck) => TruckModelFile.Read(File.ReadAllBytes(Trucks + truck + ".bytes")).Spec;

        [Test]
        public void Map_HasSixSections_OfTheRightGround()
        {
            Assert.That(Map.Sections.Select(s => s.Id), Is.EqualTo(new[] { "rural", "gravel", "mud", "rock", "hill", "sand" }));
            Assert.That(Map.TrailLength, Is.GreaterThan(1000f));
            foreach (OffroadMap.Section s in Map.Sections)
            {
                Assert.That(s.To - s.From, Is.GreaterThan(90f), s.Id);
                int right = 0, all = 0;
                float steepest = 0f;
                for (float at = s.From + 6f; at < s.To - 6f; at += 1f, all++)
                {
                    Vec3 p = Map.TrailPoint(at, out Vec3 f), q = Map.TrailPoint(at + 4f, out _);
                    if (Map.LandSurface(p.X, p.Z) == s.Surface) right++;
                    steepest = Math.Max(steepest, Math.Abs(Map.LandHeight(q.X, q.Z) - Map.LandHeight(p.X, p.Z)) / 4f);
                    Assert.That(Math.Abs(p.X) < Map.Size / 2f && Math.Abs(p.Z) < Map.Size / 2f);
                }
                Console.WriteLine($"     {s.Id}: {s.To - s.From:0} m, {100f * right / all:0}% {s.Surface}, steepest {steepest * 100f:0}%");
                Assert.That(right, Is.GreaterThan(all * 0.6f), s.Id);
                if (s.Id == "hill") Assert.That(steepest, Is.InRange(0.15f, 0.35f), "a steep hill, but one a truck can climb");
            }
            Assert.That(Map.Puddles.Length, Is.GreaterThan(5));
            Assert.That(Map.Stones.Length, Is.GreaterThan(400));
            Assert.That(Map.Puddles.All(p => Map.LandSurface(p.X, p.Z) == SurfaceType.Mud && Map.WaterDepth(p.X, Map.LandHeight(p.X, p.Z), p.Z) > 0.02f));
        }

        [Test]
        public void Map_EveryTile_NeedsOneTerrainPass()
        {
            const int tiles = 4;
            int cells = Map.Cells / tiles;
            Assert.That(cells * tiles, Is.EqualTo(Map.Cells));
            Assert.That((cells & (cells - 1)) == 0, "Unity heightmaps need a power of two plus one");
            for (int tile = 0; tile < tiles * tiles; tile++)
            {
                var kinds = new HashSet<SurfaceType>();
                for (int row = 0; row < cells; row++)
                for (int column = 0; column < cells; column++)
                    kinds.Add(Map.CellSurface(tile % tiles * cells + column, tile / tiles * cells + row));
                Assert.That(kinds.Count, Is.LessThanOrEqualTo(4), "four layers draw in one pass");
            }
        }

        private struct Result { public float ToFifteen, Top, Stop, Sink, Climb, Shake; }

        private static Result Measure(HeavyTruckSpec spec, SurfaceType kind)
        {
            Func<float, float, Surface> ground = (x, z) => Surface.Of(kind);
            var result = new Result();
            TruckRig rig = new TruckRig(spec.ratedCargoKg, null, ground, spec).Settle();
            rig.Controls.Throttle = 1f;
            float start = rig.Time, last = 0f, sum = 0f;
            int count = 0;
            rig.Run(60f, () =>
            {
                if (result.ToFifteen == 0f && rig.Kmh >= 15f) result.ToFifteen = rig.Time - start;
                if (rig.Time - start > 5f) { float a = (rig.Velocity.Y - last) / TruckRig.Dt; sum += a * a; count++; }
                last = rig.Velocity.Y;
            });
            result.Top = rig.Kmh;
            result.Shake = (float)Math.Sqrt(sum / count);
            result.Sink = rig.Truck.Wheels.Max(w => w.Sinkage);

            // Brakes on hard at the same speed on every ground.
            rig = new TruckRig(spec.ratedCargoKg, null, ground, spec).Settle();
            rig.Controls.Brake = 1f;
            rig.Run(1f); // full air pressure
            rig.Velocity = new Vec3(0f, 0f, 40f / 3.6f);
            foreach (WheelState w in rig.Truck.Wheels) w.Spin = 40f / 3.6f / spec.wheelRadius;
            float from = rig.Position.Z;
            for (int i = 0; i < 600 && rig.Velocity.Z > 0.05f; i++) rig.Run(TruckRig.Dt);
            result.Stop = rig.Position.Z - from;

            for (float grade = 0.05f; grade < 0.32f; grade += 0.025f)
            {
                float g = grade;
                rig = new TruckRig(spec.ratedCargoKg, (x, z) => g * z, ground, spec).Settle();
                rig.Run(1f);
                from = rig.Position.Z;
                rig.Controls.Throttle = 1f;
                rig.Run(10f);
                if (rig.Position.Z - from < 5f) break;
                result.Climb = grade;
            }
            return result;
        }

        [TestCase(Deccan)] [TestCase(Surya)] [TestCase(Indus)]
        public void EachGround_FeelsDifferent(string truck)
        {
            HeavyTruckSpec spec = Spec(truck);
            Dictionary<SurfaceType, Result> r = Kinds.ToDictionary(k => k, k => Measure(spec, k));
            foreach (SurfaceType k in Kinds)
                Console.WriteLine($"     {truck} {k}: 0-15 {r[k].ToFifteen:0.0} s, top {r[k].Top:0} km/h, 40-0 {r[k].Stop:0.0} m, sinks {r[k].Sink * 100f:0.0} cm, starts on {r[k].Climb * 100f:0.0}%, shake {r[k].Shake:0.00}");
            Result road = r[SurfaceType.Asphalt], dirt = r[SurfaceType.Dirt], gravel = r[SurfaceType.Gravel], rock = r[SurfaceType.Rock], sand = r[SurfaceType.Sand], mud = r[SurfaceType.Mud];
            Assert.That(road.Top > dirt.Top && dirt.Top > gravel.Top, "harder ground is faster");
            Assert.That(Math.Max(sand.Top, mud.Top), Is.LessThan(gravel.Top * 0.7f), "soft ground is slow");
            Assert.That(road.Stop < dirt.Stop && dirt.Stop < gravel.Stop && gravel.Stop < mud.Stop, "braking distance");
            Assert.That(road.Stop, Is.LessThan(11.5f));
            Assert.That(mud.Sink > sand.Sink && sand.Sink > 0.03f && gravel.Sink < 0.03f && rock.Sink == 0f && road.Sink == 0f, "sinkage");
            Assert.That(Math.Max(sand.Climb, mud.Climb), Is.LessThan(road.Climb - 0.04f), "climbing");
            Assert.That(Math.Min(rock.Shake, gravel.Shake), Is.GreaterThan(road.Shake * 3f), "rough ground shakes");
            Assert.That(r.Values.All(v => v.ToFifteen > 0f), "drives on everything");
        }

        [Test]
        public void SpinningTyre_DigsIn_AndComesCleanOnTarmac()
        {
            SurfaceType kind = SurfaceType.Mud;
            var rig = new TruckRig(0f, (x, z) => 0.33f * z, (x, z) => Surface.Of(kind)).Settle();
            float before = rig.Truck.Wheels[2].Sinkage;
            rig.Controls.Throttle = 1f;
            rig.Run(4f);
            Assert.That(rig.Truck.Wheels[2].Sinkage, Is.GreaterThan(before + 0.02f));
            kind = SurfaceType.Asphalt;
            rig.Controls = new TruckControls { Brake = 1f };
            rig.Run(4f);
            Assert.That(rig.Truck.Wheels.Max(w => w.Sinkage), Is.LessThan(0.001f));
        }

        [Test]
        public void BalanceBeam_SharesTheLoad_AndKeepsWheelsDown()
        {
            HeavyTruckSpec spec = Spec(Surya);
            float first = spec.axles.Where(a => a.drives).Max(a => a.z);
            // A 12 cm stone under one wheel, then a hole its partner has to hang into.
            foreach (float bump in new[] { 0.12f, -0.12f })
            {
                var rig = new TruckRig(0f, (x, z) => Math.Abs(z - first) < 0.35f && x > 0f ? bump : 0f, null, spec);
                rig.Controls.Brake = 1f;
                rig.Run(6f);
                WheelState[] pair = rig.Truck.Wheels.Where(w => w.Drives && w.X > 0f).ToArray();
                Console.WriteLine($"     {bump * 100f:0} cm: {pair[0].Load / 9810f:0.0} and {pair[1].Load / 9810f:0.0} t, springs {pair[0].Compression * 100f:0.0} and {pair[1].Compression * 100f:0.0} cm");
                Assert.That(pair.All(w => w.Grounded), "both wheels stay on the ground");
                Assert.That(pair.Min(w => w.Load), Is.GreaterThan(pair.Max(w => w.Load) * 0.9f));
            }
        }

        [TestCase(Deccan, 0f)] [TestCase(Deccan, 1f)] [TestCase(Vindhya, 0f)] [TestCase(Vindhya, 1f)] [TestCase(Surya, 0f)] [TestCase(Surya, 1f)]
        [TestCase(Kaveri, 0f)] [TestCase(Kaveri, 1f)] [TestCase(Sahyadri, 0f)] [TestCase(Sahyadri, 1f)] [TestCase(Indus, 0f)] [TestCase(Indus, 1f)]
        public void EveryTruck_DrivesTheWholeTrail(string truck, float share)
        {
            HeavyTruckSpec spec = Spec(truck);
            OffroadMap ground = Map;
            const float start = 14f;
            Vec3 pose = ground.ParkingPose(start, out Vec3 f);
            var rig = new TruckRig(spec.ratedCargoKg * share, ground.Height, (x, z) => Surface.Of(ground.SurfaceAt(x, z)), spec,
                pose.X, pose.Z, (float)Math.Atan2(f.X, f.Z), pose.Y - ground.Height(pose.X, pose.Z)).Settle();
            var lowest = new Dictionary<string, float>();
            float at = start, still = 0f, begin = rig.Time, widest = 0f;
            while (at < ground.TrailLength - 14f)
            {
                at = ground.NearestTrail(rig.Position.X, rig.Position.Z, out float away);
                OffroadMap.Section section = ground.SectionAt(at);
                widest = Math.Max(widest, away);
                Vec3 aim = ground.TrailPoint(at + 7f + rig.Truck.Speed * 0.5f, out _) - rig.Position;
                float error = (float)Math.Atan2(aim.X * rig.Forward.Z - aim.Z * rig.Forward.X, aim.X * rig.Forward.X + aim.Z * rig.Forward.Z);
                float target = section.Id == "rock" ? 3.2f : section.Id == "mud" ? 6f : 8f;
                rig.Controls.Steer = MathUtil.Clamp(error * 2.2f, -1f, 1f);
                rig.Controls.Throttle = rig.Truck.Speed < target ? 1f : 0f;
                rig.Controls.Brake = rig.Truck.Speed > target + 0.8f ? 0.5f : 0f;
                rig.Run(0.1f);
                lowest[section.Id] = Math.Min(lowest.TryGetValue(section.Id, out float low) ? low : 1f, rig.Up.Y);
                still = Math.Abs(rig.Truck.Speed) < 0.25f ? still + 0.1f : 0f;
                Assert.That(still, Is.LessThan(8f), $"stuck in {section.Id} at {at:0} m");
                Assert.That(rig.Up.Y, Is.GreaterThan(0.85f), $"leaning over in {section.Id} at {at:0} m");
                Assert.That(away, Is.LessThan(6f), $"left the trail in {section.Id} at {at:0} m");
            }
            Assert.That(lowest.Count, Is.EqualTo(6), "crossed every section");
            Assert.That(rig.PeakVerticalG, Is.LessThan(2.5f), "no violent jolts");
            Console.WriteLine($"     {truck} {spec.tareKg + spec.ratedCargoKg * share:0} kg: {rig.Time - begin:0} s, off centre {widest:0.0} m, peak {rig.PeakVerticalG:0.00} g, lean {string.Join(" ", lowest.Select(l => $"{l.Key} {Math.Acos(l.Value) * 57.3:0}"))} deg");
        }
    }
}
