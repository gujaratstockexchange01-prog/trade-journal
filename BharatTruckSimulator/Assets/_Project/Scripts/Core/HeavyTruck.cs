using System;

namespace BharatTruck.Core
{
    /// <summary>Centre-of-mass state of the truck's rigid body, in world axes.</summary>
    public struct BodyState
    {
        public Vec3 Position, Right, Up, Forward, Velocity, AngularVelocity;
    }

    /// <summary>Ground found below a wheel's hard point, measured along the truck's down axis.</summary>
    public struct GroundHit
    {
        public bool Found;
        public float Distance;
        public Vec3 Normal;
        public Surface Surface;
    }

    public struct TruckControls
    {
        /// <summary>-1..1, positive turns towards +x.</summary>
        public float Steer;
        /// <summary>0..1. Clutch: 1 = pedal fully pressed; ignored in automatic mode.</summary>
        public float Throttle, Brake, Clutch;
    }

    public struct MassProperties
    {
        public float Mass;
        public Vec3 CentreOfMass;
        /// <summary>Diagonal inertia about the centre of mass, in truck axes.</summary>
        public Vec3 Inertia;
    }

    public sealed class WheelState
    {
        public float X, Z;
        public bool Steers, Drives;
        /// <summary>Spin in rad/s and accumulated roll in radians.</summary>
        public float Spin, Angle;
        /// <summary>Steer angle in radians.</summary>
        public float Steer;
        /// <summary>Spring compression in metres, 0 = full droop. A wheel on a balance beam can hang a little lower.</summary>
        public float Compression;
        /// <summary>Tyre load in newtons.</summary>
        public float Load;
        public float SlipRatio, SlipAngle;
        public bool Grounded;
        /// <summary>How deep the tyre has settled into soft ground, in metres.</summary>
        public float Sinkage;
        public Vec3 Force, ContactPoint, Normal;

        internal float Inertia, SpringMain, SpringHelper, HelperStart, Damper, TreadX, TreadY, AbsRelease = 1f;
        internal float BrakeTorque, Vx, Vy, Fx, SumX, SumY, BrakeImpulse, DiffImpulse;
        internal float Raw, Effective, Closing, Plough, Turn;
        internal WheelState Mate;
        internal Vec3 Velocity, Along, Side;
        internal Surface Surface;
    }

    /// <summary>
    /// Heavy-truck physics: diesel engine, clutch, manual and automatic gearbox, differential, leaf springs,
    /// anti-roll, tyre slip and air brakes with ABS. Engine-independent: the caller supplies the body state and
    /// the ground under each wheel, then applies each wheel's Force at its ContactPoint.
    /// </summary>
    public sealed class HeavyTruck
    {
        public const float Gravity = 9.81f;
        private const float Rpm = MathUtil.RadPerSecToRpm;
        private const float Substep = 0.002f;
        /// <summary>How far a balance-beam wheel can drop below the empty spring, in metres.</summary>
        public const float BeamDrop = 0.1f;

        private readonly HeavyTruckSpec spec;
        private readonly WheelState[] wheels;
        private readonly int frontCount, rearCount, drivenCount;
        private readonly float frontZ, rearZ, wheelbase, drivenInertia, brakeNm, holdNm, clutchNm;

        private MassProperties mass;
        private float engineSpeed, clutchEngaged, shiftTimer, shiftCooldown, crankTimer, holdTimer;
        private float airPressure, blipRpm, axleTorque, driveForce;
        private int engagedGear;
        private bool holding;

