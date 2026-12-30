using BharatTruck.Core;
using BharatTruck.Settings;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>Settings for time of day, weather, sound, horn and graphics. The game waits while it is open.</summary>
    public sealed class LookPanel : MonoBehaviour
    {
        public const int Rows = 5;
        private static readonly string[] Times = { "TIME: RUNNING", "TIME: MORNING", "TIME: NOON", "TIME: EVENING", "TIME: NIGHT" },
            Weathers = { "WEATHER: CHANGING", "WEATHER: CLEAR", "WEATHER: CLOUDY", "WEATHER: RAIN", "WEATHER: FOG" }, Volumes = { "SOUND: OFF", "SOUND: LOW", "SOUND: FULL" },
            Horns = { "HORN: TWO TONE", "HORN: PRESSURE", "HORN: MUSICAL" }, Tiers = { "GRAPHICS: LOW", "GRAPHICS: MEDIUM", "GRAPHICS: HIGH" };

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private SkyDirector sky;
        [SerializeField] private GraphicsQualityManager graphics;
        [Tooltip("Driving controls, hidden while the settings are open.")]
        [SerializeField] private GameObject drivingControls;
        [SerializeField] private Text title;
        [SerializeField] private Button[] rows;
        [SerializeField] private Button closeButton;

        private Text[] labels;

        public void Configure(PlayerSpawner playerSpawner, SkyDirector director, GraphicsQualityManager quality, GameObject driving, Text heading, Button[] list, Button close)
        {
            spawner = playerSpawner;
            sky = director;
            graphics = quality;
            drivingControls = driving;
            title = heading;
            rows = list;
            closeButton = close;
        }

        private void Awake()
        {
            labels = System.Array.ConvertAll(rows, r => r.GetComponentInChildren<Text>());
            On(0, () => { LookSettings.Time = (TimeChoice)Next((int)LookSettings.Time, Times); sky.Snap(); });
            On(1, () => { LookSettings.Weather = (WeatherChoice)Next((int)LookSettings.Weather, Weathers); sky.Snap(); });
            On(2, () => LookSettings.Volume = Next(LookSettings.Volume, Volumes));
            On(3, () => LookSettings.Horn = (HornKind)Next((int)LookSettings.Horn, Horns));
            On(4, graphics.CycleTier);
            closeButton.onClick.AddListener(Close);

            void On(int row, System.Action change) => rows[row].onClick.AddListener(() =>
            {
                change();
                Show();
            });
        }

        private static int Next(int now, string[] names) => (now + 1) % names.Length;

        public void Open()
        {
            gameObject.SetActive(true);
            drivingControls.SetActive(false);
            spawner.ControlsLocked = true;
            Show();
        }

        public void Close()
        {
            spawner.ControlsLocked = false;
            drivingControls.SetActive(true);
            gameObject.SetActive(false);
        }

        private void Show()
        {
            title.text = "SETTINGS   " + sky.Air.Clock;
            labels[0].text = Times[(int)LookSettings.Time];
            labels[1].text = Weathers[(int)LookSettings.Weather];
            labels[2].text = Volumes[LookSettings.Volume];
            labels[3].text = Horns[(int)LookSettings.Horn];
            labels[4].text = Tiers[(int)graphics.Current];
        }
    }
}
