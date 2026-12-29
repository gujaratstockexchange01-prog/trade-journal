using System.Globalization;
using System.Text;
using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The job board: orders to choose from and the slip of the last delivery.</summary>
    public sealed class HaulPanel : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector director;
        [Tooltip("Driving controls, hidden while the board is open.")]
        [SerializeField] private GameObject drivingControls;
        [SerializeField] private Text earningsText, slipText;
        [SerializeField] private Button[] orderButtons;
        [SerializeField] private Button cancelButton, closeButton;

        public void Configure(PlayerSpawner playerSpawner, HaulDirector haul, GameObject driving, Text earnings, Text slip,
            Button[] orders, Button cancel, Button close)
        {
            spawner = playerSpawner;
            director = haul;
            drivingControls = driving;
            earningsText = earnings;
            slipText = slip;
            orderButtons = orders;
            cancelButton = cancel;
            closeButton = close;
        }

        private void Awake()
        {
            for (int i = 0; i < orderButtons.Length; i++)
            {
                int order = i;
                orderButtons[i].onClick.AddListener(() =>
                {
                    Close();
                    director.StartJob(order);
                });
            }
            cancelButton.onClick.AddListener(() =>
            {
                director.CancelJob();
                Close();
            });
            closeButton.onClick.AddListener(Close);
        }

        public void Open()
        {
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
            float rated = spawner.Truck.Spec.ratedCargoKg;
            for (int i = 0; i < orderButtons.Length; i++)
            {
                HaulOrder order = HaulOrder.All[i];
                CargoMaterial cargo = CargoMaterial.Of(order.Kind);
                string warning = cargo.TipLoss > 0f && spawner.Visuals.CanTip ? "   SOME BREAKS WHEN TIPPED" : string.Empty;
                orderButtons[i].GetComponentInChildren<Text>().text =
                    $"{order.Name}   {Rupees(order.PayFor(rated))}\n{cargo.Name} {HaulDirector.Tonnes(order.KgFor(rated))}, {order.From.ToUpperInvariant()} TO {order.To.ToUpperInvariant()}{warning}";
            }
            cancelButton.gameObject.SetActive(director.Job != null);
            earningsText.text = $"EARNED {Rupees(HaulStore.Money)}   {HaulStore.Trips} DELIVERIES   {HaulDirector.Tonnes(HaulStore.Tonnes * 1000f)}";
            slipText.text = Slip();
        }

        private string Slip()
        {
            HaulJob job = director.LastJob;
            if (job == null) return "CHOOSE AN ORDER. THE DIGGER LOADS YOUR TRUCK; DRIVE GENTLY AND UNLOAD IN THE YELLOW ZONE.";
            HaulReceipt r = director.Receipt;
            var text = new StringBuilder($"LAST DELIVERY: {job.Order.Name}   {Rupees(r.Total)}\n");
            text.Append($"GOOD CARGO {HaulDirector.Tonnes(job.Delivered)} / {HaulDirector.Tonnes(job.Kg)}: {Rupees(r.Base)}");
            if (r.Extra > 0f) text.Append("   EXTRA + " + Rupees(r.Extra));
            if (r.Bonus > 0f) text.Append("   ON TIME + " + Rupees(r.Bonus));
            if (r.Fine > 0f) text.Append("   OVERLOAD FINE - " + Rupees(r.Fine));
            text.Append('\n');
            Line("FELL OFF", job.LostOnTheWay);
            Line("BROKEN", job.Spoilt);
            Line("OUTSIDE THE ZONE", job.Wasted);
            return text.ToString();

            void Line(string what, float kg)
            {
                if (kg > 20f) text.Append($"{what} {kg:0} KG   ");
            }
        }

        private static string Rupees(float amount) => "Rs " + amount.ToString("N0", CultureInfo.InvariantCulture);
    }
}
