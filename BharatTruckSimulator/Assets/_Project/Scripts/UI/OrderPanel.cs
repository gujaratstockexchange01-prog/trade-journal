using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>One order with its route on the map, before the player takes it.</summary>
    public sealed class OrderPanel : ScreenPanel
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector haul;
        [SerializeField] private OpenWorld world;
        [SerializeField] private MapView map;
        [SerializeField] private Text title, text;
        [SerializeField] private Button goButton, closeButton;

        private HaulOrder order;

        public override GameScreen Screen => GameScreen.Order;

        public void Configure(PlayerSpawner player, HaulDirector director, OpenWorld openWorld, MapView view, Text heading, Text terms, Button go, Button close)
        {
            spawner = player;
            haul = director;
            world = openWorld;
            map = view;
            title = heading;
            text = terms;
            goButton = go;
            closeButton = close;
        }

        private void Awake()
        {
            goButton.onClick.AddListener(() =>
            {
                if (haul.Job != null || haul.Refusal(order) != null) return;
                screens.Drive(); // first: the truck is moved to the yard with the game running
                haul.StartJob(order);
            });
            closeButton.onClick.AddListener(Close);
        }

        public void Show(HaulOrder chosen)
        {
            order = chosen;
            Open();
        }

        public override void Shown()
        {
            if (order == null) return;
            string refusal = haul.Refusal(order);
            title.text = order.Name;
            text.text = UiText.Brief(order, CareerStore.Current, spawner.Truck.Spec.ratedCargoKg, haul.Metres(order.From, order.To), spawner.Visuals.CanTip, refusal);
            goButton.interactable = refusal == null && haul.Job == null;
            Vec3 from = world.Map.Valley.YardOf(order.From).Centre, to = world.Map.Valley.YardOf(order.To).Centre;
            map.Show(world.Map, from, 0f, world.Route(world.ToWorld(from), world.ToWorld(to)).Trace(20f), to);
        }
    }
}
