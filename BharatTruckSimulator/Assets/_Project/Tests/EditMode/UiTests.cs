using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Core;
using NUnit.Framework;

namespace BharatTruck.Tests
{
    /// <summary>Checks every screen on phones and tablets of many shapes: nothing overlaps, is lost, or is too small to read or press.</summary>
    public sealed class UiTests
    {
        private const string Folder = "Assets/_Project/Models/";
        private static readonly TruckModelFile[] Models = Directory.GetFiles(Folder + "Trucks", "*.bytes").Select(f => TruckModelFile.Read(File.ReadAllBytes(f))).OrderBy(m => m.Order).ToArray();
        private static float Metres(string from, string to)
        {
            WorldMap map = WorldTests.Map;
            Vec3 a = map.Valley.YardOf(from).Centre, b = map.Valley.YardOf(to).Centre;
            return map.Route(map.Locate(a.X, a.Z), map.Locate(b.X, b.Z)).Length;
        }

        /// <summary>Widths of the bold letters of Liberation Sans, from the space on, in thousandths of the size.</summary>
        private static readonly int[] Letters =
        {
            278, 333, 474, 556, 556, 889, 722, 238, 333, 333, 389, 584, 278, 333, 278, 278, 556, 556, 556, 556, 556, 556, 556, 556, 556, 556, 333, 333, 584, 584, 584, 611,
            975, 722, 722, 722, 722, 667, 611, 778, 722, 278, 556, 722, 611, 833, 722, 778, 667, 778, 722, 667, 611, 722, 667, 944, 667, 667, 611, 333, 278, 333, 584, 556,
            333, 556, 611, 556, 611, 556, 333, 611, 611, 278, 278, 556, 278, 889, 611, 611, 611, 611, 389, 556, 333, 611, 556, 778, 556, 556, 500
        };

        private static float WidthOf(string text, int font) => text.Sum(c => Letters[c - ' ']) * font / 1000f;

        /// <summary>Whether a text fits, with the words wrapped as Unity does.</summary>
        private static void Fits(UiBox box, string text, float margin = 0f, float spacing = 1f)
        {
            int lines = 0;
            float room = box.Width - margin * 2f;
            foreach (string line in text.Split('\n'))
            {
                lines++;
                float x = 0f;
                foreach (string word in line.Split(' '))
                {
                    float width = WidthOf(word, box.Font);
                    Assert.That(width, Is.LessThanOrEqualTo(room), $"{box.Name}: \"{word}\" is too wide");
                    if (x > 0f && x + width > room)
                    {
                        lines++;
                        x = 0f;
                    }
                    x += width + WidthOf(" ", box.Font);
                }
            }
            Assert.That(lines * box.Font * 1.15f * spacing, Is.LessThanOrEqualTo(box.Height), $"{box.Name}: {lines} lines of \"{text}\"");
        }

        private static void Button(UiBox box, string text) => Fits(box, text, 10f);
        private static void OneLine(UiBox box, string text, float margin = 10f) => Assert.That(WidthOf(text, box.Font), Is.LessThanOrEqualTo(box.Width - margin * 2f), $"{box.Name}: \"{text}\"");

        /// <summary>Safe areas in canvas units: phones and tablets from 4:3 to 22:9, with and without a notch.</summary>
        private static IEnumerable<(string Name, float Width, float Height)> Screens()
        {
            foreach ((float w, float h) in new[] { (4f, 3f), (3f, 2f), (16f, 10f), (16f, 9f), (18f, 9f), (19.5f, 9f), (20f, 9f), (21f, 9f), (22f, 9f) })
            {
                float unit = Math.Min(w / UiPlan.Width, h / UiPlan.Height); // the canvas grows beyond 1920 x 1080, never below
                foreach (float notch in new[] { 0f, 90f, 180f })
                    yield return ($"{w}:{h}, {notch} lost", w / unit - notch, h / unit - (notch > 90f ? 60f : 0f));
            }
        }

