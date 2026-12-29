using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>Truck selection: browse the collection, compare figures, repaint, look around, then drive.</summary>
    public sealed class GaragePanel : MonoBehaviour, IDragHandler
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private CameraSwitcher cameraSwitcher;
        [Tooltip("Driving controls, hidden while the garage is open.")]
        [SerializeField] private GameObject drivingControls;
        [SerializeField] private Text nameText, detailText, figuresText;
        [SerializeField] private RectTransform[] bars;
        [SerializeField] private Button previousButton, nextButton, driveButton;
        [SerializeField] private Button[] paintButtons;

        public void Configure(PlayerSpawner playerSpawner, CameraSwitcher switcher, GameObject driving, Text title, Text detail,
            Text figures, RectTransform[] figureBars, Button previous, Button next, Button drive, Button[] paints)
        {
            spawner = playerSpawner;
            cameraSwitcher = switcher;
            drivingControls = driving;
            nameText = title;
            detailText = detail;
            figuresText = figures;
            bars = figureBars;
            previousButton = previous;
            nextButton = next;
            driveButton = drive;
            paintButtons = paints;
        }

        private void Awake()
        {
            previousButton.onClick.AddListener(() => Browse(-1));
            nextButton.onClick.AddListener(() => Browse(1));
            driveButton.onClick.AddListener(Close);
            for (int i = 0; i < paintButtons.Length; i++)
            {
                int paint = i;
                paintButtons[i].onClick.AddListener(() => spawner.Paint(paint));
            }
        }

        public void Open()
        {
            gameObject.SetActive(true);
            drivingControls.SetActive(false);
            spawner.Respawn();
            spawner.ControlsLocked = true;
            cameraSwitcher.SetOrbit(true);
            Show();
        }

        public void Close()
        {
            gameObject.SetActive(false);
            drivingControls.SetActive(true);
            spawner.ControlsLocked = false;
            cameraSwitcher.SetOrbit(false);
        }

        public void Browse(int step)
        {
            int count = spawner.Catalogue.trucks.Length;
            spawner.SelectTruck((spawner.SelectedIndex + step + count) % count);
            Show();
        }

        public void OnDrag(PointerEventData pointer) => cameraSwitcher.Orbit(pointer.delta.x * 0.25f);

        private void Show()
        {
            TruckCatalogue.Entry truck = spawner.Catalogue.trucks[spawner.SelectedIndex];
            HeavyTruckSpec spec = truck.config.physics;
            nameText.text = truck.Name;
            detailText.text = $"{truck.type}, {truck.wheels} wheels\n{truck.note}";
            figuresText.text = $"Torque {spec.peakTorqueNm:0} Nm\nPayload {spec.ratedCargoKg / 1000f:0.0} t\n" +
                               $"Top speed {spec.maxForwardKmh:0} km/h\nEmpty weight {spec.tareKg / 1000f:0.0} t";
            float torque = 0f, payload = 0f, speed = 0f, weight = 0f;
            foreach (TruckCatalogue.Entry other in spawner.Catalogue.trucks)
            {
                HeavyTruckSpec s = other.config.physics;
                torque = Mathf.Max(torque, s.peakTorqueNm);
                payload = Mathf.Max(payload, s.ratedCargoKg);
                speed = Mathf.Max(speed, s.maxForwardKmh);
                weight = Mathf.Max(weight, s.tareKg);
            }
            Fill(0, spec.peakTorqueNm / torque);
            Fill(1, spec.ratedCargoKg / payload);
            Fill(2, spec.maxForwardKmh / speed);
            Fill(3, spec.tareKg / weight);
        }

        private void Fill(int bar, float share) => bars[bar].localScale = new Vector3(share, 1f, 1f);
    }
}
