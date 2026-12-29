using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    /// <summary>What kind of work an order is. Missions are fixed; the others are contracts from the board.</summary>
    public enum OrderKind { Mission, Normal, Fragile, Fast, TwoTrips, Heavy }

    /// <summary>The conditions of one kind of order.</summary>
    public sealed class OrderTerms
    {
        public string Name;
        /// <summary>Factor on the price; time allowed as a multiple of the expected time; share of the order that may be lost or broken.</summary>
        public float Pay = 1f, TimeLimit = 2.2f, Loss = 0.25f;
        public int Trips = 1, Level = 1;
        /// <summary>Smallest truck accepted, by rated load.</summary>
        public float TruckKg;
        /// <summary>Brittle goods for trucks that are unloaded by hand.</summary>
        public bool NoTipping;

        private static readonly OrderTerms[] All =
        {
            new OrderTerms { Name = "MISSION", TimeLimit = 2.5f, Loss = 0.3f },
            new OrderTerms { Name = "NORMAL" },
            new OrderTerms { Name = "FRAGILE", Pay = 1.25f, TimeLimit = 2.4f, Loss = 0.08f, Level = 2, NoTipping = true },
            new OrderTerms { Name = "FAST", Pay = 1.4f, TimeLimit = 1f, Level = 3 },
            new OrderTerms { Name = "TWO TRIPS", Pay = 1.1f, Loss = 0.2f, Trips = 2, Level = 3 },
            new OrderTerms { Name = "BIG TRUCK", Pay = 1.35f, TimeLimit = 2.4f, Level = 2, TruckKg = 15000f }
        };

        public static OrderTerms Of(OrderKind kind) => All[(int)kind];
    }

    /// <summary>An order to carry one material from one work yard to another. Weight and pay are for the smallest truck.</summary>
    public sealed class HaulOrder
    {
        public readonly string Id, Name, From, To;
        public readonly CargoKind Kind;
        public readonly OrderKind Work;
        public readonly float Kg, Pay;
        /// <summary>Career level from which it can be taken.</summary>
        public readonly int Level;

        public HaulOrder(string id, OrderKind work, string name, CargoKind kind, float kg, float pay, string from, string to, int level = 1)
        {
            Id = id; Work = work; Name = name; Kind = kind; Kg = kg; Pay = pay; From = from; To = to; Level = level;
        }

        public OrderTerms Terms => OrderTerms.Of(Work);

        /// <summary>The missions. Yard ids are those of <see cref="OffroadMap.Yards"/>. Ids are stored in saved games.</summary>
        public static readonly HaulOrder[] All =
        {
            Mission(0, "QUARRY SAND", CargoKind.Sand, 9000f, 42000f, "pit", "farm", 1),
            Mission(1, "FARM SOIL", CargoKind.Soil, 7500f, 32000f, "farm", "hill", 1),
            Mission(2, "HILL GRAVEL", CargoKind.Gravel, 9000f, 30000f, "hill", "pit", 1),
            Mission(3, "HILL BOULDERS", CargoKind.Rocks, 9400f, 44000f, "hill", "farm", 2),
            Mission(4, "BRICKS UPHILL", CargoKind.Bricks, 8000f, 40000f, "farm", "hill", 2),
            Mission(5, "CEMENT TO PIT", CargoKind.Cement, 8000f, 48000f, "farm", "pit", 3),
            // Between yards of the open world: longer trips.
            Mission(6, "FLYOVER GRAVEL", CargoKind.Gravel, 9400f, 64000f, "marble", "flyover", 3),
            Mission(7, "MARBLE BLOCKS", CargoKind.Rocks, 9400f, 78000f, "marble", "tower", 4),
            Mission(8, "SCHOOL BRICKS", CargoKind.Bricks, 8500f, 88000f, "bhatta", "school", 6),
            Mission(9, "TOWER CEMENT", CargoKind.Cement, 8500f, 82000f, "farm", "tower", 5)
        };

        private static HaulOrder Mission(int number, string name, CargoKind kind, float kg, float pay, string from, string to, int level) =>
            new HaulOrder("m" + number, OrderKind.Mission, name, kind, kg, pay, from, to, level);

        /// <summary>Bigger trucks carry more per trip and are paid for it. A mission done before pays less.</summary>
        public float KgFor(float ratedKg) => (float)Math.Round(Math.Min(ratedKg, Kg * Size(ratedKg)) / 100f) * 100f * Terms.Trips;
        public float PayFor(float ratedKg, bool repeated = false) =>
            (float)Math.Round(Pay * (1f + (Size(ratedKg) - 1f) * 0.6f) * (Terms.Trips > 1 ? 1.75f : 1f) * (repeated ? 0.7f : 1f) / 500f) * 500f;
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

    public enum JobFailure { None, Wrecked, CargoLost, TooLate, GivenUp }

    /// <summary>One accepted order from the first bucket to the payment.</summary>
    public sealed class HaulJob
    {
        public const float FreeOverload = 1.1f, FinePerTonne = 6000f, ExtraLimit = 1.2f, Enough = 0.85f;

        public readonly HaulOrder Order;
        public readonly float Kg, Pay, RatedKg, Distance, BonusSeconds;
        /// <summary>The order fails after this time, or when more cargo than this is lost, broken or tipped outside the zone.</summary>
        public readonly float LimitSeconds, LossLimit;
        /// <summary>The mission was done before.</summary>
        public readonly bool Repeated;

        public HaulJob(HaulOrder order, float ratedKg, float distance, bool repeated = false)
        {
            Distance = distance;
            Repeated = repeated;
            Order = order;
            RatedKg = ratedKg;
            Kg = order.KgFor(ratedKg);
            Pay = order.PayFor(ratedKg, repeated);
            float way = distance / 5f;
            BonusSeconds = way + 130f + (order.Terms.Trips - 1) * (2f * way + 130f);
            LimitSeconds = BonusSeconds * order.Terms.TimeLimit;
            LossLimit = Kg * order.Terms.Loss;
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

        /// <summary>Goes on with a job from a saved game.</summary>
        public void Resume(bool loaded, float time, float taken, float delivered, float spoilt, float wasted, float heaviest)
        {
            Loaded = loaded; Time = time; Taken = taken; Delivered = delivered; Spoilt = spoilt; Wasted = wasted; Heaviest = heaviest;
        }

        /// <summary>Everything that was loaded and is no longer good cargo: fallen off, broken, or tipped outside the zone.</summary>
        public float Gone(CargoLoad cargo) => Math.Max(0f, Taken - Delivered - (cargo.Kg - cargo.Broken));

        /// <summary>Why the job has failed, if it has. The clock does not count while cargo is being handed over.</summary>
        public JobFailure Failure(CargoLoad cargo, float condition, bool handingOver)
        {
            if (condition <= 0f) return JobFailure.Wrecked;
            if (Gone(cargo) > LossLimit) return JobFailure.CargoLost;
            return Time > LimitSeconds && !handingOver ? JobFailure.TooLate : JobFailure.None;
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