        private static void Tidy(IReadOnlyList<UiBox> screen, float width, float height, string where)
        {
            for (int i = 0; i < screen.Count; i++)
            {
                UiBox a = screen[i];
                Assert.That(a.Left >= 0f && a.Top >= 0f && a.Right <= width + 0.01f && a.Bottom <= height + 0.01f, Is.True, $"{where}: {a.Name} leaves the screen ({a.Left}, {a.Top}, {a.Right}, {a.Bottom})");
                if (a.Press) Assert.That(Math.Min(a.Width, a.Height), Is.GreaterThanOrEqualTo(94f), $"{where}: {a.Name} is hard to hit");
                if (a.Font > 0) Assert.That(a.Font, Is.GreaterThanOrEqualTo(UiPlan.SmallestFont), $"{where}: {a.Name} is hard to read");
                for (int j = i + 1; j < screen.Count; j++) Assert.That(a.Overlaps(screen[j]), Is.False, $"{where}: {a.Name} lies over {screen[j].Name}");
            }
        }

        [Test]
        public void Hud_IsTidy_OnEveryScreen_WithEverySetting()
        {
            int checkedScreens = 0;
            foreach ((string name, float width, float height) in Screens())
            foreach (float size in UiPlan.ButtonSizes)
            foreach (bool arrows in new[] { false, true })
            foreach (bool manual in new[] { false, true })
            {
                List<UiBox> hud = UiPlan.Hud(width, height, size, arrows, manual);
                Tidy(hud, width, height, $"{name}, size {size}, arrows {arrows}, manual {manual}");
                Assert.That(hud.Any(b => b.Name == "SteeringWheel"), Is.EqualTo(!arrows));
                Assert.That(hud.Count(b => b.Name.StartsWith("Steer")), Is.EqualTo(arrows ? 2 : 1));
                Assert.That(hud.Count(b => b.Name == "Clutch" || b.Name.StartsWith("Shift")), Is.EqualTo(manual ? 3 : 0));
                checkedScreens++;
            }
            Assert.That(checkedScreens, Is.EqualTo(9 * 3 * 3 * 2 * 2));
        }

        [Test]
        public void Hud_LeavesTheRoadFree()
        {
            foreach ((string name, float width, float height) in Screens())
            foreach (float size in UiPlan.ButtonSizes)
            {
                List<UiBox> hud = UiPlan.Hud(width, height, size, false, true);
                var road = new UiBox("Road", width * 0.35f, 295f, width * 0.24f, height * 0.31f);
                foreach (UiBox box in hud) Assert.That(box.Overlaps(road), Is.False, $"{name}, {size}: {box.Name} hides the road");
            }
        }

        [Test]
        public void Hud_TextsFit()
        {
            foreach ((string _, float width, float height) in Screens())
            foreach (float size in UiPlan.ButtonSizes)
            {
                List<UiBox> hud = UiPlan.Hud(width, height, size, true, true);
                foreach ((string name, string text) in new[]
                         {
                             ("Throttle", "GAS"), ("Brake", "BRAKE"), ("Clutch", "CLUTCH"), ("HornButton", "HORN"), ("ShiftUpButton", "GEAR +"), ("ShiftDownButton", "GEAR -"),
                             ("DirectionButton", "REVERSE"), ("CameraButton", "CAM: BUMPER"), ("LightsButton", "LIGHTS OFF"), ("DifferentialButton", "DIFF: OPEN"),
                             ("DifferentialButton", "DIFF: LOCK"), ("TransmissionButton", "MANUAL"), ("TipButton", "LOWER BODY"), ("PauseButton", "II"),
                             ("ActionButton", "ONE MORE BUCKET"), ("ActionButton", "FILL DIESEL Rs 23,400"), ("ActionButton", "OPEN GARAGE")
                         }) OneLine(UiPlan.Find(hud, name), text, 0f);
                Fits(UiPlan.Find(hud, "HintText"), "FLYOVER YARD 12.8 km   TIME LEFT 88:88");
                Fits(UiPlan.Find(hud, "MessageText"), "JOB FAILED: TOO MUCH CARGO LOST. PENALTY Rs 88,888");
                foreach (WorldMap.Road road in WorldTests.Map.Roads)
                foreach (WorldMap.Place place in WorldTests.Map.Places)
                    Fits(UiPlan.Find(hud, "WayText"), $"{place.Name.ToUpperInvariant()}  8.8 km\nSTRAIGHT ON IN 880 m: {road.Name.ToUpperInvariant()}");
            }
        }

