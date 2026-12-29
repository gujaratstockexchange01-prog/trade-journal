using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace BharatTruck.Core
{
    /// <summary>One truck written by Tools/truck-models/export.js: its data, colours, attachment points and geometry.</summary>
    public sealed class TruckModelFile
    {
        /// <summary>Triangles of one part (body, bed, front wheel...) that share one finish (paint, glass...).</summary>
        public sealed class Piece
        {
            public string Part, Finish;
            /// <summary>Metres, x right, y up, z forward; three values per vertex.</summary>
            public float[] Positions, Normals;
            /// <summary>Palette index of each vertex.</summary>
            public byte[] Colours;
            public int[] Triangles;
        }

        public int Order, WheelCount;
        public string Id, Name, Type, Note;
        public HeavyTruckSpec Spec;
        public string[] ColourNames;
        /// <summary>0xRRGGBB.</summary>
        public int[] Colours;
        public Dictionary<string, float[]> Anchors;
        public Piece[] Pieces;

        public int ColourIndex(string name) => Array.IndexOf(ColourNames, name);

        public static TruckModelFile Read(byte[] data)
        {
            using (var r = new BinaryReader(new MemoryStream(data)))
            {
                if (new string(r.ReadChars(4)) != "BTM1") throw new InvalidDataException("Not a truck model file.");
                var file = new TruckModelFile
                {
                    Order = r.ReadInt32(), Id = r.ReadString(), Name = r.ReadString(), Type = r.ReadString(), Note = r.ReadString(),
                    WheelCount = r.ReadInt32(), Spec = ReadSpec(r)
                };
                int count = r.ReadInt32();
                file.ColourNames = new string[count];
                file.Colours = new int[count];
                for (int i = 0; i < count; i++) { file.ColourNames[i] = r.ReadString(); file.Colours[i] = r.ReadInt32(); }

                file.Anchors = new Dictionary<string, float[]>();
                for (int i = r.ReadInt32(); i > 0; i--) { string name = r.ReadString(); file.Anchors[name] = ReadFloats(r); }
                float[] bay = file.Anchors["bay"];
                file.Spec.bay = new CargoBay(bay[0], bay[1], bay[2], bay[3], bay[4], bay[5], bay[6]);

                file.Pieces = new Piece[r.ReadInt32()];
                for (int i = 0; i < file.Pieces.Length; i++) file.Pieces[i] = ReadPiece(r);
                return file;
            }
        }

        private static HeavyTruckSpec ReadSpec(BinaryReader r)
        {
            var spec = new HeavyTruckSpec();
            Set(ref spec.tareKg); Set(ref spec.ratedCargoKg); Set(ref spec.peakTorqueNm); Set(ref spec.maxForwardKmh);
            Set(ref spec.wheelRadius);
            spec.halfTrack = 1f;
            Set(ref spec.halfTrack); Set(ref spec.finalDrive); Set(ref spec.reverseRatio); Set(ref spec.maxRpm); Set(ref spec.shiftUpRpm);
            Set(ref spec.peakTorqueStartRpm); Set(ref spec.peakTorqueEndRpm); Set(ref spec.engineInertia); Set(ref spec.shiftDuration);
            Set(ref spec.dragArea); Set(ref spec.brakeDeceleration);
            Set(ref spec.bodyComY); Set(ref spec.bodyComZ); Set(ref spec.cargoComY); Set(ref spec.cargoComZ);
            // Axles ahead of the cab's rear edge steer, the others drive.
            spec.axles = ReadFloats(r).Select(z => new AxleSpec(z, z > 1f, z < 1f)).ToArray();
            float[] ratios = ReadFloats(r);
            if (ratios.Length > 0) spec.forwardRatios = ratios;
            spec.loads = new[] { Load("EMPTY", 0f), Load("HALF", 0.5f), Load("FULL", 1f), Load("OVER", 1.35f) };
            return spec;

            void Set(ref float field)
            {
                float value = r.ReadSingle();
                if (value != 0f) field = value;
            }

            LoadPreset Load(string label, float share)
            {
                float cargo = spec.ratedCargoKg * share;
                string tonnes = ((spec.tareKg + cargo) / 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                return new LoadPreset($"{label} {tonnes}T", cargo);
            }
        }

        private static float[] ReadFloats(BinaryReader r)
        {
            var values = new float[r.ReadInt32()];
            for (int i = 0; i < values.Length; i++) values[i] = r.ReadSingle();
            return values;
        }

        private static Piece ReadPiece(BinaryReader r)
        {
            var piece = new Piece { Part = r.ReadString(), Finish = r.ReadString() };
            int vertices = r.ReadInt32();
            piece.Positions = new float[vertices * 3];
            piece.Normals = new float[vertices * 3];
            piece.Triangles = new int[r.ReadInt32()];
            for (int i = 0; i < piece.Positions.Length; i++) piece.Positions[i] = r.ReadInt16() / 4000f;
            for (int i = 0; i < piece.Normals.Length; i++) piece.Normals[i] = r.ReadSByte() / 127f;
            piece.Colours = r.ReadBytes(vertices);
            for (int i = 0; i < piece.Triangles.Length; i++) piece.Triangles[i] = r.ReadUInt16();
            return piece;
        }
    }
}
