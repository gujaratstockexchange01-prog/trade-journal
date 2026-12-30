using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Shows the traffic of the open world. The driving is worked out in Core (<see cref="TrafficFlow"/>).</summary>
    public sealed class WorldTraffic : MonoBehaviour
    {
        [SerializeField] private OpenWorld world;
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private Material painted;

        private TrafficFlow flow;
        private Rigidbody[] bodies;
        private bool[] shown;
        private float[] pressed;
        private TruckController truck;

        /// <summary>How many vehicles may be on the road; fewer on weak phones.</summary>
        public int Limit { get; set; } = 18;
        public System.Collections.Generic.IReadOnlyList<TrafficFlow.Vehicle> Vehicles => flow.Vehicles;
        public int OnRoad
        {
            get
            {
                int count = 0;
                foreach (TrafficFlow.Vehicle v in flow.Vehicles) if (v.OnRoad) count++;
                return count;
            }
        }

        public void Configure(OpenWorld openWorld, PlayerSpawner player, Material palette)
        {
            world = openWorld;
            spawner = player;
            painted = palette;
        }

        private void Awake()
        {
            flow = new TrafficFlow(world.Map, 1234577);
            bodies = new Rigidbody[flow.Vehicles.Length];
            shown = new bool[bodies.Length];
            pressed = new float[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                Mesh mesh = world.ShapeMesh(WorldArt.VehicleName(i));
                // The wheels of the truck do not climb onto vehicles, its body hits them.
                var item = new GameObject("Traffic_" + flow.Vehicles[i].Kind, typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider), typeof(Rigidbody)) { layer = TruckController.TruckLayer };
                item.transform.SetParent(transform, false);
                item.GetComponent<MeshFilter>().sharedMesh = mesh;
                item.GetComponent<MeshRenderer>().sharedMaterial = painted;
                var box = item.GetComponent<BoxCollider>();
                box.center = mesh.bounds.center;
                box.size = mesh.bounds.size;
                bodies[i] = item.GetComponent<Rigidbody>();
                bodies[i].isKinematic = true;
                bodies[i].interpolation = RigidbodyInterpolation.Interpolate;
                item.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (bodies == null) return;
            foreach (Rigidbody body in bodies) if (body != null) Destroy(body.GetComponent<MeshFilter>().sharedMesh);
        }

        /// <summary>After a jump: vehicles start around the new place.</summary>
        public void Gather(Vector3 at)
        {
            if (world.Contains(at)) flow.Gather(world.ToMap(at), Limit);
            for (int i = 0; i < shown.Length; i++) Show(i, false); // the next step puts them where they are now
        }

        private void FixedUpdate()
        {
            if (spawner.Truck != truck)
            {
                if (truck != null) truck.Pressed -= OnPressed;
                truck = spawner.Truck;
                if (truck != null) truck.Pressed += OnPressed;
            }
            if (truck == null) return;
            if (!world.Contains(truck.transform.position))
            {
                for (int i = 0; i < shown.Length; i++) Show(i, false);
                return;
            }
            Vector3 forward = truck.transform.forward;
            flow.Step(Time.fixedDeltaTime, world.ToMap(truck.transform.position), new Vec3(forward.x, forward.y, forward.z), Limit);
            foreach (TrafficFlow.Vehicle v in flow.Vehicles)
            {
                if (!v.OnRoad) { Show(v.Index, false); continue; }
                Vector3 at = world.ToWorld(v.Position);
                if (pressed[v.Index] > 0f && (at - truck.transform.position).sqrMagnitude > 121f) Release(v.Index);
                Quaternion turn = Quaternion.LookRotation(new Vector3(v.Forward.X, v.Forward.Y, v.Forward.Z));
                Rigidbody body = bodies[v.Index];
                if (!shown[v.Index] || (body.position - at).sqrMagnitude > 25f)
                {
                    body.transform.SetPositionAndRotation(at, turn);
                    Show(v.Index, true);
                }
                else
                {
                    body.MovePosition(at);
                    body.MoveRotation(turn);
                }
            }
        }

        private void Show(int index, bool visible)
        {
            if (shown[index] == visible) return;
            shown[index] = visible;
            Release(index);
            bodies[index].gameObject.SetActive(visible);
        }

        /// <summary>A vehicle and the truck can block each other. After four seconds they pass through one another until they are apart.</summary>
        private void OnPressed(Collider other)
        {
            int index = System.Array.IndexOf(bodies, other.attachedRigidbody);
            if (index >= 0 && (pressed[index] += Time.fixedDeltaTime) > 4f) bodies[index].detectCollisions = false;
        }

        private void Release(int index)
        {
            pressed[index] = 0f;
            bodies[index].detectCollisions = true;
        }

        /// <summary>A vehicle that was hit stands still for a while.</summary>
        public void Hit(Collider other)
        {
            int index = System.Array.IndexOf(bodies, other.attachedRigidbody);
            if (index >= 0) flow.Hold(flow.Vehicles[index], 4f);
        }
    }
}
