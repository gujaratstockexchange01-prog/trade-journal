using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Settings;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>Speed, revs and gear readouts plus the reverse, camera, reset and quality buttons.</summary>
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

        private Text directionLabel, cameraLabel, qualityLabel;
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

        private void Awake()
        {
            directionLabel = directionButton.GetComponentInChildren<Text>();
            cameraLabel = cameraButton.GetComponentInChildren<Text>();
            qualityLabel = qualityButton.GetComponentInChildren<Text>();

            directionButton.onClick.AddListener(spawner.ToggleDirection);
            cameraButton.onClick.AddListener(cameraSwitcher.SwitchNext);
            resetButton.onClick.AddListener(spawner.Respawn);
            qualityButton.onClick.AddListener(graphics.CycleTier);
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

            TruckController truck = spawner.Truck;
            if (truck == null) return;
            directionLabel.text = truck.Direction == DriveDirection.Reverse ? "REVERSE" : "DRIVE";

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
    }
}
