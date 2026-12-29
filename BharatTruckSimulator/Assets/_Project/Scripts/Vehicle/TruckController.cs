using System.Collections.Generic;
using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>
    /// Runs the <see cref="HeavyTruck"/> model on a Rigidbody: finds the ground under each wheel, applies the
    /// tyre and spring forces, and poses the wheel meshes. Callers drive it with <see cref="SetInputs"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TruckController : MonoBehaviour
    {
        [SerializeField] private TruckConfig config;
        [Tooltip("Left then right for each axle, front to rear.")]
        [SerializeField] private Transform[] wheelVisuals = System.Array.Empty<Transform>();
        [Tooltip("Pivot at the cargo floor; its height follows the load.")]
        [SerializeField] private Transform cargoVisual;

        /// <summary>Built-in "Ignore Raycast" layer, so the truck never finds itself as ground.</summary>
        public const int TruckLayer = 2;
        private const float ProbeStart = 0.5f;

        private readonly Dictionary<Collider, GroundSurface> surfaces = new Dictionary<Collider, GroundSurface>();
        private Rigidbody body;
        private HeavyTruck truck;
        private GroundHit[] ground;
        private SurfaceType[] wheelSurfaces;
        private TruckControls controls;
        private int loadIndex;

        /// <summary>Signed speed along the truck's nose, m/s.</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * MathUtil.MpsToKmh;
        public float EngineRpm => truck?.EngineRpm ?? 0f;
        public string GearLabel => truck?.GearLabel ?? "-";
        public DriveDirection Direction => truck?.Direction ?? DriveDirection.Forward;
        /// <summary>Degrees, positive = right.</summary>
        public float SteerAngle => (truck?.SteerAngle ?? 0f) * Mathf.Rad2Deg;
        public bool IsBraking => controls.Brake > 0.05f;
        public bool EngineRunning => truck?.EngineRunning ?? false;
        public bool IsAutomatic => truck?.Automatic ?? true;
        public bool AbsActive => truck?.AbsActive ?? false;
        public DifferentialMode Differential => truck?.Differential ?? DifferentialMode.LimitedSlip;
        public string LoadLabel => config.physics.loads[loadIndex].label;
        public float MassKg => body != null ? body.mass : 0f;
        public SurfaceType Surface { get; private set; }
        /// <summary>Wheel states, left then right for each axle; null before the truck is set up.</summary>
        public WheelState[] Wheels => truck?.Wheels;
        public SurfaceType SurfaceUnder(int wheel) => wheelSurfaces[wheel];
        public float WheelRadius => config.physics.wheelRadius;
        public int WheelCount => wheelVisuals.Length;

        public int GroundedWheelCount
        {
            get
            {
                int count = 0;
                if (truck != null)
                    foreach (WheelState wheel in truck.Wheels)
                        if (wheel.Grounded) count++;
                return count;
            }
        }

        /// <summary>Largest slip ratio of any wheel, for the HUD and tests.</summary>
        public float WheelSlip
        {
            get
            {
                float slip = 0f;
                if (truck != null)
                    foreach (WheelState wheel in truck.Wheels) slip = Mathf.Max(slip, Mathf.Abs(wheel.SlipRatio));
                return slip;
            }
        }

        /// <summary>Used by the prefab builder.</summary>
        public void Configure(TruckConfig truckConfig, Transform[] visuals, Transform cargo)
        {
            config = truckConfig;
            wheelVisuals = visuals;
            cargoVisual = cargo;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (config == null || wheelVisuals.Length != config.physics.axles.Length * 2)
            {
                Debug.LogError("TruckController needs a TruckConfig and two wheels per axle.", this);
                enabled = false;
                return;
            }
            foreach (Transform part in GetComponentsInChildren<Transform>(true)) part.gameObject.layer = TruckLayer;

            truck = new HeavyTruck(config.physics);
            ground = new GroundHit[truck.Wheels.Length];
            wheelSurfaces = new SurfaceType[ground.Length];
            body.linearDamping = 0f;
            body.angularDamping = 0.1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            SetLoad(config.startLoad);
        }

        public void SetInputs(float steer, float throttle, float brake, float clutch = 0f)
        {
            controls.Steer = Mathf.Clamp(steer, -1f, 1f);
            controls.Throttle = Mathf.Clamp01(throttle);
            controls.Brake = Mathf.Clamp01(brake);
            controls.Clutch = Mathf.Clamp01(clutch);
        }

        /// <returns>False when the truck must slow down before changing direction.</returns>
        public bool TryToggleDirection() => truck != null
            && truck.TrySetDirection(Direction == DriveDirection.Forward ? DriveDirection.Reverse : DriveDirection.Forward);

        public void ToggleTransmission() => truck?.SetAutomatic(!truck.Automatic);

        /// <returns>False when refused: automatic mode, clutch not pressed, or the engine would over-rev.</returns>
        public bool TryShift(int step) => truck != null && truck.TryShift(step, controls.Clutch);

        public void CycleDifferential()
        {
            if (truck != null) truck.Differential = (DifferentialMode)(((int)truck.Differential + 1) % 3);
        }

        /// <returns>False while moving: cargo only changes when the truck is stopped.</returns>
        public bool TryCycleLoad()
        {
            if (truck == null || SpeedKmh > 2f) return false;
            SetLoad((loadIndex + 1) % config.physics.loads.Length);
            return true;
        }

        public void SetLoad(int index)
        {
            loadIndex = Mathf.Clamp(index, 0, config.physics.loads.Length - 1);
            float cargo = config.physics.loads[loadIndex].cargoKg;
            truck.SetCargo(cargo);
            MassProperties mass = truck.Mass;
            body.mass = mass.Mass;
            body.centerOfMass = ToUnity(mass.CentreOfMass);
            body.inertiaTensorRotation = Quaternion.identity;
            body.inertiaTensor = ToUnity(mass.Inertia);
            if (cargoVisual == null) return;
            cargoVisual.gameObject.SetActive(cargo > 0f);
            cargoVisual.localScale = new Vector3(1f, Mathf.Max(0.05f, cargo / config.physics.ratedCargoKg), 1f);
        }

        /// <summary>Stops the truck and places it at a pose with first gear selected.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            if (body == null) body = GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            transform.SetPositionAndRotation(position, rotation);
            body.position = position;
            body.rotation = rotation;
            ForwardSpeed = 0f;
            SetInputs(0f, 0f, 0f);
            truck?.Reset();
        }

        private void FixedUpdate()
        {
            // Read the physics pose, not the interpolated transform.
            Quaternion rotation = body.rotation;
            Vector3 up = rotation * Vector3.up;
            ProbeGround(body.position, rotation, up);

            var state = new BodyState
            {
                Position = ToCore(body.position + rotation * body.centerOfMass),
                Right = ToCore(rotation * Vector3.right),
                Up = ToCore(up),
                Forward = ToCore(rotation * Vector3.forward),
                Velocity = ToCore(body.linearVelocity),
                AngularVelocity = ToCore(body.angularVelocity)
            };
            truck.Step(state, ground, controls, Time.fixedDeltaTime);
            ForwardSpeed = truck.Speed;

            foreach (WheelState wheel in truck.Wheels)
                if (wheel.Grounded) body.AddForceAtPosition(ToUnity(wheel.Force), ToUnity(wheel.ContactPoint));

            Vector3 velocity = body.linearVelocity;
            body.AddForce(-0.6f * config.physics.dragArea * velocity.magnitude * velocity);
        }

        private void ProbeGround(Vector3 position, Quaternion rotation, Vector3 up)
        {
            for (int i = 0; i < ground.Length; i++)
            {
                Vector3 hard = position + rotation * ToUnity(truck.HardPoint(truck.Wheels[i]));
                // Starting above the hard point still finds ground when a hard landing bottoms out the springs.
                bool found = Physics.Raycast(hard + up * ProbeStart, -up, out RaycastHit hit, truck.ProbeLength + ProbeStart,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                ground[i].Found = found && Vector3.Dot(hit.normal, up) > 0.3f;
                if (!ground[i].Found) continue;
                SurfaceType type = wheelSurfaces[i] = SurfaceOf(hit);
                if (truck.Wheels[i].Drives) Surface = type;
                ground[i].Distance = Mathf.Max(0.05f, hit.distance - ProbeStart);
                ground[i].Normal = ToCore(hit.normal);
                ground[i].Surface = Core.Surface.Of(type);
            }
        }

        private SurfaceType SurfaceOf(in RaycastHit hit)
        {
            if (!surfaces.TryGetValue(hit.collider, out GroundSurface surface))
                surfaces[hit.collider] = surface = hit.collider.GetComponent<GroundSurface>();
            return surface != null ? surface.At(hit.point) : SurfaceType.Asphalt;
        }

        private void Update()
        {
            for (int i = 0; i < wheelVisuals.Length; i++)
            {
                WheelState wheel = truck.Wheels[i];
                wheelVisuals[i].localPosition = ToUnity(truck.WheelCentre(wheel));
                wheelVisuals[i].localRotation = Quaternion.Euler(0f, wheel.Steer * Mathf.Rad2Deg, 0f)
                                                * Quaternion.Euler(wheel.Angle * Mathf.Rad2Deg, 0f, 0f);
            }
        }

        private static Vec3 ToCore(Vector3 v) => new Vec3(v.x, v.y, v.z);
        private static Vector3 ToUnity(Vec3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
