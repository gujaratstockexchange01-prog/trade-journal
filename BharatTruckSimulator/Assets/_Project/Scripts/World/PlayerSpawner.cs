using BharatTruck.Cameras;
using BharatTruck.Input;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Spawns the player's truck, wires input and camera to it, and handles resets.</summary>
    public sealed class PlayerSpawner : MonoBehaviour
    {
        [SerializeField] private TruckController truckPrefab;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private VehicleInputHub input;
        [SerializeField] private CameraSwitcher cameraSwitcher;
        [SerializeField] private float fallRespawnY = -10f;

        public const string CabinMountName = "CabinCameraMount";

        public TruckController Truck { get; private set; }

        public void Configure(TruckController prefab, Transform point, VehicleInputHub hub, CameraSwitcher switcher)
        {
            truckPrefab = prefab;
            spawnPoint = point;
            input = hub;
            cameraSwitcher = switcher;
        }

        private void Start()
        {
            Truck = Instantiate(truckPrefab, spawnPoint.position, spawnPoint.rotation);
            Truck.name = "PlayerTruck";
            cameraSwitcher.SetTarget(Truck.transform, Truck.transform.Find(CabinMountName));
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
            Truck.SetInputs(input.Steer, input.Throttle, input.Brake, input.Clutch);
            if (Truck.transform.position.y < fallRespawnY) Respawn();
        }
    }
}
