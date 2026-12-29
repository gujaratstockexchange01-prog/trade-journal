using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace BharatTruck.Core
{
    public enum UpgradeKind { Engine, Tyres, Brakes, Springs, Tank }

    /// <summary>A truck in the showroom: what it costs and the career level needed.</summary>
    public sealed class TruckDeal
    {
        public string Id;
        public int Price, Level;
        /// <summary>What upgrades and resale are based on; the first truck costs nothing but is worth something.</summary>
        public int Value => Price > 0 ? Price : 120000;

        public static readonly TruckDeal[] All =
        {
            new TruckDeal { Id = Career.FirstTruck, Level = 1 }, new TruckDeal { Id = "vc", Price = 145000, Level = 2 },
            new TruckDeal { Id = "sh", Price = 215000, Level = 3 }, new TruckDeal { Id = "kt", Price = 285000, Level = 4 },
            new TruckDeal { Id = "sa", Price = 360000, Level = 5 }, new TruckDeal { Id = "ih", Price = 450000, Level = 6 }
        };

        public static TruckDeal Of(string id) => Array.Find(All, d => d.Id == id);
    }

    /// <summary>One of the aims that lead through the career.</summary>
    public sealed class CareerGoal
    {
        public string Id, Name;
        public int Prize, Needed;
        public Func<Career, int> Reached;

        public static readonly CareerGoal[] All =
        {
            new CareerGoal { Id = "g1", Name = "FIRST DELIVERY", Prize = 3000, Needed = 1, Reached = c => c.Trips },
            new CareerGoal { Id = "g2", Name = "FIT AN UPGRADE", Prize = 5000, Needed = 1, Reached = c => c.UpgradesFitted },
            new CareerGoal { Id = "g3", Name = "5 DELIVERIES", Prize = 8000, Needed = 5, Reached = c => c.Trips },
            new CareerGoal { Id = "g4", Name = "BUY A SECOND TRUCK", Prize = 15000, Needed = 2, Reached = c => c.Trucks.Count },
            new CareerGoal { Id = "g5", Name = "5 CONTRACTS", Prize = 15000, Needed = 5, Reached = c => c.Contracts },
            new CareerGoal { Id = "g6", Name = "3 STARS ON 6 MISSIONS", Prize = 25000, Needed = 6, Reached = c => c.Stars.Values.Count(s => s >= 3) },
            new CareerGoal { Id = "g7", Name = "DELIVER 200 TONNES", Prize = 25000, Needed = 200, Reached = c => (int)c.Tonnes },
            new CareerGoal { Id = "g8", Name = "FINISH EVERY MISSION", Prize = 60000, Needed = HaulOrder.All.Length, Reached = c => c.Stars.Count },
            new CareerGoal { Id = "g9", Name = "REACH LEVEL 10", Prize = 80000, Needed = Career.TopLevel, Reached = c => c.Level },
            new CareerGoal { Id = "g10", Name = "OWN ALL 6 TRUCKS", Prize = 100000, Needed = TruckDeal.All.Length, Reached = c => c.Trucks.Count }
        };
    }

    /// <summary>What a finished order brought besides its pay.</summary>
    public sealed class CareerNews
    {
        public int Stars, Xp;
        /// <summary>The new level, or 0 when it stayed the same, and the money for reaching it.</summary>
        public int Level, LevelPrize;
        public List<CareerGoal> Goals = new List<CareerGoal>();
    }

    /// <summary>A job under way in a saved game: the order, how far it is, the cargo on the truck and where it stands.</summary>
    public sealed class SavedJob
    {
        public HaulOrder Order;
        public string Truck;
        public bool Repeated, Loaded;
        public float Distance, Time, Taken, Delivered, Spoilt, Wasted, Heaviest;
        public float CargoKg, Broken, Lost, OffsetX, OffsetZ;
        /// <summary>World position and heading in degrees.</summary>
        public float X, Y, Z, Yaw;

        public static SavedJob Of(HaulJob job, CargoLoad cargo, string truck, Vec3 position, float yaw) => new SavedJob
        {
            Order = job.Order, Truck = truck, Repeated = job.Repeated, Loaded = job.Loaded, Distance = job.Distance, Time = job.Time,
            Taken = job.Taken, Delivered = job.Delivered, Spoilt = job.Spoilt, Wasted = job.Wasted, Heaviest = job.Heaviest,
            CargoKg = cargo.Kg, Broken = cargo.Broken, Lost = cargo.Lost, OffsetX = cargo.OffsetX, OffsetZ = cargo.OffsetZ,
            X = position.X, Y = position.Y, Z = position.Z, Yaw = yaw
        };

        /// <summary>The job as it was, for a truck with this rated load. The cargo is put back into load.</summary>
        public HaulJob Resume(float ratedKg, CargoLoad load)
        {
            var job = new HaulJob(Order, ratedKg, Distance, Repeated);
            job.Resume(Loaded, Time, Taken, Delivered, Spoilt, Wasted, Heaviest);
            load.Resume(CargoKg, Broken, Lost, OffsetX, OffsetZ);
            return job;
        }

        internal float[] Figures => new[] { Distance, Time, Taken, Delivered, Spoilt, Wasted, Heaviest, CargoKg, Broken, Lost, OffsetX, OffsetZ, X, Y, Z, Yaw };

        internal static SavedJob From(HaulOrder order, string truck, bool repeated, bool loaded, float[] f)
        {
            for (int i = 0; i < 10; i++) if (f[i] < 0f || f[i] > 1e6f) return null;
            if (f[0] <= 0f || f[8] > f[7] + 1f || f[3] + f[4] + f[5] > f[2] + 1f || f[7] > f[2] + 1f) return null;
            for (int i = 10; i < f.Length; i++) if (Math.Abs(f[i]) > (i < 12 ? 5f : 20000f)) return null;
            return new SavedJob
            {
                Order = order, Truck = truck, Repeated = repeated, Loaded = loaded, Distance = f[0], Time = f[1], Taken = f[2], Delivered = f[3], Spoilt = f[4],
                Wasted = f[5], Heaviest = f[6], CargoKg = f[7], Broken = f[8], Lost = f[9], OffsetX = f[10], OffsetZ = f[11], X = f[12], Y = f[13], Z = f[14], Yaw = f[15]
            };
        }
    }

    /// <summary>
    /// The player's career: experience, money, trucks and their upgrades, missions, contracts and goals, and the text it is saved as.
    /// No engine dependency; storage is the caller's business.
    /// </summary>
    public sealed class Career
    {
        public const string FirstTruck = "dm";
        public const int StartingMoney = 45000, UpgradeSteps = 3, TopLevel = 10, BoardSize = 4;
        private const int MostMoney = 2000000000, Version = 7;
        private static readonly int UpgradeKinds = Enum.GetValues(typeof(UpgradeKind)).Length;

        private readonly Dictionary<string, int[]> upgrades = new Dictionary<string, int[]>();
        private readonly Dictionary<string, int> stars = new Dictionary<string, int>();
        private readonly HashSet<string> goals = new HashSet<string>();
        private readonly List<string> trucks = new List<string> { FirstTruck };

        public int Money { get; private set; } = StartingMoney;
        public int Xp { get; private set; }
        public int Trips { get; private set; }
        public float Tonnes { get; private set; }
        public int Contracts { get; private set; }
        public int Failures { get; private set; }
        /// <summary>Everything paid for deliveries so far.</summary>
        public int Earned { get; private set; }
        /// <summary>Number of the contract board; it changes when a contract ends.</summary>
        public int BoardNumber { get; private set; } = 1;
        public SavedJob Active { get; set; }
        public IReadOnlyList<string> Trucks => trucks;
        /// <summary>Best stars by mission id.</summary>
        public IReadOnlyDictionary<string, int> Stars => stars;
        public int UpgradesFitted => upgrades.Values.Sum(u => u.Sum());

        // ----- experience -----

        private static readonly int[] LevelXp = { 0, 400, 1100, 2200, 3800, 6000, 9000, 13000, 18000, 24000 };
        private static readonly string[] Titles =
        {
            "NEW DRIVER", "LEARNER", "STEADY DRIVER", "QUICK DRIVER", "USTAD", "SENIOR USTAD", "HIGHWAY KING", "TRANSPORTER", "BIG TRANSPORTER", "BHARAT NO. 1"
        };

        public static int LevelAt(int xp)
        {
            int level = 1;
            while (level < TopLevel && xp >= LevelXp[level]) level++;
            return level;
        }

        public int Level => LevelAt(Xp);
        public string Title => Titles[Level - 1];
        /// <summary>Experience at which the next level starts; 0 at the top.</summary>
        public int NextLevelXp => Level < TopLevel ? LevelXp[Level] : 0;
        public static int LevelPrize(int level) => 4000 * level;

        // ----- orders -----

        private static readonly (string yard, CargoKind[] kinds)[] Sources =
        {
            ("pit", new[] { CargoKind.Sand }), ("hill", new[] { CargoKind.Gravel, CargoKind.Rocks }), ("farm", new[] { CargoKind.Soil, CargoKind.Cement, CargoKind.Bricks }),
            ("marble", new[] { CargoKind.Rocks, CargoKind.Gravel }), ("bhatta", new[] { CargoKind.Bricks })
        };
        private static readonly string[] Targets = { "farm", "hill", "pit", "flyover", "tower", "school" };
        private static readonly string[] Clients =
        {
            "SHARMA CONSTRUCTION", "GRAM PANCHAYAT", "HIGHWAY WORKS", "DEVI BUILDERS", "RAJPUTANA INFRA", "KISAN SAMITI", "GHAT NIRMAN", "YADAV BROTHERS"
        };
        // By CargoKind.
        private static readonly float[] Worth = { 1f, 1f, 1.05f, 1.2f, 1.2f, 1.25f };

        /// <summary>
        /// The contract board: four offers, the same for the same number and level. metres(from, to) is the way by road.
        /// The first two can be taken with any truck.
        /// </summary>
        public static HaulOrder[] Board(int number, int level, Func<string, string, float> metres)
        {
            long state = (number * 7919L + 104729L) % 2147483647L;
            if (state <= 0) state += 2147483646L;
            Next(1);
            Next(1);
            var open = new List<OrderKind>();
            foreach (OrderKind kind in Enum.GetValues(typeof(OrderKind)))
                if (kind != OrderKind.Mission && kind != OrderKind.Normal && OrderTerms.Of(kind).Level <= level) open.Add(kind);
            var board = new HaulOrder[BoardSize];
            for (int i = 0; i < board.Length; i++)
            {
                OrderKind work = i < 2 || open.Count == 0 ? OrderKind.Normal : open[Next(open.Count)];
                OrderTerms terms = OrderTerms.Of(work);
                string from, to;
                CargoKind cargo;
                float way;
                int tries = 0;
                do
                {
                    (string yard, CargoKind[] kinds) = Sources[Next(Sources.Length)];
                    from = yard;
                    cargo = kinds[Next(kinds.Length)];
                    to = Targets[Next(Targets.Length)];
                    way = from == to ? 0f : metres(from, to);
                }
                while (++tries < 400 && (from == to || way > LongestWay(level) || terms.NoTipping && CargoMaterial.Of(cargo).Brittle <= 0f
                                         || Array.Exists(board, o => o != null && o.From == from && o.To == to && o.Kind == cargo)));
                float kg = 6500f + Next(6) * 500f;
                float pay = (float)Math.Round((9000f + 14f * way + kg * 0.8f) * Worth[(int)cargo] * terms.Pay / 500f) * 500f;
                board[i] = new HaulOrder($"c{number}.{i}", work, Clients[Next(Clients.Length)], cargo, kg, pay, from, to);
            }
            return board;

            int Next(int count)
            {
                state = state * 16807L % 2147483647L;
                return (int)(state * count / 2147483647L);
            }
        }

        /// <summary>New drivers get the short ways.</summary>
        public static float LongestWay(int level) => 1200f + 500f * level;

        /// <summary>Why this truck may not take an order yet, or null.</summary>
        public string Locked(HaulOrder order, float ratedKg, bool tips)
        {
            OrderTerms terms = order.Terms;
            if (order.Level > Level) return "OPENS AT LEVEL " + order.Level;
            if (ratedKg < terms.TruckKg) return $"NEEDS A {terms.TruckKg / 1000f:0} T TRUCK";
            return terms.NoTipping && tips ? "NEEDS A CARGO TRUCK" : null;
        }

        public bool Finished(HaulOrder order) => stars.ContainsKey(order.Id);

        /// <summary>Books an accepted delivery: pay, experience, stars, level prizes and goals. gone: cargo lost, broken or wasted, in kg.</summary>
        public CareerNews Finish(HaulJob job, HaulReceipt receipt, float gone)
        {
            var news = new CareerNews { Stars = 1 + (job.Time < job.BonusSeconds ? 1 : 0) + (gone <= job.Kg * 0.03f && receipt.Fine <= 0f ? 1 : 0) };
            news.Xp = (int)Math.Round(job.Pay / 160f * (0.7f + 0.15f * news.Stars) * (job.Repeated ? 0.5f : 1f));
            int before = Level, total = (int)Math.Round(receipt.Total);
            Receive(total);
            Earned = Math.Min(MostMoney, Earned + total);
            Trips++;
            Tonnes += job.Delivered / 1000f;
            Xp = Math.Min(MostMoney, Xp + news.Xp);
            if (job.Order.Work == OrderKind.Mission)
                stars[job.Order.Id] = Math.Max(news.Stars, stars.TryGetValue(job.Order.Id, out int best) ? best : 0);
            else
            {
                Contracts++;
                BoardNumber++;
            }
            if (Level > before) news.Level = Level;
            for (int level = before + 1; level <= Level; level++) news.LevelPrize += LevelPrize(level);
            Receive(news.LevelPrize);
            Active = null;
            news.Goals = ClaimGoals();
            return news;
        }

        /// <summary>A tenth of the pay for a failed order, half of that for giving it up. Never more than there is.</summary>
        public int Penalty(HaulJob job, JobFailure why) =>
            Math.Min(Money, (int)Math.Round(job.Pay * (why == JobFailure.GivenUp ? 0.05f : 0.1f) / 100f) * 100);

        /// <summary>Books a failed order. Returns the penalty paid.</summary>
        public int Fail(HaulJob job, JobFailure why)
        {
            int penalty = Penalty(job, why);
            Money -= penalty;
            Failures++;
            if (job.Order.Work != OrderKind.Mission) BoardNumber++;
            Active = null;
            return penalty;
        }

        // ----- money and garage -----

        public void Receive(int rupees) => Money = (int)Math.Min(MostMoney, (long)Money + rupees);

        /// <returns>False, and nothing is paid, when there is not enough money.</returns>
        public bool Pay(int rupees)
        {
            if (rupees < 0 || rupees > Money) return false;
            Money -= rupees;
            return true;
        }

        public bool Owns(string truck) => trucks.Contains(truck);

        /// <summary>Why a truck cannot be bought, or null.</summary>
        public string TruckRefusal(string truck)
        {
            TruckDeal deal = TruckDeal.Of(truck);
            if (deal == null || Owns(truck)) return "ALREADY YOURS";
            return Level < deal.Level ? "OPENS AT LEVEL " + deal.Level : Money < deal.Price ? "NOT ENOUGH MONEY" : null;
        }

        public bool BuyTruck(string truck)
        {
            if (TruckRefusal(truck) != null || !Pay(TruckDeal.Of(truck).Price)) return false;
            trucks.Add(truck);
            return true;
        }

        public int Upgrade(string truck, UpgradeKind kind) => upgrades.TryGetValue(truck, out int[] fitted) ? fitted[(int)kind] : 0;

        /// <summary>Price of the next step, or 0 when all are fitted.</summary>
        public int UpgradePrice(string truck, UpgradeKind kind)
        {
            int have = Upgrade(truck, kind);
            return have >= UpgradeSteps ? 0 : StepPrice(truck, have);
        }

        private static int StepPrice(string truck, int step) => (int)Math.Round(TruckDeal.Of(truck).Value * 0.05f * (step + 1) / 500f) * 500;

        /// <summary>Why the next step cannot be fitted, or null.</summary>
        public string UpgradeRefusal(string truck, UpgradeKind kind)
        {
            int have = Upgrade(truck, kind), level = 1 + 2 * have;
            if (!Owns(truck)) return "NOT YOUR TRUCK";
            if (have >= UpgradeSteps) return "COMPLETE";
            return Level < level ? "OPENS AT LEVEL " + level : Money < UpgradePrice(truck, kind) ? "NOT ENOUGH MONEY" : null;
        }

        public bool BuyUpgrade(string truck, UpgradeKind kind)
        {
            if (UpgradeRefusal(truck, kind) != null || !Pay(UpgradePrice(truck, kind))) return false;
            if (!upgrades.TryGetValue(truck, out int[] fitted)) upgrades[truck] = fitted = new int[UpgradeKinds];
            fitted[(int)kind]++;
            return true;
        }

        /// <summary>The first truck and the only truck are not for sale.</summary>
        public bool CanSell(string truck) => truck != FirstTruck && Owns(truck) && Active?.Truck != truck;

        public int SellPrice(string truck, float condition)
        {
            float spent = 0f;
            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind)))
                for (int i = 0; i < Upgrade(truck, kind); i++) spent += StepPrice(truck, i);
            float worth = (TruckDeal.Of(truck).Value * 0.6f + spent * 0.5f) * (0.6f + 0.4f * MathUtil.Clamp01(condition / 100f));
            return (int)Math.Round(worth / 500f) * 500;
        }

        public bool Sell(string truck, float condition)
        {
            if (!CanSell(truck)) return false;
            Receive(SellPrice(truck, condition));
            trucks.Remove(truck);
            upgrades.Remove(truck);
            return true;
        }

        /// <summary>The truck with its upgrades. The original figures are not touched.</summary>
        public HeavyTruckSpec Fitted(HeavyTruckSpec basis, string truck)
        {
            HeavyTruckSpec spec = basis.Copy();
            spec.peakTorqueNm *= 1f + 0.08f * Upgrade(truck, UpgradeKind.Engine);
            spec.tyreGrip *= 1f + 0.06f * Upgrade(truck, UpgradeKind.Tyres);
            spec.brakeDeceleration *= 1f + 0.12f * Upgrade(truck, UpgradeKind.Brakes);
            spec.cargoShake *= 1f - 0.25f * Upgrade(truck, UpgradeKind.Springs);
            return spec;
        }

        /// <summary>Tank size compared with the standard one.</summary>
        public float TankSize(string truck) => 1f + 0.2f * Upgrade(truck, UpgradeKind.Tank);

        // ----- goals -----

        /// <summary>The next goal, or null when all are reached.</summary>
        public CareerGoal NextGoal => Array.Find(CareerGoal.All, g => !goals.Contains(g.Id));

        /// <summary>Pays every goal that has been reached and returns those.</summary>
        public List<CareerGoal> ClaimGoals()
        {
            var reached = new List<CareerGoal>();
            foreach (CareerGoal goal in CareerGoal.All)
            {
                if (goals.Contains(goal.Id) || goal.Reached(this) < goal.Needed) continue;
                goals.Add(goal.Id);
                Receive(goal.Prize);
                reached.Add(goal);
            }
            return reached;
        }

        // ----- the saved game -----

        /// <summary>A career for a game saved before there was one: money, deliveries and the chosen truck stay, deliveries count as experience.</summary>
        public static Career FromEarlierStage(int money, int trips, float tonnes, string truck)
        {
            var career = new Career { Money = Math.Max(0, money), Trips = Math.Max(0, trips), Tonnes = Math.Max(0f, tonnes) };
            career.Xp = (int)Math.Min(1000000L, career.Trips * 250L);
            if (TruckDeal.Of(truck) != null && !career.Owns(truck)) career.trucks.Add(truck);
            return career;
        }

        public string ToText()
        {
            var text = new StringBuilder();
            Line("career", Version);
            Line("money", Money);
            Line("xp", Xp);
            Line("trips", Trips);
            Line("tonnes", Tonnes);
            Line("contracts", Contracts);
            Line("failures", Failures);
            Line("earned", Earned);
            Line("board", BoardNumber);
            Line("trucks", trucks.ToArray());
            foreach (KeyValuePair<string, int[]> u in upgrades) Line("upgrades", new object[] { u.Key }.Concat(u.Value.Cast<object>()).ToArray());
            foreach (KeyValuePair<string, int> s in stars) Line("stars", s.Key, s.Value);
            Line("goals", goals.ToArray());
            if (Active != null)
            {
                HaulOrder o = Active.Order;
                if (o.Work == OrderKind.Mission) Line("order", o.Id);
                else Line("order", o.Id, o.Work, o.Kind, o.Kg, o.Pay, o.From, o.To, o.Name); // the name may hold spaces, so it is last
                Line("job", new object[] { Active.Truck, Active.Repeated ? 1 : 0, Active.Loaded ? 1 : 0 }.Concat(Active.Figures.Cast<object>()).ToArray());
            }
            return text.Append("end").ToString();

            void Line(string key, params object[] values)
            {
                text.Append(key);
                foreach (object value in values)
                    text.Append(' ').Append(value is float f ? f.ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture));
                text.Append('\n');
            }
        }

        /// <summary>
        /// Reads the first complete text, newest first; if none is complete, whatever can be saved of the first readable one.
        /// Every good value is kept, every bad one replaced. Null when no text holds a career.
        /// </summary>
        public static Career Read(params string[] texts)
        {
            string Clean(string t) => t.Replace("\r", string.Empty).Trim();
            List<string> found = texts.Where(t => t != null).Select(Clean).Where(t => t.StartsWith("career ", StringComparison.Ordinal)).ToList();
            string best = found.Find(t => t.EndsWith("\nend", StringComparison.Ordinal)) ?? found.FirstOrDefault();
            return best == null ? null : Parse(best);
        }

        private static Career Parse(string text)
        {
            var career = new Career();
            HaulOrder order = null;
            foreach (string line in text.Split('\n'))
            {
                string[] w = line.Split(' ');
                switch (w[0])
                {
                    case "money": career.Money = Count(w, 1, career.Money); break;
                    case "xp": career.Xp = Count(w, 1, 0); break;
                    case "trips": career.Trips = Count(w, 1, 0); break;
                    case "tonnes": career.Tonnes = Number(w, 1, out float t) && t >= 0f ? Math.Min(t, 1e7f) : 0f; break;
                    case "contracts": career.Contracts = Count(w, 1, 0); break;
                    case "failures": career.Failures = Count(w, 1, 0); break;
                    case "earned": career.Earned = Count(w, 1, 0); break;
                    case "board": career.BoardNumber = Math.Max(1, Count(w, 1, 1)); break;
                    case "trucks":
                        foreach (string id in w.Skip(1)) if (TruckDeal.Of(id) != null && !career.Owns(id)) career.trucks.Add(id);
                        break;
                    case "upgrades":
                        if (w.Length < 2 || TruckDeal.Of(w[1]) == null) break;
                        var fitted = new int[UpgradeKinds];
                        for (int i = 0; i < fitted.Length; i++) fitted[i] = Math.Min(UpgradeSteps, Count(w, 2 + i, 0));
                        career.upgrades[w[1]] = fitted;
                        break;
                    case "stars":
                        if (w.Length > 2 && Array.Exists(HaulOrder.All, m => m.Id == w[1]) && Count(w, 2, 0) > 0) career.stars[w[1]] = Math.Min(3, Count(w, 2, 0));
                        break;
                    case "goals":
                        foreach (string id in w.Skip(1)) if (Array.Exists(CareerGoal.All, g => g.Id == id)) career.goals.Add(id);
                        break;
                    case "order": order = ReadOrder(w); break;
                    case "job": career.Active = ReadJob(w, order); break;
                }
            }
            foreach (string id in career.upgrades.Keys.Where(id => !career.Owns(id)).ToList()) career.upgrades.Remove(id);
            if (career.Active != null && !career.Owns(career.Active.Truck)) career.Active = null;
            return career;
        }

        private static HaulOrder ReadOrder(string[] w)
        {
            if (w.Length == 2) return Array.Find(HaulOrder.All, m => m.Id == w[1]);
            if (w.Length < 9 || !Enum.TryParse(w[2], out OrderKind work) || !Enum.IsDefined(typeof(OrderKind), work) || work == OrderKind.Mission) return null;
            if (!Enum.TryParse(w[3], out CargoKind kind) || !Enum.IsDefined(typeof(CargoKind), kind)) return null;
            if (!Number(w, 4, out float kg) || !Number(w, 5, out float pay) || kg < 1000f || kg > 30000f || pay <= 0f || pay > 1e6f) return null;
            if (!Array.Exists(Sources, s => s.yard == w[6]) || !Targets.Contains(w[7]) || w[6] == w[7]) return null;
            return new HaulOrder(w[1], work, string.Join(" ", w.Skip(8)), kind, kg, pay, w[6], w[7]);
        }

        private static SavedJob ReadJob(string[] w, HaulOrder order)
        {
            var figures = new float[16];
            if (order == null || w.Length != 4 + figures.Length || w[2] != "0" && w[2] != "1" || w[3] != "0" && w[3] != "1") return null;
            for (int i = 0; i < figures.Length; i++) if (!Number(w, 4 + i, out figures[i])) return null;
            return SavedJob.From(order, w[1], w[2] == "1", w[3] == "1", figures);
        }

        private static bool Number(string[] w, int at, out float value)
        {
            value = 0f;
            return at < w.Length && float.TryParse(w[at], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static int Count(string[] w, int at, int otherwise) =>
            at < w.Length && long.TryParse(w[at], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long value) && value >= 0 ? (int)Math.Min(MostMoney, value) : otherwise;
    }
}
