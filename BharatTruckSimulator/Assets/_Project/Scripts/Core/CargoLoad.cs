using System;

namespace BharatTruck.Core
{
    public enum CargoKind { Sand, Soil, Gravel, Rocks, Bricks, Cement }

    /// <summary>The cargo space in truck space: metres, x right, y up from the wheel-contact plane, z forward.</summary>
    [Serializable]
    public struct CargoBay
    {
        public float floorY, centreZ, halfWidth, halfLength, wallHeight;
        /// <summary>Axis the body tips around.</summary>
        public float hingeY, hingeZ;

        public CargoBay(float floorY, float centreZ, float halfWidth, float halfLength, float wallHeight, float hingeY, float hingeZ)
        {
            this.floorY = floorY; this.centreZ = centreZ; this.halfWidth = halfWidth; this.halfLength = halfLength;
            this.wallHeight = wallHeight; this.hingeY = hingeY; this.hingeZ = hingeZ;
        }
    }

    public sealed class CargoMaterial
    {
        /// <summary>Bulk density, kg/m³.</summary>
        public float Density;
        /// <summary>Floor angle in degrees at which it starts to run out.</summary>
        public float SlideAngle;
        /// <summary>How easily it is shaken out, and how much the wind takes at speed.</summary>
        public float Loose, Wind;
        /// <summary>Weight of one falling piece in kg; 0 = it trickles.</summary>
        public float Lump;
        /// <summary>How easily it breaks, and the share broken by tipping it out.</summary>
        public float Brittle, TipLoss;
        public string Name;
        /// <summary>0xRRGGBB.</summary>
        public int Colour;

        private static readonly CargoMaterial[] All =
        {
            new CargoMaterial { Name = "SAND", Density = 1600f, SlideAngle = 31f, Loose = 1f, Wind = 1f, Colour = 0xdcb566 },
            new CargoMaterial { Name = "SOIL", Density = 1350f, SlideAngle = 36f, Loose = 0.7f, Wind = 0.4f, Colour = 0x9a4a26 },
            new CargoMaterial { Name = "GRAVEL", Density = 1550f, SlideAngle = 34f, Loose = 0.8f, Colour = 0x8d8a84 },
            new CargoMaterial { Name = "ROCKS", Density = 1650f, SlideAngle = 33f, Loose = 0.5f, Lump = 110f, Colour = 0x77706a },
            new CargoMaterial { Name = "BRICKS", Density = 1500f, SlideAngle = 30f, Loose = 0.25f, Lump = 40f, Brittle = 1f, TipLoss = 0.1f, Colour = 0xb4472a },
            new CargoMaterial { Name = "CEMENT", Density = 1400f, SlideAngle = 28f, Loose = 0.1f, Lump = 50f, Brittle = 0.6f, TipLoss = 0.05f, Colour = 0x9b9890 }
        };

        public static CargoMaterial Of(CargoKind kind) => All[(int)kind];
    }

    /// <summary>What left the truck: total weight, and how much of it was broken.</summary>
    public struct CargoAmount
    {
        public float Kg, Broken;
        public CargoAmount(float kg, float broken) { Kg = kg; Broken = broken; }
    }

    /// <summary>The cargo on one truck: weight, balance, spillage, breakage and pouring. No engine dependency.</summary>
    public sealed class CargoLoad
    {
        /// <summary>No truck can be filled beyond this share of its rated load.</summary>
        public const float HardLimit = 1.35f;
        private const float FeelTime = 0.07f;

        public readonly CargoKind Kind;
        public readonly CargoMaterial Material;
        public readonly float RatedKg;
        private readonly CargoBay bay;
        private float owed, feltUp = 1f, feltSide;

        /// <summary>shake: share of the usual losses, less with better springs.</summary>
        public CargoLoad(CargoKind kind, float ratedKg, CargoBay bay, float shake = 1f)
        {
            ShakeShare = shake;
            Kind = kind;
            Material = CargoMaterial.Of(kind);
            RatedKg = ratedKg;
            this.bay = bay;
        }

