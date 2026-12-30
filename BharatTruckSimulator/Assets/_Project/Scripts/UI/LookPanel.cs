using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Settings;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>Settings for time of day, weather, sound, horn, graphics, steering, button size and camera.</summary>
    public sealed class LookPanel : ScreenPanel
    {
        public const int Rows = 8;
        private static readonly string[] Times = { "TIME: RUNNING", "TIME: MORNING", "TIME: NOON", "TIME: EVENING", "TIME: NIGHT" },
            Weathers = { "WEATHER: CHANGING", "WEATHER: CLEAR", "WEATHER: CLOUDY", "WEATHER: RAIN", "WEATHER: FOG" }, Volumes = { "SOUND: OFF", "SOUND: LOW", "SOUND: FULL" },
            Horns = { "HORN: TWO TONE", "HORN: PRESSURE", "HORN: MUSICAL" }, Tiers = { "GRAPHICS: LOW", "GRAPHICS: MEDIUM", "GRAPHICS: HIGH" },
            Steerings = { "STEERING: WHEEL", "STEERING: ARROWS" }, Sizes = { "BUTTONS: SMALL", "BUTTONS: NORMAL", "BUTTONS: LARGE" };

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private SkyDirector sky;
        [SerializeField] private GraphicsQualityManager graphics;
        [SerializeField] private CameraSwitcher cameras;
        [SerializeField] private Text title;
        [SerializeField] private Button[] rows;
        [SerializeField] private Button closeButton;

        private Text[] labels;

        public override GameScreen Screen => GameScreen.Settings;

        public void Configure(PlayerSpawner playerSpawner, SkyDirector director, GraphicsQualityManager quality, CameraSwitcher switcher, Text heading, Button[] list, Button close)
        {
            spawner = playerSpawner;
            sky = director;
            graphics = quality;
            cameras = switcher;
            title = heading;
            rows = list;
            closeButton = close;
        }

        private void Awake()
        {
            labels = System.Array.ConvertAll(rows, r => r.GetComponentInChildren<Text>(true));
            On(0, () => { LookSettings.Time = (TimeChoice)Next((int)LookSettings.Time, Times); sky.Snap(); });
            On(1, () => { LookSettings.Weather = (WeatherChoice)Next((int)LookSettings.Weather, Weathers); sky.Snap(); });
            On(2, () => LookSettings.Volume = Next(LookSettings.Volume, Volumes));
            On(3, () => LookSettings.Horn = (HornKind)Next((int)LookSettings.Horn, Horns));
            On(4, graphics.CycleTier);
            On(5, () => LookSettings.Steering = Next(LookSettings.Steering, Steerings));
            On(6, () => LookSettings.ButtonSize = Next(LookSettings.ButtonSize, Sizes));
            On(7, cameras.SwitchNext);
            closeButton.onClick.AddListener(Close);

            void On(int row, System.Action change) => rows[row].onClick.AddListener(() =>
            {
                change();
                Show();
            });
        }

        private static int Next(int now, string[] names) => (now + 1) % names.Length;

        public override void Shown() => Show();

        private void Show()
        {
            title.text = "SETTINGS   " + sky.Air.Clock;
            labels[0].text = Times[(int)LookSettings.Time];
            labels[1].text = Weathers[(int)LookSettings.Weather];
            labels[2].text = Volumes[LookSettings.Volume];
            labels[3].text = Horns[(int)LookSettings.Horn];
            labels[4].text = Tiers[(int)graphics.Current];
            labels[5].text = Steerings[LookSettings.Steering];
            labels[6].text = Sizes[LookSettings.ButtonSize];
            labels[7].text = "CAMERA: " + DrivingHud.ViewNames[(int)cameras.Mode];
        }
    }
}
