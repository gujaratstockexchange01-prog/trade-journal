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
        [SerializeField] private Button listButton, cancelButton, closeButton;

        private HaulOrder[] shown = System.Array.Empty<HaulOrder>();
        private bool contracts, sure;

        public void Configure(PlayerSpawner playerSpawner, HaulDirector haul, GameObject driving, Text earnings, Text slip,
            Button[] orders, Button list, Button cancel, Button close)
        {
            spawner = playerSpawner;
            director = haul;
            drivingControls = driving;
            earningsText = earnings;
            slipText = slip;
            orderButtons = orders;
            listButton = list;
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
                    // The board must be closed first: travelling needs the driving controls.
                    HaulOrder chosen = shown[order];
                    if (director.Job != null || director.Refusal(chosen) != null) return;
                    Close();
                    director.StartJob(chosen);
                });
            }
            listButton.onClick.AddListener(() =>
            {
                contracts = !contracts;
                Show();
            });
            cancelButton.onClick.AddListener(() =>
            {
                // It costs money, so it takes two presses.
                if (sure) director.FailJob(JobFailure.GivenUp);
                sure = !sure && director.Job != null;
                Show();
            });
            closeButton.onClick.AddListener(Close);
        }

        public void Open()
        {
            gameObject.SetActive(true);
            drivingControls.SetActive(false);
            spawner.ControlsLocked = true;
            sure = false;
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
            Career career = CareerStore.Current;
            float rated = spawner.Truck.Spec.ratedCargoKg;
            shown = contracts ? director.Board() : HaulOrder.All;
            for (int i = 0; i < orderButtons.Length; i++)
            {
                orderButtons[i].gameObject.SetActive(i < shown.Length);
                if (i >= shown.Length) continue;
                HaulOrder order = shown[i];
                CargoMaterial cargo = CargoMaterial.Of(order.Kind);
                bool done = career.Finished(order);
                string stars = done ? "   " + career.Stars[order.Id] + "/3 STARS" : string.Empty;
                string refusal = director.Refusal(order);
                string terms = refusal ?? $"{order.Terms.Name}: MAX LOSS {order.Terms.Loss * 100f:0}%"
                    + (order.Work == OrderKind.Fast ? ", ON TIME OR NOTHING" : string.Empty)
                    + (cargo.TipLoss > 0f && spawner.Visuals.CanTip ? ", SOME BREAKS WHEN TIPPED" : string.Empty);
                orderButtons[i].interactable = refusal == null && director.Job == null;
                orderButtons[i].GetComponentInChildren<Text>().text =
                    $"{order.Name}   {Rupees(order.PayFor(rated, done))}{stars}\n{cargo.Name} {HaulDirector.Tonnes(order.KgFor(rated))}, {order.From.ToUpperInvariant()} TO {order.To.ToUpperInvariant()}\n{terms}";
            }
            listButton.GetComponentInChildren<Text>().text = contracts ? "MISSIONS" : "CONTRACTS";
            cancelButton.gameObject.SetActive(director.Job != null);
            if (director.Job != null)
                cancelButton.GetComponentInChildren<Text>().text = sure ? $"SURE? PAY {Rupees(career.Penalty(director.Job, JobFailure.GivenUp))}" : "GIVE UP";
            string xp = career.NextLevelXp > 0 ? $"XP {career.Xp} / {career.NextLevelXp}" : $"XP {career.Xp}";
            CareerGoal goal = career.NextGoal;
            earningsText.text = $"LEVEL {career.Level} {career.Title}   {xp}   MONEY {Rupees(career.Money)}   {career.Trips} DELIVERIES\n"
                + (goal == null ? "ALL GOALS REACHED" : $"GOAL: {goal.Name} {Mathf.Min(goal.Reached(career), goal.Needed)}/{goal.Needed}, PRIZE {Rupees(goal.Prize)}");
            slipText.text = director.Job != null ? Running(director.Job) : Slip();
        }

        private string Running(HaulJob job)
        {
            float gone = job.Gone(spawner.Truck.Cargo);
            return $"UNDER WAY: {job.Order.Name}   {Rupees(job.Pay)}\n{HaulDirector.Tonnes(job.Kg)} {CargoMaterial.Of(job.Order.Kind).Name}, {job.Order.From.ToUpperInvariant()} TO {job.Order.To.ToUpperInvariant()}, "
                + $"DELIVERED {HaulDirector.Tonnes(job.Delivered)}\nTIME {Clock(job.Time)} OF {Clock(job.LimitSeconds)}   LOST {HaulDirector.Tonnes(gone)} OF {HaulDirector.Tonnes(job.LossLimit)} ALLOWED";
        }

        private static string Clock(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";

        private string Slip()
        {
            HaulJob job = director.LastJob;
            if (job == null) return "CHOOSE AN ORDER. THE DIGGER LOADS YOUR TRUCK; DRIVE GENTLY AND UNLOAD IN THE YELLOW ZONE.";
            if (director.LastFailure != JobFailure.None)
                return $"JOB FAILED: {job.Order.Name}\n{HaulDirector.Reason(director.LastFailure)}\nPENALTY {Rupees(director.LastPenalty)}";
            CareerNews news = director.News;
            HaulReceipt r = director.Receipt;
            var text = new StringBuilder($"LAST DELIVERY: {job.Order.Name}   {Rupees(r.Total)}\n");
            text.Append($"GOOD CARGO {HaulDirector.Tonnes(job.Delivered)} / {HaulDirector.Tonnes(job.Kg)}: {Rupees(r.Base)}");
            if (r.Extra > 0f) text.Append("   EXTRA + " + Rupees(r.Extra));
            if (r.Bonus > 0f) text.Append("   ON TIME + " + Rupees(r.Bonus));
            if (r.Fine > 0f) text.Append("   OVERLOAD FINE - " + Rupees(r.Fine));
            text.Append($"\n{news.Stars}/3 STARS   + {news.Xp} XP");
            if (news.Level > 0) text.Append($"   LEVEL {news.Level}! + {Rupees(news.LevelPrize)}");
            foreach (CareerGoal goal in news.Goals) text.Append($"   {goal.Name} + {Rupees(goal.Prize)}");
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
