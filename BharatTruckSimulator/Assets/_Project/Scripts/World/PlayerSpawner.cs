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
        [SerializeField] private float fallRespawnY = -10f;

        private bool mirrorsShown;
        private TruckVisuals mirrorOwner;

        public const string CabinMountName = "CabinCameraMount";

        public TruckController Truck { get; private set; }
        public TruckVisuals Visuals { get; private set; }
        public TruckCatalogue Catalogue => catalogue;
        public int SelectedIndex { get; private set; }
        /// <summary>True while a menu is open: the truck is held on its brakes.</summary>
        public bool ControlsLocked { get; set; }
        /// <summary>Switched off by the HUD on the lowest graphics tier.</summary>
        public bool LiveMirrors { get; set; } = true;

        public void Configure(TruckCatalogue trucks, Transform point, VehicleInputHub hub, CameraSwitcher switcher)
        {
            catalogue = trucks;
            spawnPoint = point;
            input = hub;
            cameraSwitcher = switcher;
        }

        private void Start()
        {
            string saved = GarageStore.Truck;
            SelectTruck(Mathf.Max(0, System.Array.FindIndex(catalogue.trucks, t => t.id == saved)));
        }

        /// <summary>Replaces the truck with another from the catalogue, parked at the spawn point.</summary>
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
            Truck = Instantiate(entry.prefab, spawnPoint.position, spawnPoint.rotation);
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
            if (Truck != null) Truck.TryCycleLoad();
        }

        public void Respawn()
        {
            if (Truck == null) return;
            Truck.Teleport(spawnPoint.position, spawnPoint.rotation);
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