        public HeavyTruck(HeavyTruckSpec spec)
        {
            this.spec = spec ?? throw new ArgumentNullException(nameof(spec));
            if (spec.forwardRatios == null || spec.forwardRatios.Length == 0)
                throw new ArgumentException("At least one forward gear is required.", nameof(spec));
            if (spec.axles == null || spec.axles.Length < 2)
                throw new ArgumentException("At least two axles are required.", nameof(spec));

            wheels = new WheelState[spec.axles.Length * 2];
            for (int i = 0; i < wheels.Length; i++)
            {
                AxleSpec axle = spec.axles[i / 2];
                wheels[i] = new WheelState
                {
                    X = i % 2 == 0 ? -spec.halfTrack : spec.halfTrack, Z = axle.z, Steers = axle.steers, Drives = axle.drives,
                    Inertia = axle.drives ? spec.drivenWheelInertia : spec.wheelInertia
                };
                if (axle.steers) { frontZ += axle.z; frontCount++; } else { rearZ += axle.z; rearCount++; }
                if (axle.drives) { drivenCount++; drivenInertia = spec.drivenWheelInertia; }
            }
            if (frontCount == 0 || rearCount == 0 || drivenCount == 0)
                throw new ArgumentException("The truck needs steered, unsteered and driven axles.", nameof(spec));
            // Rear axles close together share a balance beam: when one wheel climbs, its partner is pressed down.
            for (int i = 0; i + 2 < wheels.Length; i++)
            {
                WheelState a = wheels[i], b = wheels[i + 2];
                if (a.Mate != null || !a.Drives || !b.Drives || a.Z - b.Z >= 1.7f) continue;
                a.Mate = b;
                b.Mate = a;
            }
            frontZ /= frontCount;
            rearZ /= rearCount;
            wheelbase = frontZ - rearZ;

            // Leaf springs: a main pack sized for the empty truck, plus a helper pack that joins in under load.
            MassProperties empty = MassFor(0f), full = MassFor(spec.ratedCargoKg);
            foreach (WheelState w in wheels)
            {
                float e = StaticLoad(w, empty), n = StaticLoad(w, full);
                w.SpringMain = Math.Max(e / 0.12f, n / 0.34f);
                w.HelperStart = 0.13f;
                w.SpringHelper = Math.Max(0f, (n - w.SpringMain * 0.2f) / 0.07f);
                w.Damper = 0.62f * (float)Math.Sqrt((w.SpringMain + w.SpringHelper * 0.5f) * (e + n) * 0.5f / Gravity);
            }
            brakeNm = full.Mass * spec.brakeDeceleration * spec.wheelRadius;
            holdNm = full.Mass * Gravity * 0.3f * spec.wheelRadius;
            clutchNm = spec.peakTorqueNm * 1.9f;
            SetCargo(0f);
            Reset();
        }

        public WheelState[] Wheels => wheels;
        public MassProperties Mass => mass;
        public float CargoKg { get; private set; }
        public bool Automatic { get; private set; } = true;
        public DifferentialMode Differential { get; set; } = DifferentialMode.LimitedSlip;
        /// <summary>Selected gear: -1 reverse, 0 neutral, 1.. forward.</summary>
        public int Gear { get; private set; }
        public DriveDirection Direction => Gear < 0 ? DriveDirection.Reverse : DriveDirection.Forward;
        public string GearLabel => Gear < 0 ? "R" : Gear == 0 ? "N" : (Automatic ? "D" : "M") + Gear;
        public float EngineRpm => engineSpeed * Rpm;
        public bool EngineRunning { get; private set; }
        public bool IsShifting => shiftTimer > 0f;
        public bool AbsActive { get; private set; }
        /// <summary>Signed speed along the nose, m/s.</summary>
        public float Speed { get; private set; }
        /// <summary>Centre-line steer angle in radians.</summary>
        public float SteerAngle { get; private set; }

        /// <summary>Height of the suspension hard points above the wheel-contact plane.</summary>
        public float HardPointY => spec.wheelRadius + spec.suspensionTravel - 0.16f;
        /// <summary>How far below a hard point the ground can still carry a wheel.</summary>
        public float ProbeLength => spec.wheelRadius + spec.suspensionTravel + BeamDrop;
        public Vec3 HardPoint(WheelState w) => new Vec3(w.X, HardPointY, w.Z);
        /// <summary>Wheel centre in truck space. Always between full droop and full bump, so wheels never detach.</summary>
        public Vec3 WheelCentre(WheelState w) => new Vec3(w.X, HardPointY - spec.suspensionTravel + w.Compression, w.Z);

