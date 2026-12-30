using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.Settings;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The dashboard, the mini-map with directions, and the buttons that are used while driving.</summary>
    public sealed class DrivingHud : MonoBehaviour
    {
        /// <summary>Everything drawn on the dashboard.</summary>
        [System.Serializable]
        public sealed class Dash
        {
            public Image needle;
            public Text speed, gear, rpm, status;
            /// <summary>Diesel, condition and cargo.</summary>
            public Text[] values;
            public Image[] bars;
        }

        /// <summary>Buttons in the order of the names in ButtonNames.</summary>
        public static readonly string[] ButtonNames =
            { "PauseButton", "CameraButton", "LightsButton", "DifferentialButton", "TransmissionButton", "TipButton", "DirectionButton", "ShiftUpButton", "ShiftDownButton", "ActionButton", "MiniMap" };
        private const int Pause = 0, View = 1, Lights = 2, Differential = 3, Transmission = 4, Tip = 5, Direction = 6, ShiftUp = 7, ShiftDown = 8, Action = 9, Map = 10;
        public static readonly string[] ViewNames = { "CHASE", "CABIN", "TOP", "FAR", "BUMPER" };
        private static readonly Color Good = new Color(0.45f, 0.85f, 0.5f), Watch = new Color(1f, 0.75f, 0.25f), Bad = new Color(1f, 0.35f, 0.3f);

        [SerializeField] private ScreenDirector screens;
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private CameraSwitcher cameras;
        [SerializeField] private GraphicsQualityManager graphics;
        [SerializeField] private WheelEffects effects;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private OpenWorld world;
        [SerializeField] private WorldStreamer streamer;
        [SerializeField] private WorldTraffic traffic;
        [SerializeField] private WorldServices services;
        [SerializeField] private Navigator navigator;
        [SerializeField] private SkyDirector sky;
        [SerializeField] private TruckSound sound;
        [SerializeField] private Dash dash;
        [SerializeField] private Button[] buttons;
        [SerializeField] private TouchPedal horn;
        [SerializeField] private MapView minimap;
        [SerializeField] private Text wayText, hintText, messageText;

        private Text[] labels;
        private HaulJob slipShown;
        private float openSlipAt = float.MaxValue, reach = DashRules.MapReach(0f);
        private int shownSpeed = -1, shownRpm = -1, shownFuel = -1, shownCondition = -1, shownCargo = -1, shownRated = -1;
        private string shownGear;
        private CameraMode keptView;

        public void Configure(ScreenDirector director, PlayerSpawner player, CameraSwitcher switcher, GraphicsQualityManager quality, WheelEffects wheelEffects)
        {
            screens = director;
            spawner = player;
            cameras = switcher;
            graphics = quality;
            effects = wheelEffects;
        }

        public void ConfigureWorld(HaulDirector director, OpenWorld openWorld, WorldStreamer land, WorldTraffic vehicles, WorldServices roadside, Navigator guide,
            SkyDirector skyDirector, TruckSound truckSound)
        {
            haul = director;
            world = openWorld;
            streamer = land;
            traffic = vehicles;
            services = roadside;
            navigator = guide;
            sky = skyDirector;
            sound = truckSound;
        }

        public void ConfigureControls(Dash dashboard, Button[] all, TouchPedal hornButton, MapView smallMap, Text way, Text hint, Text message)
        {
            dash = dashboard;
            buttons = all;
            horn = hornButton;
            minimap = smallMap;
            wayText = way;
            hintText = hint;
            messageText = message;
        }

        private void OnEnable() => services.GarageWanted += OpenGarage;

        private void OnDisable()
        {
            services.GarageWanted -= OpenGarage;
            sound.Honk(false);
        }

        private void OpenGarage() => screens.Open(GameScreen.Garage);

        private void Awake()
        {
            labels = System.Array.ConvertAll(buttons, b => b.GetComponentInChildren<Text>(true));
            Press(Pause, () => screens.Open(GameScreen.Pause));
            Press(View, cameras.SwitchNext);
            Press(Lights, spawner.ToggleLights);
            Press(Differential, spawner.CycleDifferential);
            Press(Transmission, spawner.ToggleTransmission);
            Press(Tip, spawner.ToggleTip);
            Press(Direction, spawner.ToggleDirection);
            Press(ShiftUp, () => spawner.Shift(1));
            Press(ShiftDown, () => spawner.Shift(-1));
            Press(Action, () =>
            {
                if (haul.ActionLabel != null) haul.Act();
                else services.Act();
            });
            Press(Map, () => screens.Open(GameScreen.Map));

            void Press(int button, UnityEngine.Events.UnityAction what) => buttons[button].onClick.AddListener(what);
        }

        private void Start()
        {
            keptView = (CameraMode)LookSettings.View;
            cameras.SetMode(keptView);
        }

        private void Update()
        {
            ApplyGraphics();
            sound.Honk(horn.IsPressed);
            if (cameras.Mode != keptView)
            {
                keptView = cameras.Mode;
                LookSettings.View = (int)keptView;
            }

            TruckController truck = spawner.Truck;
            if (truck == null || truck.Cargo == null) return;
            ShowButtons(truck);
            ShowDash(truck);
            ShowWay(truck);
            ShowSlip();
        }

        private void ApplyGraphics()
        {
            GraphicsTier tier = graphics.Current;
            bool low = tier == GraphicsTier.Low;
            spawner.LiveMirrors = !low;
            effects.Budget = tier switch { GraphicsTier.Low => 0.35f, GraphicsTier.Medium => 0.7f, _ => 1f };
            streamer.PlantRange = low ? 240f : 380f;
            traffic.Limit = low ? 11 : 18;
            sky.Rain.Limit = tier switch { GraphicsTier.Low => 350, GraphicsTier.Medium => 800, _ => RainView.Most };
            sky.ReflectionPause = tier switch { GraphicsTier.Low => 30f, GraphicsTier.Medium => 14f, _ => 5f };
        }

        private void ShowButtons(TruckController truck)
        {
            labels[View].text = "CAM: " + ViewNames[(int)cameras.Mode];
            labels[Lights].text = spawner.Visuals.LightsOn ? "LIGHTS ON" : "LIGHTS OFF";
            labels[Direction].text = truck.Direction == DriveDirection.Reverse ? "REVERSE" : "DRIVE";
            labels[Transmission].text = truck.IsAutomatic ? "AUTO" : "MANUAL";
            labels[Differential].text = truck.Differential switch
            {
                DifferentialMode.Open => "DIFF: OPEN",
                DifferentialMode.Locked => "DIFF: LOCK",
                _ => "DIFF: LSD"
            };
            labels[Tip].text = spawner.Visuals.Tip > 0f ? "LOWER BODY" : "TIP BODY";
            SetVisible(buttons[Tip].gameObject, spawner.Visuals.CanTip && haul.Job == null);
            string action = haul.ActionLabel ?? services.ActionLabel;
            SetVisible(buttons[Action].gameObject, action != null);
            if (action != null) labels[Action].text = action;
        }

        // Texts are rebuilt only on change, to avoid garbage every frame.
        private void ShowDash(TruckController truck)
        {
            HeavyTruckSpec spec = truck.Spec;
            dash.needle.fillAmount = DashRules.Needle(truck.EngineRpm, spec.maxRpm) * DashRules.Sweep / 360f;
            dash.status.text = !truck.EngineRunning ? "PRESS CLUTCH"
                : truck.AbsActive ? "ABS"
                : truck.WheelSlip > 0.25f && truck.SpeedKmh > 1f ? "WHEEL SLIP"
                : SurfaceLabel(truck.Surface);
            int speed = Mathf.RoundToInt(truck.SpeedKmh), rpm = Mathf.RoundToInt(truck.EngineRpm / 50f) * 50;
            if (speed != shownSpeed) dash.speed.text = (shownSpeed = speed).ToString();
            if (rpm != shownRpm) dash.rpm.text = (shownRpm = rpm) + " RPM";
            if (truck.GearLabel != shownGear) dash.gear.text = shownGear = truck.GearLabel;

            TruckCare care = services.Care;
            int fuel = Mathf.CeilToInt(care.Fuel), condition = Mathf.RoundToInt(care.Condition), cargo = Mathf.RoundToInt(truck.Cargo.Kg / 100f), rated = Mathf.RoundToInt(spec.ratedCargoKg / 100f);
            if (fuel != shownFuel) Meter(0, (shownFuel = fuel) + "%", care.Fuel / 100f, DashRules.Fuel(care.Fuel));
            if (condition != shownCondition) Meter(1, (shownCondition = condition) + "%", care.Condition / 100f, DashRules.Condition(care.Condition));
            if (cargo == shownCargo && rated == shownRated) return;
            shownCargo = cargo;
            shownRated = rated;
            Meter(2, $"{cargo / 10f:0.0}/{rated / 10f:0.0} T", truck.Cargo.Kg / (spec.ratedCargoKg * CargoLoad.HardLimit), DashRules.Cargo(truck.Cargo.Kg, spec.ratedCargoKg));
        }

        private void Meter(int which, string value, float share, MeterLevel level)
        {
            Color colour = level switch { MeterLevel.Bad => Bad, MeterLevel.Watch => Watch, _ => Good };
            dash.values[which].text = value;
            dash.values[which].color = level == MeterLevel.Good ? Color.white : colour;
            dash.bars[which].color = colour;
            dash.bars[which].rectTransform.localScale = new Vector3(Mathf.Clamp01(share), 1f, 1f);
        }

        private void ShowWay(TruckController truck)
        {
            bool inWorld = world.Contains(truck.transform.position);
            SetVisible(minimap.gameObject, inWorld);
            if (inWorld)
            {
                reach = Mathf.Lerp(reach, DashRules.MapReach(truck.SpeedKmh), 1f - Mathf.Exp(-Time.deltaTime));
                minimap.Reach = reach;
                minimap.Show(world.Map, world.ToMap(truck.transform.position), truck.transform.eulerAngles.y, navigator.Way, navigator.Goal);
            }
            wayText.text = navigator.Advice;
            hintText.text = haul.Hint;
            messageText.text = haul.Message;
        }

        /// <summary>The slip opens by itself, a moment after a delivery or a failure.</summary>
        private void ShowSlip()
        {
            if (haul.LastJob != slipShown)
            {
                slipShown = haul.LastJob;
                if (haul.LastFailure != JobFailure.GivenUp) openSlipAt = Time.time + 3f;
            }
            if (Time.time < openSlipAt || screens.Now != GameScreen.Drive) return;
            openSlipAt = float.MaxValue;
            if (haul.Job == null) screens.Open(GameScreen.Result);
        }

        private static void SetVisible(GameObject item, bool visible)
        {
            if (item.activeSelf != visible) item.SetActive(visible);
        }

        private static string SurfaceLabel(SurfaceType surface) => surface switch
        {
            SurfaceType.Sand => "SAND",
            SurfaceType.Dirt => "DIRT",
            SurfaceType.Broken => "BROKEN ROAD",
            SurfaceType.Gravel => "GRAVEL",
            SurfaceType.Mud => "MUD",
            SurfaceType.Rock => "ROCK",
            SurfaceType.Grass => "GRASS",
            _ => "ROAD"
        };
    }
}
