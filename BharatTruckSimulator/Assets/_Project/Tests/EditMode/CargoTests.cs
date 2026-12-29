using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Checks the cargo rules, what a load does to the trucks, and whole jobs from the first bucket to the payment.</summary>
    public sealed class CargoTests
    {
        private const string Deccan = "deccan-hauler-1615", Vindhya = "vindhya-titan-2520", Surya = "surya-quarry-2825";
        private const string Kaveri = "kaveri-samrat-3528", Sahyadri = "sahyadri-ghat-3723", Indus = "indus-colossal-4230";
        private static readonly string[] Trucks = { Deccan, Vindhya, Surya, Kaveri, Sahyadri, Indus };
        private static readonly CargoKind[] Kinds = (CargoKind[])Enum.GetValues(typeof(CargoKind));

        private static OffroadMap map;
        private static OffroadMap Map => map ??= OffroadMap.Read(File.ReadAllBytes("Assets/_Project/Models/Terrain/offroad.bytes"));
        private static TruckModelFile Model(string truck) => TruckModelFile.Read(File.ReadAllBytes($"Assets/_Project/Models/Trucks/{truck}.bytes"));
        private static HeavyTruckSpec Spec(string truck) => Model(truck).Spec;

        private static CargoLoad Load(CargoKind kind, HeavyTruckSpec spec, float kg = 0f)
        {
            var load = new CargoLoad(kind, spec.ratedCargoKg, spec.bay);
            load.Add(kg);
            return load;
        }

        // ----- the load itself -----

        [Test]
        public void EveryTruck_TakesItsRatedLoad_OfEveryMaterial()
        {
            foreach (string truck in Trucks)
            foreach (CargoKind kind in Kinds)
            {
                HeavyTruckSpec spec = Spec(truck);
                CargoLoad load = Load(kind, spec, spec.ratedCargoKg);
                Assert.That(load.Kg, Is.EqualTo(spec.ratedCargoKg).Within(1f), $"{truck} {kind}");
                Assert.That(load.Volume, Is.EqualTo(load.Kg / CargoMaterial.Of(kind).Density).Within(0.01f));
                load.Add(1e6f);
                Assert.That(load.Kg, Is.LessThanOrEqualTo(spec.ratedCargoKg * CargoLoad.HardLimit + 1f), "capacity");
                Assert.That(load.Volume, Is.LessThanOrEqualTo(4f * spec.bay.halfWidth * spec.bay.halfLength * spec.bay.wallHeight + 0.01f), "the box is full");
                Assert.That(load.Add(500f), Is.EqualTo(0f));
            }
        }

        [Test]
        public void Presets_FitAsSand_AndOverloadIsAnOverload()
        {
            foreach (string truck in Trucks)
            {
                HeavyTruckSpec spec = Spec(truck);
                foreach (LoadPreset preset in spec.loads)
                {
                    float kg = Load(CargoKind.Sand, spec, preset.cargoKg).Kg;
                    if (preset.cargoKg <= spec.ratedCargoKg) Assert.That(kg, Is.EqualTo(preset.cargoKg).Within(1f), truck + " " + preset.label);
                    else Assert.That(kg, Is.GreaterThan(spec.ratedCargoKg * 1.2f), truck + " " + preset.label);
                }
            }
        }

        [Test]
        public void Balance_IsTheWeightedMean_AndBrokenGoodsLeaveInProportion()
        {
            CargoLoad load = Load(CargoKind.Bricks, Spec(Deccan));
            load.Add(1000f, 0.5f, 1f);
            load.Add(3000f, -0.1f, -1f);
            Assert.That(load.OffsetX, Is.EqualTo(0.05f).Within(0.001f));
            Assert.That(load.OffsetZ, Is.EqualTo(-0.5f).Within(0.001f));
            load.Shake(0.02f, 6f, 0f, 5f, 1f);
            float broken = load.Broken, kg = load.Kg;
            Assert.That(broken, Is.GreaterThan(1f));
            CargoAmount taken = load.Take(kg / 4f);
            Assert.That(taken.Broken, Is.EqualTo(broken / 4f).Within(0.01f));
            Assert.That(load.Broken, Is.EqualTo(broken * 0.75f).Within(0.01f));
            Assert.That(load.Kg, Is.EqualTo(kg * 0.75f).Within(0.1f));
        }

        [Test]
        public void CentreOfMass_RisesWithTheHeap_AndSwingsBackWithTheBody()
        {
            HeavyTruckSpec spec = Spec(Vindhya);
            CargoLoad half = Load(CargoKind.Sand, spec, spec.ratedCargoKg / 2f), full = Load(CargoKind.Sand, spec, spec.ratedCargoKg);
            Assert.That(full.CentreOfMass.Y, Is.GreaterThan(half.CentreOfMass.Y + 0.1f));
            Assert.That(Load(CargoKind.Soil, spec, 15000f).CentreOfMass.Y, Is.GreaterThan(Load(CargoKind.Rocks, spec, 15000f).CentreOfMass.Y), "light cargo stands higher");
            Vec3 down = full.CentreOfMass;
            full.Pour(0.0001f, 0.8f);
            Assert.That(full.CentreOfMass.Y, Is.GreaterThan(down.Y + 1f));
            Assert.That(full.CentreOfMass.Z, Is.LessThan(down.Z - 0.4f));
        }

        [Test]
        public void CalmDriving_LosesNothing_RoughDrivingSpillsAndBreaks()
        {
            var lost = new Dictionary<CargoKind, float>();
            foreach (CargoKind kind in Kinds)
            {
                HeavyTruckSpec spec = Spec(Vindhya);
                CargoLoad load = Load(kind, spec, 15000f);
                for (int i = 0; i < 3000; i++) load.Shake(0.02f, 1f + 0.2f * (float)Math.Sin(i * 0.4), 0.2f * (float)Math.Sin(i * 0.05), 11f, 1f);
                Assert.That(load.Kg, Is.EqualTo(15000f), kind + " calm");
                Assert.That(load.Broken, Is.EqualTo(0f));
                for (int i = 0; i < 500; i++) load.Shake(0.02f, 1f + 0.9f * (float)Math.Sin(i * 0.4), 0.5f * (float)Math.Sin(i * 0.1), 9f, 1f);
                Console.WriteLine($"     {kind}: 10 rough seconds: {load.Lost:0} kg fell off, {load.Broken:0} kg broke");
                Assert.That(load.Lost, Is.GreaterThan(0f), kind + " rough");
                Assert.That(load.Broken > 50f, Is.EqualTo(CargoMaterial.Of(kind).Brittle > 0f), kind + " breakage");
                Assert.That(load.Kg + load.Lost, Is.EqualTo(15000f).Within(0.5f), "nothing vanishes");
                lost[kind] = load.Lost;
            }
            Assert.That(lost[CargoKind.Sand] > lost[CargoKind.Rocks] && lost[CargoKind.Rocks] > lost[CargoKind.Cement]);
        }

        [Test]
        public void Wind_Corners_Crashes_AndRollOver_CostCargo()
        {
            HeavyTruckSpec spec = Spec(Deccan);
            CargoLoad sand = Load(CargoKind.Sand, spec, 9400f), gravel = Load(CargoKind.Gravel, spec, 9400f);
            for (int i = 0; i < 500; i++) { sand.Shake(0.02f, 1f, 0f, 20f, 1f); gravel.Shake(0.02f, 1f, 0f, 20f, 1f); }
            Assert.That(sand.Lost, Is.GreaterThan(20f), "wind takes sand");
            Assert.That(gravel.Lost, Is.EqualTo(0f), "but not gravel");

            for (int i = 0; i < 200; i++) gravel.Shake(0.02f, 1f, -0.45f, 10f, 1f);
            Assert.That(gravel.OffsetX, Is.GreaterThan(0.05f), "turning left pushes the heap to the right");

            CargoLoad bricks = Load(CargoKind.Bricks, spec, 9000f);
            Assert.That(bricks.Hit(1f).Broken, Is.EqualTo(0f), "a nudge does nothing");
            CargoAmount crash = bricks.Hit(8f);
            Assert.That(crash.Broken > 500f && crash.Kg > 0f && crash.Kg % 40f < 0.01f, "a crash breaks bricks and throws whole pieces");

            CargoLoad toppled = Load(CargoKind.Gravel, spec, 9000f);
            for (int i = 0; i < 250; i++) toppled.Shake(0.02f, 0f, 1f, 0f, 0f);
            Assert.That(toppled.Kg, Is.LessThan(2000f), "a truck on its side empties itself");
        }

        [Test]
        public void TippedBody_EmptiesAboveTheSlideAngle_AndComesDown()
        {
            foreach (CargoKind kind in Kinds)
            {
                HeavyTruckSpec spec = Spec(Surya);
                CargoMaterial material = CargoMaterial.Of(kind);
                CargoLoad load = Load(kind, spec, spec.ratedCargoKg);
                for (int i = 0; i < 200; i++) load.Pour(0.02f, (material.SlideAngle - 1f) / 57.3f);
                Assert.That(load.Kg, Is.EqualTo(spec.ratedCargoKg), kind + " stays put below its slide angle");

                var body = new TipBody();
                body.Toggle();
                float time = 0f, kg = 0f, broken = 0f, highest = 0f;
                while ((body.Raising || body.Share > 0f) && time < 60f)
                {
                    CargoAmount part = body.Step(0.02f, load, 0f);
                    kg += part.Kg;
                    broken += part.Broken;
                    highest = Math.Max(highest, body.Angle);
                    time += 0.02f;
                }
                Console.WriteLine($"     {kind}: tipped in {time:0.0} s, up to {highest * 57.3f:0} degrees");
                Assert.That(time, Is.InRange(6f, 25f));
                Assert.That(load.Kg, Is.EqualTo(0f));
                Assert.That(kg, Is.EqualTo(spec.ratedCargoKg).Within(1f));
                Assert.That(broken / kg, Is.EqualTo(material.TipLoss).Within(0.002f));
                Assert.That(load.TipAngle, Is.EqualTo(0f));
            }
        }

        // ----- payment -----

        [Test]
        public void Settlement_PaysForGoodCargo_AndFinesOverload()
        {
            HaulReceipt Pay(float good, float heaviest, float time) => HaulJob.Settle(9000f, 45000f, 200f, good, 9400f, heaviest, time);
            HaulReceipt exact = Pay(9000f, 9000f, 100f);
            Assert.That(exact.Accepted && exact.Base == 45000f && exact.Bonus == 8100f && exact.Fine == 0f && exact.Extra == 0f);
            Assert.That(Pay(9000f, 9000f, 300f).Total, Is.EqualTo(45000f), "late: no bonus");
            Assert.That(Pay(8100f, 9000f, 100f).Total, Is.EqualTo(40500f), "90% is paid at 90%");
            HaulReceipt shortfall = Pay(7000f, 9000f, 100f);
            Assert.That(!shortfall.Accepted && shortfall.MissingKg == 2000f && shortfall.Total == 0f);
            HaulReceipt little = Pay(9900f, 9900f, 300f), much = Pay(12600f, 12600f, 300f);
            Assert.That(little.Extra, Is.EqualTo(2300f).Within(100f));
            Assert.That(little.Fine, Is.EqualTo(0f));
            Assert.That(much.Fine, Is.GreaterThan(much.Extra), "a big overload costs more than it earns");
        }

        [Test]
        public void ShortOrder_NeedsAnotherTrip()
        {
            HeavyTruckSpec spec = Spec(Deccan);
            var job = new HaulJob(HaulOrder.All[0], spec.ratedCargoKg, 500f);
            job.Took(9000f);
            job.FinishLoading();
            job.Unload(new CargoAmount(5000f, 0f), true);
            job.Unload(new CargoAmount(3000f, 0f), false);
            Assert.That(job.Check().Accepted, Is.False);
            Assert.That(job.Loaded || job.Done, Is.False);
            Assert.That(job.Goal, Is.EqualTo(job.Order.From));
            Assert.That(job.Wasted, Is.EqualTo(3000f));
            Assert.That(job.LostOnTheWay, Is.EqualTo(1000f));

            CargoLoad load = Load(CargoKind.Sand, spec);
            var work = new LoadingWork(load, job, new List<Vec3> { default }, false);
            while (!work.Finished) work.Step(0.02f);
            Assert.That(load.Kg, Is.EqualTo(4000f).Within(1f), "only what is missing");
            job.Unload(load.Take(load.Kg), true);
            Assert.That(job.Check().Accepted && job.Done);
        }

        [Test]
        public void Loading_CanBeStopped_AndOverfilledOneBucketAtATime()
        {
            HeavyTruckSpec spec = Spec(Deccan);
            var job = new HaulJob(HaulOrder.All[0], spec.ratedCargoKg, 500f);
            CargoLoad load = Load(CargoKind.Sand, spec);
            var points = new List<Vec3> { default };
            var work = new LoadingWork(load, job, points, false);
            work.Step(2f);
            work.Stop();
            while (!work.Finished) work.Step(0.02f);
            float bucket = load.Kg;
            Assert.That(bucket, Is.InRange(1000f, 4000f), "one bucket");
            for (int i = 0; i < 20; i++)
            {
                work = new LoadingWork(load, job, points, true);
                while (!work.Finished) work.Step(0.02f);
            }
            Assert.That(load.Kg, Is.EqualTo(load.MaxKg).Within(1f));
            Assert.That(job.Taken, Is.EqualTo(load.Kg).Within(1f));
        }

        // ----- the digger -----

        [Test]
        public void DiggerArm_ReachesWhereItShould_WithoutJumps()
        {
            foreach (bool pallet in new[] { false, true })
            {
                var arm = new DiggerArm(5.6f, -5.6f) { Pallet = pallet };
                Assert.That(arm.TryRest(out _));
                ArmPose last = default;
                for (int i = 0; i <= 200; i++)
                {
                    Assert.That(arm.TryWork(i / 200f, -7f, 3f, 2.9f, out ArmPose pose), $"in reach at {i / 200f}");
                    if (i > 0) Assert.That(Math.Abs(pose.Yaw - last.Yaw) + Math.Abs(pose.Boom - last.Boom) + Math.Abs(pose.Stick - last.Stick), Is.LessThan(0.12f), "moves smoothly");
                    last = pose;
                    if (i == 116) // dropping: the pin is over the target and above the wall
                    {
                        double r = DiggerArm.ShoulderZ + DiggerArm.Boom * Math.Cos(pose.Boom) + DiggerArm.Stick * Math.Cos(pose.Boom + pose.Stick);
                        double y = DiggerArm.ShoulderY + DiggerArm.Boom * Math.Sin(pose.Boom) + DiggerArm.Stick * Math.Sin(pose.Boom + pose.Stick);
                        Assert.That(r * Math.Sin(pose.Yaw), Is.EqualTo(-7.0).Within(0.05));
                        Assert.That(r * Math.Cos(pose.Yaw), Is.EqualTo(3.0).Within(0.05));
                        Assert.That(y, Is.EqualTo(2.9 + (pallet ? 2.1 : 1.5)).Within(0.02));
                    }
                }
            }
            Assert.That(DiggerArm.TryReach(8f, 0f, out _, out _), Is.False);
        }

        [Test]
        public void Yards_AreLevel_AndEveryOrderHasBoth()
        {
            Assert.That(Map.Yards.Select(y => y.Id).OrderBy(i => i).ToArray(), Is.EqualTo(new[] { "bhatta", "farm", "flyover", "hill", "marble", "pit", "school", "tower" }));
            foreach (HaulOrder order in HaulOrder.All)
                Assert.That(order.From != order.To && Map.Yards.Any(y => y.Id == order.From) && Map.Yards.Any(y => y.Id == order.To), order.Name);
            Assert.That(HaulOrder.All.Select(o => o.Kind).Distinct().Count(), Is.EqualTo(Kinds.Length), "every material is carried");
            foreach (OffroadMap.Yard yard in Map.Yards)
            {
                Assert.That(Math.Abs(Vec3.Dot(yard.Forward, yard.Out)), Is.LessThan(0.01f));
                if (Math.Abs(yard.Centre.X) > Map.Size / 2f || Math.Abs(yard.Centre.Z) > Map.Size / 2f) continue; // in the open world, see WorldTests
                for (float along = -HaulYard.ZoneHalfLength; along <= HaulYard.ZoneHalfLength; along += 1f)
                for (float across = -HaulYard.ZoneHalfWidth; across <= HaulYard.ZoneHalfWidth; across += 1f)
                {
                    Vec3 p = yard.Centre + yard.Forward * along + yard.Out * across;
                    Assert.That(HaulYard.Contains(yard, p));
                    Assert.That(Map.Height(p.X, p.Z), Is.EqualTo(yard.Centre.Y).Within(0.45f), $"{yard.Id} at {along}, {across}");
                }
                Map.NearestTrail(yard.Centre.X, yard.Centre.Z, out float away);
                Assert.That(away, Is.InRange(18f, 26f));
                Map.NearestTrail(yard.Centre.X + yard.Out.X * 5f, yard.Centre.Z + yard.Out.Z * 5f, out float further);
                Assert.That(further, Is.GreaterThan(away), "out points away from the trail");
            }
        }

        // ----- what the load does to the truck -----

        [TestCase(Deccan)] [TestCase(Indus)]
        public void Load_ChangesAcceleration_Braking_AndSprings(string truck)
        {
            HeavyTruckSpec spec = Spec(truck);
            float[] shares = { 0f, 0.5f, 1f, 1.35f }, toThirty = new float[4], stop = new float[4], spring = new float[4];
            for (int i = 0; i < 4; i++)
            {
                TruckRig rig = new TruckRig(0f, null, null, spec).Carry(Load(CargoKind.Sand, spec, spec.ratedCargoKg * shares[i])).Settle();
                spring[i] = rig.Truck.Wheels.Where(w => w.Drives).Average(w => w.Compression) * 100f;
                float start = rig.Time;
                rig.Controls.Throttle = 1f;
                while (rig.Kmh < 30f && rig.Time < 60f) rig.Run(TruckRig.Dt);
                toThirty[i] = rig.Time - start;
                while (rig.Kmh < 40f && rig.Time < 90f) rig.Run(TruckRig.Dt);
                rig.Controls = new TruckControls { Brake = 1f };
                float from = rig.Position.Z;
                while (rig.Velocity.Z > 0.05f) rig.Run(TruckRig.Dt);
                stop[i] = rig.Position.Z - from;
            }
            Console.WriteLine($"     {truck}, empty / half / full / over: 0-30 {string.Join(" / ", toThirty.Select(v => v.ToString("0.0")))} s, 40-0 {string.Join(" / ", stop.Select(v => v.ToString("0.0")))} m, rear springs {string.Join(" / ", spring.Select(v => v.ToString("0.0")))} cm");
            for (int i = 1; i < 4; i++)
            {
                Assert.That(toThirty[i], Is.GreaterThan(toThirty[i - 1] * 1.05f), "slower with more weight");
                Assert.That(spring[i], Is.GreaterThan(spring[i - 1] + 1f), "springs sink further");
            }
            Assert.That(stop[3], Is.GreaterThan(stop[2] * 1.08f), "an overloaded truck brakes later");
        }

        [Test]
        public void CargoOnOneSide_LoadsThoseWheels()
        {
            HeavyTruckSpec spec = Spec(Vindhya);
            var load = Load(CargoKind.Rocks, spec);
            load.Add(12000f, 0.45f, 0f);
            TruckRig rig = new TruckRig(0f, null, null, spec).Carry(load).Settle();
            float right = rig.Truck.Wheels.Where(w => w.X > 0f).Sum(w => w.Load), left = rig.Truck.Wheels.Where(w => w.X < 0f).Sum(w => w.Load);
            Assert.That(right, Is.GreaterThan(left * 1.3f));
            Assert.That(rig.Right.Y, Is.LessThan(-0.005f), "leans to the loaded side");
            Assert.That(rig.Up.Y, Is.GreaterThan(0.98f));
        }

        [Test]
        public void HeavyLoad_RollsFurther_InTheSameBend()
        {
            HeavyTruckSpec spec = Spec(Kaveri);
            float Lean(float kg)
            {
                TruckRig rig = new TruckRig(0f, null, null, spec).Carry(Load(CargoKind.Soil, spec, kg)).Settle();
                float most = 0f;
                rig.Run(20f, () =>
                {
                    rig.Controls.Throttle = rig.Truck.Speed < 8f ? 1f : 0f;
                    rig.Controls.Steer = rig.Time > 14f ? 0.45f : 0f;
                    most = Math.Max(most, Math.Abs(rig.Right.Y));
                });
                Assert.That(rig.Up.Y, Is.GreaterThan(0.95f));
                return most;
            }
            float empty = Lean(0f), full = Lean(spec.ratedCargoKg);
            Console.WriteLine($"     lean empty {Math.Asin(empty) * 57.3:0.0}, full {Math.Asin(full) * 57.3:0.0} degrees");
            Assert.That(full, Is.GreaterThan(empty * 1.3f));
        }

        // ----- whole jobs -----

        [TestCase(Deccan, 1)] [TestCase(Vindhya, 2)] [TestCase(Surya, 0)] [TestCase(Kaveri, 4)] [TestCase(Sahyadri, 3)] [TestCase(Indus, 5)]
        public void WholeJob_FromTheFirstBucketToThePayment(string truck, int order)
        {
            TruckModelFile model = Model(truck);
            var trip = new HaulPilot(Map, model, HaulOrder.All[order]);
            HaulReceipt receipt = trip.Run();
            HaulJob job = trip.Job;
            Console.WriteLine($"     {truck} {job.Order.Name}: {job.Taken / 1000f:0.0} t loaded, {job.Delivered / 1000f:0.0} t delivered, {job.LostOnTheWay:0} kg lost, {job.Spoilt:0} kg broken, {job.Time:0} s, Rs {receipt.Total:0}");
            Assert.That(receipt.Accepted, $"delivered {job.Delivered:0} of {job.Kg:0} kg");
            Assert.That(trip.Failure, Is.EqualTo(JobFailure.None));
            Assert.That(job.Taken, Is.EqualTo(job.Kg).Within(1f));
            Assert.That(job.Wasted, Is.EqualTo(0f), "all of it lands in the zone");
            Assert.That(job.LostOnTheWay, Is.LessThan(job.Taken * 0.1f), "careful driving keeps the load");
            Assert.That(trip.Cargo.Lost, Is.EqualTo(job.LostOnTheWay).Within(2f), "the books balance");
            Assert.That(trip.Cargo.Kg, Is.EqualTo(0f));
            Assert.That(receipt.Total, Is.EqualTo(receipt.Base + receipt.Bonus).Within(1f));
        }

        [Test]
        public void HurryingOverRocks_CostsMoreCargo()
        {
            float Lost(float pace)
            {
                var trip = new HaulPilot(Map, Model(Surya), HaulOrder.All[0], pace);
                trip.Run();
                Console.WriteLine($"     pace {pace}: {trip.Job.LostOnTheWay:0} kg of {trip.Job.Taken:0} lost in {trip.Job.Time:0} s");
                return trip.Job.LostOnTheWay;
            }
            Assert.That(Lost(1.5f), Is.GreaterThan(Lost(0.8f) * 1.5f));
        }
    }
}
