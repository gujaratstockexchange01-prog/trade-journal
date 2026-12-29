using System;
using System.Collections.Generic;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Drives a truck along a route of the open world, in the left lane, on the real land and roads.</summary>
    internal sealed class WorldPilot
    {
        private readonly WorldMap map;
        private readonly List<Vec3> path = new List<Vec3>();
        public readonly TruckRig Rig;
        public readonly RoutePlan Plan;
        public float Widest, HighestKmh;

        public WorldPilot(WorldMap map, HeavyTruckSpec spec, float cargoKg, Vec3 from, Vec3 to)
        {
            this.map = map;
            Plan = map.Route(map.Locate(from.X, from.Z), map.Locate(to.X, to.Z));
            Path(map, Plan, path, 1f, Plan.Length);
            Vec3 a = path[0], b = path[3];
            Rig = new TruckRig(cargoKg, map.Height, (x, z) => Surface.Of(map.SurfaceAt(x, z)), spec, a.X, a.Z, (float)Math.Atan2(b.X - a.X, b.Z - a.Z), 0.1f).Settle();
        }

        /// <summary>Points every 2 m with the speed for them in y: slow in bends and on rough ground.</summary>
        public static void Path(WorldMap map, RoutePlan plan, List<Vec3> path, float pace, float until)
        {
            float gone = 0f;
            foreach (RoutePlan.Leg leg in plan.Legs)
            {
                WorldMap.Road road = leg.Edge.Road;
                for (float d = 0f; d < leg.Length && gone + d < until; d += 2f)
                {
                    float at = leg.From + d * leg.Direction, side = road.Class == RoadClass.Trail ? 0f : road.Class == RoadClass.Highway ? Math.Min(5f, road.Width(at) - 2.6f) : 2.3f;
                    Vec3 p = road.At(at, side * leg.Direction, out Vec3 f);
                    road.At(at + leg.Direction * 14f, 0f, out Vec3 g);
                    float bend = (float)Math.Acos(MathUtil.Clamp(Vec3.Dot(f, g), -1f, 1f)) / 14f;
                    float speed = road.Class switch { RoadClass.Highway => 18f, RoadClass.StateRoad => 13f, RoadClass.VillageRoad => 11f, RoadClass.GravelRoad => 8f, _ => TrailSpeed(p) };
                    path.Add(new Vec3(p.X, Math.Min(speed, (float)Math.Sqrt(1.7f / Math.Max(bend, 0.004f))) * pace, p.Z));
                }
                gone += leg.Length;
            }
            // Slow for the turn at a junction.
            for (int i = 3; i + 3 < path.Count; i++)
            {
                Vec3 a = path[i] - path[i - 3], b = path[i + 3] - path[i];
                if (Math.Abs(Math.Atan2(a.X * b.Z - a.Z * b.X, a.X * b.X + a.Z * b.Z)) > 0.6) path[i] = new Vec3(path[i].X, Math.Min(path[i].Y, 3.5f), path[i].Z);
            }

            float TrailSpeed(Vec3 p)
            {
                if (!map.InValley(p.X, p.Z)) return 5f;
                string section = map.Valley.SectionAt(map.Valley.NearestTrail(p.X, p.Z, out _)).Id;
                return section == "rock" ? 2.4f : 5f;
            }
        }

        public void Drive()
        {
            int next = 0;
            float still = 0f;
            while (next < path.Count - 3)
            {
                Vec3 position = Rig.Position;
                while (next < path.Count - 3 && Flat(path[next], position) < 6.5f + Rig.Truck.Speed * 0.5f) next++;
                float dx = path[next].X - position.X, dz = path[next].Z - position.Z;
                if (next < path.Count - 3 && dx * dx + dz * dz < 400f && dx * Rig.Forward.X + dz * Rig.Forward.Z < 0f) { next++; continue; } // passed beside it
                Assert.That(Rig.Time, Is.LessThan(1200f), $"arrives; now at {position.X:0}, {position.Z:0}");
                float error = (float)Math.Atan2(dx * Rig.Forward.Z - dz * Rig.Forward.X, dx * Rig.Forward.X + dz * Rig.Forward.Z), speed = path[next].Y;
                for (int i = next; i < Math.Min(path.Count, next + 30); i++) speed = Math.Min(speed, path[i].Y + (i - next) * 0.4f);
                Rig.Controls.Steer = MathUtil.Clamp(error * 2.2f, -1f, 1f);
                Rig.Controls.Throttle = Rig.Truck.Speed < speed ? 1f : 0f;
                Rig.Controls.Brake = MathUtil.Clamp((Rig.Truck.Speed - speed - 0.6f) * 0.35f, 0f, 1f);
                Rig.Run(0.06f);
                WorldMap.Spot spot = map.Locate(position.X, position.Z);
                Widest = Math.Max(Widest, spot.Away - spot.Edge.Road.Width(spot.Distance));
                HighestKmh = Math.Max(HighestKmh, Rig.Kmh);
                still = Math.Abs(Rig.Truck.Speed) < 0.25f ? still + 0.06f : 0f;
                Assert.That(still, Is.LessThan(8f), $"stuck on {spot.Edge.Road.Id} at {position.X:0}, {position.Z:0}");
                Assert.That(Rig.Up.Y, Is.GreaterThan(0.9f), $"leaning over on {spot.Edge.Road.Id} at {position.X:0}, {position.Z:0}");
            }
        }

        private static float Flat(Vec3 a, Vec3 b) => (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));
    }
}
