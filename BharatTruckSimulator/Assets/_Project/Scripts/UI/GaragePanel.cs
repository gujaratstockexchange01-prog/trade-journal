using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The garage: browse and buy trucks, compare figures, upgrade, refuel, repair, sell, repaint, look around, then drive.</summary>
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

        [SerializeField] private HaulDirector haul;
        [SerializeField] private WorldServices services;
        [SerializeField] private Text purseText;
        [Tooltip("One per upgrade, then diesel, repair and sale.")]
        [SerializeField] private Button[] goodsButtons;

        private const int Upgrades = 5, Fuel = Upgrades, Mend = Upgrades + 1, Sale = Upgrades + 2;
        public const int Goods = Upgrades + 3;
        private static readonly string[] UpgradeNames = { "ENGINE", "TYRES", "BRAKES", "SPRINGS", "TANK" };
        private static readonly string[] UpgradeEffects = { "+8% PULL", "+6% GRIP", "+12% BRAKING", "25% LESS LOSS", "+20% RANGE" };
        private Text driveLabel;
        private Text[] goodsLabels;
        private bool sure;
        private float nextShow;

        public void ConfigureShop(HaulDirector director, WorldServices roadside, Text purse, Button[] goods)
        {
            haul = director;
            services = roadside;
            purseText = purse;
            goodsButtons = goods;
        }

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
            driveButton.onClick.AddListener(BuyOrDrive);
            driveLabel = driveButton.GetComponentInChildren<Text>();
            goodsLabels = System.Array.ConvertAll(goodsButtons, b => b.GetComponentInChildren<Text>());
            for (int i = 0; i < goodsButtons.Length; i++)
            {
                int item = i;
                goodsButtons[i].onClick.AddListener(() => Take(item));
            }
            for (int i = 0; i < paintButtons.Length; i++)
            {
                int paint = i;
                paintButtons[i].onClick.AddListener(() =>
                {
                    if (CareerStore.Current.Owns(spawner.SelectedId)) spawner.Paint(paint);
                });
            }
        }

        public void Open()
        {
            gameObject.SetActive(true);
            drivingControls.SetActive(false);
            spawner.Respawn();
            spawner.ControlsLocked = true;
            sure = false;
            cameraSwitcher.SetOrbit(true);
            Show();
        }

        public void Close()
        {
            spawner.TakeOwnTruck();
            gameObject.SetActive(false);
            drivingControls.SetActive(true);
            spawner.ControlsLocked = false;
            cameraSwitcher.SetOrbit(false);
        }

        /// <summary>The next truck, also one that is not yet the player's. During a job the truck cannot be changed.</summary>
        public void Browse(int step)
        {
            if (haul.Job != null) return;
            int count = spawner.Catalogue.trucks.Length;
            spawner.SelectTruck((spawner.SelectedIndex + step + count) % count);
            sure = false;
            Show();
        }

        /// <summary>The big button: drives the player's truck, or buys the one shown.</summary>
        public void BuyOrDrive()
        {
            Career career = CareerStore.Current;
            if (career.Owns(spawner.SelectedId))
            {
                Close();
                return;
            }
            if (!career.BuyTruck(spawner.SelectedId)) return;
            Bought();
            spawner.SelectTruck(spawner.SelectedIndex); // now as the player's own
            Show();
        }

        /// <summary>An upgrade, diesel, repair or the sale, by the number of its button.</summary>
        private void Take(int item)
        {
            Career career = CareerStore.Current;
            string id = spawner.SelectedId;
            bool sell = item == Sale && sure;
            sure = item == Sale && !sure;
            if (item < Upgrades)
            {
                if (career.BuyUpgrade(id, (UpgradeKind)item))
                {
                    Bought();
                    spawner.ApplyUpgrades();
                }
            }
            else if (item == Fuel) services.Refuel();
            else if (item == Mend) services.Repair();
            else if (sell && career.Sell(id, services.Care.Condition))
            {
                services.Forget(id);
                CareerStore.Save();
                spawner.TakeOwnTruck();
            }
            Show();
        }

        private static void Bought()
        {
            CareerStore.Current.ClaimGoals();
            CareerStore.Save();
        }

        private void Update()
        {
            // Diesel and wear of a truck just chosen are known a moment later.
            if (Time.unscaledTime < nextShow) return;
            nextShow = Time.unscaledTime + 0.25f;
            ShowShop();
        }

        private void ShowShop()
        {
            Career career = CareerStore.Current;
            string id = spawner.SelectedId;
            bool own = career.Owns(id);
            purseText.text = $"MONEY {WorldServices.Rupees(career.Money)}\nLEVEL {career.Level} {career.Title}";
            string refusal = own ? null : career.TruckRefusal(id);
            driveLabel.text = own ? "DRIVE" : refusal == null || refusal == "NOT ENOUGH MONEY" ? "BUY\n" + WorldServices.Rupees(TruckDeal.Of(id).Price) : refusal;
            driveButton.interactable = refusal == null;
            previousButton.interactable = nextButton.interactable = haul.Job == null;
            foreach (Button paint in paintButtons) paint.interactable = own;
            for (int i = 0; i < Upgrades; i++)
            {
                var kind = (UpgradeKind)i;
                int have = career.Upgrade(id, kind);
                string no = career.UpgradeRefusal(id, kind);
                Offer(i, $"{UpgradeNames[i]} {have}/{Career.UpgradeSteps}   {UpgradeEffects[i]}\n"
                    + (no == null || no == "NOT ENOUGH MONEY" ? WorldServices.Rupees(career.UpgradePrice(id, kind)) : no), no == null);
            }
            int? fuel = services.FuelPrice, repair = services.RepairPrice;
            Offer(Fuel, $"DIESEL {services.Care.Fuel:0}%\n" + (fuel == 0 ? "NOTHING TO FILL" : "FILL " + WorldServices.Rupees(fuel)), own && fuel != 0);
            Offer(Mend, $"CONDITION {services.Care.Condition:0}%\n" + (repair == 0 ? "NOTHING TO REPAIR" : "REPAIR " + WorldServices.Rupees(repair)), own && repair != 0);
            bool sale = career.CanSell(id);
            Offer(Sale, sale ? (sure ? "SURE? SELL FOR " : "SELL FOR ") + WorldServices.Rupees(career.SellPrice(id, services.Care.Condition)) : "NOT FOR SALE", sale);

            void Offer(int item, string label, bool possible)
            {
                goodsLabels[item].text = label;
                goodsButtons[item].interactable = possible;
            }
        }

        public void OnDrag(PointerEventData pointer) => cameraSwitcher.Orbit(pointer.delta.x * 0.25f);

        private void Show()
        {
            TruckCatalogue.Entry truck = spawner.Catalogue.trucks[spawner.SelectedIndex];
            HeavyTruckSpec spec = spawner.Truck.Spec; // with its upgrades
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
            ShowShop();
        }

        private void Fill(int bar, float share) => bars[bar].localScale = new Vector3(Mathf.Min(1f, share), 1f, 1f);
    }
}