        /// <summary>at: centre of mass of the cargo in truck space, or the usual place for a level load.</summary>
        public void SetCargo(float kg, Vec3? at = null)
        {
            CargoKg = Math.Max(0f, kg);
            mass = MassFor(CargoKg, at);
        }

        public void Reset()
        {
            engagedGear = Gear = Automatic ? 1 : 0;
            engineSpeed = spec.idleRpm / Rpm;
            clutchEngaged = shiftTimer = shiftCooldown = crankTimer = holdTimer = 0f;
            airPressure = axleTorque = driveForce = SteerAngle = Speed = 0f;
            EngineRunning = holding = true;
            AbsActive = false;
            foreach (WheelState w in wheels)
            {
                w.Spin = w.TreadX = w.TreadY = w.Compression = w.Load = w.SlipRatio = w.SlipAngle = w.Sinkage = w.Plough = 0f;
                w.AbsRelease = 1f;
                w.Grounded = false;
            }
        }

        public void SetAutomatic(bool on)
        {
            Automatic = on;
            if (on)
            {
                if (Gear == 0) engagedGear = Gear = 1;
                EngineRunning = true;
            }
            else if (Math.Abs(Speed) < 0.5f)
            {
                // A stopped manual truck waits in neutral, so it cannot stall by itself.
                engagedGear = Gear = 0;
                shiftTimer = 0f;
            }
        }

        /// <returns>False when the truck is moving too fast to change direction.</returns>
        public bool TrySetDirection(DriveDirection direction)
        {
            if (direction == Direction) return true;
            if (Math.Abs(Speed) > spec.directionChangeSpeedMps) return false;
            BeginShift(direction == DriveDirection.Reverse ? -1 : 1);
            return true;
        }

        /// <summary>Manual shift. Needs the clutch pedal, or revs that already match.</summary>
        /// <returns>False when refused: automatic mode, no clutch, or the engine would over-rev.</returns>
        public bool TryShift(int step, float clutchPedal)
        {
            int gear = Math.Max(-1, Math.Min(spec.forwardRatios.Length, Gear + step));
            if (gear == Gear || Automatic) return false;
            float target = Speed / spec.wheelRadius * Ratio(gear) * Rpm;
            if (gear != 0 && (target > spec.maxRpm || gear * Speed < -1f)) return false;
            if (gear != 0 && clutchPedal < 0.5f && Math.Abs(target - EngineRpm) > 200f) return false;
            engagedGear = Gear = gear;
            return true;
        }

        /// <summary>Full-throttle engine torque at the given revs.</summary>
        public float TorqueAt(float rpm)
        {
            if (rpm < spec.idleRpm)
                return spec.peakTorqueNm * spec.idleTorqueFactor * MathUtil.Clamp01((rpm - 250f) / (spec.idleRpm - 250f));
            if (rpm < spec.peakTorqueStartRpm)
                return spec.peakTorqueNm * MathUtil.Lerp(spec.idleTorqueFactor, 1f,
                    (rpm - spec.idleRpm) / (spec.peakTorqueStartRpm - spec.idleRpm));
            if (rpm <= spec.peakTorqueEndRpm) return spec.peakTorqueNm;
            return spec.peakTorqueNm * MathUtil.Lerp(1f, spec.maxRpmTorqueFactor,
                (rpm - spec.peakTorqueEndRpm) / (spec.maxRpm - spec.peakTorqueEndRpm));
        }

        /// <summary>Largest road-wheel angle that keeps the loaded truck clear of its rollover and grip limits.</summary>
        public float SteerLimit(float speed, float grip)
        {
            float lateral = Math.Min(0.52f * spec.halfTrack / mass.CentreOfMass.Y, 0.75f * grip) * Gravity;
            return Math.Min(0.66f, (float)Math.Atan(lateral * wheelbase / Math.Max(1f, speed * speed)));
        }

