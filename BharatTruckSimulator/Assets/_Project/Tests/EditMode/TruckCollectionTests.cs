using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Reads every truck file and drives each truck, empty, full and overloaded.</summary>
    public sealed class TruckCollectionTests
    {
        private const string Folder = "Assets/_Project/Models/Trucks";
        private const string Deccan = "deccan-hauler-1615", Vindhya = "vindhya-titan-2520", Surya = "surya-quarry-2825";
        private const string Kaveri = "kaveri-samrat-3528", Sahyadri = "sahyadri-ghat-3723", Indus = "indus-colossal-4230";
        private static readonly string[] All = { Deccan, Vindhya, Surya, Kaveri, Sahyadri, Indus };

        private static TruckModelFile Load(string name) => TruckModelFile.Read(File.ReadAllBytes($"{Folder}/{name}.bytes"));

        private static TruckRig Rig(TruckModelFile file, float share, Func<float, float, float> height = null, Func<float, float, Surface> surface = null) =>
            new TruckRig(file.Spec.ratedCargoKg * share, height, surface, file.Spec);

        [Test]
        public void Collection_CoversTheRequestedTypes_AndNoTwoTrucksAreAlike()
        {
            TruckModelFile[] files = All.Select(Load).ToArray();
            Assert.That(Directory.GetFiles(Folder, "*.bytes").Length, Is.EqualTo(All.Length));
            Assert.That(files.Select(f => f.WheelCount).Distinct().OrderBy(n => n), Is.EqualTo(new[] { 6, 10, 12 }));
            Assert.That(files.Select(f => f.Type).Distinct().OrderBy(t => t), Is.EqualTo(new[] { "Cargo", "Dumper", "Tipper" }));
            Assert.That(files.Select(f => f.Spec.tareKg).Distinct().Count(), Is.EqualTo(All.Length));
            Assert.That(files.Select(f => f.Spec.ratedCargoKg).Distinct().Count(), Is.EqualTo(All.Length));
            Assert.That(files.Select(f => f.Spec.peakTorqueNm).Distinct().Count(), Is.EqualTo(All.Length));
            Assert.That(files.Select(f => f.Spec.maxForwardKmh).Distinct().Count(), Is.EqualTo(All.Length));
            Assert.That(files.Select(f => f.Id).Distinct().Count(), Is.EqualTo(All.Length));
        }

        [TestCase(Deccan)] [TestCase(Vindhya)] [TestCase(Surya)] [TestCase(Kaveri)] [TestCase(Sahyadri)] [TestCase(Indus)]
        public void Model_IsCompleteAndMatchesThePhysics(string name)
        {
            TruckModelFile file = Load(name);
            string[] parts = file.Pieces.Select(p => p.Part).Distinct().ToArray();
            foreach (string part in new[] { "body", "bed", "front", "rear", "frontAxle", "rearAxle", "steering" }) Assert.That(parts, Does.Contain(part));
            string[] body = file.Pieces.Where(p => p.Part == "body").Select(p => p.Finish).ToArray();
            foreach (string finish in new[] { "paint", "matte", "metal", "glass", "head", "tail", "signal", "reverse" }) Assert.That(body, Does.Contain(finish));
            foreach (string anchor in new[] { "eye", "steering", "dial0", "dial1", "mirror0", "mirror1", "lamp0", "lamp1", "heap" })
                Assert.That(file.Anchors.ContainsKey(anchor), anchor);
            Assert.That(file.Anchors.ContainsKey("hinge"), Is.EqualTo(file.Type != "Cargo"), "only tippers and dumpers tip");
            Assert.That(file.Anchors["eye"][0], Is.GreaterThan(0.3f), "the driver sits on the right");
            Assert.That(file.Spec.axles.Sum(a => a.drives ? 4 : 2), Is.EqualTo(file.WheelCount));

            foreach (string wheel in new[] { "front", "rear" })
            {
                double radius = file.Pieces.Where(p => p.Part == wheel).SelectMany(p => Enumerable.Range(0, p.Colours.Length)
                    .Select(i => Math.Sqrt(p.Positions[i * 3 + 1] * p.Positions[i * 3 + 1] + p.Positions[i * 3 + 2] * p.Positions[i * 3 + 2]))).Max();
                Assert.That(radius, Is.EqualTo(file.Spec.wheelRadius).Within(0.012));
            }

            int triangles = 0;
            foreach (TruckModelFile.Piece piece in file.Pieces)
            {
                int copies = piece.Part == "front" ? file.Spec.axles.Count(a => a.steers) * 2 : piece.Part == "rear" ? file.Spec.axles.Count(a => a.drives) * 2
                    : piece.Part == "frontAxle" ? file.Spec.axles.Count(a => a.steers) : piece.Part == "rearAxle" ? file.Spec.axles.Count(a => a.drives) : 1;
                triangles += piece.Triangles.Length / 3 * copies;
                Assert.That(piece.Triangles.Max(), Is.LessThan(piece.Colours.Length));
                Assert.That(piece.Colours.Max(), Is.LessThan(file.Colours.Length));
                Assert.That(FacingShare(piece), Is.GreaterThan(0.99f), $"{piece.Part} {piece.Finish}: triangles face the way their normals point");
            }
            Assert.That(triangles, Is.LessThan(36000), "phone budget");
        }

        /// <summary>Share of triangles whose Unity (clockwise) front side agrees with the stored normals.</summary>
        private static float FacingShare(TruckModelFile.Piece p)
        {
            int good = 0, all = 0;
            for (int i = 0; i < p.Triangles.Length; i += 3)
            {
                int a = p.Triangles[i];
                Vec3 face = Vec3.Cross(At(p.Positions, p.Triangles[i + 1]) - At(p.Positions, a), At(p.Positions, p.Triangles[i + 2]) - At(p.Positions, a));
                Vec3 normal = At(p.Normals, a) + At(p.Normals, p.Triangles[i + 1]) + At(p.Normals, p.Triangles[i + 2]);
                if (face.Length < 1e-6f) continue;
                all++;
                if (Vec3.Dot(face, normal) > 0f) good++;
            }
            return all == 0 ? 1f : (float)good / all;

            Vec3 At(float[] v, int k) => new Vec3(v[k * 3], v[k * 3 + 1], v[k * 3 + 2]);
        }

        [TestCase(Deccan, 0f)] [TestCase(Deccan, 1f)] [TestCase(Deccan, 1.35f)] [TestCase(Vindhya, 0f)] [TestCase(Vindhya, 1f)] [TestCase(Vindhya, 1.35f)]
        [TestCase(Surya, 0f)] [TestCase(Surya, 1f)] [TestCase(Surya, 1.35f)] [TestCase(Kaveri, 0f)] [TestCase(Kaveri, 1f)] [TestCase(Kaveri, 1.35f)]
        [TestCase(Sahyadri, 0f)] [TestCase(Sahyadri, 1f)] [TestCase(Sahyadri, 1.35f)] [TestCase(Indus, 0f)] [TestCase(Indus, 1f)] [TestCase(Indus, 1.35f)]
        public void EveryTruck_DrivesOnEverySurface(string name, float share)
        {
            TruckModelFile file = Load(name);
            int wheels = file.Spec.axles.Length * 2;

            // Parked: still, level, on all wheels. Then flat out to the governed speed, then a full stop.
            TruckRig rig = Rig(file, share).Settle();
            rig.Run(6f); // heavy loads take a few seconds to sink into the springs
            rig.ClearStats();
            Vec3 parked = rig.Position;
            rig.Run(5f);
            Assert.That((rig.Position - parked).Length, Is.LessThan(0.001f), "parked");
            Assert.That(rig.FewestWheels, Is.EqualTo(wheels));
            float toFifty = 0f, start = rig.Time;
            rig.Controls.Throttle = 1f;
            rig.Run(100f, () => { if (toFifty == 0f && rig.Kmh >= 50f) toFifty = rig.Time - start; });
            float top = rig.Kmh;
            Assert.That(top, Is.InRange(file.Spec.maxForwardKmh * 0.9f, file.Spec.maxForwardKmh + 1f), "top speed");
            rig.Controls = new TruckControls { Brake = 1f };
            rig.Run(12f);
            Assert.That(Math.Abs(rig.Kmh), Is.LessThan(0.1f), "stops");
            Assert.That(rig.Truck.EngineRunning, Is.True);
            Assert.That(rig.LowestUp, Is.GreaterThan(0.98f));

            rig = Rig(file, share, (x, z) => 0.12f * z).Settle();
            float hold = rig.Position.Z, back = 0f;
            rig.Controls.Throttle = 1f;
            rig.Run(25f, () => back = Math.Min(back, rig.Position.Z - hold));
            float climb = rig.Kmh;
            Assert.That(climb, Is.GreaterThan(6f), "12% slope");
            Assert.That(back, Is.GreaterThan(-0.1f), "rollback");

            rig = Rig(file, share, null, (x, z) => Surface.Of(SurfaceType.Sand)).Settle();
            rig.Controls.Throttle = 1f;
            rig.Run(20f);
            float sand = rig.Kmh;
            Assert.That(sand, Is.GreaterThan(4f), "sand");

            rig = Rig(file, share, (x, z) => z < 6f ? 0f : 0.05f * (1f - (float)Math.Cos((z - 6f) * 1.1f)) * (1f + (float)Math.Sin(x * 1.6f + z * 0.35f)),
                (x, z) => Surface.Of(SurfaceType.Dirt)).Settle();
            rig.Run(20f, () => rig.Controls.Throttle = rig.Truck.Speed < 3.3f ? 0.7f : 0f);
            Assert.That(rig.Position.Z, Is.GreaterThan(20f), "uneven ground");
            Assert.That(rig.LowestUp, Is.GreaterThan(0.93f));
            Assert.That(rig.FewestWheels, Is.GreaterThanOrEqualTo(wheels - 3));

            rig = Rig(file, share).Settle();
            rig.Controls.Throttle = 1f;
            rig.Run(50f, () => { if (rig.Kmh > file.Spec.maxForwardKmh * 0.85f) rig.Controls.Steer = 1f; });
            Assert.That(rig.LowestUp, Is.GreaterThan(0.95f), "full steering at speed must not roll it over");

            Console.WriteLine($"     {file.Name} {file.Spec.tareKg + file.Spec.ratedCargoKg * share:0} kg: 0-50 {toFifty:0.0} s, top {top:0}, 12% {climb:0}, sand {sand:0} km/h");
        }
    }
}
