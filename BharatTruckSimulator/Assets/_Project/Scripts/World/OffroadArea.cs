using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>The off-road valley in the scene: gives access to its map and to places on its trail.</summary>
    public sealed class OffroadArea : MonoBehaviour
    {
        [SerializeField] private TextAsset mapFile;

        private OffroadMap map;

        public OffroadMap Map => map ??= OffroadMap.Read(mapFile.bytes);

        public void Configure(TextAsset file) => mapFile = file;

        public bool Contains(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return Mathf.Abs(p.x) < Map.Size * 0.5f && Mathf.Abs(p.z) < Map.Size * 0.5f;
        }

        public SurfaceType SurfaceAt(Vector3 world) => Map.LandSurface(world.x - transform.position.x, world.z - transform.position.z);

        public float WaterDepth(Vector3 world)
        {
            if (!Contains(world)) return 0f;
            Vector3 p = world - transform.position;
            return Map.WaterDepth(p.x, p.y, p.z);
        }

        /// <summary>Parking pose a few metres into a section of the trail.</summary>
        public Pose SectionPose(int section) => PoseAt(Map.Sections[section].From + 14f);

        /// <summary>Parking pose on the trail, closest to a point.</summary>
        public Pose NearestPose(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return PoseAt(Mathf.Clamp(Map.NearestTrail(p.x, p.z, out _), 14f, Map.TrailLength - 14f));
        }

        /// <summary>On the trail, 40 m before a work yard, facing it.</summary>
        public Pose YardApproach(string yard, out int section)
        {
            float distance = Mathf.Max(14f, TrailDistance(ToWorld(Map.YardOf(yard).Centre)) - 40f);
            string id = Map.SectionAt(distance).Id;
            section = System.Array.FindIndex(Map.Sections, s => s.Id == id);
            return PoseAt(distance);
        }

        /// <summary>How far along the trail the closest point of it lies.</summary>
        public float TrailDistance(Vector3 world) => Map.NearestTrail(world.x - transform.position.x, world.z - transform.position.z, out _);

        public Vector3 ToWorld(Vec3 map) => transform.position + new Vector3(map.X, map.Y, map.Z);

        public Vec3 ToMap(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return new Vec3(p.x, p.y, p.z);
        }

        private Pose PoseAt(float distance)
        {
            Vec3 at = Map.ParkingPose(distance, out Vec3 forward);
            return new Pose(transform.position + new Vector3(at.X, at.Y, at.Z), Quaternion.LookRotation(new Vector3(forward.X, forward.Y, forward.Z)));
        }
    }
}
