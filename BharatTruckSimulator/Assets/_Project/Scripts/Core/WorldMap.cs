using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BharatTruck.Core
{
    public enum RoadClass { Highway, StateRoad, VillageRoad, GravelRoad, Trail }
    public enum PlaceKind { Fuel, Workshop, Garage, Village, Town, View, LoadingYard, Site }

    /// <summary>
    /// The open world baked by Tools/world/export.js: land, roads, junctions, places, built things and plants.
    /// Coordinates are metres from the centre of the off-road map, which fills a square hole in this land; both share one height scale.
    /// </summary>
    public sealed class WorldMap
    {
        public const float Shoulder = 5f;
        /// <summary>Strips across a road: shoulder, left half, right half, shoulder. Sides are counted from the right.</summary>
        public const int Strips = 4;

        public sealed class Road
        {
            /// <summary>Empty for the short pieces of paving that fill the corners of junctions; those are not part of the network.</summary>
            public string Id, Name;
            public RoadClass Class;
            public bool Closed;
            public float Spacing;
            public float[] X, Z, HalfWidth;
            /// <summary>Five heights per point: right edge of the shoulder, right edge, middle, left edge, left edge of the shoulder.</summary>
            public float[] Y;
            /// <summary>Bits 0 to 3: strips left out from here to the next point. Bit 4: planted median.</summary>
            public byte[] Flags;

            public int Points => X.Length;
            public float Length => (Points - 1) * Spacing;
            public bool Paved => Class <= RoadClass.VillageRoad;
            /// <summary>Usual speed of traffic, m/s.</summary>
            public float Speed => Class switch
            {
                RoadClass.Highway => 21f, RoadClass.StateRoad => 14f, RoadClass.VillageRoad => 11f, RoadClass.GravelRoad => 7f, _ => 4.5f
            };
            public SurfaceType Surface => Paved ? SurfaceType.Asphalt : Class == RoadClass.GravelRoad ? SurfaceType.Gravel : SurfaceType.Dirt;

            /// <summary>Distance from the middle of the road to one of the five heights; positive is left.</summary>
            public float Offset(int point, int across) => across switch
            {
                0 => -HalfWidth[point] - Shoulder, 1 => -HalfWidth[point], 2 => 0f, 3 => HalfWidth[point], _ => HalfWidth[point] + Shoulder
            };

            private Vec3[] forwards;

            /// <summary>Level forward direction at a point.</summary>
            public Vec3 Forward(int point)
            {
                if (forwards != null) return forwards[point];
                var all = new Vec3[Points];
                for (int i = 0; i < all.Length; i++) all[i] = Between(i);
                forwards = all;
                return all[point];
            }

            private Vec3 Between(int point)
            {
                int last = Points - 1, a = point - 1, b = point + 1;
                if (Closed) { if (a < 0) a = last - 1; if (b > last) b = 1; }
                else { a = Math.Max(0, a); b = Math.Min(last, b); }
                return new Vec3(X[b] - X[a], 0f, Z[b] - Z[a]).Normalized;
            }

            /// <summary>The point at a distance along the road, `side` metres to the left. Height is that of the middle.</summary>
            public Vec3 At(float distance, float side, out Vec3 forward)
            {
                int i = Locate(distance, out float t);
                Vec3 f = Forward(i), g = Forward(i + 1);
                forward = new Vec3(f.X + (g.X - f.X) * t, 0f, f.Z + (g.Z - f.Z) * t).Normalized;
                return new Vec3(X[i] + (X[i + 1] - X[i]) * t - forward.Z * side, Y[i * 5 + 2] + (Y[i * 5 + 7] - Y[i * 5 + 2]) * t,
                    Z[i] + (Z[i + 1] - Z[i]) * t + forward.X * side);
            }

            public float Width(float distance)
            {
                int i = Locate(distance, out float t);
                return HalfWidth[i] + (HalfWidth[i + 1] - HalfWidth[i]) * t;
            }

            private int Locate(float distance, out float share)
            {
                if (Closed) { distance %= Length; if (distance < 0f) distance += Length; }
                float f = MathUtil.Clamp(distance / Spacing, 0f, Points - 1.001f);
                share = f - (int)f;
                return (int)f;
            }
        }

        /// <summary>A stretch of road between two junctions. On a closed road To can lie beyond its length.</summary>
        public sealed class Edge
        {
            public int Index;
            public Road Road;
            public int A, B;
            public float From, To;
            public float Length => To - From;
        }

        public sealed class Place
        {
            public PlaceKind Kind;
            public string Name, Yard;
            /// <summary>Not written on the map: a second name for a place close by.</summary>
            public bool Quiet;
            public Vec3 Position;
        }

        public struct Thing { public int Shape; public float X, Z, Heading, Radius; }
        public struct Plant { public int Kind; public float X, Z, Size; }
        /// <summary>A position on the road network.</summary>
        public struct Spot { public Edge Edge; public float Distance, Away; }

        private const float RoadCell = 64f, PieceCell = 16.5f;
        private float[] heights;
        private readonly Dictionary<int, List<int>> roadGrid = new Dictionary<int, List<int>>(), pieceGrid = new Dictionary<int, List<int>>();
        private List<Edge>[] links;

        /// <summary>Cells per side of the land, and of one streamed square.</summary>
        public int Cells { get; private set; }
        public int SquareCells { get; private set; }
        public int Squares => Cells / SquareCells;
        public float CellSize { get; private set; }
        public float SquareSize => CellSize * SquareCells;
        public float Size => Cells * CellSize;
        public float MinX { get; private set; }
        public float MinZ { get; private set; }
        public float LowestHeight { get; private set; }
        public Road[] Roads { get; private set; }
        public string[] Nodes { get; private set; }
        public Edge[] Edges { get; private set; }
        public Place[] Places { get; private set; }
        public string[] ShapeNames { get; private set; }
        /// <summary>Built things and plants by square: row * Squares + column.</summary>
        public Thing[][] Things { get; private set; }
        public Plant[][] Plants { get; private set; }
        /// <summary>The off-road map in the middle. Its ground is used where it lies.</summary>
        public OffroadMap Valley { get; set; }

        public static WorldMap Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BTW1") throw new InvalidDataException("Not a world map.");
                var map = new WorldMap { Cells = r.ReadInt32(), SquareCells = r.ReadInt32(), CellSize = r.ReadSingle(), MinX = r.ReadSingle(), MinZ = r.ReadSingle() };
                map.LowestHeight = r.ReadSingle();
                float range = r.ReadSingle();
                map.heights = new float[(map.Cells + 1) * (map.Cells + 1)];
                for (int i = 0; i < map.heights.Length; i++) map.heights[i] = map.LowestHeight + r.ReadUInt16() / 65535f * range;

                map.Roads = new Road[r.ReadInt32()];
                for (int i = 0; i < map.Roads.Length; i++) map.Roads[i] = ReadRoad(r);
                map.Nodes = new string[r.ReadInt32()];
                for (int i = 0; i < map.Nodes.Length; i++) map.Nodes[i] = Text(r);
                map.Edges = new Edge[r.ReadInt32()];
                for (int i = 0; i < map.Edges.Length; i++)
                    map.Edges[i] = new Edge { Index = i, Road = map.Roads[r.ReadByte()], A = r.ReadByte(), B = r.ReadByte(), From = r.ReadSingle(), To = r.ReadSingle() };
                map.Places = new Place[r.ReadInt32()];
                for (int i = 0; i < map.Places.Length; i++)
                    map.Places[i] = new Place
                    {
                        Kind = (PlaceKind)r.ReadByte(), Name = Text(r), Yard = Text(r), Quiet = r.ReadByte() != 0,
                        Position = new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle())
                    };
                map.ShapeNames = new string[r.ReadInt32()];
                for (int i = 0; i < map.ShapeNames.Length; i++) map.ShapeNames[i] = Text(r);

                var things = new List<Thing>[map.Squares * map.Squares];
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var t = new Thing { Shape = r.ReadUInt16(), X = r.ReadSingle(), Z = r.ReadSingle(), Heading = r.ReadSingle(), Radius = r.ReadSingle() };
                    (things[map.SquareAt(t.X, t.Z)] ??= new List<Thing>()).Add(t);
                }
                var plants = new List<Plant>[things.Length];
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var p = new Plant { Kind = r.ReadByte(), X = r.ReadSingle(), Z = r.ReadSingle(), Size = r.ReadSingle() };
                    (plants[map.SquareAt(p.X, p.Z)] ??= new List<Plant>()).Add(p);
                }
                map.Things = Array.ConvertAll(things, l => l?.ToArray() ?? Array.Empty<Thing>());
                map.Plants = Array.ConvertAll(plants, l => l?.ToArray() ?? Array.Empty<Plant>());
                map.IndexRoads();
                return map;
            }
        }

        private static string Text(BinaryReader r) => Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));

        private static Road ReadRoad(BinaryReader r)
        {
            var road = new Road { Id = Text(r), Name = Text(r), Class = (RoadClass)r.ReadByte(), Closed = r.ReadByte() != 0, Spacing = r.ReadSingle() };
            int n = r.ReadInt32();
            road.X = new float[n]; road.Z = new float[n]; road.HalfWidth = new float[n]; road.Y = new float[n * 5]; road.Flags = new byte[n];
            for (int i = 0; i < n; i++)
            {
                road.X[i] = r.ReadSingle();
                road.Z[i] = r.ReadSingle();
                road.HalfWidth[i] = r.ReadSingle();
                for (int k = 0; k < 5; k++) road.Y[i * 5 + k] = r.ReadSingle();
                road.Flags[i] = r.ReadByte();
            }
            return road;
        }

        // ----- squares -----

        public int Column(float x) => Math.Max(0, Math.Min(Squares - 1, (int)Math.Floor((x - MinX) / SquareSize)));
        public int Row(float z) => Math.Max(0, Math.Min(Squares - 1, (int)Math.Floor((z - MinZ) / SquareSize)));
        public int SquareAt(float x, float z) => Row(z) * Squares + Column(x);
        public bool Contains(float x, float z) => x > MinX && z > MinZ && x < MinX + Size && z < MinZ + Size;
        public float CornerHeight(int column, int row) => heights[row * (Cells + 1) + column];

        /// <summary>True for a land cell that the off-road map covers.</summary>
        public bool CellInValley(int column, int row) =>
            Valley != null && InValley(MinX + (column + 0.5f) * CellSize, MinZ + (row + 0.5f) * CellSize);

        public bool InValley(float x, float z) => Valley != null && Math.Abs(x) < Valley.Size * 0.5f && Math.Abs(z) < Valley.Size * 0.5f;

        // ----- ground -----

        /// <summary>Height of the bare land, off-road map included.</summary>
        public float LandHeight(float x, float z)
        {
            if (InValley(x, z)) return Valley.Height(x, z);
            float u = MathUtil.Clamp((x - MinX) / CellSize, 0f, Cells - 0.001f), v = MathUtil.Clamp((z - MinZ) / CellSize, 0f, Cells - 0.001f);
            int i = (int)v * (Cells + 1) + (int)u;
            u -= (int)u;
            v -= (int)v;
            float a = heights[i], b = heights[i + 1], c = heights[i + Cells + 1], d = heights[i + Cells + 2];
            return u > v ? a + u * (b - a) + v * (d - b) : a + v * (c - a) + u * (d - c);
        }

        /// <summary>Height of what a tyre meets: land or road, whichever is higher.</summary>
        public float Height(float x, float z) => HeightAndSurface(x, z, out _);

        public SurfaceType SurfaceAt(float x, float z)
        {
            HeightAndSurface(x, z, out SurfaceType surface);
            return surface;
        }

        public float HeightAndSurface(float x, float z, out SurfaceType surface)
        {
            float height = LandHeight(x, z);
            surface = InValley(x, z) ? Valley.SurfaceAt(x, z) : SurfaceType.Dirt;
            int key = Key(x, z, PieceCell);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!pieceGrid.TryGetValue(key + dz * 4096 + dx, out List<int> list)) continue;
                foreach (int packed in list)
                {
                    Road road = Roads[packed >> 16];
                    int i = packed & 0xffff;
                    float px = x - road.X[i], pz = z - road.Z[i];
                    if (px * px + pz * pz > 260f) continue;
                    if (OnPiece(road, i, x, z, out float y, out int strip) && y > height)
                    {
                        height = y;
                        surface = strip == 0 || strip == 3 ? SurfaceType.Dirt : road.Surface;
                    }
                }
            }
            return height;
        }

        /// <summary>Is the point on the piece of road between points i and i + 1, on a strip that is there?</summary>
        private static bool OnPiece(Road road, int i, float x, float z, out float y, out int strip)
        {
            Vec3 f = road.Forward(i), g = road.Forward(i + 1);
            float bx = x - road.X[i], bz = z - road.Z[i], cx = x - road.X[i + 1], cz = z - road.Z[i + 1];
            float start = bx * f.X + bz * f.Z, end = -(cx * g.X + cz * g.Z); // distances from the two cross-sections
            y = 0f;
            strip = 0;
            if (start < 0f || end <= 0f) return false;
            float t = start / (start + end), side = (bz * f.X - bx * f.Z) * (1f - t) + (cz * g.X - cx * g.Z) * t;
            float width = road.HalfWidth[i] + (road.HalfWidth[i + 1] - road.HalfWidth[i]) * t;
            if (Math.Abs(side) > width + Shoulder) return false;
            strip = side < -width ? 0 : side < 0f ? 1 : side < width ? 2 : 3;
            if ((road.Flags[i] >> strip & 1) != 0) return false;
            float across = strip switch { 0 => (side + width + Shoulder) / Shoulder, 1 => (side + width) / width, 2 => side / width, _ => (side - width) / Shoulder };
            float near = road.Y[i * 5 + strip] + (road.Y[i * 5 + strip + 1] - road.Y[i * 5 + strip]) * across;
            float far = road.Y[i * 5 + 5 + strip] + (road.Y[i * 5 + 6 + strip] - road.Y[i * 5 + 5 + strip]) * across;
            y = near + (far - near) * t;
            return true;
        }

        private static int Key(float x, float z, float cell) => ((int)Math.Floor(z / cell) + 2048) * 4096 + (int)Math.Floor(x / cell) + 2048;

        private void IndexRoads()
        {
            for (int r = 0; r < Roads.Length; r++)
            for (int i = 0; i < Roads[r].Points; i++)
            {
                if (Roads[r].Id != "") Add(roadGrid, RoadCell);
                if (i + 1 < Roads[r].Points && (Roads[r].Flags[i] & 15) != 15) Add(pieceGrid, PieceCell);

                void Add(Dictionary<int, List<int>> grid, float cell)
                {
                    int key = Key(Roads[r].X[i], Roads[r].Z[i], cell);
                    if (!grid.TryGetValue(key, out List<int> list)) grid[key] = list = new List<int>();
                    list.Add(r << 16 | i);
                }
            }
            links = new List<Edge>[Nodes.Length];
            for (int i = 0; i < links.Length; i++) links[i] = new List<Edge>();
            foreach (Edge e in Edges)
            {
                links[e.A].Add(e);
                links[e.B].Add(e);
            }
        }

        /// <summary>Pieces of road that start in a square: road index and point.</summary>
        public void PiecesIn(int square, List<(Road road, int point)> found)
        {
            found.Clear();
            foreach (Road road in Roads)
                for (int i = 0; i + 1 < road.Points; i++)
                    if ((road.Flags[i] & 15) != 15 && SquareAt(road.X[i], road.Z[i]) == square) found.Add((road, i));
        }

        // ----- network -----

        public IReadOnlyList<Edge> EdgesAt(int node) => links[node];

        /// <summary>The place on the network closest to a point.</summary>
        public Spot Locate(float x, float z)
        {
            Road best = null;
            int point = 0;
            float least = float.MaxValue;
            int key = Key(x, z, RoadCell);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
                if (roadGrid.TryGetValue(key + dz * 4096 + dx, out List<int> list))
                    foreach (int packed in list) Take(Roads[packed >> 16], packed & 0xffff);
            if (least > RoadCell * RoadCell)
                foreach (Road road in Array.FindAll(Roads, r => r.Id != ""))
                    for (int i = 0; i < road.Points; i++) Take(road, i);

            Vec3 f = best.Forward(point);
            float along = MathUtil.Clamp((x - best.X[point]) * f.X + (z - best.Z[point]) * f.Z, -best.Spacing, best.Spacing);
            float distance = point * best.Spacing + along;
            if (best.Closed) distance = (distance + best.Length) % best.Length;
            else distance = MathUtil.Clamp(distance, 0f, best.Length);
            Vec3 at = best.At(distance, 0f, out _);
            float away = (float)Math.Sqrt((at.X - x) * (at.X - x) + (at.Z - z) * (at.Z - z));
            return new Spot { Edge = EdgeOf(best, ref distance), Distance = distance, Away = away };

            void Take(Road road, int i)
            {
                float d = (road.X[i] - x) * (road.X[i] - x) + (road.Z[i] - z) * (road.Z[i] - z);
                if (d >= least) return;
                least = d;
                best = road;
                point = i;
            }
        }

        private Edge EdgeOf(Road road, ref float distance)
        {
            Edge closest = null;
            float gap = float.MaxValue;
            foreach (Edge e in Edges)
            {
                if (e.Road != road) continue;
                float d = road.Closed && distance < e.From ? distance + road.Length : distance;
                float outside = Math.Max(0f, Math.Max(e.From - d, d - e.To));
                if (outside >= gap) continue;
                gap = outside;
                closest = e;
            }
            if (road.Closed && distance < closest.From) distance += road.Length;
            distance = MathUtil.Clamp(distance, closest.From, closest.To);
            return closest;
        }

        /// <summary>The quickest way between two places on the network.</summary>
        public RoutePlan Route(Spot from, Spot to)
        {
            int n = Nodes.Length;
            var time = new float[n];
            var before = new int[n];
            var leg = new RoutePlan.Leg[n];
            var done = new bool[n];
            for (int i = 0; i < n; i++) { time[i] = float.MaxValue; before[i] = -1; }
            float speed = from.Edge.Road.Speed;
            Reach(from.Edge.A, (from.Distance - from.Edge.From) / speed, -1, new RoutePlan.Leg(from.Edge, from.Distance, from.Edge.From));
            Reach(from.Edge.B, (from.Edge.To - from.Distance) / speed, -1, new RoutePlan.Leg(from.Edge, from.Distance, from.Edge.To));
            for (;;)
            {
                int next = -1;
                for (int i = 0; i < n; i++) if (!done[i] && time[i] < float.MaxValue && (next < 0 || time[i] < time[next])) next = i;
                if (next < 0) break;
                done[next] = true;
                foreach (Edge e in links[next])
                {
                    if (e == from.Edge) continue;
                    bool ahead = e.A == next;
                    Reach(ahead ? e.B : e.A, time[next] + e.Length / e.Road.Speed, next, ahead ? new RoutePlan.Leg(e, e.From, e.To) : new RoutePlan.Leg(e, e.To, e.From));
                }
            }

            Edge goal = to.Edge;
            float viaA = time[goal.A] == float.MaxValue ? float.MaxValue : time[goal.A] + (to.Distance - goal.From) / goal.Road.Speed;
            float viaB = time[goal.B] == float.MaxValue ? float.MaxValue : time[goal.B] + (goal.To - to.Distance) / goal.Road.Speed;
            float direct = from.Edge == goal ? Math.Abs(to.Distance - from.Distance) / speed : float.MaxValue;
            var legs = new List<RoutePlan.Leg>();
            if (direct <= Math.Min(viaA, viaB)) legs.Add(new RoutePlan.Leg(goal, from.Distance, to.Distance));
            else
            {
                bool a = viaA <= viaB;
                legs.Add(new RoutePlan.Leg(goal, a ? goal.From : goal.To, to.Distance));
                for (int node = a ? goal.A : goal.B; node >= 0; node = before[node]) legs.Insert(0, leg[node]);
            }
            return new RoutePlan(legs);

            void Reach(int node, float t, int via, RoutePlan.Leg way)
            {
                if (done[node] || t >= time[node]) return;
                time[node] = t;
                before[node] = via;
                leg[node] = way;
            }
        }

        /// <summary>The closest place of a kind within reach, or null.</summary>
        public Place NearPlace(float x, float z, PlaceKind kind, float reach)
        {
            Place best = null;
            foreach (Place p in Places)
            {
                if (p.Kind != kind) continue;
                float d = (float)Math.Sqrt((p.Position.X - x) * (p.Position.X - x) + (p.Position.Z - z) * (p.Position.Z - z));
                if (d >= reach) continue;
                reach = d;
                best = p;
            }
            return best;
        }

        /// <summary>A place in the left lane close to a spot, facing along the road or against it.</summary>
        public Vec3 LanePose(Spot spot, bool forwards, out Vec3 forward)
        {
            Road road = spot.Edge.Road;
            float distance = road.Closed ? spot.Distance : MathUtil.Clamp(spot.Distance, 8f, road.Length - 8f);
            float side = road.Class == RoadClass.Highway ? Math.Min(5f, road.Width(distance) - 2.6f) : road.Class == RoadClass.Trail ? 0f : 2.3f;
            Vec3 at = road.At(distance, forwards ? side : -side, out forward), ahead = road.At(distance + 3f, 0f, out _), behind = road.At(distance - 3f, 0f, out _);
            forward = new Vec3(forward.X, (ahead.Y - behind.Y) / 6f, forward.Z).Normalized;
            if (!forwards) forward *= -1f;
            at.Y = Height(at.X, at.Z) + 0.12f;
            return at;
        }
    }
}
