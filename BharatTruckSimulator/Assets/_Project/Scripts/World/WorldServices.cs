using System.Globalization;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Diesel, wear, and the pumps, workshops and garages that take care of them.</summary>
    public sealed class WorldServices : MonoBehaviour
    {
        public const float Reach = 9f;

        [SerializeField] private OpenWorld world;
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private VehicleInputHub input;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private WorldTraffic traffic;

        private TruckController truck;
        private string truckId;
        private TruckCare care = TruckCare.Fresh;
        private float nextLook, nextSave;
        private PlaceKind? here;
        private int price;

        public TruckCare Care => care;
        /// <summary>What the action button does at this place; null when there is nothing to do.</summary>
        public string ActionLabel { get; private set; }
        /// <summary>Asked for at a garage; the HUD opens the garage screen.</summary>
        public event System.Action GarageWanted;

        public void Configure(OpenWorld openWorld, PlayerSpawner player, VehicleInputHub hub, HaulDirector director, WorldTraffic vehicles)
        {
            world = openWorld;
            spawner = player;
            input = hub;
            haul = director;
            traffic = vehicles;
        }

        private void OnEnable() => input.ActionPressed += Act;

        private void OnDisable()
        {
            input.ActionPressed -= Act;
            Save();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused) Save();
        }

        private void Save()
        {
            if (truckId == null) return;
            CareStore.Save(truckId, care);
            PlayerPrefs.Save();
        }

        private void FixedUpdate()
        {
            if (spawner.Truck != truck) TakeTruck(spawner.Truck);
            if (truck == null) return;
            if (truck.EngineRunning && !spawner.ControlsLocked) care.Burn(Time.fixedDeltaTime, spawner.Throttle);
            spawner.Power = care.Power;
            if (Time.time < nextLook) return;
            nextLook = Time.time + 0.2f;
            Look();
            if (Time.time < nextSave) return;
            nextSave = Time.time + 20f;
            Save();
        }

        private void TakeTruck(TruckController next)
        {
            if (truck != null) truck.Knocked -= OnKnocked;
            Save();
            truck = next;
            if (next == null) return;
            truckId = spawner.Catalogue.trucks[spawner.SelectedIndex].id;
            care = CareStore.Load(truckId);
            truck.Knocked += OnKnocked;
        }

        private void OnKnocked(float speed, Collider other)
        {
            care.Knock(speed);
            traffic.Hit(other);
        }

        private float Tank => TruckCare.TankLitres(truck.Spec.ratedCargoKg);

        private void Look()
        {
            here = null;
            ActionLabel = null;
            if (truck.SpeedKmh > 1.3f || !world.Contains(truck.transform.position)) return;
            Vec3 at = world.ToMap(truck.transform.position);
            if (Near(PlaceKind.Fuel) && (price = care.RefuelPrice(Tank, HaulStore.Money)) > 0) Offer(PlaceKind.Fuel, "FILL DIESEL " + Rupees(price));
            else if (Near(PlaceKind.Workshop) && (price = care.RepairPrice(HaulStore.Money)) > 0) Offer(PlaceKind.Workshop, "REPAIR " + Rupees(price));
            else if (Near(PlaceKind.Garage)) Offer(PlaceKind.Garage, "OPEN GARAGE");

            bool Near(PlaceKind kind) => world.Map.NearPlace(at.X, at.Z, kind, Reach) != null;

            void Offer(PlaceKind kind, string label)
            {
                here = kind;
                ActionLabel = label;
            }
        }

        /// <summary>The action button, when the haulage job has no use for it.</summary>
        public void Act()
        {
            if (truck == null || spawner.ControlsLocked || haul.ActionLabel != null) return;
            Look();
            switch (here)
            {
                case PlaceKind.Fuel:
                    care.Refuel(Tank, price);
                    HaulStore.Spend(price);
                    break;
                case PlaceKind.Workshop:
                    care.Repair(price);
                    HaulStore.Spend(price);
                    break;
                case PlaceKind.Garage:
                    GarageWanted?.Invoke();
                    return;
                default:
                    return;
            }
            Save();
            Look();
        }

        private static string Rupees(int amount) => "Rs " + amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