        [Test]
        public void Menus_AreTidy_AndShrinkForNotches()
        {
            foreach ((string name, UiBox[] screen) in new[] { ("menu", UiPlan.Menu), ("pause", UiPlan.Pause), ("settings", UiPlan.Settings), ("help", UiPlan.Help), ("orders", UiPlan.Orders),
                         ("order", UiPlan.Order), ("result", UiPlan.Result), ("map", UiPlan.Map), ("garage", UiPlan.Garage) })
                Tidy(screen, UiPlan.SheetWidth, UiPlan.SheetHeight, name);
            foreach ((string name, float width, float height) in Screens())
            {
                float scale = UiPlan.SheetScale(width, height);
                Assert.That(scale, Is.InRange(0.9f, 1f), name);
                Assert.That(UiPlan.SheetWidth * scale, Is.LessThanOrEqualTo(width + 0.01f));
                Assert.That(UiPlan.SheetHeight * scale, Is.LessThanOrEqualTo(height + 0.01f));
            }
            Assert.That(UiPlan.SheetScale(900f, 2000f), Is.EqualTo(0.5f));
        }

        [Test]
        public void Lists_HaveARowForEverything()
        {
            foreach ((UiBox[] screen, int count, int columns, float row) in new[] { (UiPlan.Orders, HaulOrder.All.Length, 1, UiPlan.OrderRow), (UiPlan.Map, WorldTests.Map.Places.Count(p => !p.Quiet), 2, UiPlan.PlaceRow) })
            {
                UiBox list = UiPlan.Find(screen, "List");
                UiBox[] rows = Enumerable.Range(0, count).Select(i => UiPlan.Row(screen, i, columns, row)).ToArray();
                Tidy(rows, list.Width, (count + columns - 1) / columns * row, "list");
            }
            foreach (WorldMap.Place place in WorldTests.Map.Places.Where(p => !p.Quiet)) Button(UiPlan.Row(UiPlan.Map, 0, 2, UiPlan.PlaceRow), place.Name.ToUpperInvariant());
        }

        [Test]
        public void OrderTexts_Fit_ForEveryOrderAndTruck()
        {
            UiBox row = UiPlan.Row(UiPlan.Orders, 0, 1, UiPlan.OrderRow), title = UiPlan.Find(UiPlan.Order, "Title"), text = UiPlan.Find(UiPlan.Order, "Text");
            Career done = Career.Read("career 7\nmoney 500000\nxp 9000\n" + string.Concat(HaulOrder.All.Select(o => $"stars {o.Id} 3\n")) + "end"), rich = Career.Read("career 7\nmoney 123456789\nxp 9000\ntrucks dm vc sh kt sa ih\nend");
            Assert.That(done.Stars.Count, Is.EqualTo(HaulOrder.All.Length));
            var orders = new List<HaulOrder>(HaulOrder.All);
            for (int board = 0; board < 40; board++) orders.AddRange(Career.Board(board, 1 + board % 10, Metres));
            Assert.That(orders.Select(o => o.Work).Distinct().Count(), Is.EqualTo(6));
            foreach (HaulOrder order in orders)
            foreach (TruckModelFile truck in Models)
            foreach (string refusal in new[] { null, "REPAIR THE TRUCK FIRST", new Career().Locked(order, truck.Spec.ratedCargoKg, true) })
            {
                Button(row, UiText.Row(order, done, truck.Spec.ratedCargoKg, refusal));
                OneLine(title, order.Name, 0f);
                Fits(text, UiText.Brief(order, done, truck.Spec.ratedCargoKg, Metres(order.From, order.To), truck.Type != "Cargo", refusal));
                var job = new HaulJob(order, truck.Spec.ratedCargoKg, Metres(order.From, order.To));
                Fits(new UiBox("Running", 0f, 0f, UiPlan.Find(UiPlan.Orders, "List").Width, UiPlan.Find(UiPlan.Orders, "List").Height, 40), "UNDER WAY: " + UiText.Running(job, 1234f));
                Fits(UiPlan.Find(UiPlan.Pause, "Line"), UiText.Paused(job, 100f, 100f));
                Fits(UiPlan.Find(UiPlan.Menu, "Driver"), UiText.Driver(rich, truck.Name, job));
                Fits(UiPlan.Find(UiPlan.Menu, "Driver"), UiText.Driver(rich, truck.Name, null));
            }
            Fits(UiPlan.Find(UiPlan.Orders, "Career"), UiText.Standing(rich));
            for (int xp = 0; xp < 9000; xp += 100) Fits(UiPlan.Find(UiPlan.Orders, "Career"), UiText.Standing(Career.Read($"career 7\nmoney 1234567\nxp {xp}\nend")));
        }

