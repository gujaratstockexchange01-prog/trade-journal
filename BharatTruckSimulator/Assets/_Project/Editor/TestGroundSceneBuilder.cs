using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Settings;
using BharatTruck.UI;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace BharatTruck.Editor
{
    /// <summary>Assembles the TestGround scene: lighting, terrain, props, open world, spawn, camera and HUD.</summary>
    internal static class TestGroundSceneBuilder
    {
        private static Sprite roundSprite, boxSprite;
        private static Font font;

        public static void Build(TruckCatalogue trucks)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Light sun = BuildLighting();
            TerrainBuilder.Build();
            BuildProps();
            OffroadArea offroad = OffroadBuilder.Build();
            OpenWorld world = WorldBuilder.Build(offroad);

            var spawnPoint = new GameObject("PlayerSpawnPoint").transform;
            spawnPoint.position = new Vector3(TestGroundShape.TurnRadius, TestGroundShape.BaseHeight + 0.2f, -60f);

            var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(CameraSwitcher));
            cameraObject.tag = "MainCamera";
            var camera = cameraObject.GetComponent<Camera>();
            camera.nearClipPlane = 0.15f;
            camera.farClipPlane = 700f;
            cameraObject.transform.position = spawnPoint.position + new Vector3(0f, 4.6f, -11.5f);
            var switcher = cameraObject.GetComponent<CameraSwitcher>();

            var systems = new GameObject("GameSystems");
            var graphics = systems.AddComponent<GraphicsQualityManager>();
            var keyboard = systems.AddComponent<KeyboardVehicleInput>();
            var input = systems.AddComponent<VehicleInputHub>();
            var spawner = systems.AddComponent<PlayerSpawner>();
            spawner.Configure(trucks, spawnPoint, input, switcher);
            spawner.ConfigureOffroad(offroad);
            WorldStreamer streamer = WorldBuilder.AddStreamer(world, spawner);
            WorldTraffic traffic = WorldBuilder.AddTraffic(world, spawner);
            spawner.ConfigureWorld(world, streamer, traffic);
            var effects = new GameObject("WheelEffects").AddComponent<WheelEffects>();
            effects.Configure(spawner, offroad, OffroadBuilder.DustMaterial(), OffroadBuilder.BitMaterial(), OffroadBuilder.TrackMaterial());

            HaulDirector haul = HaulBuilder.Build(spawner, input, offroad, effects, world);
            WorldServices services = WorldBuilder.AddServices(world, spawner, input, haul, traffic);
            Navigator navigator = WorldBuilder.AddNavigator(world, spawner, haul);

            SkyDirector sky = WorldBuilder.AddSky(world, spawner, switcher, effects, sun, traffic, offroad, haul, out TruckSound sound);

            BuildHud(input, keyboard, spawner, switcher, graphics, trucks, effects, haul, world, streamer, traffic, services, navigator, sky, sound);

            ProjectPaths.EnsureFolderFor(ProjectPaths.Scene);
            EditorSceneManager.SaveScene(scene, ProjectPaths.Scene);
        }

        private static Light BuildLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.85f);
            sun.intensity = 1.4f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(48f, -35f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            // Fixed gradient ambient: needs no light bake, so it looks the same on every device.
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.2f, 0.17f);
            return sun; // SkyDirector moves it with the clock
        }

        private static void BuildProps()
        {
            Material concrete = ProjectPaths.LitMaterial("Prop_Concrete", new Color(0.62f, 0.6f, 0.56f));
            Material cone = ProjectPaths.LitMaterial("Prop_Cone", new Color(0.95f, 0.3f, 0.05f));
            var root = new GameObject("TestProps").transform;
            float ground = TestGroundShape.BaseHeight;

            // Slope tests inside the oval: 12% and 18%, each with a deck to stop on.
            Ramp("Ramp12", 0f, 7f);
            Ramp("Ramp18", -30f, 10.2f);

            // Low speed breaker across the straight ahead of the spawn point.
            GameObject breaker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Place(breaker, "SpeedBreaker", new Vector3(TestGroundShape.TurnRadius, ground - 0.9f, 60f),
                new Vector3(2f, TestGroundShape.RoadHalfWidth, 2f), Quaternion.Euler(0f, 0f, 90f), concrete);
            // The default capsule collider would be the wrong shape, so match the visible mesh.
            Object.DestroyImmediate(breaker.GetComponent<Collider>());
            breaker.AddComponent<MeshCollider>().convex = true;

            // Slalom on the far straight.
            for (int i = 0; i < 6; i++)
            {
                GameObject item = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Place(item, "SlalomCone", new Vector3(-TestGroundShape.TurnRadius, ground + 0.5f, -60f + i * 24f),
                    new Vector3(0.4f, 0.5f, 0.4f), Quaternion.identity, cone);
                item.AddComponent<Rigidbody>().mass = 5f;
            }

            void Ramp(string name, float x, float angle)
            {
                const float run = 16f, width = 8f, thickness = 1f, deckLength = 14f;
                float sin = Mathf.Sin(angle * Mathf.Deg2Rad), cos = Mathf.Cos(angle * Mathf.Deg2Rad);
                float rise = run * sin, flat = run * cos;
                float y = ground + rise * 0.5f - thickness * 0.5f * cos, z = (deckLength + flat) * 0.5f - thickness * 0.5f * sin;
                var size = new Vector3(width, thickness, run);
                Slab(name + "Up", new Vector3(x, y, -z), size, -angle);
                Slab(name + "Deck", new Vector3(x, ground + rise - thickness * 0.5f, 0f), new Vector3(width, thickness, deckLength), 0f);
                Slab(name + "Down", new Vector3(x, y, z), size, angle);
            }

            void Slab(string name, Vector3 position, Vector3 size, float pitch) =>
                Place(GameObject.CreatePrimitive(PrimitiveType.Cube), name, position, size, Quaternion.Euler(pitch, 0f, 0f), concrete);

            void Place(GameObject item, string name, Vector3 position, Vector3 scale, Quaternion rotation, Material material)
            {
                item.name = name;
                item.transform.SetParent(root, false);
                item.transform.SetPositionAndRotation(position, rotation);
                item.transform.localScale = scale;
                item.GetComponent<MeshRenderer>().sharedMaterial = material;
            }
        }

        private static void BuildHud(VehicleInputHub input, KeyboardVehicleInput keyboard, PlayerSpawner spawner,
            CameraSwitcher switcher, GraphicsQualityManager graphics, TruckCatalogue trucks, WheelEffects effects, HaulDirector haul,
            OpenWorld world, WorldStreamer streamer, WorldTraffic traffic, WorldServices services, Navigator navigator, SkyDirector sky, TruckSound sound)
        {
            roundSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            boxSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            // The input module assigns the default UI actions itself when it is enabled.
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var canvasObject = new GameObject("DrivingCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            RectTransform screen = Stretch("SafeArea", canvasObject.transform);
            screen.gameObject.AddComponent<SafeAreaFitter>();
            RectTransform garage = Stretch("Garage", screen);
            RectTransform board = Stretch("JobBoard", screen);
            RectTransform atlas = Stretch("WorldMap", screen);
            RectTransform settings = Stretch("Settings", screen);
            RectTransform safe = Stretch("DrivingControls", screen);
            RectTransform buttonParent = safe;

            var bottomLeft = Vector2.zero;
            var bottomRight = new Vector2(1f, 0f);
            var topLeft = new Vector2(0f, 1f);
            var topRight = Vector2.one;
            var topCentre = new Vector2(0.5f, 1f);

            Image rim = Panel("SteeringWheel", safe, bottomLeft, new Vector2(270f, 260f), new Vector2(420f, 420f), roundSprite, new Color(0.08f, 0.08f, 0.08f, 0.65f));
            Decor(rim.transform, "Spoke", Vector2.zero, new Vector2(360f, 36f), new Color(0.85f, 0.85f, 0.85f, 0.8f));
            Decor(rim.transform, "TopMark", new Vector2(0f, 165f), new Vector2(30f, 50f), new Color(0.95f, 0.45f, 0.08f, 0.95f));
            var wheel = rim.gameObject.AddComponent<TouchSteeringWheel>();

            TouchPedal throttle = Pedal("Throttle", "GAS", new Vector2(-150f, 220f), new Vector2(210f, 320f), new Color(0.1f, 0.5f, 0.18f, 0.7f));
            TouchPedal brake = Pedal("Brake", "BRAKE", new Vector2(-400f, 180f), new Vector2(230f, 240f), new Color(0.65f, 0.1f, 0.1f, 0.7f));

            Button direction = MakeButton("DirectionButton", "DRIVE", bottomRight, new Vector2(-400f, 370f), new Vector2(230f, 100f));
            Button cameraSwitch = MakeButton("CameraButton", "CAM", topRight, new Vector2(-160f, -70f), new Vector2(270f, 90f));
            Button quality = MakeButton("QualityButton", "GFX", topRight, new Vector2(-450f, -70f), new Vector2(270f, 90f));
            Button reset = MakeButton("ResetButton", "RESET", topLeft, new Vector2(130f, -70f), new Vector2(210f, 90f));

            TouchPedal clutch = Pedal("Clutch", "CLUTCH", new Vector2(-650f, 180f), new Vector2(210f, 240f), new Color(0.15f, 0.3f, 0.6f, 0.7f));
            Button shiftUp = MakeButton("ShiftUpButton", "GEAR +", bottomRight, new Vector2(-120f, 450f), new Vector2(200f, 100f));
            Button shiftDown = MakeButton("ShiftDownButton", "GEAR -", bottomRight, new Vector2(-650f, 370f), new Vector2(210f, 100f));
            Button transmission = MakeButton("TransmissionButton", "AUTO", topLeft, new Vector2(370f, -70f), new Vector2(230f, 90f));
            Button load = MakeButton("LoadButton", "LOAD", topLeft, new Vector2(150f, -175f), new Vector2(250f, 90f));
            Button differential = MakeButton("DifferentialButton", "DIFF", topLeft, new Vector2(420f, -175f), new Vector2(250f, 90f));

            Button openGarage = MakeButton("GarageButton", "GARAGE", topRight, new Vector2(-160f, -170f), new Vector2(270f, 90f));
            Button lights = MakeButton("LightsButton", "LIGHTS", topRight, new Vector2(-450f, -170f), new Vector2(270f, 90f));
            Button tip = MakeButton("TipButton", "TIP BODY", topLeft, new Vector2(165f, -280f), new Vector2(280f, 90f));

            Button travel = MakeButton("TravelButton", "OFF-ROAD", topLeft, new Vector2(465f, -280f), new Vector2(290f, 90f));

            Text speed = Label("SpeedText", safe, topCentre, new Vector2(0f, -60f), new Vector2(420f, 90f), "0 km/h", 72);
            Text info = Label("InfoText", safe, topCentre, new Vector2(0f, -130f), new Vector2(420f, 50f), "D1", 36);
            Text status = Label("StatusText", safe, topCentre, new Vector2(0f, -178f), new Vector2(520f, 44f), "ROAD", 30);

            Button jobs = MakeButton("JobsButton", "JOBS", topRight, new Vector2(-160f, -270f), new Vector2(270f, 90f));
            Button action = MakeButton("ActionButton", "LOAD CARGO", new Vector2(0.5f, 0f), new Vector2(-60f, 110f), new Vector2(420f, 120f));
            action.image.color = new Color(0.95f, 0.5f, 0.12f, 0.92f);
            Text hint = Label("HintText", safe, topCentre, new Vector2(0f, -225f), new Vector2(760f, 44f), "", 32);
            hint.color = new Color(1f, 0.85f, 0.3f);
            Text message = Label("MessageText", safe, topCentre, new Vector2(0f, -360f), new Vector2(900f, 60f), "", 38);

            input.Configure(wheel, throttle, brake, clutch, keyboard);
            var hud = canvasObject.AddComponent<DrivingHud>();
            hud.Configure(spawner, switcher, graphics, speed, info, direction, cameraSwitch, reset, quality);
            hud.ConfigureDrivetrain(status, transmission, shiftUp, shiftDown, differential, load, clutch.gameObject);
            hud.ConfigureGarage(BuildGarage(), openGarage, lights, tip);
            hud.ConfigureOffroad(effects, travel);
            hud.ConfigureHaulage(haul, BuildJobBoard(), jobs, action, hint, message);

            // Between the buttons at the top left and the steering wheel; a tap opens the big map.
            var middle = new Vector2(0.5f, 0.5f);
            Image frame = Panel("MiniMap", safe, bottomLeft, new Vector2(150f, 612f), new Vector2(256f, 256f), boxSprite, new Color(0.05f, 0.1f, 0.12f, 0.9f));
            MapView minimap = MapOn(frame.gameObject, 240f, 45, 900f);
            Button openMap = MakeButton("MapButton", "MAP", bottomLeft, new Vector2(345f, 690f), new Vector2(130f, 100f));
            Text way = Label("WayText", safe, topCentre, new Vector2(0f, -290f), new Vector2(900f, 84f), "", 32);
            way.color = new Color(0.55f, 0.9f, 1f);
            Text care = Label("CareText", safe, topRight, new Vector2(-260f, -345f), new Vector2(480f, 44f), "", 30);
            hud.ConfigureWorld(world, streamer, traffic, services, navigator, minimap, BuildMap(), openMap, way, care);

            TouchPedal horn = Pedal("HornButton", "HORN", Vector2.zero, new Vector2(270f, 90f), new Color(0.1f, 0.1f, 0.12f, 0.7f));
            var hornPlace = (RectTransform)horn.transform;
            hornPlace.anchorMin = hornPlace.anchorMax = topRight;
            hornPlace.anchoredPosition = new Vector2(-450f, -270f);
            Button openSettings = MakeButton("SettingsButton", "SETTINGS", topRight, new Vector2(-160f, -430f), new Vector2(270f, 90f));
            hud.ConfigureLook(sky, sound, BuildSettings(), openSettings, horn);

            LookPanel BuildSettings()
            {
                buttonParent = settings;
                Image card = Panel("Card", settings, middle, Vector2.zero, new Vector2(900f, 900f), boxSprite, new Color(0.03f, 0.15f, 0.2f, 0.96f));
                Text title = Label("Title", card.transform, middle, new Vector2(0f, 385f), new Vector2(840f, 70f), "", 40);
                var rows = new Button[LookPanel.Rows];
                for (int i = 0; i < rows.Length; i++) rows[i] = MakeButton("Setting" + i, "", middle, new Vector2(0f, 270f - i * 120f), new Vector2(760f, 105f));
                Button close = MakeButton("CloseSettings", "DRIVE", middle, new Vector2(0f, -365f), new Vector2(400f, 110f));
                close.image.color = new Color(0.95f, 0.5f, 0.12f);
                var panel = settings.gameObject.AddComponent<LookPanel>();
                panel.Configure(spawner, sky, graphics, safe.gameObject, title, rows, close);
                settings.gameObject.SetActive(false);
                return panel;
            }

            MapView MapOn(GameObject owner, float size, int dotCount, float metres)
            {
                var picture = Rect("Picture", owner.transform, middle, Vector2.zero, new Vector2(size, size)).gameObject.AddComponent<RawImage>();
                picture.texture = WorldBuilder.MapPicture();
                picture.raycastTarget = false;
                var dots = new RectTransform[dotCount];
                for (int i = 0; i < dotCount; i++) dots[i] = Mark("Way", 9f, new Color(0.1f, 0.45f, 0.95f));
                RectTransform goal = Mark("Goal", 22f, new Color(0.9f, 0.15f, 0.1f)), arrow = Mark("Truck", 20f, new Color(1f, 0.55f, 0.1f));
                Decor(arrow, "Nose", new Vector2(0f, 12f), new Vector2(6f, 20f), new Color(1f, 0.55f, 0.1f));
                var view = owner.AddComponent<MapView>();
                view.Configure(picture, arrow, goal, dots, metres);
                return view;

                RectTransform Mark(string name, float width, Color colour)
                {
                    Image mark = Panel(name, picture.transform, middle, Vector2.zero, new Vector2(width, width), roundSprite, colour);
                    mark.raycastTarget = false;
                    return mark.rectTransform;
                }
            }

            MapPanel BuildMap()
            {
                buttonParent = atlas;
                Image card = Panel("Card", atlas, middle, Vector2.zero, new Vector2(1720f, 1020f), boxSprite, new Color(0.03f, 0.15f, 0.2f, 0.96f));
                Image back = Panel("Map", card.transform, middle, new Vector2(-405f, 0f), new Vector2(870f, 870f), boxSprite, new Color(0.05f, 0.1f, 0.12f));
                MapView view = MapOn(back.gameObject, 850f, 90, 0f);
                Text title = Label("Title", card.transform, middle, new Vector2(445f, 465f), new Vector2(800f, 60f), "", 32);
                WorldMap.Place[] places = MapPanel.Listed(world.Map);
                var list = new Button[places.Length];
                int rows = (places.Length + 1) / 2;
                float step = Mathf.Min(66f, 790f / rows);
                for (int i = 0; i < list.Length; i++)
                {
                    list[i] = MakeButton("Place" + i, places[i].Name.ToUpperInvariant(), middle, new Vector2(i / rows == 0 ? 245f : 650f, 400f - i % rows * step), new Vector2(395f, step - 6f));
                    list[i].GetComponentInChildren<Text>().fontSize = 21;
                }
                Button show = MakeButton("ShowWay", "SHOW WAY", middle, new Vector2(180f, -440f), new Vector2(250f, 95f));
                Button go = MakeButton("GoThere", "GO THERE", middle, new Vector2(447f, -440f), new Vector2(250f, 95f));
                show.image.color = go.image.color = new Color(0.95f, 0.5f, 0.12f);
                Button close = MakeButton("CloseMap", "CLOSE", middle, new Vector2(715f, -440f), new Vector2(250f, 95f));
                var panel = atlas.gameObject.AddComponent<MapPanel>();
                panel.Configure(spawner, world, navigator, haul, safe.gameObject, view, title, list, show, go, close);
                atlas.gameObject.SetActive(false);
                return panel;
            }

            HaulPanel BuildJobBoard()
            {
                buttonParent = board;
                var centre = new Vector2(0.5f, 0.5f);
                Image card = Panel("Card", board, centre, Vector2.zero, new Vector2(1560f, 960f), boxSprite, new Color(0.03f, 0.15f, 0.2f, 0.94f));
                Text earnings = Label("Earnings", card.transform, topCentre, new Vector2(0f, -62f), new Vector2(1500f, 90f), "", 32);
                Text slip = Label("Slip", card.transform, topCentre, new Vector2(0f, -190f), new Vector2(1500f, 150f), "", 28);
                var orders = new Button[HaulOrder.All.Length];
                for (int i = 0; i < orders.Length; i++)
                {
                    orders[i] = MakeButton("Order" + i, "", centre, new Vector2(i % 2 == 0 ? -380f : 380f, 165f - i / 2 * 118f), new Vector2(740f, 108f));
                    orders[i].GetComponentInChildren<Text>().fontSize = 24;
                }
                Button list = MakeButton("OrderList", "CONTRACTS", centre, new Vector2(0f, -400f), new Vector2(330f, 110f));
                Button cancel = MakeButton("CancelJob", "GIVE UP", centre, new Vector2(-380f, -400f), new Vector2(400f, 110f));
                cancel.image.color = new Color(0.65f, 0.1f, 0.1f, 0.9f);
                Button close = MakeButton("CloseBoard", "DRIVE", centre, new Vector2(380f, -400f), new Vector2(400f, 110f));
                close.image.color = new Color(0.95f, 0.5f, 0.12f);
                var panel = board.gameObject.AddComponent<HaulPanel>();
                panel.Configure(spawner, haul, safe.gameObject, earnings, slip, orders, list, cancel, close);
                board.gameObject.SetActive(false);
                return panel;
            }

            GaragePanel BuildGarage()
            {
                buttonParent = garage;
                var bottomCentre = new Vector2(0.5f, 0f);
                var catcher = garage.gameObject.AddComponent<Image>(); // Receives drags that turn the view.
                catcher.color = Color.clear;
                Image card = Panel("Card", garage, bottomLeft, new Vector2(330f, 330f), new Vector2(600f, 600f), boxSprite, new Color(0.03f, 0.15f, 0.2f, 0.88f));
                Text title = Label("Name", card.transform, topCentre, new Vector2(0f, -55f), new Vector2(560f, 70f), "", 46);
                Text detail = Label("Detail", card.transform, topCentre, new Vector2(0f, -155f), new Vector2(560f, 130f), "", 30);
                Text figures = Label("Figures", card.transform, topCentre, new Vector2(0f, -350f), new Vector2(560f, 240f), "", 32);
                figures.alignment = TextAnchor.UpperLeft;
                figures.lineSpacing = 1.6f;
                var bars = new RectTransform[4];
                for (int i = 0; i < bars.Length; i++)
                {
                    Panel("BarBack", card.transform, topLeft, new Vector2(300f, -280f - i * 59f), new Vector2(560f, 8f), boxSprite, new Color(1f, 1f, 1f, 0.2f));
                    bars[i] = Panel("Bar", card.transform, topLeft, new Vector2(20f, -280f - i * 59f), new Vector2(560f, 8f), boxSprite, new Color(0.95f, 0.5f, 0.12f)).rectTransform;
                    bars[i].pivot = new Vector2(0f, 0.5f);
                }
                Button previous = MakeButton("PreviousTruck", "<", bottomLeft, new Vector2(110f, 95f), new Vector2(130f, 100f));
                Button next = MakeButton("NextTruck", ">", bottomLeft, new Vector2(550f, 95f), new Vector2(130f, 100f));
                Button drive = MakeButton("DriveButton", "DRIVE", bottomRight, new Vector2(-210f, 100f), new Vector2(340f, 130f));
                drive.image.color = new Color(0.95f, 0.5f, 0.12f);
                var paints = new Button[trucks.paints.Length];
                for (int i = 0; i < paints.Length; i++)
                {
                    paints[i] = MakeButton("Paint" + i, "", bottomCentre, new Vector2(-230f + i * 105f, 95f), new Vector2(95f, 95f));
                    paints[i].image.color = trucks.paints[i];
                }
                // Upgrades, diesel, repair and sale.
                Image shop = Panel("Shop", garage, bottomRight, new Vector2(-270f, 580f), new Vector2(500f, 780f), boxSprite, new Color(0.03f, 0.15f, 0.2f, 0.88f));
                buttonParent = shop.rectTransform;
                Text purse = Label("Purse", shop.transform, topCentre, new Vector2(0f, -45f), new Vector2(480f, 80f), "", 27);
                var goods = new Button[GaragePanel.Goods];
                for (int i = 0; i < goods.Length; i++)
                {
                    goods[i] = MakeButton("Goods" + i, "", topCentre, new Vector2(0f, -128f - i * 85f), new Vector2(470f, 78f));
                    goods[i].GetComponentInChildren<Text>().fontSize = 24;
                }
                var panel = garage.gameObject.AddComponent<GaragePanel>();
                panel.Configure(spawner, switcher, safe.gameObject, title, detail, figures, bars, previous, next, drive, paints);
                panel.ConfigureShop(haul, services, purse, goods);
                garage.gameObject.SetActive(false);
                return panel;
            }


            TouchPedal Pedal(string name, string label, Vector2 position, Vector2 size, Color colour)
            {
                Image image = Panel(name, safe, bottomRight, position, size, boxSprite, colour);
                Label("Label", image.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size, label, 44);
                return image.gameObject.AddComponent<TouchPedal>();
            }

            Button MakeButton(string name, string label, Vector2 anchor, Vector2 position, Vector2 size)
            {
                Image image = Panel(name, buttonParent, anchor, position, size, boxSprite, new Color(0.1f, 0.1f, 0.12f, 0.7f));
                Label("Label", image.transform, new Vector2(0.5f, 0.5f), Vector2.zero, size, label, 34);
                var button = image.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                return button;
            }
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent, Vector2.zero, Vector2.zero, Vector2.zero);
            rect.anchorMax = Vector2.one;
            return rect;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Image Panel(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, Sprite sprite, Color colour)
        {
            var image = Rect(name, parent, anchor, position, size).gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite == boxSprite ? Image.Type.Sliced : Image.Type.Simple;
            image.color = colour;
            return image;
        }

        private static void Decor(Transform parent, string name, Vector2 position, Vector2 size, Color colour) =>
            Panel(name, parent, new Vector2(0.5f, 0.5f), position, size, boxSprite, colour).raycastTarget = false;

        private static Text Label(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size, string content, int fontSize)
        {
            var text = Rect(name, parent, anchor, position, size).gameObject.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }
    }
}
