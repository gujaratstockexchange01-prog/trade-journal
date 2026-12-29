using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Settings;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>Driving readouts plus the gearbox, differential, load, camera, reset and quality buttons.</summary>
    public sealed class DrivingHud : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private CameraSwitcher cameraSwitcher;
        [SerializeField] private GraphicsQualityManager graphics;
        [SerializeField] private Text speedText;
        [SerializeField] private Text infoText;
        [SerializeField] private Button directionButton;
        [SerializeField] private Button cameraButton;
        [SerializeField] private Button resetButton;
        [SerializeField] private Button qualityButton;
        [SerializeField] private Text statusText;
        [SerializeField] private Button transmissionButton;
        [SerializeField] private Button shiftUpButton;
        [SerializeField] private Button shiftDownButton;
        [SerializeField] private Button differentialButton;
        [SerializeField] private Button loadButton;
        [SerializeField] private GameObject clutchPedal;
        [SerializeField] private Button garageButton, lightsButton, tipButton;
        [SerializeField] private GaragePanel garage;
        [SerializeField] private WheelEffects effects;
        [SerializeField] private Button travelButton;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private HaulPanel haulPanel;
        [SerializeField] private Button jobsButton, actionButton;
        [SerializeField] private Text hintText, messageText;

        private Text directionLabel, cameraLabel, qualityLabel, transmissionLabel, differentialLabel, loadLabel, lightsLabel, tipLabel, travelLabel, actionLabel, jobsLabel;
        private HaulJob slipShown;
        private float openBoardAt = float.MaxValue;
        private int shownSpeed = -1, shownRpm = -1;
        private string shownGear;

        public void Configure(PlayerSpawner playerSpawner, CameraSwitcher switcher, GraphicsQualityManager quality,
            Text speed, Text info, Button direction, Button cameraSwitch, Button reset, Button qualityCycle)
        {
            spawner = playerSpawner;
            cameraSwitcher = switcher;
            graphics = quality;
            speedText = speed;
            infoText = info;
            directionButton = direction;
            cameraButton = cameraSwitch;
            resetButton = reset;
            qualityButton = qualityCycle;
        }

        public void ConfigureDrivetrain(Text status, Button transmission, Button shiftUp, Button shiftDown,
            Button differential, Button load, GameObject clutch)
        {
            statusText = status;
            transmissionButton = transmission;
            shiftUpButton = shiftUp;
            shiftDownButton = shiftDown;
            differentialButton = differential;
            loadButton = load;
            clutchPedal = clutch;
        }

        public void ConfigureGarage(GaragePanel panel, Button open, Button lights, Button tip)
        {
            garage = panel;
            garageButton = open;
            lightsButton = lights;
            tipButton = tip;
        }

        public void ConfigureOffroad(WheelEffects wheelEffects, Button travel)
        {
            effects = wheelEffects;
            travelButton = travel;
        }

        public void ConfigureHaulage(HaulDirector director, HaulPanel panel, Button jobs, Button action, Text hint, Text message)
        {
            haul = director;
            haulPanel = panel;
            jobsButton = jobs;
            actionButton = action;
            hintText = hint;
            messageText = message;
        }

        private void Awake()
        {
            directionLabel = directionButton.GetComponentInChildren<Text>();
            cameraLabel = cameraButton.GetComponentInChildren<Text>();
            qualityLabel = qualityButton.GetComponentInChildren<Text>();
            transmissionLabel = transmissionButton.GetComponentInChildren<Text>();
            differentialLabel = differentialButton.GetComponentInChildren<Text>();
            loadLabel = loadButton.GetComponentInChildren<Text>();
            lightsLabel = lightsButton.GetComponentInChildren<Text>();
            tipLabel = tipButton.GetComponentInChildren<Text>();
            travelLabel = travelButton.GetComponentInChildren<Text>();
            actionLabel = actionButton.GetComponentInChildren<Text>();
            jobsLabel = jobsButton.GetComponentInChildren<Text>();

            directionButton.onClick.AddListener(spawner.ToggleDirection);
            cameraButton.onClick.AddListener(cameraSwitcher.SwitchNext);
            resetButton.onClick.AddListener(spawner.Respawn);
            qualityButton.onClick.AddListener(graphics.CycleTier);
            transmissionButton.onClick.AddListener(spawner.ToggleTransmission);
            shiftUpButton.onClick.AddListener(() => spawner.Shift(1));
            shiftDownButton.onClick.AddListener(() => spawner.Shift(-1));
            differentialButton.onClick.AddListener(spawner.CycleDifferential);
            loadButton.onClick.AddListener(spawner.CycleLoad);
            garageButton.onClick.AddListener(garage.Open);
            lightsButton.onClick.AddListener(spawner.ToggleLights);
            tipButton.onClick.AddListener(spawner.ToggleTip);
            travelButton.onClick.AddListener(spawner.Travel);
            jobsButton.onClick.AddListener(haulPanel.Open);
            actionButton.onClick.AddListener(haul.Act);
        }

        private void Update()
        {
            cameraLabel.text = cameraSwitcher.Mode switch
            {
                CameraMode.Cabin => "CAM: CABIN",
                CameraMode.Top => "CAM: TOP",
                _ => "CAM: CHASE"
            };
            qualityLabel.text = graphics.Current switch
            {
                GraphicsTier.Low => "GFX: LOW",
                GraphicsTier.Medium => "GFX: MED",
                _ => "GFX: HIGH"
            };

            spawner.LiveMirrors = graphics.Current != GraphicsTier.Low;
            effects.Budget = graphics.Current switch { GraphicsTier.Low => 0.35f, GraphicsTier.Medium => 0.7f, _ => 1f };
            travelLabel.text = spawner.Place switch
            {
                0 => "AT: VILLAGE", 1 => "AT: GRAVEL", 2 => "AT: MUD", 3 => "AT: ROCKS", 4 => "AT: HILL", 5 => "AT: SAND PIT",
                _ => "OFF-ROAD"
            };

            TruckController truck = spawner.Truck;
            if (truck == null) return;
            ShowHaulage();
            directionLabel.text = truck.Direction == DriveDirection.Reverse ? "REVERSE" : "DRIVE";
            transmissionLabel.text = truck.IsAutomatic ? "AUTO" : "MANUAL";
            differentialLabel.text = truck.Differential switch
            {
                DifferentialMode.Open => "DIFF: OPEN",
                DifferentialMode.Locked => "DIFF: LOCK",
                _ => "DIFF: LSD"
            };
            loadLabel.text = truck.LoadLabel;
            lightsLabel.text = spawner.Visuals.LightsOn ? "LIGHTS ON" : "LIGHTS OFF";
            tipLabel.text = spawner.Visuals.Tip > 0f ? "LOWER BODY" : "TIP BODY";
            SetVisible(tipButton.gameObject, spawner.Visuals.CanTip && haul.Job == null);
            SetVisible(loadButton.gameObject, haul.Job == null);
            SetVisible(clutchPedal, !truck.IsAutomatic);
            SetVisible(shiftUpButton.gameObject, !truck.IsAutomatic);
            SetVisible(shiftDownButton.gameObject, !truck.IsAutomatic);
            statusText.text = !truck.EngineRunning ? "STALLED: PRESS CLUTCH"
                : truck.AbsActive ? "ABS"
                : truck.WheelSlip > 0.25f && truck.SpeedKmh > 1f ? "WHEEL SLIP"
                : SurfaceLabel(truck.Surface);

            // Rebuild strings only on change to avoid garbage every frame.
            int speed = Mathf.RoundToInt(truck.SpeedKmh);
            if (speed != shownSpeed)
            {
                shownSpeed = speed;
                speedText.text = speed + " km/h";
            }
            int rpm = Mathf.RoundToInt(truck.EngineRpm / 50f) * 50;
            string gear = truck.GearLabel;
            if (rpm != shownRpm || gear != shownGear)
            {
                shownRpm = rpm;
                shownGear = gear;
                infoText.text = gear + "   " + rpm + " rpm";
            }
        }

        private void ShowHaulage()
        {
            jobsLabel.text = haul.Job != null ? "JOB" : "JOBS";
            hintText.text = haul.Hint;
            messageText.text = haul.Message;
            SetVisible(actionButton.gameObject, haul.ActionLabel != null);
            if (haul.ActionLabel != null) actionLabel.text = haul.ActionLabel;

            // The board opens by itself with the slip, a moment after a delivery.
            if (haul.LastJob != slipShown)
            {
                slipShown = haul.LastJob;
                openBoardAt = Time.time + 3f;
            }
            if (Time.time < openBoardAt) return;
            openBoardAt = float.MaxValue;
            if (haul.Job == null && !spawner.ControlsLocked) haulPanel.Open();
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
