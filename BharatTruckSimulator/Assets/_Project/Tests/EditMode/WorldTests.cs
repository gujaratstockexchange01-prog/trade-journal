using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Checks the open world: land and road surface, route finding, traffic, services, and trips through all of it.</summary>
    public sealed class WorldTests
    {
        private const string Folder = "Assets/_Project/Models/", Trucks = Folder + "Trucks/";
        private static WorldMap map;
        private static WorldArt art;

        internal static WorldMap Map
        {
            get
            {
                if (map != null) return map;
                map = WorldMap.Read(File.ReadAllBytes(Folder + "World/world.bytes"));
                map.Valley = OffroadMap.Read(File.ReadAllBytes(Folder + "Terrain/offroad.bytes"));
                return map;
            }
        }

        private static WorldArt Art => art ??= WorldArt.Read(File.ReadAllBytes(Folder + "World/art.bytes"));
        private static HeavyTruckSpec Spec(string truck) => TruckModelFile.Read(File.ReadAllBytes(Trucks + truck + ".bytes")).Spec;
        private static WorldMap.Place Place(string name) => Map.Places.First(p => p.Name == name);
        private static WorldMap.Road Road(string id) => Map.Roads.First(r => r.Id == id);

        [Test]
        public void World_HasEverythingTheStageAsksFor()
        {
            Assert.That(Map.Size, Is.EqualTo(4960f).Within(1f));
            foreach ((PlaceKind kind, int least) in new[] { (PlaceKind.Fuel, 4), (PlaceKind.Workshop, 3), (PlaceKind.Garage, 2), (PlaceKind.Village, 5), (PlaceKind.Town, 1), (PlaceKind.LoadingYard, 3), (PlaceKind.Site, 3) })
                Assert.That(Map.Places.Count(p => p.Kind == kind), Is.GreaterThanOrEqualTo(least), kind.ToString());
            Assert.That(Map.Roads.Select(r => r.Class).Distinct().Count(), Is.EqualTo(5), "highway to trail");
            Assert.That(Map.Roads.Sum(r => r.Length), Is.GreaterThan(20000f));
            float top = Road("ring").Y.Max(), foot = Road("ring").Y.Min();
            Assert.That(top - foot, Is.GreaterThan(100f), "a mountain road");
            Assert.That(Map.Things.Sum(t => t.Length), Is.GreaterThan(1000));
            foreach (WorldMap.Place p in Map.Places.Where(p => p.Yard != ""))
                Assert.That(Map.Valley.Yards.Any(y => y.Id == p.Yard), p.Name);
        }

        [Test]
        public void Art_HasAShapeForEverything()
        {
            foreach (string name in Map.ShapeNames) Assert.That(Art.Find(name), Is.Not.Null, name);
            for (int kind = 0; kind < WorldArt.PlantKinds; kind++)
            {
                int near = Art.Find(WorldArt.PlantName(kind, false)).Colours.Length, far = Art.Find(WorldArt.PlantName(kind, true)).Colours.Length;
                Assert.That(far, Is.LessThan(near), "far plants are simpler");
            }
            for (int i = 0; i < TrafficFlow.Mix.Length; i++)
            {
                float length = Art.Find(WorldArt.VehicleName(i)).Points.Max(p => p.Z);
                Assert.That(length, Is.EqualTo(TrafficFlow.HalfLengthOf(TrafficFlow.Mix[i])).Within(1f), "vehicle " + i + " is a " + TrafficFlow.Mix[i]);
            }
            Assert.That(Art.Shapes.SelectMany(s => s.Colours).Max(), Is.LessThan(Art.Colours));
        }

        /// <summary>One square is one mesh for the ground and one for what is built: both stay small, and so does all that is loaded at once.</summary>
        [Test]
        public void Squares_StayWithinTheBudgetOfAPhone()
        {
            var built = Map.Things.Select(l => l.Sum(t => Art.Find(Map.ShapeNames[t.Shape]).Colours.Length)).ToArray();
            var pieces = new List<(WorldMap.Road, int)>();
            int busiest = 0, mostRoad = 0;
            for (int s = 0; s < built.Length; s++)
            {
                Map.PiecesIn(s, pieces);
                mostRoad = Math.Max(mostRoad, pieces.Count);
                int around = 0; // triangles within the reach of buildings
                for (int dz = -4; dz <= 4; dz++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int column = s % Map.Squares + dx, row = s / Map.Squares + dz;
                    if (dx * dx + dz * dz <= 16 && column >= 0 && row >= 0 && column < Map.Squares && row < Map.Squares) around += built[row * Map.Squares + column];
                }
                busiest = Math.Max(busiest, around);
            }
            Console.WriteLine($"     fullest square {built.Max()} triangles, busiest place {busiest}, most road pieces {mostRoad}, plants in a square {Map.Plants.Max(p => p.Length)}");
            Assert.That(built.Max(), Is.LessThan(20000));
            Assert.That(busiest, Is.LessThan(150000));
            Assert.That(Map.Plants.Max(p => p.Length), Is.LessThan(60));
        }

        [Test]
        public void Valley_FitsItsHoleInTheLand()
        {
            WorldMap bare = WorldMap.Read(File.ReadAllBytes(Folder + "World/world.bytes")); // without the valley
            float half = Map.Valley.Size / 2f, worst = 0f;
            for (float t = -half; t <= half; t += 0.5f)
                foreach ((float x, float z) in new[] { (t, -half), (t, half), (-half, t), (half, t) })
                    worst = Math.Max(worst, Math.Abs(bare.LandHeight(x, z) - Map.Valley.LandHeight(x, z)));
            Console.WriteLine($"     seam {worst * 100f:0.0} cm");
            Assert.That(worst, Is.LessThan(0.03f));
        }

        [Test]
        public void Valley_KeepsItsOwnGround()
        {
            foreach (OffroadMap.Stone stone in Map.Valley.Stones)
                Assert.That(Map.LandHeight(stone.X, stone.Z), Is.EqualTo(Map.Valley.Height(stone.X, stone.Z)).Within(0.001f), "stones are felt");
        }

        /// <summary>The scene builds its road meshes from these corners; the tyres must find the same road there.</summary>
        [Test]
        public void RoadCorners_LieWhereTheRoadIsFelt()
        {
            int all = 0, wrong = 0;
            foreach (WorldMap.Road road in Map.Roads.Where(r => r.Id != ""))
                for (int i = 1; i + 1 < road.Points; i++)
                {
                    if ((road.Flags[i] & 15) != 0 || (road.Flags[i - 1] & 15) != 0) continue;
                    Vec3 f = road.Forward(i);
                    for (int across = 0; across < 5; across++)
                    {
                        float side = road.Offset(i, across) * 0.99f;
                        float felt = Map.Height(road.X[i] - f.Z * side, road.Z[i] + f.X * side);
                        all++;
                        if (Math.Abs(felt - road.Y[i * 5 + across]) > 0.12f) wrong++;
                    }
                }
            Console.WriteLine($"     {all} corners, {wrong} off");
            Assert.That(all, Is.GreaterThan(10000));
            Assert.That(wrong, Is.LessThan(all * 0.01f));
        }

        /// <summary>Along every lane of every road: always on the road, never a step, never too steep.</summary>
        [Test]
        public void Roads_AreSmoothAndUnbroken()
        {
            foreach (WorldMap.Road road in Map.Roads.Where(r => r.Id != ""))
            {
                float jump = 0f, steep = 0f, jumpAt = 0f;
                int off = 0, all = 0;
                foreach (float share in new[] { -0.8f, -0.4f, 0.4f, 0.8f })
                {
                    float before = float.NaN;
                    for (float s = 1f; s < road.Length - 1f; s += 0.5f)
                    {
                        Vec3 p = road.At(s, share * road.Width(s), out _);
                        if (road.Class == RoadClass.Trail && Map.InValley(p.X, p.Z)) { before = float.NaN; continue; } // has its own test
                        float y = Map.HeightAndSurface(p.X, p.Z, out SurfaceType surface);
                        all++;
                        if (surface != road.Surface && !(surface == SurfaceType.Asphalt)) off++;
                        if (!float.IsNaN(before))
                        {
                            if (Math.Abs(y - before) > jump) { jump = Math.Abs(y - before); jumpAt = s; }
                        }
                        before = y;
                        Vec3 q = road.At(s + 8f, share * road.Width(s), out _);
                        steep = Math.Max(steep, Math.Abs(Map.Height(q.X, q.Z) - y) / 8f);
                    }
                }
                Console.WriteLine($"     {road.Id}: {road.Length:0} m, step {jump * 100f:0} cm at {jumpAt:0}, steepest {steep * 100f:0}%, off the surface {100f * off / all:0.0}%");
                Assert.That(jump, Is.LessThan(0.13f), road.Id + " has a step");
                Assert.That(steep, Is.LessThan(0.2f), road.Id);
                Assert.That(off, Is.LessThan(all * 0.02f), road.Id + " has holes");
            }
        }

        [Test]
        public void Routes_ConnectAllPlaces_WithoutGaps()
        {
            foreach (WorldMap.Place a in Map.Places)
            foreach (WorldMap.Place b in Map.Places)
            {
                if (a == b) continue;
                RoutePlan plan = Map.Route(Map.Locate(a.Position.X, a.Position.Z), Map.Locate(b.Position.X, b.Position.Z));
                List<Vec3> line = plan.Trace(5f);
                for (int i = 1; i < line.Count; i++)
                    Assert.That((line[i] - line[i - 1]).Length, Is.LessThan(12f), $"{a.Name} to {b.Name}");
                float crow = (a.Position - b.Position).Length;
                Assert.That(plan.Length, Is.GreaterThan(crow - 90f).And.LessThan(9000f), $"{a.Name} to {b.Name}");
            }
        }

        [Test]
        public void Route_IsTheQuickest_AndTurnsAreCalledRight()
        {
            // Against every way of up to six roads, tried one by one.
            WorldMap.Spot from = Map.Locate(Place("Sonpur").Position.X, Place("Sonpur").Position.Z), to = Map.Locate(Place("Devgarh").Position.X, Place("Devgarh").Position.Z);
            float Time(RoutePlan p) => p.Legs.Sum(l => l.Length / l.Edge.Road.Speed);
            float best = float.MaxValue;
            void Try(int node, float time, HashSet<int> seen)
            {
                if (time >= best || !seen.Add(node)) return;
                if (node == to.Edge.A) best = Math.Min(best, time + (to.Distance - to.Edge.From) / to.Edge.Road.Speed);
                if (node == to.Edge.B) best = Math.Min(best, time + (to.Edge.To - to.Distance) / to.Edge.Road.Speed);
                foreach (WorldMap.Edge e in Map.EdgesAt(node)) Try(e.A == node ? e.B : e.A, time + e.Length / e.Road.Speed, new HashSet<int>(seen));
            }
            Try(from.Edge.A, (from.Distance - from.Edge.From) / from.Edge.Road.Speed, new HashSet<int>());
            Try(from.Edge.B, (from.Edge.To - from.Distance) / from.Edge.Road.Speed, new HashSet<int>());
            RoutePlan plan = Map.Route(from, to);
            Assert.That(Time(plan), Is.EqualTo(best).Within(0.5f));

            // Northwards on Dakshin Marg the highway behind lies south; from there, west is left when going south.
            WorldMap.Road dakshin = Road("dakshin"), highway = Road("nh48");
            float middle = dakshin.Length / 2f;
            Vec3 start = dakshin.At(middle, 0f, out _), end = dakshin.At(dakshin.Length, 0f, out _);
            float join = Enumerable.Range(0, highway.Points).OrderBy(i => (highway.X[i] - end.X) * (highway.X[i] - end.X) + (highway.Z[i] - end.Z) * (highway.Z[i] - end.Z)).First() * highway.Spacing;
            Assert.That(end.Z, Is.LessThan(start.Z), "heads south");
            foreach (float along in new[] { -400f, 400f })
            {
                Vec3 goal = highway.At(join + along, 0f, out _);
                RoutePlan way = Map.Route(Map.Locate(start.X, start.Z), Map.Locate(goal.X, goal.Z));
                RoutePlan.Turn turn = way.Turns()[0];
                Assert.That(turn.Side, Is.EqualTo(goal.X > end.X ? RoutePlan.Side.Left : RoutePlan.Side.Right), "going south, east is on the left");
                Assert.That(turn.Onto, Is.SameAs(highway));
                dakshin.At(middle, 0f, out Vec3 forward);
                StringAssert.StartsWith(goal.X > end.X ? "LEFT IN" : "RIGHT IN", way.Advice(forward, 0f));
                StringAssert.StartsWith("WRONG WAY", way.Advice(forward * -1f, 0f));
            }
        }

        private const string Deccan = "deccan-hauler-1615", Vindhya = "vindhya-titan-2520", Surya = "surya-quarry-2825";
        private const string Kaveri = "kaveri-samrat-3528", Sahyadri = "sahyadri-ghat-3723", Indus = "indus-colossal-4230";

        /// <summary>Between them these trips use every road, every way out of the valley and every truck.</summary>
        [TestCase(Deccan, 0f, "S>J2>J1>J8")] [TestCase(Kaveri, 1f, "J2>J4>K>E")] [TestCase(Vindhya, 1f, "J4>J5>J6")] [TestCase(Indus, 0.6f, "W>J8>J6")]
        [TestCase(Surya, 1f, "J6>N>W")] [TestCase(Sahyadri, 1f, "K>J5>K>E")] [TestCase(Deccan, 1f, "A>B>S")]
        public void Trucks_CrossTheWholeNetwork(string truck, float share, string way)
        {
            HeavyTruckSpec spec = Spec(truck);
            Vec3[] stops = way.Split('>').Select(NodePoint).ToArray();
            float metres = 0f, seconds = 0f;
            for (int i = 1; i < stops.Length; i++)
            {
                var pilot = new WorldPilot(Map, spec, spec.ratedCargoKg * share, stops[i - 1], stops[i]);
                pilot.Rig.ClearStats();
                pilot.Drive();
                metres += pilot.Plan.Length;
                seconds += pilot.Rig.Time;
                bool trail = pilot.Plan.Legs.Any(l => l.Edge.Road.Class == RoadClass.Trail);
                Console.WriteLine($"     {truck} {way.Split('>')[i - 1]}>{way.Split('>')[i]}: {pilot.Plan.Length:0} m by {string.Join(" ", pilot.Plan.Legs.Select(l => l.Edge.Road.Id).Distinct())}, {pilot.HighestKmh:0} km/h, wheels in the air {pilot.Rig.WheelLiftSeconds:0.0} s, peak {pilot.Rig.PeakVerticalG:0.00} g, off the edge {pilot.Widest:0.0} m");
                Assert.That(pilot.Widest, Is.LessThan(2.5f), "stays on the road");
                if (trail) continue;
                Assert.That(pilot.Rig.PeakVerticalG, Is.LessThan(2f), "no steps");
                Assert.That(pilot.Rig.WheelLiftSeconds, Is.LessThan(pilot.Rig.Time * 0.02f), "wheels on the ground");
            }
        }

        private static Vec3 NodePoint(string name)
        {
            int node = Array.IndexOf(Map.Nodes, name);
            WorldMap.Edge edge = Map.EdgesAt(node)[0];
            return edge.Road.At(edge.A == node ? edge.From : edge.To, 0f, out _);
        }

        [TestCase("J4")] [TestCase("J2")] [TestCase("J6")] [TestCase("S")] [TestCase("J8")]
        public void Traffic_KeepsLeft_KeepsApart_AndKeepsMoving(string junction)
        {
            var flow = new TrafficFlow(Map, 7);
            Vec3 player = NodePoint(junction) + new Vec3(300f, 0f, 14f), centre = NodePoint(junction), forward = new Vec3(0f, 0f, 1f);
            flow.Gather(centre, flow.Vehicles.Length);
            float moved = 0f, driven = 0f, longest = 0f, jump = 0f;
            int seen = 0, overlaps = 0, wrong = 0;
            var stood = new float[flow.Vehicles.Length];
            for (int step = 0; step < 6000; step++)
            {
                var before = flow.Vehicles.Select(v => (v.Position, v.OnRoad)).ToArray();
                flow.Step(0.05f, player, forward, flow.Vehicles.Length);
                foreach (TrafficFlow.Vehicle v in flow.Vehicles)
                {
                    if (!v.OnRoad || !before[v.Index].OnRoad) continue;
                    float d = (v.Position - before[v.Index].Position).Length;
                    if (d > 40f) continue; // came back somewhere else
                    jump = Math.Max(jump, d - v.Speed * 0.05f);
                    moved += d;
                    driven += 0.05f;
                    stood[v.Index] = v.Speed < 0.2f ? stood[v.Index] + 0.05f : 0f;
                    longest = Math.Max(longest, stood[v.Index]);
                    if (step % 20 != 0) continue;
                    seen++;
                    WorldMap.Spot spot = Map.Locate(v.Position.X, v.Position.Z);
                    Vec3 middle = spot.Edge.Road.At(spot.Distance, 0f, out _), off = v.Position - middle;
                    if (!v.Turning && (spot.Away > spot.Edge.Road.Width(spot.Distance) || off.Z * v.Forward.X - off.X * v.Forward.Z < 0.5f)) wrong++;
                    foreach (TrafficFlow.Vehicle o in flow.Vehicles)
                    {
                        if (o.Index >= v.Index || !o.OnRoad) continue;
                        Vec3 gap = o.Position - v.Position;
                        float along = Math.Abs(gap.X * v.Forward.X + gap.Z * v.Forward.Z), across = Math.Abs(gap.X * v.Forward.Z - gap.Z * v.Forward.X);
                        if (across < 1.5f && along < (o.HalfLength + v.HalfLength) * 0.8f) overlaps++;
                    }
                }
            }
            Console.WriteLine($"     {junction}: {seen / 300f:0.0} vehicles, {moved / driven * 3.6f:0} km/h, overlap {100f * overlaps / seen:0.00}%, on the wrong side {100f * wrong / seen:0.00}%, longest stop {longest:0} s, jump {jump:0.00} m");
            Assert.That(seen / 300f, Is.GreaterThan(6f));
            Assert.That(moved / driven * 3.6f, Is.GreaterThan(14f));
            Assert.That(overlaps, Is.LessThan(seen * 0.015f));
            Assert.That(wrong, Is.LessThanOrEqualTo(seen * 0.005f));
            Assert.That(longest, Is.LessThan(30f));
            Assert.That(jump, Is.LessThan(1.5f));
        }

        [Test]
        public void Traffic_WaitsBehindThePlayer()
        {
            var flow = new TrafficFlow(Map, 3);
            TrafficFlow.Vehicle bus = flow.Vehicles[1];
            flow.PlaceAlone(bus, "purab", 200f, 1);
            Vec3 player = Road("purab").At(290f, 2.6f, out Vec3 forward);
            float gap = 99f;
            for (int i = 0; i < 1000; i++)
            {
                flow.Step(0.02f, player, forward, 2);
                gap = Math.Min(gap, (bus.Position - player).Length - 4.6f - bus.HalfLength);
            }
            Assert.That(gap, Is.InRange(0.5f, 12f));
            Assert.That(bus.Speed, Is.LessThan(0.2f));
        }

        [Test]
        public void Care_FuelAndRepair()
        {
            TruckCare care = TruckCare.Fresh;
            Assert.That(care.Power, Is.EqualTo(1f));
            Assert.That(care.RefuelPrice(140f, 100000), Is.EqualTo(0), "full");
            for (int i = 0; i < 60 * 26; i++) care.Burn(1f, 1f);
            Assert.That(care.Fuel, Is.LessThan(0.5f), "26 minutes");
            care.Burn(60f, 1f);
            Assert.That(care.Power, Is.EqualTo(0.4f), "reserve");
            float tank = TruckCare.TankLitres(9600f);
            Assert.That(tank, Is.EqualTo(140f));
            int price = care.RefuelPrice(tank, 100000);
            Assert.That(price, Is.EqualTo(12600));
            int little = care.RefuelPrice(tank, 900);
            Assert.That(little, Is.EqualTo(900));
            care.Refuel(tank, little);
            Assert.That(care.Fuel, Is.EqualTo(10f / 140f * 100f).Within(0.1f));
            Assert.That(care.RefuelPrice(tank, 20), Is.EqualTo(0), "no money");
            care.Refuel(tank, care.RefuelPrice(tank, 100000));
            Assert.That(care.Fuel, Is.EqualTo(100f).Within(0.1f));

            care.Knock(1f);
            Assert.That(care.Condition, Is.EqualTo(100f), "a touch");
            for (int i = 0; i < 8; i++) care.Knock(8f);
            Assert.That(care.Condition, Is.LessThan(35f));
            Assert.That(care.Power, Is.EqualTo(0.65f));
            care.Repair(care.RepairPrice(100000));
            Assert.That(care.Condition, Is.EqualTo(100f).Within(0.1f));
        }

        [Test]
        public void ServicePlaces_AreLevel_AndClearOfThings()
        {
            foreach (WorldMap.Place p in Map.Places.Where(p => p.Kind <= PlaceKind.Garage))
            {
                float low = float.MaxValue, high = float.MinValue;
                for (float x = -5f; x <= 5f; x += 1f)
                for (float z = -5f; z <= 5f; z += 1f)
                {
                    float y = Map.Height(p.Position.X + x, p.Position.Z + z);
                    low = Math.Min(low, y);
                    high = Math.Max(high, y);
                }
                Assert.That(high - low, Is.LessThan(1f), p.Name);
                foreach (WorldMap.Thing t in Map.Things.SelectMany(l => l))
                    Assert.That(t.Radius == 0f || Math.Sqrt((t.X - p.Position.X) * (t.X - p.Position.X) + (t.Z - p.Position.Z) * (t.Z - p.Position.Z)) > t.Radius + 2.5f, p.Name + " is blocked by " + Map.ShapeNames[t.Shape]);
                Assert.That(Map.NearPlace(p.Position.X + 3f, p.Position.Z, p.Kind, 9f), Is.SameAs(p));
            }
        }

        [Test]
        public void WorldYards_AreNearlyLevel_BesideARoad()
        {
            OffroadMap.Yard[] yards = Map.Valley.Yards.Where(y => !Map.InValley(y.Centre.X, y.Centre.Z)).ToArray();
            Assert.That(yards.Length, Is.EqualTo(5));
            foreach (OffroadMap.Yard yard in yards)
            {
                float steep = 0f;
                for (float along = -HaulYard.ZoneHalfLength; along <= HaulYard.ZoneHalfLength; along += 1f)
                for (float across = -HaulYard.ZoneHalfWidth; across <= HaulYard.DiggerOut + 2f; across += 1f)
                {
                    Vec3 p = yard.Centre + yard.Forward * along + yard.Out * across;
                    foreach (Vec3 step in new[] { yard.Forward, yard.Out })
                        steep = Math.Max(steep, Math.Abs(Map.Height(p.X + step.X, p.Z + step.Z) - Map.Height(p.X, p.Z)));
                }
                float away = Map.Locate(yard.Centre.X, yard.Centre.Z).Away, further = Map.Locate(yard.Centre.X + yard.Out.X * 5f, yard.Centre.Z + yard.Out.Z * 5f).Away;
                Console.WriteLine($"     {yard.Id}: steepest {steep * 100f:0}%, {away:0} m from the road");
                Assert.That(steep, Is.LessThan(0.09f), yard.Id);
                Assert.That(away, Is.InRange(12f, 30f), yard.Id);
                Assert.That(further, Is.GreaterThan(away), "out points away from the road");
            }
        }

        [TestCase(6, Surya)] [TestCase(7, Indus)] [TestCase(8, Deccan)] [TestCase(9, Vindhya)]
        public void OpenWorldOrder_FromTheDiggerToThePayment(int order, string truck)
        {
            TruckModelFile model = TruckModelFile.Read(File.ReadAllBytes(Trucks + truck + ".bytes"));
            var trip = new HaulPilot(Map.Valley, model, HaulOrder.All[order], 1f, Map);
            HaulReceipt receipt = trip.Run();
            Console.WriteLine($"     {HaulOrder.All[order].Name} with {truck}: {trip.Job.Time:0} s, bonus until {trip.Job.BonusSeconds:0} s, {receipt.Share * 100f:0}% good, lost {trip.Job.LostOnTheWay:0} kg, Rs {receipt.Total:0}");
            Assert.That(receipt.Accepted, Is.True);
            Assert.That(receipt.Share, Is.GreaterThan(0.9f));
            Assert.That(trip.Failure, Is.EqualTo(JobFailure.None));
        }
    }
}
