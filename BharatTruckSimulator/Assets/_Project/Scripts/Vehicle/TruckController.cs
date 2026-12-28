using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>
    /// Applies the drivetrain and steering models to the wheel colliders.
    /// Knows nothing about where its inputs come from; callers use <see cref="SetInputs"/>.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TruckController : MonoBehaviour
    {
        [SerializeField] private TruckConfig config;
        [SerializeField] private TruckWheel[] wheels = System.Array.Empty<TruckWheel>();

        private const float AirDensity = 1.2f;

        private Rigidbody body;
        private DrivetrainModel drivetrain;
        private SteeringModel steering;
        private float steerInput, throttleInput, brakeInput;
        private int drivenCount, frontCount, rearCount;

        /// <summary>Signed speed along the truck's nose, m/s.</summary>
        public float ForwardSpeed { get; private set; }
        public float SpeedKmh => Mathf.Abs(ForwardSpeed) * MathUtil.MpsToKmh;
        public float EngineRpm => drivetrain?.EngineRpm ?? 0f;
        public string GearLabel => drivetrain?.GearLabel ?? "-";
        public DriveDirection Direction => drivetrain?.Direction ?? DriveDirection.Forward;
        public float SteerAngle => steering?.Angle ?? 0f;
        public bool IsBraking => brakeInput > 0.05f;

        public int GroundedWheelCount
        {
            get
            {
                int count = 0;
                foreach (TruckWheel wheel in wheels)
                    if (wheel.collider.isGrounded) count++;
                return count;
            }
        }

        /// <summary>Used by the prefab builder.</summary>
        public void Configure(TruckConfig truckConfig, TruckWheel[] truckWheels)
        {
            config = truckConfig;
            wheels = truckWheels;
        }

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            if (config == null || wheels.Length == 0)
            {
                Debug.LogError("TruckController needs a TruckConfig and wheels.", this);
                enabled = false;
                return;
            }

            drivetrain = new DrivetrainModel(config.drivetrain);
            steering = new SteeringModel(config.steering);

            body.mass = config.massKg;
            body.centerOfMass = config.centreOfMass;
            body.linearDamping = 0f;
            body.angularDamping = 0.1f;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            foreach (TruckWheel wheel in wheels)
            {
                wheel.ApplyConfig(config);
                if (wheel.drives) drivenCount++;
                if (wheel.steers) frontCount++; else rearCount++;
            }
            // Extra substeps at low speed keep a heavy truck from creeping or jittering.
            wheels[0].collider.ConfigureVehicleSubsteps(5f, 12, 8);
        }

        public void SetInputs(float steer, float throttle, float brake)
        {
            steerInput = Mathf.Clamp(steer, -1f, 1f);
            throttleInput = Mathf.Clamp01(throttle);
            brakeInput = Mathf.Clamp01(brake);
        }

        /// <returns>False when the truck must slow down before changing direction.</returns>
        public bool TryToggleDirection()
        {
            if (drivetrain == null) return false;
            DriveDirection next = drivetrain.Direction == DriveDirection.Forward
                ? DriveDirection.Reverse
                : DriveDirection.Forward;
            return drivetrain.TrySetDirection(next, ForwardSpeed);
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
            drivetrain?.Reset();
            steering?.Reset();
        }

        private void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;
            ForwardSpeed = Vector3.Dot(body.linearVelocity, transform.forward);

            DrivetrainOutput output = drivetrain.Step(throttleInput, brakeInput, ForwardSpeed, dt);
            steering.Step(steerInput, ForwardSpeed, dt);
            steering.GetWheelAngles(out float leftAngle, out float rightAngle);

            foreach (TruckWheel wheel in wheels)
            {
                float axleShare = wheel.steers
                    ? config.frontBrakeShare / Mathf.Max(1, frontCount)
                    : (1f - config.frontBrakeShare) / Mathf.Max(1, rearCount);
                float brakeTorque = output.BrakeTorque * axleShare;

                if (wheel.drives)
                {
                    wheel.collider.motorTorque = output.DriveTorque / drivenCount;
                    brakeTorque += output.EngineBrakeTorque / drivenCount;
                }
                if (wheel.steers) wheel.collider.steerAngle = wheel.isLeft ? leftAngle : rightAngle;
                wheel.collider.brakeTorque = brakeTorque;
            }

            Vector3 velocity = body.linearVelocity;
            body.AddForce(-0.5f * AirDensity * config.dragCoefficientArea * velocity.magnitude * velocity);
        }

        private void Update()
        {
            foreach (TruckWheel wheel in wheels) wheel.SyncVisual();
        }
    }
}