        public void Step(in BodyState body, GroundHit[] ground, in TruckControls controls, float dt)
        {
            float radius = spec.wheelRadius;
            Speed = Vec3.Dot(body.Velocity, body.Forward);
            float foot = MathUtil.Clamp01(controls.Brake);
            // Foot brake cuts the throttle, as on any drive-by-wire truck.
            float throttle = foot > 0.05f ? 0f : MathUtil.Clamp01(controls.Throttle);

            float grip = 0f, rolling = 0f;
            int hits = 0;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (!ground[i].Found) continue;
                grip += ground[i].Surface.Grip * spec.tyreGrip;
                rolling += ground[i].Surface.Rolling + wheels[i].Plough;
                hits++;
            }
            grip = hits > 0 ? grip / hits : 0.8f;
            rolling = hits > 0 ? rolling / hits : 0f;

            float steerTarget = MathUtil.Clamp(controls.Steer, -1f, 1f) * SteerLimit(Speed, grip);
            SteerAngle = MathUtil.MoveTowards(SteerAngle, steerTarget, 0.95f * dt);
            UpdateGearbox(throttle, foot, MathUtil.Clamp01(controls.Clutch), body.Forward.Y, rolling, dt);
            // Air pressure builds up and bleeds off.
            airPressure = MathUtil.MoveTowards(airPressure, foot, dt * (foot > airPressure ? 4f : 6f));

            float totalLoad = UpdateSuspension(body, ground, dt);
            PrepareTyres(body, totalLoad);
            SpinWheels(throttle, foot, dt);
            FinishTyres(foot, dt, radius);
        }

        private float UpdateSuspension(in BodyState body, GroundHit[] ground, float dt)
        {
            float travel = spec.suspensionTravel;
            for (int i = 0; i < wheels.Length; i++)
            {
                WheelState w = wheels[i];
                float distance = 0f;
                if (ground[i].Found)
                {
                    Vec3 hard = body.Position + body.Right * (w.X - mass.CentreOfMass.X)
                                + body.Up * (HardPointY - mass.CentreOfMass.Y) + body.Forward * (w.Z - mass.CentreOfMass.Z);
                    w.Surface = ground[i].Surface;
                    Vec3 top = hard - body.Up * ground[i].Distance;
                    if (w.Surface.Rough > 0f) ground[i].Distance -= w.Surface.Rough * Surface.Roughness(top.X, top.Z);
                    Settle(w, dt);
                    distance = ground[i].Distance + w.Sinkage;
                    w.ContactPoint = hard - body.Up * distance;
                    w.Normal = ground[i].Normal;
                    w.Velocity = body.Velocity + Vec3.Cross(body.AngularVelocity, w.ContactPoint - body.Position);
                    w.Closing = -Vec3.Dot(w.Velocity, w.Normal);
                }
                w.Raw = ground[i].Found ? travel + spec.wheelRadius - distance : -1f;
                w.Grounded = w.Raw > (w.Mate != null ? -BeamDrop : 0f);
            }

            foreach (WheelState w in wheels)
            {
                float x = w.Raw, closing = w.Closing, share = 1f;
                if (w.Mate != null)
                {
                    // Both springs feel the average of the pair; a wheel in the air leaves its load to its partner.
                    x = (Math.Max(x, -BeamDrop) + Math.Max(w.Mate.Raw, -BeamDrop)) * 0.5f;
                    if (!w.Mate.Grounded) share = 2f; else closing = (closing + w.Mate.Closing) * 0.5f;
                }
                w.Effective = MathUtil.Clamp(x, 0f, travel);
                w.Load = 0f;
                if (!w.Grounded)
                {
                    w.Compression = w.TreadX = w.TreadY = w.SlipRatio = w.SlipAngle = 0f;
                    w.Force = default;
                    continue;
                }
                w.Compression = Math.Min(w.Raw, travel);
                if (x <= 0f) continue;
                w.Load = share * (w.SpringMain * x + w.SpringHelper * Math.Max(0f, x - w.HelperStart)
                         + 14f * w.SpringMain * Math.Max(0f, x - (travel - 0.05f)) // rubber bump stop
                         + w.Damper * (closing > 0f ? 0.8f : 1.2f) * closing);
            }

            // The anti-roll bar moves load across an axle but can never pull on the ground.
            for (int i = 0; i < wheels.Length; i += 2)
            {
                WheelState a = wheels[i], b = wheels[i + 1];
                float f = MathUtil.Clamp((a.Effective - b.Effective) * a.SpringMain * 0.8f, -Math.Max(0f, b.Load), Math.Max(0f, a.Load));
                if (a.Grounded) a.Load += f;
                if (b.Grounded) b.Load -= f;
            }

            float total = 0f;
            foreach (WheelState w in wheels)
            {
                w.Load = Math.Max(0f, w.Load);
                total += w.Load;
            }
            return total;
        }

