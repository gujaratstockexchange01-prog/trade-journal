using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    public enum VehicleKind { Car, Bus, Auto, Truck, Bike, Tempo, Tractor }

    /// <summary>
    /// Vehicles that drive the road network on the left, follow each other, slow for bends, turn at junctions and wait for the player.
    /// They exist only around the player: far ones are taken off the road and put back ahead.
    /// </summary>
    public sealed class TrafficFlow
    {
        public sealed class Vehicle
        {
            public VehicleKind Kind;
            public int Index;
            public bool OnRoad;
            public Vec3 Position, Forward;
            public float Speed, HalfLength;
            internal WorldMap.Edge Edge;
            internal float Distance, Wait, Still, Bold, Top;
            internal int Direction;
            internal Curve Turn;
            public bool Turning => Turn != null;
        }

        internal sealed class Curve { public Vec3 A, M, B; public float Share, Length; }

        /// <summary>The mix, in the order of the vehicle shapes in the art file.</summary>
        public static readonly VehicleKind[] Mix =
        {
            VehicleKind.Car, VehicleKind.Bus, VehicleKind.Auto, VehicleKind.Truck, VehicleKind.Car, VehicleKind.Bike, VehicleKind.Auto, VehicleKind.Car, VehicleKind.Tempo,
            VehicleKind.Bike, VehicleKind.Bus, VehicleKind.Tractor, VehicleKind.Car, VehicleKind.Truck, VehicleKind.Bike, VehicleKind.Car, VehicleKind.Auto, VehicleKind.Tempo
        };

        private const float Gone = 540f, Nearest = 230f, Farthest = 460f;
        private readonly WorldMap map;
        private readonly Random random;
        private readonly List<WorldMap.Edge> edges = new List<WorldMap.Edge>();
        private readonly float total;

        public Vehicle[] Vehicles { get; }

        public TrafficFlow(WorldMap world, int seed)
        {
            map = world;
            random = new Random(seed);
            foreach (WorldMap.Edge e in map.Edges)
                if (e.Road.Paved) { edges.Add(e); total += e.Length; }
            Vehicles = new Vehicle[Mix.Length];
            for (int i = 0; i < Mix.Length; i++)
                Vehicles[i] = new Vehicle { Kind = Mix[i], Index = i, Forward = new Vec3(0f, 0f, 1f), HalfLength = HalfLengthOf(Mix[i]), Top = TopKmh(Mix[i]) / 3.6f };
        }

        public static float HalfLengthOf(VehicleKind kind) => kind switch
        {
            VehicleKind.Bus => 5f, VehicleKind.Truck => 4.6f, VehicleKind.Tempo => 2.6f, VehicleKind.Tractor => 2.4f, VehicleKind.Bike => 1f, _ => 2f
        };

        private static float TopKmh(VehicleKind kind) => kind switch
        {
            VehicleKind.Auto => 27f, VehicleKind.Car => 58f, VehicleKind.Bus => 46f, VehicleKind.Bike => 45f, VehicleKind.Tractor => 20f, VehicleKind.Truck => 42f, _ => 44f
        };

        private static float Trim(WorldMap.Edge e) => e.Road.Class == RoadClass.Highway ? 20f : 13f;

        /// <summary>The lane of a vehicle, in metres to the left of the middle of the road.</summary>
        private static float Lane(Vehicle v, float distance)
        {
            float width = v.Edge.Road.Width(distance);
            return Math.Min(v.Edge.Road.Class != RoadClass.Highway ? width / 2f : v.Top < 12f ? 6.6f : 3.2f + v.Index % 2 * 3.4f, width - 2.2f);
        }

        private static Vec3 LanePoint(Vehicle v, float distance, out Vec3 travel)
        {
            Vec3 at = v.Edge.Road.At(distance, Lane(v, distance) * v.Direction, out travel);
            travel *= v.Direction;
            return at;
        }

        private void Sit(Vehicle v)
        {
            Vec3 at = LanePoint(v, v.Distance, out Vec3 travel);
            Place(v, at, travel);
        }

        private void Place(Vehicle v, Vec3 at, Vec3 travel)
        {
            at.Y = map.Height(at.X, at.Z);
            v.Position = at;
            v.Forward = new Vec3(travel.X, (map.Height(at.X + travel.X * 2f, at.Z + travel.Z * 2f) - at.Y) / 2f, travel.Z).Normalized;
        }

        private float Next() => (float)random.NextDouble();

        private void Enter(Vehicle v, Vec3 player, float from, float to)
        {
            for (int attempt = 0; attempt < 24; attempt++)
            {
                float pick = Next() * total;
                WorldMap.Edge edge = edges[edges.Count - 1];
                foreach (WorldMap.Edge e in edges)
                    if ((pick -= e.Length) <= 0f) { edge = e; break; }
                float margin = Trim(edge) + 6f;
                if (edge.Length < margin * 2f + 5f) continue;
                v.Edge = edge;
                v.Distance = edge.From + margin + Next() * (edge.Length - margin * 2f);
                v.Direction = Next() < 0.5f ? 1 : -1;
                v.Turn = null;
                float away = Flat(LanePoint(v, v.Distance, out _) - player);
                if (away < from || away > to) continue;
                Sit(v);
                bool free = true;
                foreach (Vehicle o in Vehicles) free &= o == v || !o.OnRoad || Flat(o.Position - v.Position) > 14f + o.HalfLength + v.HalfLength;
                if (!free) continue;
                v.OnRoad = true;
                v.Speed = v.Top * 0.6f;
                v.Wait = v.Still = v.Bold = 0f;
                return;
            }
        }

        /// <summary>Chooses the road after the junction ahead and a smooth curve into its left lane.</summary>
        private void Leave(Vehicle v)
        {
            WorldMap.Edge was = v.Edge;
            int node = v.Direction > 0 ? was.B : was.A, choices = 0;
            foreach (WorldMap.Edge e in map.EdgesAt(node)) if (e != was && e.Road.Paved) choices++;
            Vec3 a = LanePoint(v, v.Distance, out Vec3 ta);
            if (choices == 0) v.Direction = -v.Direction;
            else
            {
                int pick = (int)(Next() * choices);
                foreach (WorldMap.Edge e in map.EdgesAt(node))
                    if (e != was && e.Road.Paved && pick-- == 0) v.Edge = e;
                v.Direction = v.Edge.A == node ? 1 : -1;
            }
            v.Distance = v.Direction > 0 ? v.Edge.From + Trim(v.Edge) : v.Edge.To - Trim(v.Edge);
            Vec3 b = LanePoint(v, v.Distance, out Vec3 tb), m = (a + b) * 0.5f;
            float cross = ta.X * tb.Z - ta.Z * tb.X;
            if (Math.Abs(cross) > 0.25f)
            {
                float k = ((b.X - a.X) * tb.Z - (b.Z - a.Z) * tb.X) / cross;
                if (k > 0f && k < 60f) m = a + ta * k;
            }
            v.Turn = new Curve { A = a, M = m, B = b, Length = Math.Max(1f, Flat(m - a) + Flat(b - m)) };
        }

        /// <summary>Moves everything on. Vehicles with an index of `active` or more leave the road once they are out of sight.</summary>
        public void Step(float dt, Vec3 player, Vec3 playerForward, int active)
        {
            foreach (Vehicle v in Vehicles)
            {
                if (v.OnRoad)
                {
                    float away = Flat(v.Position - player);
                    if (away > Gone || (v.Index >= active && away > 200f)) v.OnRoad = false;
                }
                if (!v.OnRoad)
                {
                    if (v.Index < active && Next() < dt * 2f) Enter(v, player, Nearest, Farthest);
                    continue;
                }
                Move(v, dt, player, playerForward);
            }
        }

        private void Move(Vehicle v, float dt, Vec3 player, Vec3 playerForward)
        {
            float gap = 60f;
            bool byPlayer = false;
            Vehicle blocker = null;
            v.Bold = Math.Max(0f, v.Bold - dt);
            if (v.Bold <= 0f)
                foreach (Vehicle o in Vehicles)
                    if (o != v && o.OnRoad) Look(o.Position, o.Forward, o.HalfLength, 1.9f, o);
            Look(player, playerForward, 4.6f, 2.5f, null);

            float top = Math.Min(v.Top, v.Edge.Road.Speed * 1.05f);
            if (v.Turn != null) top = Math.Min(top, 5.5f);
            else
            {
                v.Edge.Road.At(v.Distance, 0f, out Vec3 here);
                v.Edge.Road.At(v.Distance + v.Direction * 16f, 0f, out Vec3 there);
                float bend = (float)Math.Acos(MathUtil.Clamp(Vec3.Dot(here, there), -1f, 1f)) / 16f;
                float left = (v.Direction > 0 ? v.Edge.To - v.Distance : v.Distance - v.Edge.From) - Trim(v.Edge);
                top = Math.Min(top, (float)Math.Min(Math.Sqrt(2.4f / Math.Max(bend, 0.003f)), Math.Sqrt(30f + 5f * Math.Max(0f, left))));
            }
            v.Wait = Math.Max(0f, v.Wait - dt);
            float want = v.Wait > 0f ? 0f : top * MathUtil.Clamp((gap - 3f) / (8f + v.Speed * 1.4f), 0f, 1f);
            v.Speed = want < v.Speed ? Math.Max(want, v.Speed - 7f * dt) : Math.Min(want, v.Speed + 1.8f * dt);

            // Two vehicles waiting for each other: one goes, the other lets it.
            v.Still = v.Speed < 0.3f && !byPlayer && v.Wait <= 0f && !(blocker != null && blocker.Bold > 0f) ? v.Still + dt : 0f;
            if (v.Still > 5f) { v.Bold = 4f; v.Still = 0f; }

            if (v.Turn != null)
            {
                Curve c = v.Turn;
                c.Share += v.Speed * dt / c.Length;
                float k = Math.Min(1f, c.Share), i = 1f - k;
                Vec3 at = c.A * (i * i) + c.M * (2f * i * k) + c.B * (k * k), along = (c.M - c.A) * i + (c.B - c.M) * k;
                along.Y = 0f;
                Place(v, at, along.Length > 0.01f ? along.Normalized : new Vec3(v.Forward.X, 0f, v.Forward.Z).Normalized);
                if (k >= 1f) v.Turn = null;
                return;
            }
            v.Distance += v.Speed * v.Direction * dt;
            float first = v.Edge.From + Trim(v.Edge), last = v.Edge.To - Trim(v.Edge);
            bool end = v.Direction > 0 ? v.Distance > last : v.Distance < first;
            if (end) v.Distance = v.Direction > 0 ? last : first;
            Sit(v);
            if (end) Leave(v);

            void Look(Vec3 at, Vec3 forward, float halfLength, float wide, Vehicle other)
            {
                Vec3 d = at - v.Position;
                float ahead = d.X * v.Forward.X + d.Z * v.Forward.Z, across = Math.Abs(d.X * v.Forward.Z - d.Z * v.Forward.X);
                if (ahead < 0f || ahead > 46f || across > wide + ahead * 0.02f) return; // the one in front never waits for the one behind
                if (forward.X * v.Forward.X + forward.Z * v.Forward.Z < -0.3f && ahead > 15f) return; // oncoming
                float free = ahead - halfLength - v.HalfLength;
                if (free >= gap) return;
                gap = free;
                byPlayer = other == null;
                blocker = other;
            }
        }

        /// <summary>After a jump: vehicles start around the new place.</summary>
        public void Gather(Vec3 player, int active)
        {
            foreach (Vehicle v in Vehicles) v.OnRoad = false;
            foreach (Vehicle v in Vehicles) if (v.Index < active) Enter(v, player, 45f, 420f);
        }

        /// <summary>A hit makes a vehicle stand still for a while.</summary>
        public void Hold(Vehicle v, float seconds)
        {
            v.Speed = 0f;
            v.Wait = Math.Max(v.Wait, seconds);
        }

        /// <summary>Puts one vehicle on a road and takes the others off.</summary>
        public void PlaceAlone(Vehicle v, string road, float distance, int direction)
        {
            foreach (Vehicle o in Vehicles) o.OnRoad = false;
            v.Edge = Array.Find(map.Edges, e => e.Road.Id == road && distance >= e.From && distance <= e.To);
            v.Distance = distance;
            v.Direction = direction;
            v.Turn = null;
            v.OnRoad = true;
            v.Speed = v.Wait = v.Still = v.Bold = 0f;
            Sit(v);
        }

        /// <summary>Distance from the middle of the road the vehicle is on, positive to its own left.</summary>
        public float OffsetOf(Vehicle v) => Lane(v, v.Distance);

        private static float Flat(Vec3 v) => (float)Math.Sqrt(v.X * v.X + v.Z * v.Z);
    }
}
