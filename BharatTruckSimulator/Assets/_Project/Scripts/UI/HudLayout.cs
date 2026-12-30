using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;

namespace BharatTruck.UI
{
    /// <summary>Puts the driving controls where UiPlan wants them for this screen, button size, steering and gearbox.</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class HudLayout : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [Tooltip("Named as in UiPlan.")]
        [SerializeField] private RectTransform[] items;

        // The plan leaves these out when they are not in use. The others are shown and hidden by DrivingHud.
        private static readonly HashSet<string> Optional = new HashSet<string> { "SteeringWheel", "SteerLeft", "SteerRight", "Clutch", "ShiftUpButton", "ShiftDownButton" };

        private Vector2 placedFor;
        private bool placedManual;

        public void Configure(PlayerSpawner player, RectTransform[] controls)
        {
            spawner = player;
            items = controls;
        }

        // The settings may have changed while the controls were hidden.
        private void OnEnable() => placedFor = Vector2.zero;

        private void Update()
        {
            Vector2 room = ((RectTransform)transform).rect.size;
            bool manual = spawner.Truck != null && !spawner.Truck.IsAutomatic;
            if (room.x <= 0f || (room == placedFor && manual == placedManual)) return;
            placedFor = room;
            placedManual = manual;
            List<UiBox> plan = UiPlan.Hud(room.x, room.y, UiPlan.ButtonSizes[LookSettings.ButtonSize], LookSettings.Steering == 1, manual);
            foreach (RectTransform item in items)
            {
                int at = plan.FindIndex(b => b.Name == item.name);
                if (at >= 0) Place(item, plan[at]);
                if (Optional.Contains(item.name) && item.gameObject.activeSelf != at >= 0) item.gameObject.SetActive(at >= 0);
            }
        }

        public static void Place(RectTransform item, in UiBox box)
        {
            item.anchorMin = item.anchorMax = new Vector2(0f, 1f);
            item.anchoredPosition = new Vector2(box.Left + box.Width * 0.5f, -box.Top - box.Height * 0.5f);
            item.sizeDelta = new Vector2(box.Width, box.Height);
        }
    }
}
