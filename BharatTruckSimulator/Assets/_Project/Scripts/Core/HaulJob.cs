using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    /// <summary>An order to carry one material from one work yard to another. Weight and pay are for the smallest truck.</summary>
    public sealed class HaulOrder
    {
        public readonly string Name, From, To;
        public readonly CargoKind Kind;
        public readonly float Kg, Pay;

        private HaulOrder(string name, CargoKind kind, float kg, float pay, string from, string to)
        {
            Name = name; Kind = kind; Kg = kg; Pay = pay; From = from; To = to;
        }

        /// <summary>Yard ids are those of <see cref="OffroadMap.Yards"/>.</summary>
        public static readonly HaulOrder[] All =
        {
            new HaulOrder("QUARRY SAND", CargoKind.Sand, 9000f, 42000f, "pit", "farm"),
            new HaulOrder("FARM SOIL", CargoKind.Soil, 7500f, 32000f, "farm", "hill"),
            new HaulOrder("HILL GRAVEL", CargoKind.Gravel, 9000f, 30000f, "hill", "pit"),
            new HaulOrder("HILL BOULDERS", CargoKind.Rocks, 9400f, 44000f, "hill", "farm"),
            new HaulOrder("BRICKS UPHILL", CargoKind.Bricks, 8000f, 40000f, "farm", "hill"),
            new HaulOrder("CEMENT TO PIT", CargoKind.Cement, 8000f, 48000f, "farm", "pit"),
            // Between yards of the open world: longer trips.
            new HaulOrder("FLYOVER GRAVEL", CargoKind.Gravel, 9400f, 64000f, "marble", "flyover"),
            new HaulOrder("MARBLE BLOCKS", CargoKind.Rocks, 9400f, 78000f, "marble", "tower"),
            new HaulOrder("SCHOOL BRICKS", CargoKind.Bricks, 8500f, 88000f, "bhatta", "school"),
            new HaulOrder("TOWER CEMENT", CargoKind.Cement, 8500f, 82000f, "farm", "tower")
        };

        /// <summary>Bigger trucks carry more per trip and are paid for it.</summary>
        public float KgFor(float ratedKg) => (float)Math.Round(Math.Min(ratedKg, Kg * Size(ratedKg)) / 100f) * 100f;
        public float PayFor(float ratedKg) => (float)Math.Round(Pay * (1f + (Size(ratedKg) - 1f) * 0.6f) / 500f) * 500f;
        private static float Size(float ratedKg) => ratedKg / 9400f;
    }

    /// <summary>What the unloading site pays, in rupees.</summary>
    public struct HaulReceipt
    {
        public bool Accepted;
        /// <summary>Good cargo delivered as a share of the order, and what is still missing in kg.</summary>
        public float Share, MissingKg;
        public float Base, Extra, Bonus, Fine, Total;
    }

    /// <summary>One accepted order from the first bucket to the payment.</summary>
    public sealed class HaulJob
    {
        public const float FreeOverload = 1.1f, FinePerTonne = 6000f, ExtraLimit = 1.2f, Enough = 0.85f;

        public readonly HaulOrder Order;
        public readonly float Kg, Pay, RatedKg, BonusSeconds;

        public HaulJob(HaulOrder order, float ratedKg, float distance)
        {
            Order = order;
            RatedKg = ratedKg;
            Kg = order.KgFor(ratedKg);
            Pay = order.PayFor(ratedKg);
            BonusSeconds = distance / 5f + 130f;
        }

        /// <summary>True from the end of loading until the order is complete or found short.</summary>
        public bool Loaded { get; private set; }
        public bool Done { get; private set; }
        public string Goal => Loaded ? Order.To : Order.From;
        public float Time { get; private set; }
        /// <summary>Loaded in total; good and broken cargo in the unloading zone; cargo tipped outside it.</summary>
        public float Taken { get; private set; }
        public float Delivered { get; private set; }
        public float Spoilt { get; private set; }
        public float Wasted { get; private set; }
        /// <summary>The heaviest load carried, for the weighbridge.</summary>
        public float Heaviest { get; private set; }
        public float LostOnTheWay => Math.Max(0f, Taken - Delivered - Spoilt - Wasted);
        public float StillWanted => Math.Max(0f, Kg - Delivered);

        public void Tick(float dt, float cargoKg)
        {
            Time += dt;
            if (Loaded) Heaviest = Math.Max(Heaviest, cargoKg);
        }

        public void Took(float kg) => Taken += kg;
        public void FinishLoading() => Loaded = true;

        /// <summary>Cargo left the truck at an unloading place.</summary>
        public void Unload(CargoAmount amount, bool inZone)
        {
            if (inZone)
            {
                Delivered += amount.Kg - amount.Broken;
                Spoilt += amount.Broken;
            }
            else Wasted += amount.Kg;
        }

        /// <summary>The site checks weight, breakage and time once the truck is empty. A short order needs another trip.</summary>
        public HaulReceipt Check()
        {
            HaulReceipt receipt = Settle(Kg, Pay, BonusSeconds, Delivered, RatedKg, Heaviest, Time);
            Done = receipt.Accepted;
            Loaded = receipt.Accepted;
            return receipt;
        }

        public static HaulReceipt Settle(float ordered, float pay, float bonusSeconds, float good, float ratedKg, float heaviest, float time)
        {
            float share = good / ordered;
            if (share < Enough) return new HaulReceipt { Share = share, MissingKg = ordered - good };
            var r = new HaulReceipt
            {
                Accepted = true, Share = share,
                Base = Hundreds(Math.Min(1f, share) * pay),
                Extra = Hundreds(MathUtil.Clamp(good - ordered, 0f, ordered * (ExtraLimit - 1f)) * pay / ordered * 0.5f),
                Fine = Hundreds(Math.Max(0f, heaviest - ratedKg * FreeOverload) / 1000f * FinePerTonne),
                Bonus = time < bonusSeconds && share >= 0.95f ? Hundreds(pay * 0.18f) : 0f
            };
            r.Total = Math.Max(0f, r.Base + r.Extra + r.Bonus - r.Fine);
            return r;
        }

        private static float Hundreds(float rupees) => (float)Math.Round(rupees / 100f) * 100f;
    }

    /// <summary>The digger filling one truck, bucket by bucket.</summary>
    public sealed class LoadingWork
    {
        public const float BucketSeconds = 3.1f;

        private readonly CargoLoad cargo;
        private readonly HaulJob job;
        private readonly List<Vec3> points;
        private readonly float bucketKg, targetKg;
        private bool dropped, stopping;
        private int bucket;

        /// <summary>extra: one bucket more than the order asks for.</summary>
        public LoadingWork(CargoLoad cargo, HaulJob job, List<Vec3> dropPoints, bool extra)
        {
            this.cargo = cargo;
            this.job = job;
            points = dropPoints;
            float left = Math.Max(300f, job.StillWanted);
            bucketKg = MathUtil.Clamp(left / 6f, cargo.Material.Density * 0.8f, cargo.Material.Density * 2.4f);
            targetKg = extra ? Math.Min(cargo.MaxKg, cargo.Kg + bucketKg) : Math.Min(left, cargo.RatedKg);
        }

        /// <summary>0 to 1 through the current bucket.</summary>
        public float Progress { get; private set; }
        /// <summary>Where this bucket goes, from the middle of the bay.</summary>
        public Vec3 Point => points[bucket % points.Count];
        public bool Finished { get; private set; }
        /// <summary>The body took no more.</summary>
        public bool Brimming { get; private set; }

        /// <summary>Ends after the current bucket.</summary>
        public void Stop() => stopping = true;

        /// <summary>Returns the weight dropped into the body during this step, usually 0.</summary>
        public float Step(float dt)
        {
            if (Finished) return 0f;
            float added = 0f;
            Progress += dt / BucketSeconds;
            if (Progress > 0.58f && !dropped)
            {
                dropped = true;
                float left = targetKg - cargo.Kg, kg = left < bucketKg * 1.35f ? left : bucketKg;
                added = cargo.Add(kg, Point.X, Point.Z);
                Brimming = added < kg - 1f;
                job.Took(added);
            }
            if (Progress < 1f) return added;
            Progress = 0f;
            dropped = false;
            bucket++;
            Finished = stopping || Brimming || cargo.Kg >= targetKg - 1f;
            if (Finished && cargo.Kg >= 1f) job.FinishLoading();
            return added;
        }
    }

    /// <summary>The tipping body: up in 5 s, down in 4 s, 47 degrees at most.</summary>
    public sealed class TipBody
    {
        public const float MaxAngle = 0.82f, UpSeconds = 5f, DownSeconds = 4f;
        private bool poured;

        public bool Raising { get; private set; }
        /// <summary>0 = down, 1 = fully raised.</summary>
        public float Share { get; private set; }
        public float Angle => MathUtil.SmoothStep(0f, 1f, Share) * MaxAngle;

        public void Toggle() { Raising = !Raising; if (Raising) poured = false; }

        /// <summary>Moves the body and lets the cargo run out. Once it has emptied the truck it comes down by itself.</summary>
        public CargoAmount Step(float dt, CargoLoad cargo, float pitch)
        {
            if (Share <= 0f && !Raising) return default;
            Share = MathUtil.Clamp01(Share + (Raising ? dt / UpSeconds : -dt / DownSeconds));
            CargoAmount left = cargo.Pour(dt, Angle, pitch);
            poured |= left.Kg > 0f;
            if (poured && cargo.Kg <= 0f && Share > 0.5f) Raising = false;
            return left;
        }
    }
}
