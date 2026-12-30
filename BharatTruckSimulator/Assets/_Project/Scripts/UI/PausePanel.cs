using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The pause screen: the way to every other screen, and help for a truck that is stuck.</summary>
    public sealed class PausePanel : ScreenPanel
    {
        public const int Tiles = 9;
        private const int Load = 6, Travel = 7;

        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private WorldServices services;
        [SerializeField] private Text line;
        [SerializeField] private Button goButton;
        [SerializeField] private Button[] tiles;

        private Text[] labels;

        public override GameScreen Screen => GameScreen.Pause;

        public void Configure(PlayerSpawner player, HaulDirector director, WorldServices roadside, Text state, Button go, Button[] all)
        {
            spawner = player;
            haul = director;
            services = roadside;
            line = state;
            goButton = go;
            tiles = all;
        }

        private void Awake()
        {
            labels = System.Array.ConvertAll(tiles, t => t.GetComponentInChildren<Text>(true));
            goButton.onClick.AddListener(screens.Drive);
            Tile(0, "ORDERS", () => screens.Open(GameScreen.Orders));
            Tile(1, "MAP", () => screens.Open(GameScreen.Map));
            Tile(2, "GARAGE", () => screens.Open(GameScreen.Garage));
            Tile(3, "SETTINGS", () => screens.Open(GameScreen.Settings));
            Tile(4, "HELP", () => screens.Open(GameScreen.Help));
            Tile(5, "BACK TO THE ROAD", () => OnTheRoad(spawner.Respawn));
            Tile(Load, string.Empty, () =>
            {
                spawner.CycleLoad();
                Shown();
            });
            Tile(Travel, string.Empty, () => OnTheRoad(spawner.Travel));
            Tile(8, "MAIN MENU", () => screens.Open(GameScreen.Menu));

            void Tile(int number, string label, UnityEngine.Events.UnityAction press)
            {
                labels[number].text = label;
                tiles[number].onClick.AddListener(press);
            }
        }

        /// <summary>The truck is put down with the game running, so it settles on its wheels.</summary>
        private void OnTheRoad(System.Action move)
        {
            screens.Drive();
            move();
        }

        public override void Shown()
        {
            line.text = UiText.Paused(haul.Job, services.Care.Fuel, services.Care.Condition);
            labels[Load].text = "TEST LOAD: " + spawner.Truck.LoadLabel;
            labels[Travel].text = spawner.Place < 0 ? "OFF-ROAD VALLEY" : "NEXT TEST TRACK";
            tiles[Load].interactable = tiles[Travel].interactable = haul.Job == null; // a job is driven, not skipped
        }
    }
}
