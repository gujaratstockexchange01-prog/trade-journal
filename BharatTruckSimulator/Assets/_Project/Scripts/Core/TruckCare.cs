using System;

namespace BharatTruck.Core
{
    /// <summary>Diesel and condition of a truck, in percent, and what they cost at the roadside.</summary>
    public struct TruckCare
    {
        /// <summary>Minutes a full tank lasts with the pedal down.</summary>
        public const float FullThrottleMinutes = 26f;
        public const float RupeesPerLitre = 90f, RupeesPerPercent = 120f, Worn = 35f;

        public float Fuel, Condition;

        public static TruckCare Fresh => new TruckCare { Fuel = 100f, Condition = 100f };

        /// <summary>Share of the engine's power left: a dry tank runs on reserve, a battered truck pulls less.</summary>
        public float Power => Math.Min(Fuel <= 0f ? 0.4f : 1f, Condition < Worn ? 0.65f : 1f);

        public static float TankLitres(float ratedCargoKg) => (float)Math.Round(ratedCargoKg / 120f + 60f);

        public void Burn(float seconds, float throttle) =>
            Fuel = Math.Max(0f, Fuel - seconds * (0.12f + 0.88f * throttle) * 100f / (FullThrottleMinutes * 60f));

        /// <summary>A knock at a speed in m/s. Gentle contact does nothing.</summary>
        public void Knock(float speed)
        {
            if (speed > 1.5f) Condition = Math.Max(0f, Condition - speed * 1.1f);
        }

        /// <summary>Price of filling up, or of as much as the money buys. 0 when there is nothing to do.</summary>
        public int RefuelPrice(float tankLitres, int money)
        {
            float litres = Math.Min((100f - Fuel) / 100f * tankLitres, money / RupeesPerLitre);
            return (100f - Fuel) / 100f * tankLitres < 3f || litres < 1f ? 0 : (int)Math.Round(litres * RupeesPerLitre);
        }

        public void Refuel(float tankLitres, int price) => Fuel = Math.Min(100f, Fuel + price / RupeesPerLitre / tankLitres * 100f);

        public int RepairPrice(int money)
        {
            float percent = Math.Min(100f - Condition, money / RupeesPerPercent);
            return 100f - Condition < 2f || percent < 1f ? 0 : (int)Math.Round(percent * RupeesPerPercent);
        }

        public void Repair(int price) => Condition = Math.Min(100f, Condition + price / RupeesPerPercent);
    }
}
