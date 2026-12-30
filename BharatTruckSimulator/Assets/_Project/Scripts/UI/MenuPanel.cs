using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The main menu, in front of the player's truck.</summary>
    public sealed class MenuPanel : ScreenPanel
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private Text driver;
        [SerializeField] private Button goButton, ordersButton, garageButton, settingsButton, helpButton;

        private Text goLabel;
        private float nextShow;

        public override GameScreen Screen => GameScreen.Menu;

        public void Configure(PlayerSpawner player, HaulDirector director, Text card, Button go, Button orders, Button garage, Button settings, Button help)
        {
            spawner = player;
            haul = director;
            driver = card;
            goButton = go;
            ordersButton = orders;
            garageButton = garage;
            settingsButton = settings;
            helpButton = help;
        }

        private void Awake()
        {
            goLabel = goButton.GetComponentInChildren<Text>(true);
            goButton.onClick.AddListener(screens.Drive);
            ordersButton.onClick.AddListener(() => screens.Open(GameScreen.Orders));
            garageButton.onClick.AddListener(() => screens.Open(GameScreen.Garage));
            settingsButton.onClick.AddListener(() => screens.Open(GameScreen.Settings));
            helpButton.onClick.AddListener(() => screens.Open(GameScreen.Help));
        }

        public override void Shown() => nextShow = 0f;

        // The truck and a saved order arrive a moment after the first frame.
        private void Update()
        {
            bool ready = spawner.Truck != null;
            goButton.interactable = ordersButton.interactable = garageButton.interactable = ready;
            if (!ready || Time.unscaledTime < nextShow) return;
            nextShow = Time.unscaledTime + 0.5f;
            goLabel.text = haul.Job != null ? "CONTINUE ORDER" : "DRIVE";
            driver.text = UiText.Driver(CareerStore.Current, spawner.Catalogue.trucks[spawner.SelectedIndex].Name, haul.Job);
        }
    }
}
