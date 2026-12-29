using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>The open world in the scene: reads its map and shapes, and finds places to stand on its roads.</summary>
    public sealed class OpenWorld : MonoBehaviour
    {
        [SerializeField] private TextAsset mapFile, artFile;
        [SerializeField] private OffroadArea valley;

        private WorldMap map;
        private WorldArt art;

        public WorldMap Map
        {
            get
            {
                if (map != null) return map;
                map = WorldMap.Read(mapFile.bytes);
                map.Valley = valley.Map;
                return map;
            }
        }

        public WorldArt Art => art ??= WorldArt.Read(artFile.bytes);

        public void Configure(TextAsset mapData, TextAsset artData, OffroadArea offroad)
        {
            mapFile = mapData;
            artFile = artData;
            valley = offroad;
        }

        public Vector3 ToWorld(Vec3 p) => transform.position + new Vector3(p.X, p.Y, p.Z);

        public Vec3 ToMap(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return new Vec3(p.x, p.y, p.z);
        }

        public bool Contains(Vector3 world)
        {
            Vec3 p = ToMap(world);
            return Map.Contains(p.X, p.Z);
        }

        public SurfaceType SurfaceAt(Vector3 world)
        {
            Vec3 p = ToMap(world);
            return Map.SurfaceAt(p.X, p.Z);
        }

        /// <summary>The left lane of the nearest road. The truck keeps the direction it faces most.</summary>
        public Pose NearestPose(Vector3 world, Vector3 facing)
        {
            Vec3 p = ToMap(world);
            WorldMap.Spot spot = Map.Locate(p.X, p.Z);
            if (valley.Contains(world) && spot.Edge.Road.Class == RoadClass.Trail) return valley.NearestPose(world); // keeps clear of stones
            spot.Edge.Road.At(spot.Distance, 0f, out Vec3 forward);
            return LanePose(spot, forward.X * facing.x + forward.Z * facing.z >= 0f);
        }

        /// <summary>On the road, 45 m before a work yard.</summary>
        public Pose YardApproach(string yard)
        {
            Vec3 centre = Map.Valley.YardOf(yard).Centre;
            WorldMap.Spot spot = Map.Locate(centre.X, centre.Z);
            spot.Distance -= 45f;
            return LanePose(spot, true);
        }

        /// <summary>Metres by road between two places.</summary>
        public float RoadDistance(Vector3 from, Vector3 to) => Route(from, to).Length;

        public RoutePlan Route(Vector3 from, Vector3 to)
        {
            Vec3 a = ToMap(from), b = ToMap(to);
            return Map.Route(Map.Locate(a.X, a.Z), Map.Locate(b.X, b.Z));
        }

        private Pose LanePose(WorldMap.Spot spot, bool forwards)
        {
            Vec3 at = Map.LanePose(spot, forwards, out Vec3 f);
            return new Pose(ToWorld(at), Quaternion.LookRotation(new Vector3(f.X, f.Y, f.Z)));
        }

        /// <summary>A mesh of one baked shape, coloured through the palette texture.</summary>
        public Mesh ShapeMesh(string name)
        {
            WorldArt.Shape shape = Art.Find(name);
            var corners = new List<Vector3>(shape.Points.Length);
            var colours = new List<Vector2>(shape.Points.Length);
            var triangles = new int[shape.Points.Length];
            for (int i = 0; i < shape.Points.Length; i++)
            {
                corners.Add(new Vector3(shape.Points[i].X, shape.Points[i].Y, shape.Points[i].Z));
                colours.Add(PaletteUv(shape.Colours[i / 3]));
                triangles[i] = i;
            }
            var mesh = new Mesh { name = name };
            mesh.SetVertices(corners);
            mesh.SetUVs(0, colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); // corners are not shared, so faces stay flat
            mesh.RecalculateBounds();
            return mesh;
        }

        public const int PaletteSize = 16;

        /// <summary>Middle of a colour's texel in the 16 x 16 palette texture.</summary>
        public static Vector2 PaletteUv(int colour) =>
            new Vector2((colour % PaletteSize + 0.5f) / PaletteSize, (colour / PaletteSize + 0.5f) / PaletteSize);
    }
}
