using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Checks the career: levels, orders and their conditions, money, upgrades on the real truck, and the saved game.</summary>
    public sealed class CareerTests
    {
        private const string Folder = "Assets/_Project/Models/";
        private static WorldMap map;
        private static readonly Dictionary<string, float> ways = new Dictionary<string, float>();

        private static WorldMap Map
        {
            get
            {
                if (map != null) return map;
                map = WorldMap.Read(File.ReadAllBytes(Folder + "World/world.bytes"));
                map.Valley = OffroadMap.Read(File.ReadAllBytes(Folder + "Terrain/offroad.bytes"));
                return map;
            }
        }

        private static float Metres(string from, string to)
        {
            if (ways.TryGetValue(from + to, out float way)) return way;
            Vec3 a = Map.Valley.YardOf(from).Centre, b = Map.Valley.YardOf(to).Centre;
            return ways[from + to] = Map.Route(Map.Locate(a.X, a.Z), Map.Locate(b.X, b.Z)).Length;
        }

        private static readonly TruckModelFile[] Models = Directory.GetFiles(Folder + "Trucks", "*.bytes").Select(f => TruckModelFile.Read(File.ReadAllBytes(f))).OrderBy(m => m.Order).ToArray();
        private static TruckModelFile Model(string id) => Models.First(m => m.Id == id);
        private static HeavyTruckSpec Spec(string id) => Model(id).Spec;
        private static bool Tips(string id) => Model(id).Type != "Cargo";
        private static CargoLoad Load(HeavyTruckSpec spec, CargoKind kind, float kg)
        {
            var load = new CargoLoad(kind, spec.ratedCargoKg, spec.bay, spec.cargoShake);
            load.Add(kg);
            return load;
        }

        private static Career With(int money = Career.StartingMoney, int xp = 0) => Career.Read($"career 7\nmoney {money}\nxp {xp}\nend");
        private static HaulOrder Contract(OrderKind work, float pay = 30000f) => new HaulOrder("c1.0", work, "TEST", CargoKind.Sand, 8000f, pay, "pit", "farm");

        /// <summary>A job delivered in full, in this time and with this much lost.</summary>
        private static CareerNews Deliver(Career career, HaulOrder order, float ratedKg = 9400f, float seconds = 100f, float gone = 0f)
        {
            var job = new HaulJob(order, ratedKg, 1000f, career.Finished(order));
            job.Tick(seconds, 0f);
            job.Took(job.Kg);
            job.FinishLoading();
            job.Unload(new CargoAmount(job.Kg - gone, 0f), true);
            HaulReceipt receipt = job.Check();
            Assert.That(receipt.Accepted, Is.True);
            return career.Finish(job, receipt, gone);
        }

        // ----- levels and orders -----

        [Test]
        public void Levels_RiseWithExperience()
        {
            Assert.That(Career.LevelAt(0), Is.EqualTo(1));
            Assert.That(Career.LevelAt(399), Is.EqualTo(1));
            Assert.That(Career.LevelAt(400), Is.EqualTo(2));
            Assert.That(Career.LevelAt(int.MaxValue), Is.EqualTo(Career.TopLevel));
            Assert.That(With(xp: 500).NextLevelXp, Is.EqualTo(1100));
            Assert.That(With(xp: 99999).NextLevelXp, Is.EqualTo(0));
            foreach (int level in Enumerable.Range(1, 10)) Assert.That(With(xp: level * 2500).Title, Is.Not.Empty);
        }

        [Test]
        public void Board_AlwaysHasFourFairOffers()
        {
            var seen = new HashSet<string>();
            for (int number = 1; number <= 1500; number++)
                foreach (int level in new[] { 1, 2, 3, 6, 10 })
                {
                    HaulOrder[] board = Career.Board(number, level, Metres);
                    Assert.That(board.Length, Is.EqualTo(4));
                    Assert.That(board.Select(o => o.From + o.To + o.Kind).Distinct().Count(), Is.EqualTo(4), $"board {number} level {level}: all different");
                    foreach (HaulOrder o in board)
                    {
                        seen.Add(level + " " + o.Work);
                        Assert.That(o.Terms.Level, Is.LessThanOrEqualTo(level));
                        Assert.That(Metres(o.From, o.To), Is.InRange(100f, Career.LongestWay(level)), $"{o.From} {o.To}");
                        Assert.That(o.Kg, Is.InRange(6500f, 9000f));
                        Assert.That(o.Pay, Is.InRange(12000f, 160000f));
                        if (o.Terms.NoTipping) Assert.That(CargoMaterial.Of(o.Kind).Brittle, Is.GreaterThan(0f));
                    }
                    var beginner = new Career();
                    Assert.That(board.Take(2).All(o => beginner.Locked(o, 9400f, false) == null), "two offers for any truck");
                }
            foreach (string kind in new[] { "1 Normal", "2 Fragile", "2 Heavy", "3 Fast", "3 TwoTrips" }) Assert.That(seen, Does.Contain(kind));
            Assert.That(seen, Does.Not.Contain("2 Fast"));
            string Text(int number) => string.Join("|", Career.Board(number, 3, Metres).Select(o => o.From + o.To + o.Kind + o.Work + o.Kg + o.Pay + o.Name));
            Assert.That(Text(5), Is.EqualTo(Text(5)));
            Assert.That(Text(5), Is.Not.EqualTo(Text(6)));
        }

        [Test]
        public void Orders_GrowWithTheTruck_AndRepeatsPayLess()
        {
            HaulOrder sand = HaulOrder.All[0];
            Assert.That(sand.KgFor(9400f), Is.EqualTo(9000f));
            Assert.That(sand.KgFor(26800f), Is.GreaterThan(25000f));
            Assert.That(sand.PayFor(26800f), Is.GreaterThan(sand.PayFor(9400f) * 1.8f));
            Assert.That(sand.PayFor(9400f, true), Is.EqualTo(29500f));
            HaulOrder two = Contract(OrderKind.TwoTrips), one = Contract(OrderKind.Normal);
            Assert.That(two.KgFor(9400f), Is.EqualTo(2f * one.KgFor(9400f)));
            Assert.That(two.PayFor(9400f), Is.GreaterThan(one.PayFor(9400f) * 1.6f));
            Assert.That(new HaulJob(two, 9400f, 1000f).BonusSeconds, Is.EqualTo(200f + 130f + 400f + 130f).Within(0.1f));
        }

        [Test]
        public void Locks_AskForLevel_Size_AndCargoTruck()
        {
            Career beginner = With(), driver = With(xp: 6000);
            HaulOrder school = HaulOrder.All[8];
            Assert.That(beginner.Locked(school, 9400f, false), Is.EqualTo("OPENS AT LEVEL 6"));
            Assert.That(driver.Locked(school, 9400f, false), Is.Null);
            Assert.That(driver.Locked(Contract(OrderKind.Heavy), 9400f, false), Is.EqualTo("NEEDS A 15 T TRUCK"));
            Assert.That(driver.Locked(Contract(OrderKind.Heavy), 15600f, true), Is.Null);
            Assert.That(driver.Locked(Contract(OrderKind.Fragile), 15600f, true), Is.EqualTo("NEEDS A CARGO TRUCK"));
            Assert.That(driver.Locked(Contract(OrderKind.Fragile), 9400f, false), Is.Null);
            Assert.That(HaulOrder.All.Count(o => beginner.Locked(o, 9400f, false) == null), Is.GreaterThanOrEqualTo(3), "work for a new driver");
        }

        // ----- success and failure -----

        [Test]
        public void Job_FailsOnTime_Loss_AndWreck_AndOnlyThen()
        {
            HeavyTruckSpec spec = Spec("dm");
            var job = new HaulJob(Contract(OrderKind.Normal), spec.ratedCargoKg, 1000f);
            CargoLoad cargo = Load(spec, CargoKind.Sand, job.Kg);
            job.Took(cargo.Kg);
            job.FinishLoading();
            Assert.That(job.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.None));
            Assert.That(job.Failure(cargo, 0f, false), Is.EqualTo(JobFailure.Wrecked));
            Assert.That(job.LossLimit, Is.EqualTo(2000f));
            cargo.Take(1990f);
            Assert.That(job.Gone(cargo), Is.EqualTo(1990f).Within(1f));
            Assert.That(job.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.None));
            job.Unload(cargo.Take(3000f), true);
            Assert.That(job.Gone(cargo), Is.EqualTo(1990f).Within(1f), "delivered cargo is not lost");
            job.Unload(cargo.Take(20f), false);
            Assert.That(job.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.CargoLost), "tipped outside the zone");

            var late = new HaulJob(Contract(OrderKind.Fast), spec.ratedCargoKg, 1000f);
            cargo = Load(spec, CargoKind.Sand, 0f);
            late.Tick(late.LimitSeconds - 1f, 0f);
            Assert.That(late.LimitSeconds, Is.EqualTo(late.BonusSeconds).Within(0.1f));
            Assert.That(late.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.None));
            late.Tick(2f, 0f);
            Assert.That(late.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.TooLate));
            Assert.That(late.Failure(cargo, 80f, true), Is.EqualTo(JobFailure.None), "not while unloading");
        }

        [Test]
        public void BrokenGoodsOnTheTruck_CountAsGone()
        {
            HeavyTruckSpec spec = Spec("dm");
            var job = new HaulJob(new HaulOrder("c1.0", OrderKind.Fragile, "TEST", CargoKind.Bricks, 8000f, 30000f, "farm", "hill"), spec.ratedCargoKg, 1000f);
            CargoLoad cargo = Load(spec, CargoKind.Bricks, job.Kg);
            job.Took(cargo.Kg);
            job.FinishLoading();
            for (int i = 0; i < 400 && job.Failure(cargo, 80f, false) == JobFailure.None; i++) cargo.Hit(3f);
            Assert.That(job.Failure(cargo, 80f, false), Is.EqualTo(JobFailure.CargoLost));
            Assert.That(cargo.Broken, Is.GreaterThan(0f));
            Assert.That(job.Gone(cargo), Is.InRange(640f, 1500f), "8 percent of 8 t, and one more knock");
        }

        [Test]
        public void Success_PaysMoney_Experience_Stars_Levels_AndGoals()
        {
            Career career = With(xp: 100);
            HaulOrder sand = HaulOrder.All[0];
            CareerNews news = Deliver(career, sand);
            Assert.That(news.Stars, Is.EqualTo(3));
            Assert.That(career.Stars["m0"], Is.EqualTo(3));
            Assert.That(news.Goals.Single().Id, Is.EqualTo("g1"));
            int pay = 42000 + 7600; // with the bonus for being on time
            Assert.That(news.Xp, Is.EqualTo(302));
            Assert.That(news.Level, Is.EqualTo(2));
            Assert.That(news.LevelPrize, Is.EqualTo(8000));
            Assert.That(career.Money, Is.EqualTo(Career.StartingMoney + pay + 3000 + 8000));
            Assert.That(career.Earned, Is.EqualTo(pay));
            Assert.That(career.Tonnes, Is.EqualTo(9f).Within(0.01f));
            Assert.That(career.BoardNumber, Is.EqualTo(1), "missions leave the board alone");

            CareerNews again = Deliver(career, sand, seconds: 600f, gone: 1000f);
            Assert.That(again.Stars, Is.EqualTo(1));
            Assert.That(again.Xp, Is.LessThan(news.Xp / 2));
            Assert.That(career.Stars["m0"], Is.EqualTo(3), "the best result stays");
            Assert.That(again.Goals, Is.Empty, "a goal is paid once");

            Deliver(career, Contract(OrderKind.Normal));
            Assert.That(career.Contracts, Is.EqualTo(1));
            Assert.That(career.BoardNumber, Is.EqualTo(2));
            Assert.That(Deliver(With(), Contract(OrderKind.Normal), seconds: 600f).Stars, Is.EqualTo(2));
            Assert.That(Deliver(With(), Contract(OrderKind.Normal), gone: 700f).Stars, Is.EqualTo(2));

            Career leap = With();
            Assert.That(Deliver(leap, Contract(OrderKind.Normal, 400000f)).LevelPrize, Is.EqualTo(8000 + 12000 + 16000), "several levels at once");
        }

        [Test]
        public void Failure_CostsATenth_NeverMoreThanThereIs()
        {
            var job = new HaulJob(Contract(OrderKind.Normal, 30000f), 9400f, 1000f);
            Career career = With();
            career.Active = SavedJob.Of(job, Load(Spec("dm"), CargoKind.Sand, 0f), "dm", new Vec3(1f, 2f, 3f), 0f);
            Assert.That(career.Fail(job, JobFailure.CargoLost), Is.EqualTo(3000));
            Assert.That(career.Money, Is.EqualTo(Career.StartingMoney - 3000));
            Assert.That(career.Active, Is.Null);
            Assert.That(career.Xp + career.Trips, Is.EqualTo(0));
            Assert.That(career.Failures, Is.EqualTo(1));
            Assert.That(career.BoardNumber, Is.EqualTo(2));
            Assert.That(career.Fail(job, JobFailure.GivenUp), Is.EqualTo(1500));
            Assert.That(With(money: 700).Fail(job, JobFailure.TooLate), Is.EqualTo(700));
            Assert.That(With(money: 0).Fail(job, JobFailure.Wrecked), Is.EqualTo(0));
        }

        // ----- garage -----

        [Test]
        public void Trucks_AreBoughtWithLevelAndMoney_AndSoldAtALoss()
        {
            Assert.That(Models.Select(m => m.Id), Is.EquivalentTo(TruckDeal.All.Select(d => d.Id)), "every truck has a price");
            Career poor = With(xp: 400), young = With(money: 900000), ready = With(money: 900000, xp: 9000);
            Assert.That(poor.TruckRefusal("vc"), Is.EqualTo("NOT ENOUGH MONEY"));
            Assert.That(young.TruckRefusal("vc"), Is.EqualTo("OPENS AT LEVEL 2"));
            Assert.That(poor.BuyTruck("vc") || young.BuyTruck("vc") || ready.BuyTruck("dm") || ready.BuyTruck("nonsense"), Is.False);
            Assert.That(poor.Money, Is.EqualTo(Career.StartingMoney));
            Assert.That(ready.BuyTruck("vc"), Is.True);
            Assert.That(ready.Money, Is.EqualTo(755000));
            Assert.That(ready.BuyTruck("vc"), Is.False, "only once");
            Assert.That(ready.CanSell("dm"), Is.False);
            int paid = 145000;
            foreach (UpgradeKind kind in Enum.GetValues(typeof(UpgradeKind))) { paid += ready.UpgradePrice("vc", kind); Assert.That(ready.BuyUpgrade("vc", kind)); }
            Assert.That(ready.SellPrice("vc", 100f), Is.LessThan(paid * 0.65f));
            Assert.That(ready.SellPrice("vc", 0f), Is.LessThan(ready.SellPrice("vc", 100f)));
            int before = ready.Money, price = ready.SellPrice("vc", 50f);
            Assert.That(ready.Sell("vc", 50f), Is.True);
            Assert.That(ready.Money, Is.EqualTo(before + price));
            Assert.That(ready.Owns("vc"), Is.False);
            Assert.That(ready.UpgradesFitted, Is.EqualTo(0));
        }

        [Test]
        public void Upgrades_CostMoreEachStep_AndNeedALevel()
        {
            Career career = With(money: 900000, xp: 400);
            int first = career.UpgradePrice("dm", UpgradeKind.Engine);
            Assert.That(career.BuyUpgrade("dm", UpgradeKind.Engine), Is.True);
            Assert.That(career.Money, Is.EqualTo(900000 - first));
            Assert.That(career.UpgradePrice("dm", UpgradeKind.Engine), Is.EqualTo(first * 2));
            Assert.That(career.UpgradeRefusal("dm", UpgradeKind.Engine), Is.EqualTo("OPENS AT LEVEL 3"));
            Assert.That(career.BuyUpgrade("dm", UpgradeKind.Engine) || career.BuyUpgrade("ih", UpgradeKind.Tank), Is.False);
            Career master = With(money: 900000, xp: 9000);
            for (int i = 0; i < 3; i++) Assert.That(master.BuyUpgrade("dm", UpgradeKind.Tank), Is.True);
            Assert.That(master.UpgradeRefusal("dm", UpgradeKind.Tank), Is.EqualTo("COMPLETE"));
            Assert.That(master.TankSize("dm"), Is.EqualTo(1.6f).Within(0.001f));
        }

        [Test]
        public void Upgrades_AreFeltOnTheRoad()
        {
            Career career = Career.Read("career 7\nupgrades dm 3 3 3 3 3\nend");
            HeavyTruckSpec basis = Spec("dm"), tuned = career.Fitted(basis, "dm");
            Assert.That(basis.peakTorqueNm, Is.EqualTo(Spec("dm").peakTorqueNm), "the original stays");
            Assert.That(With().Fitted(basis, "dm").peakTorqueNm, Is.EqualTo(basis.peakTorqueNm));

            (float up, float stop) Drive(HeavyTruckSpec spec, SurfaceType ground)
            {
                var rig = new TruckRig(spec.ratedCargoKg, null, (x, z) => Surface.Of(ground), spec).Settle();
                rig.Controls.Throttle = 1f;
                float start = rig.Time;
                while (rig.Truck.Speed < 11f && rig.Time - start < 60f) rig.Run(TruckRig.Dt);
                float up = rig.Time - start, from = rig.Position.Z;
                rig.Controls.Throttle = 0f;
                rig.Controls.Brake = 1f;
                while (rig.Truck.Speed > 0.2f && rig.Time - start < 90f) rig.Run(TruckRig.Dt);
                return (up, rig.Position.Z - from);
            }
            var road = (Drive(basis, SurfaceType.Asphalt), Drive(tuned, SurfaceType.Asphalt));
            HeavyTruckSpec tyres = Career.Read("career 7\nupgrades dm 0 3 0 0 0\nend").Fitted(basis, "dm");
            var dirt = (Drive(basis, SurfaceType.Dirt), Drive(tyres, SurfaceType.Dirt));
            Console.WriteLine($"     0-40 km/h {road.Item1.up:0.0} -> {road.Item2.up:0.0} s, road 40-0 {road.Item1.stop:0.0} -> {road.Item2.stop:0.0} m, dirt 40-0 {dirt.Item1.stop:0.0} -> {dirt.Item2.stop:0.0} m");
            Assert.That(road.Item2.up, Is.LessThan(road.Item1.up * 0.92f), "engine");
            Assert.That(road.Item2.stop, Is.LessThan(road.Item1.stop * 0.95f), "brakes");
            Assert.That(dirt.Item2.stop, Is.LessThan(dirt.Item1.stop * 0.97f), "tyres alone, where the ABS works");

            float Lost(HeavyTruckSpec spec)
            {
                CargoLoad load = Load(spec, CargoKind.Sand, spec.ratedCargoKg);
                for (int i = 0; i < 500; i++) load.Shake(0.02f, 1.6f, 0.3f, 8f, 1f);
                return load.Lost;
            }
            Assert.That(Lost(tuned), Is.InRange(Lost(basis) * 0.2f, Lost(basis) * 0.35f), "springs");
        }

        [Test]
        public void RunningCosts_DependOnLoad_Ground_AndTank()
        {
            float Minutes(float share, float tank)
            {
                TruckCare care = TruckCare.Fresh;
                int seconds = 0;
                for (; care.Fuel > 0f; seconds++) care.Burn(1f, 1f, share, tank);
                return seconds / 60f;
            }
            Assert.That(Minutes(0f, 1f), Is.EqualTo(26f).Within(0.1f));
            Assert.That(Minutes(1f, 1f), Is.InRange(18f, 21f));
            Assert.That(Minutes(0f, 1.6f), Is.EqualTo(26f * 1.6f).Within(0.2f));

            float Wear(bool rough, float share)
            {
                TruckCare care = TruckCare.Fresh;
                for (int i = 0; i < 1000; i++) care.Drive(10f, rough, share);
                return 100f - care.Condition;
            }
            Assert.That(Wear(false, 1f), Is.EqualTo(2f).Within(0.05f));
            Assert.That(Wear(true, 1f), Is.EqualTo(6f).Within(0.05f));
            Assert.That(Wear(false, 1.3f), Is.EqualTo(4f).Within(0.05f));

            float small = TruckCare.RepairRate(9400f), big = TruckCare.RepairRate(26800f);
            Assert.That(small, Is.EqualTo(120f));
            Assert.That(big, Is.EqualTo(250f));
            var worn = new TruckCare { Fuel = 100f, Condition = 60f };
            Assert.That(worn.RepairPrice(1000000, big), Is.EqualTo(10000));
            worn.Repair(10000, big);
            Assert.That(worn.Condition, Is.EqualTo(100f).Within(0.1f));

            var stranded = new TruckCare { Fuel = 0f, Condition = 5f };
            Assert.That(stranded.NeedsFuelHelp(20) && stranded.NeedsRepairHelp(20, big));
            Assert.That(stranded.NeedsFuelHelp(5000) || stranded.NeedsRepairHelp(5000, big), Is.False, "who has money pays");
            stranded.GiveFuel();
            stranded.GiveRepair();
            Assert.That(stranded.Fuel, Is.EqualTo(25f));
            Assert.That(stranded.Condition, Is.EqualTo(30f));
            Assert.That(stranded.NeedsFuelHelp(0) || stranded.NeedsRepairHelp(0, big), Is.False);
        }

        // ----- the saved game -----

        private static Career Busy()
        {
            Career career = With(money: 900000, xp: 6100);
            career.BuyTruck("sh");
            career.BuyUpgrade("sh", UpgradeKind.Engine);
            career.BuyUpgrade("sh", UpgradeKind.Engine);
            career.BuyUpgrade("dm", UpgradeKind.Tank);
            Deliver(career, HaulOrder.All[0]);
            Deliver(career, HaulOrder.All[4], gone: 800f);
            Deliver(career, Contract(OrderKind.Normal));
            HeavyTruckSpec spec = Spec("sh");
            HaulOrder order = Career.Board(career.BoardNumber, 6, Metres)[3];
            var job = new HaulJob(order, spec.ratedCargoKg, Metres(order.From, order.To));
            CargoLoad cargo = Load(spec, order.Kind, 9000f);
            cargo.Add(3000f, 0.3f, -0.5f);
            job.Took(12000f);
            job.FinishLoading();
            job.Tick(123.456f, 12000f);
            job.Unload(cargo.Take(500f), false);
            cargo.Hit(4f);
            career.Active = SavedJob.Of(job, cargo, "sh", new Vec3(-812.25f, 31.5f, 1407.125f), 271.5f);
            return career;
        }

        [Test]
        public void SaveAndLoad_GiveEverythingBack()
        {
            Career career = Busy();
            var culture = System.Globalization.CultureInfo.CurrentCulture;
            try
            {
                // A phone set to a language with decimal commas must not matter.
                System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                string text = career.ToText();
                Career back = Career.Read(text);
                Assert.That(back.ToText(), Is.EqualTo(text));
                Assert.That(back.Money, Is.EqualTo(career.Money));
                Assert.That(back.Tonnes, Is.EqualTo(career.Tonnes));
                Assert.That(back.Trucks, Is.EqualTo(career.Trucks));
                Assert.That(back.Upgrade("sh", UpgradeKind.Engine), Is.EqualTo(2));
                Assert.That(back.Stars, Is.EquivalentTo(career.Stars));
                Assert.That(back.NextGoal.Id, Is.EqualTo(career.NextGoal.Id));
                Assert.That(back.ClaimGoals(), Is.Empty, "no goal is paid twice");

                SavedJob was = career.Active, now = back.Active;
                HeavyTruckSpec spec = Spec("sh");
                CargoLoad load = Load(spec, now.Order.Kind, 0f);
                HaulJob job = now.Resume(spec.ratedCargoKg, load), old = was.Resume(spec.ratedCargoKg, Load(spec, was.Order.Kind, 0f));
                Assert.That(now.Order.Name, Is.EqualTo(was.Order.Name));
                Assert.That((job.Kg, job.Pay, job.LimitSeconds, job.LossLimit, job.Time, job.Taken, job.Wasted, job.Loaded), Is.EqualTo((old.Kg, old.Pay, old.LimitSeconds, old.LossLimit, 123.456f, 12000f, 500f, true)));
                Assert.That(load.Kg, Is.EqualTo(was.CargoKg));
                Assert.That(load.OffsetZ, Is.EqualTo(was.OffsetZ));
                Assert.That(job.Gone(load), Is.EqualTo(500f + was.Lost + was.Broken).Within(1f), "the losses are not forgotten");
                Assert.That((now.X, now.Y, now.Z, now.Yaw), Is.EqualTo((-812.25f, 31.5f, 1407.125f, 271.5f)));
            }
            finally { System.Globalization.CultureInfo.CurrentCulture = culture; }
        }

        [Test]
        public void EarlierStages_KeepMoney_Truck_AndGetExperience()
        {
            Career career = Career.FromEarlierStage(250000, 9, 88.5f, "kt");
            Assert.That(career.Money, Is.EqualTo(250000));
            Assert.That(career.Trips, Is.EqualTo(9));
            Assert.That(career.Level, Is.EqualTo(4));
            Assert.That(career.Trucks, Is.EqualTo(new[] { "dm", "kt" }));
            Assert.That(Career.FromEarlierStage(-5, -5, -5f, null).Trucks, Is.EqualTo(new[] { "dm" }));
        }

        [Test]
        public void DamagedSaves_LoseOnlyWhatIsDamaged()
        {
            Career career = Busy();
            string good = career.ToText();
            string[] lines = good.Split('\n');
            foreach (string junk in new[] { "", "NaN", "-5", "1e99", "x", "99999999999999999999", "0", "Infinity", "sh sh sh", "1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19" })
                for (int i = 1; i < lines.Length; i++)
                    for (int word = 1; word <= lines[i].Split(' ').Length; word++)
                    {
                        string[] w = lines[i].Split(' ');
                        string bad = string.Join(" ", w.Take(word)) + " " + junk + " " + string.Join(" ", w.Skip(word + 1));
                        string text = string.Join("\n", lines.Take(i).Append(bad).Concat(lines.Skip(i + 1)));
                        Career back = Career.Read(text);
                        Assert.That(back, Is.Not.Null, bad);
                        Assert.That(back.Money, Is.GreaterThanOrEqualTo(0), bad);
                        if (w[0] != "money") Assert.That(back.Money, Is.EqualTo(career.Money), bad);
                        Assert.That(back.Owns("dm"), bad);
                        Assert.That(back.BoardNumber, Is.GreaterThan(0), bad);
                        Assert.That(back.Level, Is.InRange(1, 10), bad);
                        if (back.Active != null)
                        {
                            Assert.That(back.Owns(back.Active.Truck), bad);
                            HeavyTruckSpec spec = Spec(back.Active.Truck);
                            CargoLoad load = Load(spec, back.Active.Order.Kind, 0f);
                            HaulJob job = back.Active.Resume(spec.ratedCargoKg, load);
                            Assert.That(job.LimitSeconds > 0f && job.Pay > 0f && load.Kg >= load.Broken && load.Kg <= load.MaxKg, bad);
                        }
                        Assert.That(Career.Read(back.ToText()).ToText(), Is.EqualTo(back.ToText()), bad);
                    }
            for (int cut = 0; cut < good.Length; cut++)
            {
                Career back = Career.Read(good.Substring(0, cut), good);
                Assert.That(back.ToText(), Is.EqualTo(good), "a half-written save: the copy is used");
                Career alone = Career.Read(good.Substring(0, cut));
                if (cut > 30) Assert.That(alone.Money, Is.EqualTo(career.Money), "without a copy: what is there");
            }
            Assert.That(Career.Read(null, string.Empty, "{}"), Is.Null);
        }

        [Test]
        public void Contract_OfASoldOrUnknownTruck_IsDropped()
        {
            string text = Busy().ToText();
            Assert.That(Career.Read(text.Replace("trucks dm sh", "trucks dm")).Active, Is.Null);
            Career career = Career.Read(text);
            Assert.That(career.CanSell("sh"), Is.False, "not while it is working");
        }

        // ----- progress -----

        [TestCase("careful", 0.97f, 0.1f, 0.02f)] [TestCase("average", 0.85f, 0.4f, 0.06f)] [TestCase("clumsy", 0.5f, 0.9f, 0.2f)]
        public void WholeCareer_ReachesTheTop_SavedAfterEveryOrder(string driver, float success, float slow, float loss)
        {
            var random = new Random(11);
            float Roll() => (float)random.NextDouble();
            Career career = new Career();
            string truck = Career.FirstTruck;
            float fuel = 100f, condition = 100f;
            int orders = 0;
            var bought = new List<string>();
            while (orders < 700 && (career.Level < Career.TopLevel || career.Trucks.Count < 6 || career.Stars.Count < HaulOrder.All.Length))
            {
                orders++;
                HeavyTruckSpec spec = Spec(truck);
                HaulOrder[] open = HaulOrder.All.Where(o => !career.Finished(o)).Concat(Career.Board(career.BoardNumber, career.Level, Metres)).Where(o => career.Locked(o, spec.ratedCargoKg, Tips(truck)) == null).ToArray();
                Assert.That(open, Is.Not.Empty, "there is always work");
                HaulOrder order = open[random.Next(open.Length)];
                var job = new HaulJob(order, spec.ratedCargoKg, Metres(order.From, order.To), career.Finished(order));
                var care = new TruckCare { Fuel = fuel, Condition = condition };
                care.Burn(job.BonusSeconds * 0.7f, 0.6f, 0.6f, career.TankSize(truck));
                care.Drive(job.Distance, true, 1f);
                if (Roll() < success)
                {
                    job.Tick(job.BonusSeconds * (Roll() < slow ? 1.2f : 0.8f), job.Kg);
                    float gone = Math.Min(job.Kg * loss * Roll(), Math.Min(job.LossLimit, job.Kg * 0.14f));
                    job.Took(job.Kg);
                    job.Unload(new CargoAmount(job.Kg - gone, 0f), true);
                    career.Finish(job, job.Check(), gone);
                }
                else
                {
                    career.Fail(job, JobFailure.CargoLost);
                    care.Knock(20f);
                }
                float tank = TruckCare.TankLitres(spec.ratedCargoKg) * career.TankSize(truck), rate = TruckCare.RepairRate(spec.ratedCargoKg);
                if (care.Fuel < 40f)
                {
                    int price = care.RefuelPrice(tank, career.Money);
                    if (price > 0 && career.Pay(price)) care.Refuel(tank, price);
                    else if (care.NeedsFuelHelp(career.Money)) care.GiveFuel();
                }
                if (care.Condition < 60f)
                {
                    int price = care.RepairPrice(career.Money, rate);
                    if (price > 0 && career.Pay(price)) care.Repair(price, rate);
                    else if (care.NeedsRepairHelp(career.Money, rate)) care.GiveRepair();
                }
                fuel = care.Fuel;
                condition = care.Condition;
                TruckDeal next = TruckDeal.All.FirstOrDefault(d => career.TruckRefusal(d.Id) == null && career.Money > d.Price + 15000);
                if (next != null && career.BuyTruck(next.Id))
                {
                    truck = next.Id;
                    fuel = condition = 100f;
                    bought.Add($"{next.Id}@{orders}");
                }
                career.ClaimGoals();
                string text = career.ToText();
                career = Career.Read(text);
                Assert.That(career.ToText(), Is.EqualTo(text));
            }
            Console.WriteLine($"     {driver}: {orders} orders, trucks {string.Join(" ", bought)}, level {career.Level}, Rs {career.Money}, {career.Failures} failed");
            Assert.That(orders, Is.LessThan(700));
            Assert.That(orders, Is.GreaterThan(15), "not over at once");
        }

        // ----- contracts on the real roads -----

        [TestCase(OrderKind.Normal, CargoKind.Rocks, "hill", "farm", "vc")] [TestCase(OrderKind.Fast, CargoKind.Sand, "pit", "flyover", "sh")]
        [TestCase(OrderKind.Fast, CargoKind.Soil, "farm", "tower", "ih")] [TestCase(OrderKind.Fast, CargoKind.Gravel, "marble", "hill", "dm")]
        [TestCase(OrderKind.Fragile, CargoKind.Bricks, "bhatta", "school", "kt")] [TestCase(OrderKind.TwoTrips, CargoKind.Gravel, "hill", "pit", "sa")]
        [TestCase(OrderKind.Heavy, CargoKind.Cement, "farm", "school", "kt")]
        public void Contract_CanBeKept(OrderKind work, CargoKind cargo, string from, string to, string truck)
        {
            var trip = new HaulPilot(Map.Valley, Model(truck), new HaulOrder("c1.0", work, "TEST", cargo, 8500f, 40000f, from, to), 1f, Map);
            HaulReceipt receipt = trip.Run();
            HaulJob job = trip.Job;
            Console.WriteLine($"     {work} {cargo} {from}-{to} {job.Distance:0} m with {truck}: {job.Time:0} s of {job.LimitSeconds:0}, bonus until {job.BonusSeconds:0}, gone {job.Gone(trip.Cargo):0} of {job.LossLimit:0} kg allowed, Rs {receipt.Total:0}");
            Assert.That(trip.Failure, Is.EqualTo(JobFailure.None));
            Assert.That(receipt.Accepted, Is.True);
        }
    }
}
