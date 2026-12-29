using System;
using BharatTruck.Core;

namespace BharatTruck.Tests
{
    /// <summary>
    /// Drives a <see cref="HeavyTruck"/> over a height field with a six-degree-of-freedom rigid body that is
    /// integrated like PhysX (forces, then velocity, then pose) at Unity's fixed time step.
    /// </summary>
    internal sealed class TruckRig
    {
        public const float Dt = 0.02f;
        public static readonly Func<float, float, float> Level = (x, z) => 0f;

        public readonly HeavyTruck Truck;
        public Vec3 Position, Velocity, Spin;
        public Vec3 Right = new Vec3(1f, 0f, 0f), Up = new Vec3(0f, 1f, 0f), Forward = new Vec3(0f, 0f, 1f);
        public TruckControls Controls;
        public float Time;

        // Worst values seen since the last ClearStats.
        public int FewestWheels;
        public float LowestUp, WheelLiftSeconds, DeepestSink, PeakVerticalG, LowestRpm, HighestRpm, PeakSlip;

        private readonly HeavyTruckSpec spec;
        private readonly Func<float, float, float> height;
        private readonly Func<float, float, Surface> surface;
        private readonly GroundHit[] ground;
        private float qx, qy, qz, qw = 1f;

        public TruckRig(float cargoKg, Func<float, float, float> height = null, Func<float, float, Surface> surface = null,
            HeavyTruckSpec spec = null, float x = 0f, float z = 0f, float heading = 0f, float clearance = 0.04f)
        {
            this.spec = spec ?? new HeavyTruckSpec();
            this.height = height ?? Level;
            this.surface = surface ?? ((a, b) => Surface.Of(SurfaceType.Asphalt));
            Truck = new HeavyTruck(this.spec);
            Truck.SetCargo(cargoKg);
            ground = new GroundHit[Truck.Wheels.Length];

            // Start on the slope of the ground between the axles.
            float fx = (float)Math.Sin(heading), fz = (float)Math.Cos(heading);
            float pitch = (float)Math.Atan2(this.height(x + 2f * fx, z + 2f * fz) - this.height(x - 2f * fx, z - 2f * fz), 4.0);
            float roll = (float)Math.Atan2(this.height(x + fz, z - fx) - this.height(x - fz, z + fx), 2.0);
            float sp = (float)Math.Sin(-pitch / 2), cp = (float)Math.Cos(pitch / 2), sr = (float)Math.Sin(roll / 2), cr = (float)Math.Cos(roll / 2);
            float ax = sp * cr, ay = -sp * sr, az = cp * sr, aw = cp * cr, sh = (float)Math.Sin(heading / 2), ch = (float)Math.Cos(heading / 2);
            qx = ch * ax + sh * az; qy = ch * ay + sh * aw; qz = ch * az - sh * ax; qw = ch * aw - sh * ay;
            UpdateAxes();
            Vec3 com = Truck.Mass.CentreOfMass;
            Position = new Vec3(x, this.height(x, z) + clearance, z) + Up * com.Y + Forward * com.Z;
            ClearStats();
        }

        /// <summary>Cargo that rides along: it moves the centre of mass and is shaken loose. Null for a fixed weight.</summary>
        public CargoLoad Cargo { get; private set; }

        public TruckRig Carry(CargoLoad cargo)
        {
            Cargo = cargo;
            UpdateCargo();
            return this;
        }

        /// <summary>Call after cargo was added or taken off. The truck stays where it is while its centre of mass moves.</summary>
        public void UpdateCargo()
        {
            Vec3 before = Truck.Mass.CentreOfMass;
            Truck.SetCargo(Cargo.Kg, Cargo.CentreOfMass);
            Vec3 moved = Truck.Mass.CentreOfMass - before;
            Position += ToWorld(moved);
        }

        /// <summary>Turns a direction in truck space into world space.</summary>
        public Vec3 ToWorld(Vec3 local) => Right * local.X + Up * local.Y + Forward * local.Z;
        /// <summary>World position of a point in truck space.</summary>
        public Vec3 PointAt(Vec3 local) => Position + ToWorld(local - Truck.Mass.CentreOfMass);

        public float Kmh => Truck.Speed * MathUtil.MpsToKmh;

        public void ClearStats()
        {
            FewestWheels = Truck.Wheels.Length;
            LowestUp = 1f;
            WheelLiftSeconds = DeepestSink = PeakVerticalG = HighestRpm = PeakSlip = 0f;
            LowestRpm = float.MaxValue;
        }

        public TruckRig Settle()
        {
            Run(2f);
            ClearStats();
            return this;
        }

        public void Run(float seconds, Action onStep = null)
        {
            int steps = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                onStep?.Invoke();
                Step();
            }
        }

