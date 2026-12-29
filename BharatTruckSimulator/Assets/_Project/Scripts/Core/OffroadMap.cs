using System;
using System.IO;
using System.Text;

namespace BharatTruck.Core
{
    /// <summary>
    /// The off-road valley baked by Tools/terrain/export.js: heights, ground kinds, the trail and what lies on it.
    /// Coordinates are metres from the centre of the map; heights start at 0.
    /// </summary>
    public sealed class OffroadMap
    {
        public struct Section { public string Id; public SurfaceType Surface; public float From, To, HalfWidth; }
        public struct Puddle { public float X, Y, Z, Radius; }
        /// <summary>A flat stone set in the ground. Cos and Sin turn map axes into its own.</summary>
        public struct Stone { public float X, Z, HalfWidth, HalfLength, Height, Cos, Sin; }
        /// <summary>A boulder beside the trail, to be driven around.</summary>
        public struct Boulder { public float X, Z, Radius; }

        /// <summary>A level work yard beside the trail. Forward runs along the trail, Out points away from it; both are level.</summary>
        public struct Yard { public string Id; public Vec3 Centre, Forward, Out; }

        private const float StoneCell = 3f;
        private static readonly SurfaceType[] Kinds =
            { SurfaceType.Grass, SurfaceType.Dirt, SurfaceType.Broken, SurfaceType.Gravel, SurfaceType.Mud, SurfaceType.Rock, SurfaceType.Sand };

        private float[] heights;
        private SurfaceType[] kinds;
        private float[] trail; // x, z pairs
        private int[][] stoneGrid;
        private int stoneColumns;

        public int Resolution { get; private set; }
        public int Cells => Resolution - 1;
        public float Size { get; private set; }
        public float MaxHeight { get; private set; }
        public float TrailSpacing { get; private set; }
        public float TrailLength => (trail.Length / 2 - 1) * TrailSpacing;
        public Section[] Sections { get; private set; }
        public Puddle[] Puddles { get; private set; }
        public Stone[] Stones { get; private set; }
        public Boulder[] Boulders { get; private set; }
        public Yard[] Yards { get; private set; }

        public float CornerHeight(int column, int row) => heights[row * Resolution + column];
        public SurfaceType CellSurface(int column, int row) => kinds[row * Cells + column];