        [Test]
        public void MenuTexts_Fit()
        {
            OneLine(UiPlan.Find(UiPlan.Menu, "Title"), "BHARAT TRUCK SIMULATOR", 0f);
            foreach ((string name, string text) in new[] { ("Go", "CONTINUE ORDER"), ("Orders", "ORDERS"), ("Garage", "GARAGE"), ("Settings", "SETTINGS"), ("Help", "HOW TO PLAY") })
                OneLine(UiPlan.Find(UiPlan.Menu, name), text);
            foreach (string text in new[] { "BACK TO THE ROAD", "NEXT TEST TRACK", "OFF-ROAD VALLEY", "MAIN MENU" }) OneLine(UiPlan.Find(UiPlan.Pause, "Tile0"), text);
            foreach (CargoMaterial cargo in Enum.GetValues(typeof(CargoKind)).Cast<CargoKind>().Select(CargoMaterial.Of)) Button(UiPlan.Find(UiPlan.Pause, "Tile0"), $"TEST LOAD: {cargo.Name} 88.8T");
            foreach (string text in new[] { "WEATHER: CHANGING", "GRAPHICS: MEDIUM", "STEERING: ARROWS", "HORN: TWO TONE" }) OneLine(UiPlan.Find(UiPlan.Settings, "Tile0"), text);
            Fits(UiPlan.Find(UiPlan.Help, "LeftText"), UiText.Controls, 0f, 1.15f);
            Fits(UiPlan.Find(UiPlan.Help, "RightText"), UiText.Work, 0f, 1.15f);
            foreach (string text in new[] { "SHOW WAY", "GO THERE", "CLOSE" }) OneLine(UiPlan.Find(UiPlan.Map, "ShowWay"), text);
            Fits(UiPlan.Find(UiPlan.Orders, "GiveUp"), "SURE? PAY Rs 88,888", 10f);

            foreach (TruckModelFile truck in Models)
            {
                OneLine(UiPlan.Find(UiPlan.Garage, "Name"), truck.Name, 0f);
                Fits(UiPlan.Find(UiPlan.Garage, "Detail"), $"{truck.Type}, {truck.Spec.axles.Length * 4} wheels\n{truck.Note}");
            }
            foreach (string text in new[] { "SPRINGS 3/3   25% LESS LOSS\nRs 88,888", "BRAKES 3/3   +12% BRAKING\nFULLY UPGRADED", "CONDITION 100%\nREPAIR Rs 88,888", "SURE? SELL FOR Rs 888,888" })
                Button(UiPlan.Find(UiPlan.Garage, "Goods0"), text);
            for (int xp = 0; xp < 9000; xp += 100)
            {
                Career career = Career.Read($"career 7\nmoney 12345678\nxp {xp}\nend");
                Fits(UiPlan.Find(UiPlan.Garage, "Purse"), $"MONEY {UiText.Rupees(career.Money)}\nLEVEL {career.Level} {career.Title}");
            }
        }