        /// <summary>Share of the usual shaking losses the truck's springs let through.</summary>
        public float ShakeShare { get; set; }
        public float Kg { get; private set; }
        /// <summary>Broken goods still on the truck, included in <see cref="Kg"/>.</summary>
        public float Broken { get; private set; }
        /// <summary>Fallen off while driving, in total.</summary>
        public float Lost { get; private set; }
        /// <summary>Balance of the load, from the middle of the bay: metres right and forward.</summary>
        public float OffsetX { get; private set; }
        public float OffsetZ { get; private set; }
        /// <summary>Angle of the tipped body, radians.</summary>
        public float TipAngle { get; private set; }

        public float MaxKg => Math.Min(RatedKg * HardLimit, bay.halfWidth * bay.halfLength * 4f * bay.wallHeight * Material.Density);
        public float Volume => Kg / Material.Density;
        /// <summary>Average depth of the heap; it does not reach into the corners.</summary>
        public float Height => Volume / (4f * bay.halfWidth * bay.halfLength * 0.85f);

        /// <summary>In truck space. It swings back and up with a raised body.</summary>
        public Vec3 CentreOfMass
        {
            get
            {
                float y = bay.floorY + Height * 0.5f - bay.hingeY, z = bay.centreZ + OffsetZ - bay.hingeZ;
                float c = (float)Math.Cos(TipAngle), s = (float)Math.Sin(TipAngle);
                return new Vec3(OffsetX, bay.hingeY + y * c + z * s, bay.hingeZ - y * s + z * c);
            }
        }

        /// <summary>Drops cargo onto the floor at x, z from the middle of the bay. Returns the weight that fitted.</summary>
        public float Add(float kg, float x = 0f, float z = 0f)
        {
            kg = MathUtil.Clamp(kg, 0f, Math.Max(0f, MaxKg - Kg));
            if (kg <= 0f) return 0f;
            float total = Kg + kg;
            OffsetX = (OffsetX * Kg + MathUtil.Clamp(x, -bay.halfWidth * 0.6f, bay.halfWidth * 0.6f) * kg) / total;
            OffsetZ = (OffsetZ * Kg + MathUtil.Clamp(z, -bay.halfLength * 0.7f, bay.halfLength * 0.7f) * kg) / total;
            Kg = total;
            return kg;
        }

        /// <summary>Puts back the cargo of a saved game.</summary>
        public void Resume(float kg, float broken, float lost, float x, float z)
        {
            Kg = MathUtil.Clamp(kg, 0f, MaxKg);
            Broken = MathUtil.Clamp(broken, 0f, Kg);
            Lost = lost;
            OffsetX = Kg > 0f ? MathUtil.Clamp(x, -bay.halfWidth, bay.halfWidth) : 0f;
            OffsetZ = Kg > 0f ? MathUtil.Clamp(z, -bay.halfLength, bay.halfLength) : 0f;
        }

        /// <summary>Takes cargo off, broken goods in proportion.</summary>
        public CargoAmount Take(float kg)
        {
            kg = MathUtil.Clamp(kg, 0f, Kg);
            float broken = Kg > 0f ? Broken * kg / Kg : 0f;
            Kg -= kg;
            Broken -= broken;
            if (Kg >= 1f) return new CargoAmount(kg, broken);
            var all = new CargoAmount(kg + Kg, broken + Broken);
            Kg = Broken = OffsetX = OffsetZ = 0f;
            return all;
        }