        public static OffroadMap Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BTL2") throw new InvalidDataException("Not an off-road map.");
                var map = new OffroadMap { Resolution = r.ReadInt32(), Size = r.ReadSingle(), MaxHeight = r.ReadSingle() };
                map.heights = new float[map.Resolution * map.Resolution];
                for (int i = 0; i < map.heights.Length; i++) map.heights[i] = r.ReadUInt16() / 65535f * map.MaxHeight;
                map.kinds = new SurfaceType[map.Cells * map.Cells];
                for (int i = 0; i < map.kinds.Length; i++) map.kinds[i] = Kinds[r.ReadByte()];
                map.TrailSpacing = r.ReadSingle();
                map.trail = new float[r.ReadInt32() * 2];
                for (int i = 0; i < map.trail.Length; i++) map.trail[i] = r.ReadSingle();
                map.Sections = new Section[r.ReadInt32()];
                for (int i = 0; i < map.Sections.Length; i++)
                    map.Sections[i] = new Section
                    {
                        Id = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())), Surface = Kinds[r.ReadByte()],
                        From = r.ReadSingle(), To = r.ReadSingle(), HalfWidth = r.ReadSingle()
                    };
                map.Puddles = new Puddle[r.ReadInt32()];
                for (int i = 0; i < map.Puddles.Length; i++)
                    map.Puddles[i] = new Puddle { X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Radius = r.ReadSingle() };
                map.Stones = new Stone[r.ReadInt32()];
                for (int i = 0; i < map.Stones.Length; i++)
                {
                    var s = new Stone { X = r.ReadSingle(), Z = r.ReadSingle(), HalfWidth = r.ReadSingle(), HalfLength = r.ReadSingle(), Height = r.ReadSingle() };
                    float angle = r.ReadSingle();
                    s.Cos = (float)Math.Cos(angle);
                    s.Sin = (float)Math.Sin(angle);
                    map.Stones[i] = s;
                }
                map.Boulders = new Boulder[r.ReadInt32()];
                for (int i = 0; i < map.Boulders.Length; i++)
                    map.Boulders[i] = new Boulder { X = r.ReadSingle(), Z = r.ReadSingle(), Radius = r.ReadSingle() };
                map.Yards = new Yard[r.ReadInt32()];
                for (int i = 0; i < map.Yards.Length; i++)
                    map.Yards[i] = new Yard
                    {
                        Id = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())),
                        Centre = new Vec3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle()),
                        Forward = new Vec3(r.ReadSingle(), 0f, r.ReadSingle()), Out = new Vec3(r.ReadSingle(), 0f, r.ReadSingle())
                    };
                map.IndexStones();
                return map;
            }
        }

        /// <summary>Height of the bare terrain, on the same triangles Unity's terrain collider uses.</summary>
        public float LandHeight(float x, float z)
        {
            int column = Cell(x, out float u), row = Cell(z, out float v);
            int i = row * Resolution + column;
            float a = heights[i], b = heights[i + 1], c = heights[i + Resolution], d = heights[i + Resolution + 1];
            return u > v ? a + u * (b - a) + v * (d - b) : a + v * (c - a) + u * (d - c);
        }

        /// <summary>Height of the ground a tyre meets, stones included.</summary>
        public float Height(float x, float z) => LandHeight(x, z) + StoneHeight(x, z);

        public SurfaceType SurfaceAt(float x, float z) =>
            StoneHeight(x, z) > 0.01f ? SurfaceType.Rock : LandSurface(x, z);

        public SurfaceType LandSurface(float x, float z) => CellSurface(Cell(x, out _), Cell(z, out _));

        public float StoneHeight(float x, float z)
        {
            int[] near = StoneCellAt(x, z);
            if (near == null) return 0f;
            float height = 0f;
            foreach (int i in near)
            {
                Stone s = Stones[i];
                float dx = x - s.X, dz = z - s.Z, a = (dx * s.Cos + dz * s.Sin) / s.HalfWidth, b = (dz * s.Cos - dx * s.Sin) / s.HalfLength;
                height = Math.Max(height, s.Height * Dome(a * a + b * b));
            }
            return height;
        }

        /// <summary>Profile of a stone: 1 in the middle, 0 at the rim. The argument is the squared share of its radius.</summary>
        public static float Dome(float q) => q < 1f ? (1f - q) * (1f + q * 0.6f) * (1f - q * q * 0.6f) : 0f;

        /// <summary>Depth of the water over the ground, 0 when dry.</summary>
        public float WaterDepth(float x, float y, float z)
        {
            foreach (Puddle p in Puddles)
                if ((p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < p.Radius * p.Radius * 1.8f) return Math.Max(0f, p.Y - y);
            return 0f;
        }

        /// <summary>Middle of the trail at a distance along it. Forward is level and one metre long.</summary>
        public Vec3 TrailPoint(float distance, out Vec3 forward)
        {
            float f = MathUtil.Clamp(distance / TrailSpacing, 0f, trail.Length / 2 - 1.001f);
            int i = (int)f * 2;
            float ax = trail[i], az = trail[i + 1], bx = trail[i + 2], bz = trail[i + 3], t = f - (int)f;
            forward = new Vec3(bx - ax, 0f, bz - az).Normalized;
            float x = ax + (bx - ax) * t, z = az + (bz - az) * t;
            return new Vec3(x, Height(x, z), z);
        }

        /// <summary>Distance along the trail of the point closest to x, z.</summary>
        public float NearestTrail(float x, float z, out float away)
        {
            int best = 0;
            float least = float.MaxValue;
            for (int i = 0; i < trail.Length; i += 2)
            {
                float d = (trail[i] - x) * (trail[i] - x) + (trail[i + 1] - z) * (trail[i + 1] - z);
                if (d < least) { least = d; best = i; }
            }
            away = (float)Math.Sqrt(least);
            return best / 2 * TrailSpacing;
        }

        public Yard YardOf(string id) => Array.Find(Yards, y => y.Id == id);

        public Section SectionAt(float distance)
        {
            foreach (Section s in Sections) if (distance < s.To) return s;
            return Sections[Sections.Length - 1];
        }

        /// <summary>Where to put a truck so that it stands along the slope and clears every stone and rut under it.</summary>
        public Vec3 ParkingPose(float distance, out Vec3 forward)
        {
            Vec3 at = TrailPoint(distance, out Vec3 level);
            const float front = 3f, rear = 3.5f, half = 1.2f;
            float slope = (LandHeight(at.X + level.X * front, at.Z + level.Z * front) - LandHeight(at.X - level.X * rear, at.Z - level.Z * rear)) / (front + rear);
            float highest = float.MinValue;
            for (float along = -rear; along <= front; along += 0.5f)
            for (float across = -half; across <= half; across += 0.4f)
                highest = Math.Max(highest, Height(at.X + level.X * along + level.Z * across, at.Z + level.Z * along - level.X * across) - slope * along);
            forward = new Vec3(level.X, slope, level.Z).Normalized;
            return new Vec3(at.X, highest + 0.05f, at.Z);
        }

        private int Cell(float metres, out float share)
        {
            float f = MathUtil.Clamp((metres / Size + 0.5f) * Cells, 0f, Cells - 0.001f);
            int i = (int)f;
            share = f - i;
            return i;
        }

        private int[] StoneCellAt(float x, float z)
        {
            int c = (int)((x + Size * 0.5f) / StoneCell), r = (int)((z + Size * 0.5f) / StoneCell);
            return c < 0 || r < 0 || c >= stoneColumns || r >= stoneColumns ? null : stoneGrid[r * stoneColumns + c];
        }

        private void IndexStones()
        {
            stoneColumns = (int)(Size / StoneCell) + 1;
            var lists = new System.Collections.Generic.List<int>[stoneColumns * stoneColumns];
            for (int i = 0; i < Stones.Length; i++)
            {
                Stone s = Stones[i];
                float reach = Math.Max(s.HalfWidth, s.HalfLength);
                int c0 = Column(s.X - reach), c1 = Column(s.X + reach), r0 = Column(s.Z - reach), r1 = Column(s.Z + reach);
                for (int r = r0; r <= r1; r++)
                for (int c = c0; c <= c1; c++)
                    (lists[r * stoneColumns + c] ??= new System.Collections.Generic.List<int>()).Add(i);
            }
            stoneGrid = Array.ConvertAll(lists, l => l?.ToArray());

            int Column(float metres) => Math.Max(0, Math.Min(stoneColumns - 1, (int)((metres + Size * 0.5f) / StoneCell)));
        }
    }
}