        [Test]
        public void Slip_TellsWhatWasEarned_AndFits()
        {
            HaulOrder order = HaulOrder.All.OrderByDescending(o => o.Name.Length).First();
            var job = new HaulJob(order, 9400f, 3000f);
            job.Took(job.Kg * 1.3f);
            job.FinishLoading();
            job.Tick(10f, 12000f);
            job.Unload(new CargoAmount(job.Kg * 1.1f, 100f), true);
            job.Unload(new CargoAmount(90f, 0f), false);
            HaulReceipt receipt = job.Check();
            var news = new CareerNews { Stars = 3, Xp = 1234, Level = 9, LevelPrize = 88888, Goals = CareerGoal.All.OrderByDescending(g => g.Name.Length).Take(3).ToList() };
            string slip = UiText.Slip(job, receipt, news);
            foreach (string part in new[] { order.Name, UiText.Rupees(receipt.Total), "GOOD CARGO", "EXTRA CARGO + ", "ON TIME + ", "OVERLOAD FINE - ", "+ 1234 XP", "LEVEL 9!", "GOAL ", "FELL OFF", "BROKEN 100 KG", "OUTSIDE THE ZONE 90 KG" })
                Assert.That(slip, Does.Contain(part));
            Fits(UiPlan.Find(UiPlan.Result, "Text"), slip);
            string plain = UiText.Slip(job, new HaulReceipt { Total = 5f, Base = 5f }, new CareerNews { Xp = 7 });
            Assert.That(plain, Does.Not.Contain("FINE").And.Not.Contain("LEVEL").And.Not.Contain("GOAL").And.Not.Contain("\n\n"));
        }

        [Test]
        public void Order_IsExplainedBeforeItIsTaken()
        {
            HaulOrder bricks = HaulOrder.All.First(o => o.Kind == CargoKind.Bricks);
            string text = UiText.Brief(bricks, new Career(), 9400f, 2345f, true, "NEEDS LEVEL 6");
            var job = new HaulJob(bricks, 9400f, 2345f);
            foreach (string part in new[] { "2.3 km", UiText.Rupees(job.Pay), UiText.Tonnes(job.Kg), "WITHIN " + UiText.Clock(job.BonusSeconds), "AFTER " + UiText.Clock(job.LimitSeconds), UiText.Tonnes(job.LossLimit) + " LOST", "SOME BREAKS WHEN TIPPED", "NEEDS LEVEL 6" })
                Assert.That(text, Does.Contain(part));
            Assert.That(UiText.Brief(bricks, new Career(), 9400f, 2345f, false, null), Does.Not.Contain("TIPPED").And.Not.Contain("LEVEL"));
            Assert.That(UiText.Clock(125.9f), Is.EqualTo("2:05"));
            Assert.That(UiText.Paused(null, 50f, 60f), Is.EqualTo("FREE DRIVE\nDIESEL 50%   TRUCK 60%"));
            Assert.That(UiText.Paused(job, 50f, 60f), Does.Contain("LOAD AT " + bricks.From.ToUpperInvariant()));
            job.FinishLoading();
            Assert.That(UiText.Paused(job, 50f, 60f), Does.Contain("UNLOAD AT " + bricks.To.ToUpperInvariant()));
        }