        /// <summary>Soft ground gives way under the load, and more under a spinning tyre.</summary>
        private void Settle(WheelState w, float dt)
        {
            Surface s = w.Surface;
            float deep = 0f;
            if (s.Sink > 0f)
                deep = s.Sink * Math.Min(1.5f, (float)Math.Sqrt(Math.Max(0f, w.Load) / (w.Drives ? 2f : 1f) / 30000f)) // twin tyres share the load
                       + s.Dig * MathUtil.Clamp01(Math.Abs(w.Spin * spec.wheelRadius - Speed) / 3f);
            w.Sinkage += (deep - w.Sinkage) * Math.Min(1f, dt * 6f);
            w.Plough = s.Drag * w.Sinkage + s.Thick * Math.Abs(Speed);
        }

        private void PrepareTyres(in BodyState body, float totalLoad)
        {
            float tan = (float)Math.Tan(SteerAngle);
            AbsActive = false;
            foreach (WheelState w in wheels)
            {
                // Ackermann: every steered wheel points around the same turning centre.
                w.Steer = w.Steers && Math.Abs(tan) > 1e-4f ? (float)Math.Atan((w.Z - rearZ) / (wheelbase / tan - w.X)) : 0f;
                // The load-sensing valve sends each wheel the share its weight can use.
                w.BrakeTorque = airPressure * brakeNm * w.AbsRelease * w.Load / Math.Max(totalLoad, mass.Mass * Gravity)
                                + (holding ? holdNm / wheels.Length : 0f);
                w.SumX = w.SumY = w.Turn = 0f;
                if (!w.Grounded) continue;
                Vec3 heading = body.Forward * (float)Math.Cos(w.Steer) + body.Right * (float)Math.Sin(w.Steer);
                w.Along = (heading - w.Normal * Vec3.Dot(heading, w.Normal)).Normalized;
                w.Side = Vec3.Cross(w.Normal, w.Along);
                w.Vx = Vec3.Dot(w.Velocity, w.Along);
                w.Vy = Vec3.Dot(w.Velocity, w.Side);
            }
        }

