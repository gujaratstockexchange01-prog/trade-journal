using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The map of the open world: choose a place, then be shown the way or go there at once.</summary>
    public sealed class MapPanel : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private OpenWorld world;
        [SerializeField] private Navigator navigator;
        [SerializeField] private HaulDirector haul;
        [Tooltip("Driving controls, hidden while the map is open.")]
        [SerializeField] private GameObject drivingControls;
        [SerializeField] private MapView map;
        [SerializeField] private Text title;
        [SerializeField] private Button[] placeButtons;
        [SerializeField] private Button wayButton, goButton, closeButton;

        private WorldMap.Place[] places;
        private WorldMap.Place chosen;

        /// <summary>Places that can be chosen, in the order of the buttons.</summary>
        public static WorldMap.Place[] Listed(WorldMap world) => System.Array.FindAll(world.Places, p => !p.Quiet);

        public void Configure(PlayerSpawner playerSpawner, OpenWorld openWorld, Navigator guide, HaulDirector director, GameObject driving, MapView view, Text heading,
            Button[] list, Button way, Button go, Button close)
        {
            spawner = playerSpawner;
            world = openWorld;
            navigator = guide;
            haul = director;
            drivingControls = driving;
            map = view;
            title = heading;
            placeButtons = list;
            wayButton = way;
            goButton = go;
            closeButton = close;
        }

        private void Awake()
        {
            places = Listed(world.Map);
            for (int i = 0; i < placeButtons.Length; i++)
            {
                WorldMap.Place place = places[i];
                placeButtons[i].onClick.AddListener(() =>
                {
                    chosen = place;
                    Show();
                });
            }
            wayButton.onClick.AddListener(() =>
            {
                navigator.ShowWay(chosen);
                Close();
            });
            goButton.onClick.AddListener(() =>
            {
                Close();
                spawner.TravelTo(chosen);
            });
            closeButton.onClick.AddListener(Close);
        }

        public void Open()
        {
            chosen = null;
            gameObject.SetActive(true);
            drivingControls.SetActive(false);
            spawner.ControlsLocked = true;
            Show();
        }

        public void Close()
        {
            gameObject.SetActive(false);
            drivingControls.SetActive(true);
            spawner.ControlsLocked = false;
        }

        private void Show()
        {
            Vector3 truck = spawner.Truck.transform.position;
            bool inWorld = world.Contains(truck);
            List<Vec3> way = navigator.Way;
            Vec3? goal = navigator.Goal;
            if (chosen != null)
            {
                goal = chosen.Position;
                way = inWorld ? world.Route(truck, world.ToWorld(chosen.Position)).Trace(20f) : new List<Vec3>();
            }
            map.Show(world.Map, world.ToMap(truck), spawner.Truck.transform.eulerAngles.y, way, goal);
            title.text = chosen == null ? "CHOOSE A PLACE"
                : chosen.Name.ToUpperInvariant() + (inWorld ? "   " + RoutePlan.Metres(world.RoadDistance(truck, world.ToWorld(chosen.Position))) + " BY ROAD" : string.Empty);
            wayButton.interactable = chosen != null && inWorld;
            goButton.interactable = chosen != null && haul.Job == null; // a job is driven, not skipped
        }
    }
}