        [Test]
        public void Screens_FromLaunchToDelivery_AndBack()
        {
            var flow = new ScreenFlow();
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Menu));
            Assert.That(flow.Back(), Is.False, "Back leaves the game");
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Menu));

            flow.Open(GameScreen.Orders);
            flow.Open(GameScreen.Order);
            Assert.That(flow.Back(), Is.True);
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Orders));
            flow.Back();
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Menu), "back where the player came from");

            flow.Open(GameScreen.Orders);
            flow.Open(GameScreen.Order);
            flow.Open(GameScreen.Drive);
            Assert.That(flow.Driving, Is.True);
            flow.Open(GameScreen.Result);
            flow.Close();
            Assert.That(flow.Driving, Is.True, "nothing is left from before the drive");
            flow.Close();
            Assert.That(flow.Driving, Is.True, "the road stays");
        }

        [Test]
        public void Pause_StopsTheGame_AndOpensEverything()
        {
            var flow = new ScreenFlow();
            foreach ((GameScreen screen, bool frozen) in new[] { (GameScreen.Pause, true), (GameScreen.Orders, true), (GameScreen.Order, true), (GameScreen.Result, true), (GameScreen.Map, true),
                         (GameScreen.Garage, false), (GameScreen.Settings, true), (GameScreen.Help, true) })
            {
                flow.Open(GameScreen.Drive);
                Assert.That(flow.Frozen, Is.False);
                flow.Back();
                Assert.That(flow.Now, Is.EqualTo(GameScreen.Pause));
                flow.Open(screen);
                Assert.That(flow.Frozen, Is.EqualTo(frozen), screen.ToString());
                Assert.That(flow.Driving, Is.False);
                if (screen != GameScreen.Pause) flow.Back();
                Assert.That(flow.Now, Is.EqualTo(GameScreen.Pause));
                flow.Back();
                Assert.That(flow.Driving, Is.True);
            }
            flow.Interrupted();
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Pause), "a phone call");
            flow.Open(GameScreen.Settings);
            flow.Interrupted();
            Assert.That(flow.Now, Is.EqualTo(GameScreen.Settings));
            flow.Open(GameScreen.Pause);
            flow.Back();
            Assert.That(flow.Driving, Is.True, "a screen is never open twice");
        }

        [Test]
        public void Dash_WarnsInTime()
        {
            Assert.That(new[] { 100f, 34f, 14f }.Select(DashRules.Fuel), Is.EqualTo(new[] { MeterLevel.Good, MeterLevel.Watch, MeterLevel.Bad }));
            Assert.That(new[] { 100f, 60f, 30f }.Select(DashRules.Condition), Is.EqualTo(new[] { MeterLevel.Good, MeterLevel.Watch, MeterLevel.Bad }));
            Assert.That(new[] { 0f, 9000f, 9500f, 10000f }.Select(kg => DashRules.Cargo(kg, 9000f)), Is.EqualTo(new[] { MeterLevel.Good, MeterLevel.Good, MeterLevel.Watch, MeterLevel.Bad }));
            foreach (TruckModelFile truck in Models)
            {
                HeavyTruckSpec s = truck.Spec;
                Assert.That(DashRules.Needle(s.shiftUpRpm, s.maxRpm), Is.LessThan(DashRules.RedStart), "the automatic gearbox changes before the red part");
                Assert.That(DashRules.Needle(s.maxRpm, s.maxRpm), Is.InRange(DashRules.RedStart, 1f));
            }
            Assert.That(DashRules.Needle(99999f, 2500f), Is.EqualTo(1f));
            Assert.That(DashRules.MapReach(0f), Is.LessThan(DashRules.MapReach(40f)));
            Assert.That(DashRules.MapReach(200f), Is.EqualTo(1200f));
        }

        [Test]
        public void LookAround_FollowsTheFinger_AndSwingsBack()
        {
            var look = new LookAround();
            look.Drag(300f);
            Assert.That(look.Yaw, Is.EqualTo(48f).Within(0.01f));
            for (int i = 0; i < 100; i++) look.Step(0.02f, true);
            Assert.That(look.Yaw, Is.EqualTo(48f).Within(0.01f), "held");
            for (int i = 0; i < 25; i++) look.Step(0.02f, false);
            Assert.That(look.Yaw, Is.InRange(3f, 10f), "swings back smoothly");
            for (int i = 0; i < 100; i++) look.Step(0.02f, false);
            Assert.That(look.Yaw, Is.EqualTo(0f));
            look.Drag(-99999f);
            Assert.That(look.Yaw, Is.EqualTo(-LookAround.Most));
            look.Reset();
            Assert.That(look.Yaw, Is.EqualTo(0f));
        }
    }
}