        /// <summary>Tyres, wheels, differential, clutch and engine, solved together in 2 ms steps.</summary>
        private void SpinWheels(float throttle, float foot, float dt)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(dt / Substep - 1e-3f));
            float h = dt / steps, radius = spec.wheelRadius, efficiency = spec.efficiency;
            float limitKmh = Gear < 0 ? spec.maxReverseKmh : spec.maxForwardKmh;
            float governor = MathUtil.Clamp01((limitKmh - Math.Abs(Speed) * MathUtil.MpsToKmh) / 4f);
            float ratio = Ratio(engagedGear), capacity = engagedGear != 0 ? clutchEngaged * clutchNm : 0f;
            float clutchSum = 0f;

            for (int k = 0; k < steps; k++)
            {
                foreach (WheelState w in wheels) StepTread(w, h, 1f / steps);

                float engine = Math.Max(0f, engineSpeed + EngineTorque(throttle * governor, foot) / spec.engineInertia * h);
                foreach (WheelState w in wheels)
                {
                    w.Spin -= w.Fx * radius / w.Inertia * h;
                    w.BrakeImpulse = w.DiffImpulse = 0f;
                }

                float locking = Differential switch
                {
                    DifferentialMode.Locked => 1e9f,
                    DifferentialMode.LimitedSlip => 900f + 0.3f * Math.Abs(axleTorque) / drivenCount,
                    _ => 60f
                };
                float clutchImpulse = 0f;
                for (int iteration = 0; iteration < 6; iteration++)
                {
                    if (capacity > 0f)
                    {
                        // Clutch: friction that tries to match both sides, up to what its springs can hold.
                        float wanted = clutchImpulse + (engine - DrivenAverage() * ratio)
                            / (1f / spec.engineInertia + ratio * ratio * efficiency / (drivenCount * drivenInertia));
                        float next = MathUtil.Clamp(wanted, -capacity * h, capacity * h), change = next - clutchImpulse;
                        clutchImpulse = next;
                        engine -= change / spec.engineInertia;
                        foreach (WheelState w in wheels)
                            if (w.Drives) w.Spin += change * ratio * efficiency / (drivenCount * drivenInertia);
                    }

                    float average = DrivenAverage();
                    foreach (WheelState w in wheels)
                    {
                        if (w.Drives)
                        {
                            float next = MathUtil.Clamp(w.DiffImpulse + (average - w.Spin) * w.Inertia, -locking * h, locking * h);
                            w.Spin += (next - w.DiffImpulse) / w.Inertia;
                            w.DiffImpulse = next;
                        }
                    }
                    foreach (WheelState w in wheels)
                    {
                        // Brakes and rolling resistance only ever stop a wheel.
                        float limit = (w.BrakeTorque + (w.Grounded ? w.Surface.Rolling * w.Load * radius : 0f)) * h;
                        float next = MathUtil.Clamp(w.BrakeImpulse - w.Spin * w.Inertia, -limit, limit);
                        w.Spin += (next - w.BrakeImpulse) / w.Inertia;
                        w.BrakeImpulse = next;
                    }
                }
                engineSpeed = Math.Max(0f, engine);
                axleTorque = clutchImpulse / h * ratio * efficiency;
                clutchSum += clutchImpulse / dt;
                foreach (WheelState w in wheels)
                {
                    w.Angle = (w.Angle + w.Spin * h) % (2f * (float)Math.PI);
                    w.Turn += w.Spin / steps;
                }
            }
            driveForce = clutchSum * ratio * efficiency / radius;
            if (EngineRunning && EngineRpm < 330f && !Automatic) EngineRunning = false; // stalled
        }

        /// <summary>Tread deflection: a spring at rest, slip ratio and slip angle once rolling.</summary>
        private void StepTread(WheelState w, float h, float weight)
        {
            w.Fx = 0f;
            if (!w.Grounded) return;
            float rim = w.Spin * spec.wheelRadius, slide = w.Vx - rim;
            float stiffX = 31f * w.Surface.Stiffness * w.Load, stiffY = 11.7f * w.Surface.Stiffness * w.Load;
            w.TreadX = (w.TreadX + slide * h) / (1f + Math.Max(Math.Abs(w.Vx), Math.Abs(rim)) * h / 0.45f);
            w.TreadY = (w.TreadY + w.Vy * h) / (1f + Math.Abs(w.Vx) * h / 0.6f);
            float fx = -stiffX * (w.TreadX + 0.04f * slide), fy = -stiffY * (w.TreadY + 0.05f * w.Vy);
            float wanted = Hypot(fx, fy);
            // Locked or spinning tyres grip less than rolling ones.
            float limit = w.Surface.Grip * spec.tyreGrip * w.Load * MathUtil.Lerp(1f, w.Surface.Slide, (Hypot(slide, w.Vy) - 0.6f) / 4f);
            if (wanted > limit)
            {
                fx *= limit / wanted;
                fy *= limit / wanted;
                float deflection = Hypot(stiffX * w.TreadX, stiffY * w.TreadY);
                if (deflection > limit) { w.TreadX *= limit / deflection; w.TreadY *= limit / deflection; }
            }
            w.Fx = fx;
            w.SumX += fx * weight;
            w.SumY += fy * weight;
        }

        private void FinishTyres(float foot, float dt, float radius)
        {
            foreach (WheelState w in wheels)
            {
                if (!w.Grounded) continue;
                float reference = Math.Max(Math.Abs(w.Vx), 1f);
                // Averaged over the step, so a shaking tyre is not taken for a sliding one.
                w.SlipRatio = (w.Turn * radius - w.Vx) / reference;
                w.SlipAngle = (float)Math.Atan2(w.Vy, reference);
                // ABS releases a wheel that is about to lock.
                bool skid = foot > 0.05f && Math.Abs(w.Vx) > 1.8f && w.SlipRatio * Math.Sign(w.Vx) < -0.16f;
                w.AbsRelease = skid ? Math.Max(0.08f, w.AbsRelease - dt * 14f) : Math.Min(1f, w.AbsRelease + dt * 5f);
                AbsActive |= skid;
                w.Force = w.Normal * w.Load + w.Along * (w.SumX - w.Plough * w.Load * MathUtil.Clamp(w.Vx / 0.3f, -1f, 1f)) + w.Side * w.SumY;
            }
        }

        private float EngineTorque(float throttle, float foot)
        {
            float rpm = EngineRpm;
            if (!EngineRunning) return crankTimer > 0f ? 260f : -180f;
            // The exhaust brake works together with the brake pedal.
            float drag = spec.engineFrictionNm * (0.4f + 0.6f * rpm / spec.maxRpm) * (foot > 0.05f && rpm > 900f ? 3f : 1f);
            float fuel = shiftTimer > 0f ? MathUtil.Clamp((blipRpm - rpm) / 250f, 0f, 0.8f) : throttle;
            fuel = Math.Max(fuel * MathUtil.Clamp01((spec.maxRpm - rpm) / 120f), MathUtil.Clamp01((spec.idleRpm + 40f - rpm) / 160f));
            return fuel * (TorqueAt(rpm) + drag) - drag;
        }

        /// <summary>Automatic shifting, clutch and hill hold.</summary>
        private void UpdateGearbox(float throttle, float foot, float pedal, float slope, float rolling, float dt)
        {
            float direction = Gear < 0 ? -1f : 1f;
            float weight = mass.Mass * Gravity;
            float resistance = weight * (slope * direction + rolling) + 0.6f * spec.dragArea * Speed * Speed;
            shiftCooldown = Math.Max(0f, shiftCooldown - dt);

            if (shiftTimer > 0f)
            {
                shiftTimer -= dt;
                if (shiftTimer < spec.shiftDuration * 0.55f) engagedGear = Gear;
                blipRpm = Math.Max(spec.idleRpm, RoadRpm(Gear));
                if (shiftTimer <= 0f) shiftCooldown = 0.35f;
            }
            else if (Automatic && Gear > 0 && shiftCooldown <= 0f)
            {
                float rpm = RoadRpm(Gear);
                float up = throttle > 0.02f ? MathUtil.Lerp(1700f, spec.shiftUpRpm, throttle) : spec.shiftUpRpm + 150f;
                float down = MathUtil.Lerp(900f, spec.shiftDownRpm, throttle);
                bool weak = throttle > 0.8f && Pull(Gear) < resistance * 1.02f;
                bool nextCanPull = Gear < spec.forwardRatios.Length
                    && (throttle < 0.02f || Pull(Gear + 1) > resistance * 1.1f || rpm > spec.maxRpm - 120f);
                if (rpm > up && nextCanPull) BeginShift(Gear + 1);
                else if (Gear > 1 && (rpm < down || weak) && RoadRpm(Gear - 1) < spec.shiftUpRpm) BeginShift(Gear - 1);
            }

            if (Automatic)
            {
                float rpm = RoadRpm(engagedGear), closing = spec.shiftDuration * 0.45f, target;
                if (foot >= 0.6f || EngineRpm < spec.idleRpm - 150f) target = 0f; // opens before a hard stop can stall the engine
                else if (shiftTimer > 0f) target = shiftTimer > closing ? 0f : 1f - shiftTimer / closing;
                else if (throttle > 0.01f)
                    target = rpm > 1000f ? 1f : Math.Max(EngineRpm > spec.idleRpm && rpm > 900f ? 0.8f : 0f,
                        MathUtil.Clamp01((EngineRpm - spec.idleRpm) / 850f));
                else target = rpm > 800f && EngineRpm > spec.idleRpm + 60f ? 1f : 0f;
                clutchEngaged = MathUtil.MoveTowards(clutchEngaged, target, dt * (target < clutchEngaged ? 30f : 5f));
            }
            else
            {
                clutchEngaged = shiftTimer > 0f ? 0f : (1f - pedal) * (1f - pedal);
                if (EngineRunning) crankTimer = 0f;
                else if (pedal > 0.5f || engagedGear == 0)
                {
                    crankTimer += dt;
                    if (crankTimer > 0.7f)
                    {
                        EngineRunning = true;
                        crankTimer = 0f;
                        engineSpeed = Math.Max(engineSpeed, spec.idleRpm / Rpm);
                    }
                }
            }

            // Hill hold grips when stopped off the throttle and lets go once the engine can carry the slope.
            bool free = Automatic || clutchEngaged < 0.05f || engagedGear == 0;
            if (Math.Abs(Speed) < 0.35f && throttle < 0.01f && free)
            {
                holding = true;
                holdTimer = 0f;
            }
            else if (holding)
            {
                holdTimer += dt;
                float needed = weight * Math.Max(0f, slope * direction) * 0.95f + 500f;
                if (Math.Abs(Speed) > 0.8f || holdTimer > 2.5f || driveForce * direction > needed || (throttle < 0.01f && !free))
                    holding = false;
            }
        }

        private void BeginShift(int gear)
        {
            Gear = gear;
            shiftTimer = spec.shiftDuration;
        }

        /// <summary>Signed total ratio, negative in reverse.</summary>
        private float Ratio(int gear) =>
            (gear < 0 ? -spec.reverseRatio : gear == 0 ? 0f : spec.forwardRatios[gear - 1]) * spec.finalDrive;

        /// <summary>Revs from road speed, not wheel speed, so wheelspin cannot cause gear hunting.</summary>
        private float RoadRpm(int gear) => Math.Max(0f, Speed / spec.wheelRadius * Ratio(gear) * Rpm);

        private float Pull(int gear) => TorqueAt(RoadRpm(gear)) * Math.Abs(Ratio(gear)) * spec.efficiency / spec.wheelRadius;

        private float DrivenAverage()
        {
            float sum = 0f;
            foreach (WheelState w in wheels) if (w.Drives) sum += w.Spin;
            return sum / drivenCount;
        }

        private float StaticLoad(WheelState w, in MassProperties p)
        {
            float front = (p.CentreOfMass.Z - rearZ) / wheelbase * p.Mass * Gravity;
            return w.Steers ? front / frontCount : (p.Mass * Gravity - front) / rearCount;
        }

        private MassProperties MassFor(float cargo, Vec3? at = null)
        {
            float total = spec.tareKg + cargo;
            var body = new Vec3(0f, spec.bodyComY, spec.bodyComZ);
            Vec3 load = at ?? new Vec3(0f, spec.cargoComY, spec.cargoComZ);
            Vec3 com = (body * spec.tareKg + load * cargo) * (1f / total);
            return new MassProperties
            {
                Mass = total,
                CentreOfMass = com,
                Inertia = BoxInertia(spec.tareKg, new Vec3(2.4f, 2f, 7.5f), body - com)
                          + BoxInertia(cargo, new Vec3(2.3f, 1.2f, 5.4f), load - com)
            };
        }

        private static Vec3 BoxInertia(float mass, Vec3 size, Vec3 offset)
        {
            float x = size.X * size.X / 12f + offset.X * offset.X;
            float y = size.Y * size.Y / 12f + offset.Y * offset.Y;
            float z = size.Z * size.Z / 12f + offset.Z * offset.Z;
            return new Vec3(y + z, x + z, x + y) * mass;
        }

        private static float Hypot(float a, float b) => (float)Math.Sqrt(a * a + b * b);
    }
}