        private void Step()
        {
            Vec3 com = Truck.Mass.CentreOfMass;
            for (int i = 0; i < ground.Length; i++)
            {
                Vec3 local = Truck.HardPoint(Truck.Wheels[i]) - com;
                ground[i] = Probe(Position + Right * local.X + Up * local.Y + Forward * local.Z);
                if (ground[i].Found) DeepestSink = Math.Max(DeepestSink, spec.wheelRadius - ground[i].Distance);
            }
            Truck.Step(new BodyState { Position = Position, Right = Right, Up = Up, Forward = Forward, Velocity = Velocity, AngularVelocity = Spin },
                ground, Controls, Dt);

            MassProperties mass = Truck.Mass;
            Vec3 force = new Vec3(0f, -mass.Mass * HeavyTruck.Gravity, 0f) - Velocity * (0.6f * spec.dragArea * Velocity.Length), torque = default;
            int wheels = 0;
            foreach (WheelState w in Truck.Wheels)
            {
                PeakSlip = Math.Max(PeakSlip, Math.Abs(w.SlipRatio));
                if (!w.Grounded) continue;
                wheels++;
                force += w.Force;
                torque += Vec3.Cross(w.ContactPoint - Position, w.Force);
            }

            Velocity += force * (Dt / mass.Mass);
            if (Cargo != null)
            {
                float held = Cargo.Kg, across = Cargo.OffsetX;
                Cargo.Ride(Dt, force * (1f / mass.Mass), Right, Up, Truck.Speed);
                if (held != Cargo.Kg || across != Cargo.OffsetX) UpdateCargo();
            }
            Spin += Right * (Vec3.Dot(torque, Right) / mass.Inertia.X * Dt) + Up * (Vec3.Dot(torque, Up) / mass.Inertia.Y * Dt)
                    + Forward * (Vec3.Dot(torque, Forward) / mass.Inertia.Z * Dt);
            Spin *= 1f - 0.1f * Dt;
            Position += Velocity * Dt;
            float h = Dt * 0.5f, x = qx, y = qy, z = qz, w0 = qw;
            qx = x + h * (Spin.X * w0 + Spin.Y * z - Spin.Z * y);
            qy = y + h * (Spin.Y * w0 + Spin.Z * x - Spin.X * z);
            qz = z + h * (Spin.Z * w0 + Spin.X * y - Spin.Y * x);
            qw = w0 - h * (Spin.X * x + Spin.Y * y + Spin.Z * z);
            UpdateAxes();
            Time += Dt;

            if (float.IsNaN(Position.X + Position.Y + Position.Z + qw)) throw new InvalidOperationException("Physics blew up at " + Time + " s");
            FewestWheels = Math.Min(FewestWheels, wheels);
            if (wheels < ground.Length) WheelLiftSeconds += Dt;
            LowestUp = Math.Min(LowestUp, Up.Y);
            PeakVerticalG = Math.Max(PeakVerticalG, Math.Abs(force.Y) / mass.Mass / HeavyTruck.Gravity);
            LowestRpm = Math.Min(LowestRpm, Truck.EngineRpm);
            HighestRpm = Math.Max(HighestRpm, Truck.EngineRpm);
        }

        private GroundHit Probe(Vec3 origin)
        {
            float distance = 0f;
            for (int i = 0; i < 4; i++)
            {
                Vec3 p = origin - Up * distance;
                distance += (p.Y - height(p.X, p.Z)) / Up.Y;
            }
            if (Up.Y < 0.2f || distance > Truck.ProbeLength) return default;
            Vec3 hit = origin - Up * distance;
            const float e = 0.1f;
            float dx = (height(hit.X + e, hit.Z) - height(hit.X - e, hit.Z)) / (2f * e);
            float dz = (height(hit.X, hit.Z + e) - height(hit.X, hit.Z - e)) / (2f * e);
            return new GroundHit
            {
                Found = true, Distance = Math.Max(0.05f, distance), Normal = new Vec3(-dx, 1f, -dz).Normalized,
                Surface = surface(hit.X, hit.Z)
            };
        }

        private void UpdateAxes()
        {
            float l = 1f / (float)Math.Sqrt(qx * qx + qy * qy + qz * qz + qw * qw);
            qx *= l; qy *= l; qz *= l; qw *= l;
            Right = new Vec3(1 - 2 * (qy * qy + qz * qz), 2 * (qx * qy + qz * qw), 2 * (qx * qz - qy * qw));
            Up = new Vec3(2 * (qx * qy - qz * qw), 1 - 2 * (qx * qx + qz * qz), 2 * (qy * qz + qx * qw));
            Forward = new Vec3(2 * (qx * qz + qy * qw), 2 * (qy * qz - qx * qw), 1 - 2 * (qx * qx + qy * qy));
        }
    }
}
