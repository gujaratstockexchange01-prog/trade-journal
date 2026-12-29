using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>
    /// Shows the way: to a place chosen on the map, or else to the goal of the haulage job. The way is worked out
    /// again twice a second, so it corrects itself after a wrong turn.
    /// </summary>
    public sealed class Navigator : MonoBehaviour
    {
        private const float Arrival = 25f;

        [SerializeField] private OpenWorld world;
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector haul;

        private float nextLook;

        /// <summary>The place chosen by the player, or null.</summary>
        public WorldMap.Place Destination { get; private set; }
        /// <summary>One line for the driver, empty without a goal.</summary>
        public string Advice { get; private set; } = string.Empty;
        /// <summary>Points along the way in map coordinates, for drawing.</summary>
        public List<Vec3> Way { get; private set; } = new List<Vec3>();
        public Vec3? Goal { get; private set; }

        public void Configure(OpenWorld openWorld, PlayerSpawner player, HaulDirector director)
        {
            world = openWorld;
            spawner = player;
            haul = director;
        }

        public void ShowWay(WorldMap.Place place)
        {
            Destination = place;
            nextLook = 0f;
        }

        private void Update()
        {
            TruckController truck = spawner.Truck;
            if (truck == null || Time.time < nextLook) return;
            nextLook = Time.time + 0.5f;
            Vector3 at = truck.transform.position;
            if (Destination != null && Vector3.Distance(at, world.ToWorld(Destination.Position)) < Arrival) Destination = null;
            Goal = Destination?.Position ?? (haul.Job != null ? world.Map.Valley.YardOf(haul.Job.Goal).Centre : (Vec3?)null);
            if (Goal == null || !world.Contains(at) || Vector3.Distance(at, world.ToWorld(Goal.Value)) < Arrival)
            {
                Advice = string.Empty;
                Way.Clear();
                return;
            }
            RoutePlan plan = world.Route(at, world.ToWorld(Goal.Value));
            Way = plan.Trace(20f);
            Vec3 me = world.ToMap(at);
            Vector3 forward = truck.transform.forward;
            string name = Destination != null ? Destination.Name.ToUpperInvariant() + "  " + RoutePlan.Metres(plan.Length) + "\n" : string.Empty;
            Advice = name + plan.Advice(new Vec3(forward.x, 0f, forward.z).Normalized, world.Map.Locate(me.X, me.Z).Away);
        }
    }
}
