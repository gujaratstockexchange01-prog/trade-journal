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
            float share = truck.Cargo.Kg / truck.Cargo.RatedKg;
            if (truck.EngineRunning && !spawner.ControlsLocked) care.Burn(Time.fixedDeltaTime, spawner.Throttle, share, CareerStore.Current.TankSize(truckId));
            care.Drive(Mathf.Abs(truck.ForwardSpeed) * Time.fixedDeltaTime, truck.Surface != SurfaceType.Asphalt && truck.Surface != SurfaceType.Broken, share);
            spawner.Power = care.Power;
            if (haul.Watch(care.Condition)) TowToWorkshop();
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
            truckId = spawner.SelectedId;
            care = CareStore.Load(truckId);
            truck.Knocked += OnKnocked;
        }

        private void OnKnocked(float speed, Collider other)
        {
            care.Knock(speed);
            traffic.Hit(other);
        }

        /// <summary>A wrecked truck fails its job and is brought to the closest workshop, hardly able to drive.</summary>
        private void TowToWorkshop()
        {
            care.Condition = 5f;
            spawner.TowTo(PlaceKind.Workshop);
            Save();
        }

        private float Tank => TruckCare.TankLitres(truck.Spec.ratedCargoKg) * CareerStore.Current.TankSize(truckId);
        private float Rate => TruckCare.RepairRate(truck.Spec.ratedCargoKg);
        private static int Money => CareerStore.Current.Money;

        /// <summary>Price of diesel and repair for the truck here, 0 when there is nothing to do; null when the driver is broke and gets help for nothing.</summary>
        public int? FuelPrice => truck == null ? 0 : care.NeedsFuelHelp(Money) ? (int?)null : care.RefuelPrice(Tank, Money);
        public int? RepairPrice => truck == null ? 0 : care.NeedsRepairHelp(Money, Rate) ? (int?)null : care.RepairPrice(Money, Rate);

        public void Refuel()
        {
            int? cost = FuelPrice;
            if (cost == null) care.GiveFuel();
            else if (cost > 0 && CareerStore.Current.Pay(cost.Value)) care.Refuel(Tank, cost.Value);
            Settle();
        }

        public void Repair()
        {
            int? cost = RepairPrice;
            if (cost == null) care.GiveRepair();
            else if (cost > 0 && CareerStore.Current.Pay(cost.Value)) care.Repair(cost.Value, Rate);
            Settle();
        }

        private void Settle()
        {
            Save();
            CareerStore.Save();
        }

        /// <summary>The truck was sold: its diesel and wear go with it.</summary>
        public void Forget(string soldTruck)
        {
            if (truckId == soldTruck)
            {
                if (truck != null) truck.Knocked -= OnKnocked;
                truck = null;
                truckId = null;
            }
            CareStore.Forget(soldTruck);
        }

        private void Look()
        {
            here = null;
            ActionLabel = null;
            if (truck.SpeedKmh > 1.3f || !world.Contains(truck.transform.position)) return;
            Vec3 at = world.ToMap(truck.transform.position);
            if (Near(PlaceKind.Fuel) && FuelPrice != 0) Offer(PlaceKind.Fuel, "FILL DIESEL " + Rupees(FuelPrice));
            else if (Near(PlaceKind.Workshop) && RepairPrice != 0) Offer(PlaceKind.Workshop, "REPAIR " + Rupees(RepairPrice));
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
                    Refuel();
                    break;
                case PlaceKind.Workshop:
                    Repair();
                    break;
                case PlaceKind.Garage:
                    GarageWanted?.Invoke();
                    return;
                default:
                    return;
            }
            Look();
        }

        public static string Rupees(int? amount) => amount == null ? "FREE" : "Rs " + amount.Value.ToString("N0", CultureInfo.InvariantCulture);
    }
}
