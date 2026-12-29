using BharatTruck.Cameras;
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
        [SerializeField] private float fallRespawnY = -10f;

        private bool mirrorsShown;
        private TruckVisuals mirrorOwner;

        public const string CabinMountName = "CabinCameraMount";

        public TruckController Truck { get; private set; }
        public TruckVisuals Visuals { get; private set; }
        public TruckCatalogue Catalogue => catalogue;
        public int SelectedIndex { get; private set; }
        /// <summary>Off-road section the player last travelled to, or -1 on the test ground.</summary>
        public int Place { get; private set; } = -1;
        public string PlaceName => Place < 0 ? "test ground" : offroad.Map.Sections[Place].Id;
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

        private void Start()
        {
            string saved = GarageStore.Truck;
            SelectTruck(Mathf.Max(0, System.Array.FindIndex(catalogue.trucks, t => t.id == saved)));
        }

        /// <summary>Replaces the truck with another from the catalogue, parked at the place last travelled to.</summary>
        public void SelectTruck(int index)
        {
            bool lights = Visuals != null && Visuals.LightsOn;
            if (Truck != null)
            {
                Truck.gameObject.SetActive(false); // Destroy waits for the end of the frame; two trucks must never overlap.
                Destroy(Truck.gameObject);
            }
            SelectedIndex = index;
            TruckCatalogue.Entry entry = catalogue.trucks[index];
            Pose park = Place < 0 ? new Pose(spawnPoint.position, spawnPoint.rotation) : offroad.SectionPose(Place);
            Truck = Instantiate(entry.prefab, park.position, park.rotation);
            Truck.name = "PlayerTruck";
            Visuals = Truck.GetComponent<TruckVisuals>();
            Visuals.SetLights(lights);
            ApplyPaint();
            cameraSwitcher.SetTarget(Truck.transform, Truck.transform.Find(CabinMountName));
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
            if (Truck != null) Truck.TryShift(step);
        }

        public void CycleDifferential()
        {
            if (Truck != null) Truck.CycleDifferential();
        }

        public void CycleLoad()
        {
            if (Truck != null && !CargoLocked) Truck.TryCycleLoad();
        }

        /// <summary>Back to the spawn point, or to the nearest point of the trail when off-road.</summary>
        public void Respawn()
        {
            if (Truck == null) return;
            Vector3 at = Truck.transform.position;
            Park(offroad.Contains(at) ? offroad.NearestPose(at) : new Pose(spawnPoint.position, spawnPoint.rotation));
        }

        /// <summary>Takes the truck to the next off-road section, and after the last one back to the test ground.</summary>
        public void Travel()
        {
            if (Truck == null) return;
            Place = Place + 1 < offroad.Map.Sections.Length ? Place + 1 : -1;
            Park(Place < 0 ? new Pose(spawnPoint.position, spawnPoint.rotation) : offroad.SectionPose(Place));
        }

        /// <summary>Puts the truck on the trail a little before a work yard.</summary>
        public void TravelToYard(string yard)
        {
            Pose pose = offroad.YardApproach(yard, out int section);
            Place = section;
            Park(pose);
        }

        private void Park(Pose pose)
        {
            Truck.Teleport(pose.position, pose.rotation);
            cameraSwitcher.SnapToTarget();
        }

        private void Update()
        {
            if (Truck == null) return;
            if (ControlsLocked) Truck.SetInputs(0f, 0f, 1f, 1f);
            else Truck.SetInputs(input.Steer, input.Throttle, input.Brake, input.Clutch);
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