        /// <summary>
        /// One time step of driving. The force the cargo feels comes from the truck's acceleration, smoothed over a few
        /// hundredths of a second. Kg of the result fell off, Broken broke but stayed on the truck.
        /// </summary>
        public CargoAmount Ride(float dt, Vec3 acceleration, Vec3 right, Vec3 up, float speed)
        {
            const float g = 9.81f;
            var felt = acceleration + new Vec3(0f, g, 0f);
            float k = 1f - (float)Math.Exp(-dt / FeelTime);
            feltUp += (Vec3.Dot(felt, up) / g - feltUp) * k;
            feltSide += (Vec3.Dot(felt, right) / g - feltSide) * k;
            return Shake(dt, feltUp, feltSide, Math.Abs(speed), up.Y);
        }

        /// <summary>up and side: force on the cargo in g along the truck's axes (1 and 0 at rest); upright: 1 level, 0 on its side.</summary>
        public CargoAmount Shake(float dt, float up, float side, float speed, float upright)
        {
            if (Kg <= 0f) return default;
            float full = Kg / RatedKg, heaped = 0.35f + 0.65f * full + 4f * Over(full, 1f);
            float bounce = Over(Math.Abs(up - 1f), 0.22f), sway = Over(Math.Abs(side), 0.24f);
            float rate = Material.Loose * heaped * (0.05f * bounce + 0.1f * sway) + Material.Wind * heaped * 0.00012f * Over(speed, 12.5f);
            rate *= ShakeShare;
            bool toppled = upright < 0.55f;
            if (toppled) rate += 0.8f * (1f - upright);
            float broke = Break(Kg * ((0.045f * bounce + 0.02f * sway) * ShakeShare + (toppled ? 0.3f : 0f)) * dt);
            // The heap creeps to the outside of the bend.
            if (sway > 0f)
                OffsetX = MathUtil.Clamp(OffsetX - Math.Sign(side) * sway * (0.6f - 0.4f * Material.Brittle) * dt, -0.3f * bay.halfWidth, 0.3f * bay.halfWidth);
            owed += Kg * Math.Min(1f, rate * dt);
            float fell = Material.Lump > 0f ? (float)Math.Floor(owed / Material.Lump) * Material.Lump : owed;
            owed -= fell;
            return new CargoAmount(Lose(fell), broke);
        }

        /// <summary>A collision that changes the truck's speed by this much, m/s.</summary>
        public CargoAmount Hit(float speedChange)
        {
            float k = Over(speedChange, 1.5f);
            if (Kg <= 0f || k <= 0f) return default;
            float broke = Break(Kg * 0.022f * k), fell = Kg * Math.Min(0.3f, 0.012f * k * (0.4f + Material.Loose));
            if (Material.Lump > 0f) fell = (float)Math.Round(fell / Material.Lump) * Material.Lump;
            return new CargoAmount(Lose(fell), broke);
        }

        /// <summary>Body raised by this angle, truck pitched nose-up by pitch, both in radians. Returns what ran out over the tail.</summary>
        public CargoAmount Pour(float dt, float tipAngle, float pitch = 0f)
        {
            TipAngle = tipAngle;
            float steep = Over((tipAngle + pitch) * 57.29578f, Material.SlideAngle) / 10f;
            if (Kg <= 0f || steep <= 0f) return default;
            OffsetZ = Math.Max(-bay.halfLength * 0.7f, OffsetZ - steep * dt * 1.2f);
            CargoAmount poured = Take((RatedKg * 0.22f + Kg * 0.3f) * steep * dt);
            poured.Broken = Math.Min(poured.Kg, poured.Broken + (poured.Kg - poured.Broken) * Material.TipLoss);
            return poured;
        }

        /// <summary>Forgets the force felt so far, after the truck was placed somewhere else.</summary>
        public void Calm() { feltUp = 1f; feltSide = 0f; }

        private float Break(float kg)
        {
            kg = Math.Min(Over(Kg, Broken), Material.Brittle * kg);
            Broken += kg;
            return kg;
        }

        private float Lose(float kg)
        {
            if (kg <= 0f) return 0f;
            kg = Take(kg).Kg;
            Lost += kg;
            return kg;
        }

        private static float Over(float value, float limit) => Math.Max(0f, value - limit);
    }
}
