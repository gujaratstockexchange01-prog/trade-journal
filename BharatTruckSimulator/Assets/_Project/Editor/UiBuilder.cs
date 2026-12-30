using System.Collections.Generic;
using System.IO;
using System.Linq;
using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Settings;
using BharatTruck.UI;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BharatTruck.Editor
{
    /// <summary>Everything in the scene that the screens show or change.</summary>
    internal sealed class UiNeeds
    {
        public VehicleInputHub input;
        public KeyboardVehicleInput keyboard;
        public PlayerSpawner spawner;
        public CameraSwitcher cameras;
        public GraphicsQualityManager graphics;
        public TruckCatalogue trucks;
        public WheelEffects effects;
        public HaulDirector haul;
        public OpenWorld world;
        public WorldStreamer streamer;
        public WorldTraffic traffic;
        public WorldServices services;
        public Navigator navigator;
        public SkyDirector sky;
        public TruckSound sound;
    }

    /// <summary>Builds the canvas: driving controls and every menu, all placed by UiPlan.</summary>
    internal sealed class UiBuilder
    {
        private static readonly Color Dark = new Color(0.06f, 0.09f, 0.12f, 0.78f), Sheet = new Color(0.03f, 0.13f, 0.18f, 0.95f), Tile = new Color(0.12f, 0.25f, 0.32f, 1f),
            Orange = new Color(0.95f, 0.5f, 0.12f, 1f), Red = new Color(0.65f, 0.1f, 0.1f, 0.92f);

        private readonly UiNeeds needs;
        private readonly Sprite box, disc, ring, star;
        private readonly Font font;

        private UiBuilder(UiNeeds scene)
        {
            needs = scene;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            box = Shape("Box", 64, 22f, (x, y) =>
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x) - 0.4f), dy = Mathf.Max(0f, Mathf.Abs(y) - 0.4f);
                return 0.6f - Mathf.Sqrt(dx * dx + dy * dy);
            });
            disc = Shape("Disc", 128, 0f, (x, y) => 0.98f - Mathf.Sqrt(x * x + y * y));
            ring = Shape("Ring", 256, 0f, (x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y);
                return Mathf.Min(0.98f - r, r - 0.84f);
            });
            star = Shape("Star", 128, 0f, (x, y) =>
            {
                // Distance to the nearest edge of a five-pointed star.
                float angle = Mathf.Repeat(Mathf.Atan2(x, y), Mathf.PI * 0.4f);
                angle = Mathf.Min(angle, Mathf.PI * 0.4f - angle);
                float r = Mathf.Sqrt(x * x + y * y);
                Vector2 at = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * r, tip = new Vector2(0.95f, 0f);
                Vector2 edge = new Vector2(Mathf.Cos(Mathf.PI * 0.2f), Mathf.Sin(Mathf.PI * 0.2f)) * 0.42f - tip;
                return Vector2.Dot(at - tip, new Vector2(-edge.y, edge.x).normalized);
            });
        }

        public static void Build(UiNeeds scene) => new UiBuilder(scene).Build();

        private void Build()
        {
            // The input module assigns the default UI actions itself when it is enabled.
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            var canvas = new GameObject("GameCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(UiPlan.Width, UiPlan.Height);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand; // never less room than the plan needs, on phones and tablets

            RectTransform safe = Stretch("SafeArea", canvas.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            var screens = canvas.AddComponent<ScreenDirector>();
            RectTransform driving = Stretch("DrivingControls", safe);
            BuildDriving(driving, canvas, screens);

            OrderPanel order = BuildOrder(NewScreen<OrderPanel>("Order", true, out RectTransform sheet), sheet);
            var panels = new ScreenPanel[]
            {
                BuildMenu(NewScreen<MenuPanel>("MainMenu", false, out sheet), sheet),
                BuildPause(NewScreen<PausePanel>("Pause", true, out sheet), sheet),
                BuildOrders(NewScreen<HaulPanel>("Orders", true, out sheet), sheet, order),
                order,
                BuildResult(NewScreen<ResultPanel>("Result", true, out sheet), sheet),
                BuildMap(NewScreen<MapPanel>("WorldMap", true, out sheet), sheet),
                BuildGarage(NewScreen<GaragePanel>("Garage", false, out sheet), sheet),
                BuildSettings(NewScreen<LookPanel>("Settings", true, out sheet), sheet),
                BuildHelp(NewScreen<HelpPanel>("Help", true, out sheet), sheet)
            };
            foreach (ScreenPanel panel in panels)
            {
                panel.ConfigureScreens(screens);
                panel.gameObject.SetActive(false);
            }
            driving.gameObject.SetActive(false);
            screens.Configure(needs.spawner, needs.input, needs.cameras, driving.gameObject, panels);

            T NewScreen<T>(string name, bool filled, out RectTransform page) where T : ScreenPanel
            {
                RectTransform area = Stretch(name, safe);
                if (filled)
                {
                    // Reaches under the notch too, and keeps presses from the road.
                    Image shade = Colour(Stretch("Shade", area), new Color(0f, 0f, 0f, 0.6f));
                    shade.rectTransform.offsetMin = Vector2.one * -400f;
                    shade.rectTransform.offsetMax = Vector2.one * 400f;
                }
                var middle = Vector2.one * 0.5f;
                page = Rect("Sheet", area);
                page.anchorMin = page.anchorMax = middle;
                page.sizeDelta = new Vector2(UiPlan.SheetWidth, UiPlan.SheetHeight);
                page.gameObject.AddComponent<SheetFitter>();
                if (filled) Shape(page, box, Sheet);
                return area.gameObject.AddComponent<T>();
            }
        }

        // ----- driving -----

        private void BuildDriving(RectTransform area, GameObject canvas, ScreenDirector screens)
        {
            // First, so that every control lies above it.
            Image pad = Colour(Stretch("LookPad", area), Color.clear);
            pad.gameObject.AddComponent<LookPad>().Configure(needs.cameras);

            // The layout places these again for the real screen; here only names and letters matter.
            List<UiBox> plan = UiPlan.Hud(UiPlan.Width, UiPlan.Height, 1f, false, true);
            plan.AddRange(UiPlan.Hud(UiPlan.Width, UiPlan.Height, 1f, true, true).Where(b => b.Name.StartsWith("Steer")));
            plan = plan.GroupBy(b => b.Name).Select(g => g.First()).ToList();
            var items = new List<RectTransform>();
            RectTransform Item(string name)
            {
                RectTransform rect = At(area, UiPlan.Find(plan, name));
                items.Add(rect);
                return rect;
            }

            Image rim = Shape(Item("SteeringWheel"), disc, new Color(0.08f, 0.08f, 0.08f, 0.6f));
            Part("Rim", rim.transform, Vector2.zero, Vector2.one, ring, new Color(0.9f, 0.9f, 0.9f, 0.75f));
            Part("Spoke", rim.transform, new Vector2(0.08f, 0.46f), new Vector2(0.92f, 0.54f), box, new Color(0.85f, 0.85f, 0.85f, 0.8f));
            Part("TopMark", rim.transform, new Vector2(0.46f, 0.84f), new Vector2(0.54f, 0.97f), box, Orange);
            var wheel = rim.gameObject.AddComponent<TouchSteeringWheel>();
            TouchPedal left = Pedal("SteerLeft", "<", Dark), right = Pedal("SteerRight", ">", Dark);
            TouchPedal gas = Pedal("Throttle", "GAS", new Color(0.1f, 0.5f, 0.18f, 0.75f)), brake = Pedal("Brake", "BRAKE", new Color(0.65f, 0.1f, 0.1f, 0.75f));
            TouchPedal clutch = Pedal("Clutch", "CLUTCH", new Color(0.15f, 0.3f, 0.6f, 0.75f)), horn = Pedal("HornButton", "HORN", Dark);
            needs.input.Configure(wheel, gas, brake, clutch, needs.keyboard);
            needs.input.ConfigureArrows(left, right);

            var texts = new Dictionary<string, string>
            {
                ["PauseButton"] = "II", ["ShiftUpButton"] = "GEAR +", ["ShiftDownButton"] = "GEAR -", ["ActionButton"] = "LOAD CARGO"
            };
            Button[] buttons = DrivingHud.ButtonNames.Where(n => n != "MiniMap").Select(n =>
                Press(Item(n), UiPlan.Find(plan, n).Font, texts.TryGetValue(n, out string label) ? label : string.Empty, n == "ActionButton" ? Orange : Dark)).ToArray();
            RectTransform frame = Item("MiniMap");
            Button openMap = Press(frame, 0, null, new Color(0.05f, 0.1f, 0.12f, 0.95f));
            MapView minimap = MapOn(frame, 262f, 45, 600f);

            Text way = Label(Item("WayText"), UiPlan.Find(plan, "WayText").Font, new Color(0.55f, 0.9f, 1f));
            Text hint = Label(Item("HintText"), UiPlan.Find(plan, "HintText").Font, new Color(1f, 0.85f, 0.3f));
            Text message = Label(Item("MessageText"), UiPlan.Find(plan, "MessageText").Font, Color.white);
            foreach (Text line in new[] { way, hint, message }) line.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);

            var dash = new DrivingHud.Dash { values = new Text[3], bars = new Image[3] };
            BuildDial(Item("Dial"), dash);
            BuildMeters(Item("Meters"), dash);

            area.gameObject.AddComponent<HudLayout>().Configure(needs.spawner, items.ToArray());
            var hud = canvas.AddComponent<DrivingHud>();
            hud.Configure(screens, needs.spawner, needs.cameras, needs.graphics, needs.effects);
            hud.ConfigureWorld(needs.haul, needs.world, needs.streamer, needs.traffic, needs.services, needs.navigator, needs.sky, needs.sound);
            hud.ConfigureControls(dash, buttons.Append(openMap).ToArray(), horn, minimap, way, hint, message);

            TouchPedal Pedal(string name, string label, Color colour)
            {
                RectTransform rect = Item(name);
                Shape(rect, box, colour);
                Label(Stretch("Label", rect), UiPlan.Find(plan, name).Font, Color.white, label);
                return rect.gameObject.AddComponent<TouchPedal>();
            }
        }

        /// <summary>The rev counter: a ring that fills, red at the end, around the speed.</summary>
        private void BuildDial(RectTransform dial, DrivingHud.Dash dash)
        {
            Shape(dial, disc, new Color(0.04f, 0.06f, 0.08f, 0.88f)).raycastTarget = false;
            Arc("Scale", 0f, 1f, new Color(1f, 1f, 1f, 0.2f));
            Arc("RedPart", DashRules.RedStart, 1f, new Color(0.9f, 0.2f, 0.15f, 0.9f));
            dash.needle = Arc("Needle", 0f, 1f, Orange);
            dash.speed = Row("Speed", 48f, 90f, 84, Color.white);
            Row("Unit", 128f, 36f, 30, new Color(1f, 1f, 1f, 0.75f)).text = "km/h";
            dash.gear = Row("Gear", 160f, 42f, 38, Orange);
            dash.rpm = Row("Rpm", 202f, 36f, 30, Color.white);

            Image Arc(string name, float from, float to, Color colour)
            {
                Image arc = Part(name, dial, Vector2.zero, Vector2.one, ring, colour);
                arc.type = Image.Type.Filled;
                arc.fillMethod = Image.FillMethod.Radial360;
                arc.fillOrigin = (int)Image.Origin360.Bottom;
                arc.fillClockwise = true;
                arc.fillAmount = (to - from) * DashRules.Sweep / 360f;
                float open = (360f - DashRules.Sweep) * 0.5f; // the gap at the bottom
                arc.transform.localRotation = Quaternion.Euler(0f, 0f, -open - from * DashRules.Sweep);
                return arc;
            }

            Text Row(string name, float top, float height, int size, Color colour) => Label(At(dial, new UiBox(name, 20f, top, 210f, height)), size, colour);
        }

        private void BuildMeters(RectTransform area, DrivingHud.Dash dash)
        {
            Shape(area, box, new Color(0.04f, 0.06f, 0.08f, 0.88f)).raycastTarget = false;
            dash.status = Label(At(area, new UiBox("Status", 15f, 8f, 280f, 40f)), UiPlan.SmallestFont, new Color(1f, 0.85f, 0.3f));
            string[] names = { "DIESEL", "TRUCK", "CARGO" };
            for (int i = 0; i < names.Length; i++)
            {
                float top = 52f + i * 65f;
                Label(At(area, new UiBox(names[i], 15f, top, 130f, 40f)), UiPlan.SmallestFont, new Color(1f, 1f, 1f, 0.8f), names[i]).alignment = TextAnchor.MiddleLeft;
                dash.values[i] = Label(At(area, new UiBox(names[i] + "Value", 130f, top, 165f, 40f)), UiPlan.SmallestFont, Color.white);
                dash.values[i].alignment = TextAnchor.MiddleRight;
                dash.bars[i] = Bar(area, new UiBox(names[i] + "Bar", 15f, top + 42f, 280f, 10f));
            }
        }

        // ----- menus -----

        private MenuPanel BuildMenu(MenuPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Menu;
            Text title = Write(sheet, plan, "Title", "BHARAT TRUCK SIMULATOR"), line = Write(sheet, plan, "Subtitle", "DRIVE. LOAD. DELIVER.");
            title.alignment = line.alignment = TextAnchor.MiddleLeft;
            title.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(4f, -4f);
            line.color = new Color(1f, 0.8f, 0.4f);
            UiBox card = UiPlan.Find(plan, "Driver");
            Shape(At(sheet, new UiBox("Card", card.Left - 30f, card.Top - 20f, card.Width + 60f, card.Height + 40f)), box, Dark);
            Text driver = Write(sheet, plan, "Driver");
            driver.alignment = TextAnchor.MiddleLeft;
            panel.Configure(needs.spawner, needs.haul, driver, Key(sheet, plan, "Go", "DRIVE", Orange), Key(sheet, plan, "Orders", "ORDERS", Dark), Key(sheet, plan, "Garage", "GARAGE", Dark),
                Key(sheet, plan, "Settings", "SETTINGS", Dark), Key(sheet, plan, "Help", "HOW TO PLAY", Dark));
            return panel;
        }

        private PausePanel BuildPause(PausePanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Pause;
            Write(sheet, plan, "Title", "PAUSED");
            panel.Configure(needs.spawner, needs.haul, needs.services, Write(sheet, plan, "Line"), Key(sheet, plan, "Go", "CONTINUE", Orange), Keys(sheet, plan, "Tile", PausePanel.Tiles));
            return panel;
        }

        private LookPanel BuildSettings(LookPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Settings;
            panel.Configure(needs.spawner, needs.sky, needs.graphics, needs.cameras, Write(sheet, plan, "Title"), Keys(sheet, plan, "Tile", LookPanel.Rows), Key(sheet, plan, "Close", "DONE", Orange));
            return panel;
        }

        private HelpPanel BuildHelp(HelpPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Help;
            Write(sheet, plan, "Title", "HOW TO PLAY");
            Text left = Write(sheet, plan, "LeftText", UiText.Controls), right = Write(sheet, plan, "RightText", UiText.Work);
            left.alignment = right.alignment = TextAnchor.UpperLeft;
            left.lineSpacing = right.lineSpacing = 1.15f;
            panel.Configure(Key(sheet, plan, "Close", "OK", Orange));
            return panel;
        }

        private HaulPanel BuildOrders(HaulPanel panel, RectTransform sheet, OrderPanel order)
        {
            UiBox[] plan = UiPlan.Orders;
            int most = Mathf.Max(HaulOrder.All.Length, Career.BoardSize);
            RectTransform content = List(sheet, UiPlan.Find(plan, "List"), most * UiPlan.OrderRow);
            var rows = new Button[most];
            for (int i = 0; i < most; i++) rows[i] = Press(At(content, UiPlan.Row(plan, i, 1, UiPlan.OrderRow)), UiPlan.Find(plan, "List").Font, string.Empty, Tile);
            Text running = Label(At(sheet, UiPlan.Find(plan, "List")), 40, Color.white);
            running.name = "Running";
            panel.Configure(needs.spawner, needs.haul, order, Write(sheet, plan, "Career"), running, content.parent.gameObject, content, rows,
                Key(sheet, plan, "Contracts", "CONTRACTS", Tile), Key(sheet, plan, "GiveUp", "GIVE UP", Red), Key(sheet, plan, "Close", "BACK", Orange));
            return panel;
        }

        private OrderPanel BuildOrder(OrderPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Order;
            Text text = Write(sheet, plan, "Text");
            text.alignment = TextAnchor.UpperLeft;
            panel.Configure(needs.spawner, needs.haul, needs.world, BigMap(sheet, plan), Write(sheet, plan, "Title"), text, Key(sheet, plan, "Go", "START", Orange), Key(sheet, plan, "Close", "BACK", Tile));
            return panel;
        }

        private ResultPanel BuildResult(ResultPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Result;
            var stars = new Image[3];
            for (int i = 0; i < stars.Length; i++) stars[i] = Shape(At(sheet, UiPlan.Find(plan, "Star" + i)), star, Color.white);
            panel.Configure(needs.haul, Write(sheet, plan, "Title"), Write(sheet, plan, "Text"), stars, Key(sheet, plan, "Next", "NEXT ORDER", Orange), Key(sheet, plan, "Close", "DRIVE", Tile));
            return panel;
        }

        private MapPanel BuildMap(MapPanel panel, RectTransform sheet)
        {
            UiBox[] plan = UiPlan.Map;
            WorldMap.Place[] places = MapPanel.Listed(needs.world.Map);
            RectTransform content = List(sheet, UiPlan.Find(plan, "List"), (places.Length + 1) / 2 * UiPlan.PlaceRow);
            var list = new Button[places.Length];
            for (int i = 0; i < list.Length; i++)
                list[i] = Press(At(content, UiPlan.Row(plan, i, 2, UiPlan.PlaceRow)), UiPlan.Find(plan, "List").Font, places[i].Name.ToUpperInvariant(), Tile);
            panel.Configure(needs.spawner, needs.world, needs.navigator, needs.haul, BigMap(sheet, plan), Write(sheet, plan, "Title"), list,
                Key(sheet, plan, "ShowWay", "SHOW WAY", Orange), Key(sheet, plan, "GoThere", "GO THERE", Orange), Key(sheet, plan, "Close", "CLOSE", Tile));
            return panel;
        }

        private GaragePanel BuildGarage(GaragePanel panel, RectTransform sheet)
        {
            // Receives drags that turn the view; the sheet itself lets them through.
            Colour(Stretch("Turn", panel.transform), Color.clear).transform.SetAsFirstSibling();
            UiBox[] plan = UiPlan.Garage;
            Shape(At(sheet, new UiBox("Card", 20f, 125f, 600f, 580f)), box, Sheet);
            Shape(At(sheet, new UiBox("Shop", 1200f, 5f, 580f, 980f)), box, Sheet);
            var figures = new Text[4];
            var bars = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                figures[i] = Write(sheet, plan, "Figure" + i);
                figures[i].alignment = TextAnchor.MiddleLeft;
                Image bar = Bar(sheet, UiPlan.Find(plan, "Bar" + i));
                bar.color = Orange;
                bars[i] = bar.rectTransform;
            }
            Button[] paints = Keys(sheet, plan, "Paint", needs.trucks.paints.Length);
            for (int i = 0; i < paints.Length; i++) paints[i].image.color = needs.trucks.paints[i];
            panel.Configure(needs.spawner, needs.cameras, Write(sheet, plan, "Name"), Write(sheet, plan, "Detail"), figures, bars, Key(sheet, plan, "PreviousTruck", "<", Dark),
                Key(sheet, plan, "NextTruck", ">", Dark), Key(sheet, plan, "DriveButton", "DRIVE", Orange), Key(sheet, plan, "Close", "BACK", Dark), paints);
            panel.ConfigureShop(needs.haul, needs.services, Write(sheet, plan, "Purse"), Keys(sheet, plan, "Goods", GaragePanel.Goods));
            return panel;
        }

        // ----- parts -----

        /// <summary>A list that scrolls. Returns the part that holds the rows.</summary>
        private RectTransform List(RectTransform sheet, in UiBox place, float height)
        {
            RectTransform window = At(sheet, place);
            Colour(window, new Color(0f, 0f, 0f, 0.25f)); // also takes the drags
            window.gameObject.AddComponent<RectMask2D>();
            RectTransform content = Rect("Content", window);
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(0f, 1f);
            content.sizeDelta = new Vector2(place.Width, height);
            var scroll = window.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = window;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            return content;
        }

        private MapView BigMap(RectTransform sheet, UiBox[] plan)
        {
            UiBox place = UiPlan.Find(plan, "Map");
            RectTransform frame = At(sheet, place);
            Shape(frame, box, new Color(0.05f, 0.1f, 0.12f));
            return MapOn(frame, place.Width - 20f, 90, 0f);
        }

        private MapView MapOn(RectTransform frame, float size, int dotCount, float metres)
        {
            RectTransform area = Rect("Picture", frame);
            area.sizeDelta = Vector2.one * size;
            var picture = area.gameObject.AddComponent<RawImage>();
            picture.texture = WorldBuilder.MapPicture();
            picture.raycastTarget = false;
            var dots = new RectTransform[dotCount];
            for (int i = 0; i < dotCount; i++) dots[i] = Mark("Way", 10f, new Color(0.1f, 0.45f, 0.95f));
            RectTransform goal = Mark("Goal", 26f, new Color(0.9f, 0.15f, 0.1f)), arrow = Mark("Truck", 24f, new Color(1f, 0.55f, 0.1f));
            RectTransform nose = Mark("Nose", 8f, Color.white);
            nose.SetParent(arrow, false);
            nose.sizeDelta = new Vector2(8f, 24f);
            nose.anchoredPosition = new Vector2(0f, 12f);
            var view = frame.gameObject.AddComponent<MapView>();
            view.Configure(picture, arrow, goal, dots, metres);
            return view;

            RectTransform Mark(string name, float width, Color colour)
            {
                RectTransform mark = Rect(name, area);
                mark.sizeDelta = Vector2.one * width;
                Shape(mark, disc, colour).raycastTarget = false;
                return mark;
            }
        }

        private Image Bar(RectTransform parent, in UiBox place)
        {
            Colour(At(parent, new UiBox(place.Name + "Back", place.Left, place.Top, place.Width, place.Height)), new Color(1f, 1f, 1f, 0.18f)).raycastTarget = false;
            RectTransform rect = At(parent, place);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(place.Left, rect.anchoredPosition.y);
            Image bar = Colour(rect, Color.white);
            bar.raycastTarget = false;
            return bar;
        }

        private Text Write(RectTransform sheet, UiBox[] plan, string name, string text = "")
        {
            UiBox place = UiPlan.Find(plan, name);
            return Label(At(sheet, place), place.Font, Color.white, text);
        }

        private Button Key(RectTransform sheet, UiBox[] plan, string name, string text, Color colour)
        {
            UiBox place = UiPlan.Find(plan, name);
            return Press(At(sheet, place), place.Font, text, colour);
        }

        private Button[] Keys(RectTransform sheet, UiBox[] plan, string name, int count) =>
            Enumerable.Range(0, count).Select(i => Key(sheet, plan, name + i, string.Empty, Tile)).ToArray();

        /// <summary>A button. Without text it has no label at all.</summary>
        private Button Press(RectTransform rect, int size, string text, Color colour)
        {
            Image image = Shape(rect, box, colour);
            if (text != null && size > 0)
            {
                RectTransform inner = Stretch("Label", rect);
                inner.offsetMin = new Vector2(10f, 0f);
                inner.offsetMax = new Vector2(-10f, 0f);
                Label(inner, size, Color.white, text);
            }
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            return button;
        }

        private Text Label(RectTransform rect, int size, Color colour, string content = "")
        {
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = colour;
            text.raycastTarget = false;
            return text;
        }

        private static Image Part(string name, Transform parent, Vector2 from, Vector2 to, Sprite sprite, Color colour)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = from;
            rect.anchorMax = to;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            Image image = Shape(rect, sprite, colour);
            image.raycastTarget = false;
            return image;
        }

        private static Image Shape(RectTransform rect, Sprite sprite, Color colour)
        {
            Image image = Colour(rect, colour);
            image.sprite = sprite;
            image.type = sprite.border == Vector4.zero ? Image.Type.Simple : Image.Type.Sliced;
            return image;
        }

        private static Image Colour(RectTransform rect, Color colour)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = colour;
            return image;
        }

        private static RectTransform At(Transform parent, in UiBox place)
        {
            RectTransform rect = Rect(place.Name, parent);
            HudLayout.Place(rect, place);
            return rect;
        }

        private static RectTransform Stretch(string name, Transform parent)
        {
            RectTransform rect = Rect(name, parent);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return rect;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        /// <summary>A white shape with soft edges. inside: how far a point is inside it, where the picture runs from -1 to 1.</summary>
        private static Sprite Shape(string name, int size, float border, System.Func<float, float, float> inside)
        {
            string path = $"{ProjectPaths.Interface}/{name}.png";
            ProjectPaths.EnsureFolderFor(path);
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(inside((x + 0.5f) * 2f / size - 1f, (y + 0.5f) * 2f / size - 1f) * size * 0.5f + 0.5f)));
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = Vector4.one * border;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = border <= 0f; // discs and rings are also drawn much smaller
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
        }
    }
}
