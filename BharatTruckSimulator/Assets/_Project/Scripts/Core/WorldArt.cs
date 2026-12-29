using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BharatTruck.Core
{
    /// <summary>Shapes of the open world baked by Tools/world/art.js: buildings, signs, plants and vehicles, coloured from one palette.</summary>
    public sealed class WorldArt
    {
        public const int PlantKinds = 7;

        /// <summary>A flat picture on a shape: part of the sign texture, size, centre and turn. It faces +z.</summary>
        public struct Sign { public float U0, V0, U1, V1, Width, Height, X, Y, Z, Turn; }

        public sealed class Shape
        {
            public string Name;
            /// <summary>Three corners per triangle.</summary>
            public Vec3[] Points;
            /// <summary>One palette entry per triangle.</summary>
            public int[] Colours;
            public Sign[] Signs;
        }

        private readonly Dictionary<string, Shape> byName = new Dictionary<string, Shape>();

        /// <summary>Red, green and blue bytes, one after another.</summary>
        public byte[] Palette { get; private set; }
        public int Colours => Palette.Length / 3;
        public IReadOnlyCollection<Shape> Shapes => byName.Values;
        public Shape Find(string name) => byName.TryGetValue(name, out Shape shape) ? shape : null;

        public static string PlantName(int kind, bool far) => "plant" + kind + (far ? "far" : "near");
        public static string VehicleName(int index) => "vehicle" + index;

        public static WorldArt Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data), Encoding.UTF8))
            {
                if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "BTA1") throw new InvalidDataException("Not a world art file.");
                var art = new WorldArt();
                art.Palette = r.ReadBytes(r.ReadInt32() * 3);
                for (int n = r.ReadInt32(); n > 0; n--)
                {
                    var s = new Shape { Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte())) };
                    int triangles = r.ReadInt32();
                    s.Points = new Vec3[triangles * 3];
                    for (int i = 0; i < s.Points.Length; i++) s.Points[i] = new Vec3(r.ReadInt16() / 1000f, r.ReadInt16() / 1000f, r.ReadInt16() / 1000f);
                    s.Colours = new int[triangles];
                    for (int i = 0; i < triangles; i++) s.Colours[i] = r.ReadUInt16();
                    s.Signs = new Sign[r.ReadInt32()];
                    for (int i = 0; i < s.Signs.Length; i++)
                        s.Signs[i] = new Sign
                        {
                            U0 = r.ReadSingle(), V0 = r.ReadSingle(), U1 = r.ReadSingle(), V1 = r.ReadSingle(), Width = r.ReadSingle(), Height = r.ReadSingle(),
                            X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadSingle(), Turn = r.ReadSingle()
                        };
                    art.byName.Add(s.Name, s);
                }
                return art;
            }
        }
    }
}
