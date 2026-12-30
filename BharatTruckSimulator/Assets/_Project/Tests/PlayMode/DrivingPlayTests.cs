using System;
using System.Collections;
using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.UI;
using BharatTruck.Vehicle;
using BharatTruck.World;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BharatTruck.Tests
{
    /// <summary>Drives the real truck in the real scene, through the on-screen controls.</summary>
    public sealed class DrivingPlayTests
    {
        /// <summary>Owns every truck, so each can be driven.</summary>
        private const string Rich = "career 7\nmoney 500000\nxp 9000\ntrucks dm vc sh kt sa ih\nend";
        private PlayerSpawner spawner;
        private ScreenDirector screens;
        private TruckController truck;
        private TouchPedal gas, brake;
        private TouchSteeringWheel wheel;
        private PointerEventData gasPointer, brakePointer, wheelPointer;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            Time.timeScale = 1f;
            // A job still running in the old scene would save itself into the new career.
            var running = UnityEngine.Object.FindFirstObjectByType<HaulDirector>();
            if (running != null) running.FailJob(JobFailure.GivenUp);
            CareerStore.Replace(Rich);
            foreach (TruckDeal deal in TruckDeal.All) CareStore.Forget(deal.Id);
            GarageStore.Forget("dm");
            LookSettings.Steering = LookSettings.View = 0;
            LookSettings.ButtonSize = 1;
            yield return SceneManager.LoadSceneAsync("TestGround");
            yield return null;
            spawner = UnityEngine.Object.FindFirstObjectByType<PlayerSpawner>();
            truck = spawner.Truck;
            screens = UnityEngine.Object.FindFirstObjectByType<ScreenDirector>();
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Menu), "the game starts at the main menu");
            screens.Drive();
            yield return null;
            gas = GameObject.Find("Throttle").GetComponent<TouchPedal>();
            brake = GameObject.Find("Brake").GetComponent<TouchPedal>();
            wheel = UnityEngine.Object.FindFirstObjectByType<TouchSteeringWheel>();
            gasPointer = new PointerEventData(EventSystem.current) { pointerId = 1 };
            brakePointer = new PointerEventData(EventSystem.current) { pointerId = 2 };
            wheelPointer = new PointerEventData(EventSystem.current) { pointerId = 3 };
            yield return new WaitForSeconds(2f); // Let the suspension settle.
        }

        private static IEnumerator WaitUntil(Func<bool> condition, float timeout, string what)
        {
            float end = Time.time + timeout;
            while (!condition())
            {
                if (Time.time > end) Assert.Fail("Timed out: " + what);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Spawn_TruckRestsOnFourWheels()
        {
            Assert.That(truck.GroundedWheelCount, Is.EqualTo(4));
            Assert.That(truck.SpeedKmh, Is.LessThan(0.5f));
            Assert.That(truck.transform.up.y, Is.GreaterThan(0.99f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator Gas_Accelerates_ThenBrakeStops()
        {
            Vector3 start = truck.transform.position;
            gas.OnPointerDown(gasPointer);
            yield return WaitUntil(() => truck.SpeedKmh > 25f, 15f, "reach 25 km/h");
            Assert.That(Vector3.Dot(truck.transform.position - start, Vector3.forward), Is.GreaterThan(5f));

            gas.OnPointerUp(gasPointer);
            brake.OnPointerDown(brakePointer);
            yield return WaitUntil(() => truck.SpeedKmh < 0.5f, 6f, "stop");
            brake.OnPointerUp(brakePointer);
            Assert.That(truck.transform.up.y, Is.GreaterThan(0.98f));
        }

        [UnityTest]
        public IEnumerator Wheel_DraggedRight_TurnsTruckRight()
        {
            Vector2 centre = RectTransformUtility.WorldToScreenPoint(null, wheel.transform.position);
            wheelPointer.position = centre + Vector2.up * 100f;
            wheel.OnPointerDown(wheelPointer);
            wheelPointer.position = centre + Vector2.right * 100f;
            wheel.OnDrag(wheelPointer);
            Assert.That(wheel.Value, Is.EqualTo(0.5f).Within(0.02f));

            gas.OnPointerDown(gasPointer);
            yield return new WaitForSeconds(4f);
            Assert.That(truck.SteerAngle, Is.GreaterThan(2f));
            Assert.That(Mathf.DeltaAngle(0f, truck.transform.eulerAngles.y), Is.GreaterThan(5f));
            Assert.That(truck.transform.up.y, Is.GreaterThan(0.95f), "truck must not roll over");
        }

        [UnityTest]
        public IEnumerator Reverse_MovesBackwards()
        {
            Vector3 start = truck.transform.position;
            spawner.ToggleDirection();
            Assert.That(truck.Direction, Is.EqualTo(DriveDirection.Reverse));
            gas.OnPointerDown(gasPointer);
            yield return new WaitForSeconds(4f);
            Assert.That(truck.ForwardSpeed, Is.LessThan(-0.5f));
            Assert.That(truck.transform.position.z, Is.LessThan(start.z - 1f));
            Assert.That(truck.SpeedKmh, Is.LessThan(18f));
        }

        [UnityTest]
        public IEnumerator SandAndUnevenStrips_AreDrivable_AtEveryLoad()
        {
            foreach (float x in new[] { TestGroundShape.SandX, TestGroundShape.UnevenX })
            for (int load = 0; load < 4; load++)
            {
                truck.SetLoad(load);
                truck.Teleport(new Vector3(x, TestGroundShape.BaseHeight + 0.2f, -50f), Quaternion.identity);
                yield return new WaitForSeconds(2f);
                gas.OnPointerDown(gasPointer);
                float end = Time.time + 6f;
                while (Time.time < end)
                {
                    Assert.That(truck.transform.up.y, Is.GreaterThan(0.93f), $"upright at x {x}, load {load}");
                    Assert.That(truck.GroundedWheelCount, Is.GreaterThanOrEqualTo(2));
                    yield return null;
                }
                gas.OnPointerUp(gasPointer);
                Assert.That(truck.transform.position.z, Is.GreaterThan(-45f), $"moved at x {x}, load {load}");
            }
        }

        [UnityTest]
        public IEnumerator Offroad_EverySection_CanBeReached_AndDriven_WithEffects()
        {
            var effects = UnityEngine.Object.FindFirstObjectByType<WheelEffects>();
            var expected = new[] { SurfaceType.Broken, SurfaceType.Gravel, SurfaceType.Mud, SurfaceType.Rock, SurfaceType.Dirt, SurfaceType.Sand };
            for (int section = 0; section < expected.Length; section++)
            {
                spawner.Travel();
                Assert.That(spawner.Place, Is.EqualTo(section));
                yield return new WaitForSeconds(2f);
                Assert.That(truck.GroundedWheelCount, Is.GreaterThanOrEqualTo(truck.WheelCount - 1), spawner.PlaceName);
                Vector3 start = truck.transform.position;
                int pieces = effects.TrackPieces, thrown = 0;
                bool found = false;
                gas.OnPointerDown(gasPointer);
                float end = Time.time + 4f;
                while (Time.time < end)
                {
                    found |= truck.Surface == expected[section];
                    thrown = Mathf.Max(thrown, effects.DustCount + effects.BitCount);
                    Assert.That(truck.transform.up.y, Is.GreaterThan(0.85f), spawner.PlaceName);
                    yield return null;
                }
                gas.OnPointerUp(gasPointer);
                Assert.That(found, Is.True, spawner.PlaceName + " ground");
                Assert.That((truck.transform.position - start).magnitude, Is.GreaterThan(4f), spawner.PlaceName);
                Assert.That(thrown, Is.GreaterThan(0), spawner.PlaceName + " particles");
                if (expected[section] != SurfaceType.Broken) Assert.That(effects.TrackPieces, Is.GreaterThan(pieces), spawner.PlaceName + " tracks");

                spawner.Respawn();
                yield return new WaitForSeconds(1f);
                Assert.That((truck.transform.position - start).magnitude, Is.LessThan(40f), "reset stays on the trail");
            }
            spawner.Travel();
            Assert.That(spawner.Place, Is.EqualTo(-1));
            yield return new WaitForSeconds(1f);
            Assert.That(truck.Surface, Is.EqualTo(SurfaceType.Asphalt));
        }

        [UnityTest]
        public IEnumerator OpenWorld_LandLoadsAround_TruckDrives_AndFarLandGoes()
        {
            var world = UnityEngine.Object.FindFirstObjectByType<OpenWorld>();
            var streamer = UnityEngine.Object.FindFirstObjectByType<WorldStreamer>();
            var traffic = UnityEngine.Object.FindFirstObjectByType<WorldTraffic>();
            Assert.That(streamer.LoadedSquares, Is.EqualTo(0), "nothing at the test ground");
            foreach (string name in new[] { "Toll Naka", "Devgarh", "Sahyadri Point", "Rampur" })
            {
                spawner.TravelTo(System.Array.Find(world.Map.Places, p => p.Name == name));
                Assert.That(streamer.LoadedSquares, Is.InRange(30, 130), name);
                yield return new WaitForSeconds(2f);
                Assert.That(truck.GroundedWheelCount, Is.EqualTo(truck.WheelCount), name);
                Assert.That(truck.Surface, Is.EqualTo(SurfaceType.Asphalt), name);
                Assert.That(traffic.OnRoad, Is.GreaterThan(0), name);
                Vector3 start = truck.transform.position;
                gas.OnPointerDown(gasPointer);
                yield return new WaitForSeconds(3f);
                gas.OnPointerUp(gasPointer);
                Assert.That((truck.transform.position - start).magnitude, Is.GreaterThan(3f), name);
                Assert.That(truck.transform.up.y, Is.GreaterThan(0.95f), name);
                Assert.That(streamer.LoadedSquares, Is.LessThan(150), name);
            }
        }

        [UnityTest]
        public IEnumerator Pump_FillsTheTank_AndNavigatorShowsTheWay()
        {
            var world = UnityEngine.Object.FindFirstObjectByType<OpenWorld>();
            var services = UnityEngine.Object.FindFirstObjectByType<WorldServices>();
            var navigator = UnityEngine.Object.FindFirstObjectByType<Navigator>();
            string id = spawner.Catalogue.trucks[spawner.SelectedIndex].id;
            int other = (spawner.SelectedIndex + 1) % spawner.Catalogue.trucks.Length, first = spawner.SelectedIndex;
            spawner.SelectTruck(other); // the first truck's care is saved now and can be changed
            yield return new WaitForSeconds(0.5f);
            CareStore.Save(id, new TruckCare { Fuel = 40f, Condition = 100f });
            spawner.SelectTruck(first);
            truck = spawner.Truck;
            yield return new WaitForSeconds(0.5f);

            WorldMap.Place pump = System.Array.Find(world.Map.Places, p => p.Kind == PlaceKind.Fuel);
            spawner.TravelTo(pump);
            navigator.ShowWay(System.Array.Find(world.Map.Places, p => p.Name == "Devgarh"));
            yield return new WaitForSeconds(1f);
            Assert.That(navigator.Way.Count, Is.GreaterThan(10));
            Assert.That(navigator.Advice, Is.Not.Empty);

            truck.Teleport(world.ToWorld(pump.Position) + Vector3.up * 0.3f, truck.transform.rotation);
            yield return WaitUntil(() => services.ActionLabel != null && services.ActionLabel.StartsWith("FILL DIESEL"), 5f, "stands at the pump");
            int money = CareerStore.Current.Money;
            services.Act();
            Assert.That(services.Care.Fuel, Is.EqualTo(100f).Within(0.5f));
            Assert.That(CareerStore.Current.Money, Is.LessThan(money));
        }

        [UnityTest]
        public IEnumerator Ramp18_FullTruck_HoldsAndClimbs()
        {
            truck.SetLoad(2);
            // Halfway up the ramp, which rises from about z = -22.7 to z = -7.
            truck.Teleport(new Vector3(-30f, TestGroundShape.BaseHeight + 1.7f, -15f), Quaternion.Euler(-10.2f, 0f, 0f));
            yield return new WaitForSeconds(2f);
            float parked = truck.transform.position.z;
            yield return new WaitForSeconds(2f);
            Assert.That(truck.transform.position.z, Is.EqualTo(parked).Within(0.05f), "hill hold");
            gas.OnPointerDown(gasPointer);
            yield return WaitUntil(() => truck.transform.position.z > -2f, 12f, "reach the deck");
        }

        [UnityTest]
        public IEnumerator Garage_EveryTruck_CanBeChosen_Painted_AndDriven()
        {
            var garage = UnityEngine.Object.FindFirstObjectByType<GaragePanel>(FindObjectsInactive.Include);
            GameObject controls = GameObject.Find("DrivingControls");
            for (int i = 0; i < spawner.Catalogue.trucks.Length; i++)
            {
                garage.Open();
                Assert.That(controls.activeSelf, Is.False);
                if (i > 0) garage.Browse(1);
                TruckCatalogue.Entry entry = spawner.Catalogue.trucks[i];
                Assert.That(spawner.SelectedIndex, Is.EqualTo(i));
                int before = GarageStore.Paint(entry.id);
                spawner.Paint(4);
                Assert.That(GarageStore.Paint(entry.id), Is.EqualTo(4));
                GarageStore.SetPaint(entry.id, before);
                yield return new WaitForSeconds(2f);
                truck = spawner.Truck;
                Assert.That(truck.GroundedWheelCount, Is.EqualTo(entry.config.physics.axles.Length * 2), entry.Name);
                Assert.That(truck.SpeedKmh, Is.LessThan(0.5f), entry.Name);
                garage.Close();

                spawner.ToggleTip();
                yield return new WaitForSeconds(1f);
                Assert.That(spawner.Visuals.Tip > 0f, Is.EqualTo(entry.type != "Cargo"), entry.Name + " tipping body");
                spawner.ToggleTip();
                yield return new WaitForSeconds(1.5f);
                gas.OnPointerDown(gasPointer);
                yield return WaitUntil(() => truck.SpeedKmh > 15f, 15f, entry.Name + " reaches 15 km/h");
                gas.OnPointerUp(gasPointer);
                Assert.That(truck.transform.up.y, Is.GreaterThan(0.98f), entry.Name);
            }
        }

        [UnityTest]
        public IEnumerator Camera_CyclesThroughAllViews_AndReset_ReturnsToSpawn()
        {
            var switcher = UnityEngine.Object.FindFirstObjectByType<CameraSwitcher>();
            Vector3 start = truck.transform.position;
            Vector3 chase = switcher.transform.position;

            switcher.SwitchNext();
            yield return null;
            Assert.That(switcher.Mode, Is.EqualTo(CameraMode.Cabin));
            Assert.That(Vector3.Distance(switcher.transform.position, truck.transform.position), Is.LessThan(5f));
            switcher.SwitchNext();
            yield return null;
            Assert.That(switcher.Mode, Is.EqualTo(CameraMode.Top));
            Assert.That(switcher.transform.position.y, Is.GreaterThan(truck.transform.position.y + 20f));
            switcher.SwitchNext();
            yield return null;
            Assert.That(switcher.Mode, Is.EqualTo(CameraMode.Far));
            Assert.That(Vector3.Distance(switcher.transform.position, truck.transform.position), Is.GreaterThan(Vector3.Distance(chase, truck.transform.position) + 3f));
            switcher.SwitchNext();
            yield return null;
            Assert.That(switcher.Mode, Is.EqualTo(CameraMode.Bumper));
            Assert.That(truck.transform.InverseTransformPoint(switcher.transform.position).z, Is.GreaterThan(2f), "ahead of the truck");
            switcher.SwitchNext();
            yield return null;
            Assert.That(Vector3.Distance(switcher.transform.position, chase), Is.LessThan(1f));
            yield return null;
            Assert.That(LookSettings.View, Is.EqualTo(0), "the view is remembered");

            gas.OnPointerDown(gasPointer);
            yield return new WaitForSeconds(3f);
            gas.OnPointerUp(gasPointer);
            spawner.Respawn();
            yield return new WaitForSeconds(1f);
            Assert.That(Vector3.Distance(truck.transform.position, start), Is.LessThan(2f));
        }

        [UnityTest]
        public IEnumerator Job_TipperIsLoaded_Delivers_AndIsPaid()
        {
            var haul = UnityEngine.Object.FindFirstObjectByType<HaulDirector>();
            var offroad = UnityEngine.Object.FindFirstObjectByType<OffroadArea>();
            spawner.SelectTruck(System.Array.FindIndex(spawner.Catalogue.trucks, t => t.type == "Tipper"));
            yield return new WaitForSeconds(1f);
            truck = spawner.Truck;
            Assert.That(haul.StartJob(HaulOrder.All[2]), Is.True);
            HaulJob job = haul.Job;
            yield return new WaitForSeconds(1f);
            Assert.That(truck.Cargo.Kg, Is.EqualTo(0f));
            Assert.That(haul.ActionLabel, Is.Null, "no loading away from the digger");
            float emptyMass = truck.MassKg;

            ParkInYard(job.Order.From);
            yield return WaitUntil(() => haul.ActionLabel == "LOAD CARGO", 5f, "the digger is in reach");
            haul.Act();
            yield return WaitUntil(() => job.Loaded, 60f, "loading ends");
            Assert.That(truck.Cargo.Kg, Is.EqualTo(job.Kg).Within(1f));
            Assert.That(truck.MassKg, Is.EqualTo(emptyMass + job.Kg).Within(2f));

            // The trail itself is driven by the edit-mode tests; here the truck only moves under its own power.
            gas.OnPointerDown(gasPointer);
            yield return WaitUntil(() => truck.SpeedKmh > 5f, 15f, "pulls away loaded");
            gas.OnPointerUp(gasPointer);

            ParkInYard(job.Order.To);
            yield return WaitUntil(() => haul.ActionLabel == "RAISE BODY", 5f, "stands in the zone");
            int money = CareerStore.Current.Money;
            haul.Act();
            yield return WaitUntil(() => haul.Job == null, 40f, "delivery is accepted");
            Assert.That(haul.LastJob, Is.SameAs(job));
            Assert.That(haul.Receipt.Accepted, Is.True);
            int prizes = haul.News.LevelPrize;
            foreach (CareerGoal goal in haul.News.Goals) prizes += goal.Prize;
            Assert.That(CareerStore.Current.Money, Is.EqualTo(money + Mathf.RoundToInt(haul.Receipt.Total) + prizes));
            Assert.That(CareerStore.Current.Stars[job.Order.Id], Is.EqualTo(haul.News.Stars));
            Assert.That(truck.MassKg, Is.EqualTo(emptyMass).Within(2f));
            Assert.That(job.Wasted, Is.EqualTo(0f));
            yield return WaitUntil(() => UnityEngine.Object.FindFirstObjectByType<ResultPanel>() != null, 6f, "the slip is shown");

            void ParkInYard(string id)
            {
                OffroadMap.Yard yard = offroad.Map.YardOf(id);
                truck.Teleport(offroad.ToWorld(yard.Centre) + Vector3.up * 0.3f, Quaternion.LookRotation(new Vector3(yard.Forward.X, 0f, yard.Forward.Z)));
            }
        }

        [UnityTest]
        public IEnumerator Job_SurvivesARestart_AndFailsWhenTheTruckIsWrecked()
        {
            var haul = UnityEngine.Object.FindFirstObjectByType<HaulDirector>();
            CareerStore.Replace(null);
            Assert.That(haul.StartJob(HaulOrder.All[8]), Is.False, "too early in the career");
            Assert.That(haul.StartJob(HaulOrder.All[0]), Is.True);
            haul.Job.Took(6000f);
            haul.Job.FinishLoading();
            truck.Cargo.Add(6000f);
            truck.CargoChanged();
            yield return new WaitForSeconds(3f);
            haul.SendMessage("OnApplicationPause", true); // as when the player leaves the game
            float time = haul.Job.Time;

            yield return SceneManager.LoadSceneAsync("TestGround");
            yield return new WaitForSeconds(1f);
            haul = UnityEngine.Object.FindFirstObjectByType<HaulDirector>();
            spawner = UnityEngine.Object.FindFirstObjectByType<PlayerSpawner>();
            truck = spawner.Truck;
            Assert.That(haul.Job, Is.Not.Null, "the job goes on");
            Assert.That(haul.Job.Order.Id, Is.EqualTo("m0"));
            Assert.That(haul.Job.Time, Is.GreaterThanOrEqualTo(time));
            Assert.That(truck.Cargo.Kg, Is.EqualTo(6000f).Within(100f));

            int money = CareerStore.Current.Money;
            Assert.That(haul.Watch(0f), Is.True);
            Assert.That(haul.Job, Is.Null);
            Assert.That(haul.LastFailure, Is.EqualTo(JobFailure.Wrecked));
            Assert.That(CareerStore.Current.Money, Is.EqualTo(money - haul.LastPenalty));
            Assert.That(Career.Read(CareerStore.Current.ToText()).Active, Is.Null);
        }

        [UnityTest]
        public IEnumerator Garage_BuysUpgrades_AndTrucks_AndOnlyShowsTheOthers()
        {
            CareerStore.Replace("career 7\nmoney 400000\nxp 400\nend");
            var garage = UnityEngine.Object.FindFirstObjectByType<GaragePanel>(FindObjectsInactive.Include);
            garage.Open();
            float torque = truck.Spec.peakTorqueNm;
            GameObject.Find("Goods0").GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
            Assert.That(CareerStore.Current.Upgrade("dm", UpgradeKind.Engine), Is.EqualTo(1));
            Assert.That(truck.Spec.peakTorqueNm, Is.EqualTo(torque * 1.08f).Within(0.5f));

            garage.Browse(1);
            yield return new WaitForSeconds(0.5f);
            Assert.That(spawner.SelectedId, Is.EqualTo("vc"));
            garage.Close();
            Assert.That(spawner.SelectedId, Is.EqualTo("dm"), "a truck that is not bought stays in the showroom");

            garage.Open();
            garage.Browse(1);
            garage.BuyOrDrive();
            Assert.That(CareerStore.Current.Owns("vc"), Is.True);
            garage.BuyOrDrive();
            Assert.That(spawner.SelectedId, Is.EqualTo("vc"));
            yield return new WaitForSeconds(1f);
        }
    
        [UnityTest]
        public IEnumerator Menus_LeadFromLaunchToAnOrder_AndThePauseStopsTheTruck()
        {
            screens.Open(GameScreen.Menu);
            Assert.That(spawner.ControlsLocked, Is.True);
            yield return null;
            Press("Orders");
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Orders));
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Press("Row0");
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Order));
            Press("Go");
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Drive));
            Assert.That(UnityEngine.Object.FindFirstObjectByType<HaulDirector>().Job, Is.Not.Null);
            Assert.That(Time.timeScale, Is.EqualTo(1f));

            yield return new WaitForSeconds(2f);
            gas.OnPointerDown(gasPointer);
            yield return WaitUntil(() => truck.SpeedKmh > 5f, 15f, "drives");
            screens.SendMessage("OnApplicationPause", true); // a phone call
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Pause));
            Vector3 stood = truck.transform.position;
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.That(Vector3.Distance(truck.transform.position, stood), Is.LessThan(0.01f));
            foreach (GameScreen screen in new[] { GameScreen.Orders, GameScreen.Map, GameScreen.Settings, GameScreen.Help, GameScreen.Garage })
            {
                screens.Open(screen);
                yield return null;
                screens.Back();
                Assert.That(screens.Now, Is.EqualTo(GameScreen.Pause));
            }
            screens.Back();
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Drive));
            Assert.That(gas.IsPressed, Is.False, "the finger was lifted during the pause");
            screens.Back();
            Assert.That(screens.Now, Is.EqualTo(GameScreen.Pause));

            void Press(string name) => GameObject.Find(name).GetComponent<UnityEngine.UI.Button>().onClick.Invoke();
        }

        [UnityTest]
        public IEnumerator SteeringArrows_TurnTheTruck_AndLargeButtonsAreLarger()
        {
            LookSettings.Steering = 1;
            screens.Open(GameScreen.Settings);
            screens.Close();
            yield return null;
            Assert.That(GameObject.Find("SteeringWheel"), Is.Null);
            var right = GameObject.Find("SteerRight").GetComponent<TouchPedal>();
            var arrow = new PointerEventData(EventSystem.current) { pointerId = 3 };
            gas.OnPointerDown(gasPointer);
            yield return WaitUntil(() => truck.SpeedKmh > 8f, 15f, "drives");
            float before = truck.transform.eulerAngles.y;
            right.OnPointerDown(arrow);
            yield return new WaitForSeconds(2f);
            Assert.That(Mathf.DeltaAngle(before, truck.transform.eulerAngles.y), Is.GreaterThan(5f));

            float width = ((RectTransform)gas.transform).sizeDelta.x;
            LookSettings.ButtonSize = 2;
            screens.Open(GameScreen.Settings);
            screens.Close();
            yield return null;
            Assert.That(((RectTransform)gas.transform).sizeDelta.x, Is.GreaterThan(width));
        }

        [UnityTest]
        public IEnumerator Settings_ChangeTimeAndWeather_AndTheTruckIsHeard()
        {
            var sky = UnityEngine.Object.FindFirstObjectByType<SkyDirector>();
            var sound = UnityEngine.Object.FindFirstObjectByType<TruckSound>();
            var lights = GameObject.Find("Sun").GetComponent<Light>();
            Assert.That(sky, Is.Not.Null);
            try
            {
                LookSettings.Volume = 2;
                LookSettings.Weather = WeatherChoice.Clear;
                LookSettings.Time = TimeChoice.Noon;
                sky.Snap();
                yield return null;
                yield return null;
                float noon = lights.intensity;
                Assert.That(sky.Rain.Drops, Is.EqualTo(0));
                Assert.That(sky.ReflectionsMade, Is.GreaterThan(0));

                LookSettings.Time = TimeChoice.Night;
                LookSettings.Weather = WeatherChoice.Rain;
                sky.Snap();
                yield return null;
                yield return null;
                Assert.That(lights.intensity, Is.LessThan(noon * 0.3f));
                Assert.That(sky.Rain.Drops, Is.GreaterThan(100));
                Assert.That(spawner.Visuals.LightsOn, Is.True, "headlights come on in the dark");

                float idle = sound.Mix.Roar;
                gas.OnPointerDown(gasPointer);
                yield return WaitUntil(() => truck.SpeedKmh > 5f, 15f, "truck moves");
                Assert.That(sound.Mix.Roar, Is.GreaterThan(idle * 1.5f));
                gas.OnPointerUp(gasPointer);
            }
            finally
            {
                LookSettings.Time = TimeChoice.Running;
                LookSettings.Weather = WeatherChoice.Changing;
            }
        }
}
}
