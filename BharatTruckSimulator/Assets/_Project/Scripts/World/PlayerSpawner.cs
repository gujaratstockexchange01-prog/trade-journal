using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Spawns the player's truck, wires input and camera to it, and handles resets.</summary>
    public sealed class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private TruckCatalogue catalogue;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private VehicleInputHub input;
        [SerializeField] private CameraSwitcher cameraSwitcher;
        [SerializeField] private OffroadArea offroad;
        [SerializeField] private OpenWorld world;
        [SerializeField] private WorldStreamer streamer;
        [SerializeField] private WorldTraffic traffic;
        [SerializeField] private float fallRespawnY = -10f;

        private bool mirrorsShown;
        private TruckVisuals mirrorOwner;

        public const string CabinMountName = "CabinCameraMount";

        public TruckController Truck { get; private set; }
        public TruckVisuals Visuals { get; private set; }
        public TruckCatalogue Catalogue => catalogue;
        public int SelectedIndex { get; private set; }
        /// <summary>Off-road section the player last travelled to, or -1 anywhere else.</summary>
        public int Place { get; private set; } = -1;
        public string PlaceName => Place < 0 ? "road" : offroad.Map.Sections[Place].Id;
        /// <summary>True while a menu is open: the truck is held on its brakes.</summary>
        public bool ControlsLocked { get; set; }
        /// <summary>True during a haulage job: the load presets are off then.</summary>
        public bool CargoLocked { get; set; }
        /// <summary>Switched off by the HUD on the lowest graphics tier.</summary>
        public bool LiveMirrors { get; set; } = true;

        public void Configure(TruckCatalogue trucks, Transform point, VehicleInputHub hub, CameraSwitcher switcher)
        {
            catalogue = trucks;
            spawnPoint = point;
            input = hub;
            cameraSwitcher = switcher;
        }

        public void ConfigureOffroad(OffroadArea area) => offroad = area;

        public void ConfigureWorld(OpenWorld openWorld, WorldStreamer land, WorldTraffic vehicles)
        {
            world = openWorld;
            streamer = land;
            traffic = vehicles;
        }

        /// <summary>Share of the engine's power that diesel and wear leave, 0 to 1.</summary>
        public float Power { get; set; } = 1f;
        /// <summary>The driver's right foot, 0 to 1.</summary>
        public float Throttle { get; private set; }

        /// <summary>Manual gearbox: the clutch was not pressed, or the gear does not fit the speed.</summary>
        public event System.Action GearRefused;

        private void Start()
        {
            string saved = GarageStore.Truck;
            SelectTruck(OwnedIndex(saved));
        }

        public string SelectedId => catalogue.trucks[SelectedIndex].id;

        /// <summary>The place of a truck in the catalogue, or of the first truck when the player does not own it.</summary>
        private int OwnedIndex(string id) =>
            Mathf.Max(0, System.Array.FindIndex(catalogue.trucks, t => t.id == (CareerStore.Current.Owns(id) ? id : Career.FirstTruck)));

        /// <summary>Back to the player's own truck after looking at one in the showroom.</summary>
        public void TakeOwnTruck()
        {
            if (!CareerStore.Current.Owns(SelectedId)) SelectTruck(OwnedIndex(GarageStore.Truck));
        }

        /// <summary>Fits the upgrades the player has bought for this truck.</summary>
        public void ApplyUpgrades() => Truck.Fit(CareerStore.Current.Fitted(catalogue.trucks[SelectedIndex].config.physics, SelectedId));

        /// <summary>Replaces the truck with another from the catalogue, on the road closest to where the old one stood. One the player does not own is only shown.</summary>
        public void SelectTruck(int index)
        {
            Pose park = Truck == null ? new Pose(spawnPoint.position, spawnPoint.rotation) : NearestPose();
            bool lights = Visuals != null && Visuals.LightsOn;
            if (Truck != null)
            {
                Truck.gameObject.SetActive(false); // Destroy waits for the end of the frame; two trucks must never overlap.
                Destroy(Truck.gameObject);
            }
            SelectedIndex = index;
            TruckCatalogue.Entry entry = catalogue.trucks[index];
            Truck = Instantiate(entry.prefab, park.position, park.rotation);
            Truck.name = "PlayerTruck";
            Visuals = Truck.GetComponent<TruckVisuals>();
            Visuals.SetLights(lights);
            ApplyUpgrades();
            ApplyPaint();
            cameraSwitcher.SetTarget(Truck.transform, Truck.transform.Find(CabinMountName));
            if (!CareerStore.Current.Owns(entry.id)) return;
            GarageStore.Truck = entry.id;
            GarageStore.Save();
        }

        public void Paint(int paint)
        {
            GarageStore.SetPaint(catalogue.trucks[SelectedIndex].id, paint);
            GarageStore.Save();
            ApplyPaint();
        }

        private void ApplyPaint()
        {
            int paint = GarageStore.Paint(catalogue.trucks[SelectedIndex].id);
            Visuals.Paint(paint >= 0 && paint < catalogue.paints.Length ? catalogue.paints[paint] : (Color?)null);
        }

        public void ToggleLights()
        {
            if (Visuals != null) Visuals.SetLights(!Visuals.LightsOn);
        }

        public void ToggleTip()
        {
            if (Visuals != null) Visuals.TryToggleTip();
        }

        private void OnEnable()
        {
            input.DirectionTogglePressed += ToggleDirection;
            input.CameraSwitchPressed += cameraSwitcher.SwitchNext;
            input.ResetPressed += Respawn;
            input.TransmissionPressed += ToggleTransmission;
            input.ShiftPressed += Shift;
            input.DifferentialPressed += CycleDifferential;
            input.LoadPressed += CycleLoad;
            input.LightsPressed += ToggleLights;
            input.TipPressed += ToggleTip;
        }

        private void OnDisable()
        {
            input.DirectionTogglePressed -= ToggleDirection;
            input.CameraSwitchPressed -= cameraSwitcher.SwitchNext;
            input.ResetPressed -= Respawn;
            input.TransmissionPressed -= ToggleTransmission;
            input.ShiftPressed -= Shift;
            input.DifferentialPressed -= CycleDifferential;
            input.LoadPressed -= CycleLoad;
            input.LightsPressed -= ToggleLights;
            input.TipPressed -= ToggleTip;
        }

        public void ToggleDirection()
        {
            if (Truck != null) Truck.TryToggleDirection();
        }

        public void ToggleTransmission()
        {
            if (Truck != null) Truck.ToggleTransmission();
        }

        public void Shift(int step)
        {
            if (Truck != null && !Truck.IsAutomatic && !Truck.TryShift(step)) GearRefused?.Invoke();
        }

        public void CycleDifferential()
        {
            if (Truck != null) Truck.CycleDifferential();
        }

        public void CycleLoad()
        {
            if (Truck != null && !CargoLocked) Truck.TryCycleLoad();
        }

        /// <summary>Back to the spawn point, or in the open world to the nearest road.</summary>
        public void Respawn()
        {
            if (Truck == null) return;
            Park(NearestPose());
        }

        private Pose NearestPose()
        {
            Vector3 at = Truck.transform.position;
            return world.Contains(at) ? world.NearestPose(at, Truck.transform.forward) : new Pose(spawnPoint.position, spawnPoint.rotation);
        }

        /// <summary>Goes to a place on the map: onto the road beside it.</summary>
        public void TravelTo(WorldMap.Place place)
        {
            if (Truck == null) return;
            Place = -1;
            Park(world.NearestPose(world.ToWorld(place.Position), Vector3.forward));
        }

        /// <summary>Takes the truck to the next off-road section, and after the last one back to the test ground.</summary>
        public void Travel()
        {
            if (Truck == null) return;
            Place = Place + 1 < offroad.Map.Sections.Length ? Place + 1 : -1;
            Park(Place < 0 ? new Pose(spawnPoint.position, spawnPoint.rotation) : offroad.SectionPose(Place));
        }

        /// <summary>Puts the truck on the road or trail a little before a work yard.</summary>
        public void TravelToYard(string yard)
        {
            int section = -1;
            bool inValley = offroad.Contains(offroad.ToWorld(offroad.Map.YardOf(yard).Centre));
            Pose pose = inValley ? offroad.YardApproach(yard, out section) : world.YardApproach(yard);
            Place = section;
            Park(pose);
        }

        /// <summary>Continues where a saved job was left: on the road closest to that point.</summary>
        public void ContinueAt(Vector3 position, float yaw)
        {
            Place = -1;
            Vector3 facing = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Park(world.Contains(position) ? world.NearestPose(position, facing) : new Pose(spawnPoint.position, spawnPoint.rotation));
        }

        /// <summary>To the closest place of a kind, such as a workshop for a broken truck.</summary>
        public void TowTo(PlaceKind kind)
        {
            WorldMap.Place best = null;
            float nearest = float.MaxValue;
            foreach (WorldMap.Place place in world.Map.Places)
            {
                float away = (world.ToWorld(place.Position) - Truck.transform.position).sqrMagnitude;
                if (place.Kind != kind || away >= nearest) continue;
                nearest = away;
                best = place;
            }
            if (best != null) TravelTo(best);
        }

        private void Park(Pose pose)
        {
            if (world.Contains(pose.position)) streamer.LoadAround(pose.position); // there must be ground to land on
            Truck.Teleport(pose.position, pose.rotation);
            traffic.Gather(pose.position);
            cameraSwitcher.SnapToTarget();
        }

        private void Update()
        {
            if (Truck == null) return;
            if (ControlsLocked) Truck.SetInputs(0f, 0f, 1f, 1f);
            else Truck.SetInputs(input.Steer, input.Throttle * Power, input.Brake, input.Clutch);
            Throttle = ControlsLocked ? 0f : input.Throttle;
            bool cabin = cameraSwitcher.Mode == CameraMode.Cabin && !cameraSwitcher.IsOrbiting && LiveMirrors;
            if (cabin != mirrorsShown || mirrorOwner != Visuals)
            {
                mirrorsShown = cabin;
                mirrorOwner = Visuals;
                Visuals.SetMirrors(cabin);
            }
            if (Truck.transform.position.y < fallRespawnY) Respawn();
        }
    }
}
