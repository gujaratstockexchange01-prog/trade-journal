using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The job board: missions and contracts to choose from, or the order that is under way.</summary>
    public sealed class HaulPanel : ScreenPanel
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private HaulDirector director;
        [SerializeField] private OrderPanel details;
        [SerializeField] private Text careerText, runningText;
        [SerializeField] private RectTransform rows;
        [SerializeField] private GameObject list;
        [SerializeField] private Button[] orderButtons;
        [SerializeField] private Button listButton, cancelButton, closeButton;

        private HaulOrder[] shown = System.Array.Empty<HaulOrder>();
        private bool contracts, sure;

        public override GameScreen Screen => GameScreen.Orders;

        public void Configure(PlayerSpawner playerSpawner, HaulDirector haul, OrderPanel order, Text career, Text running, GameObject scroll, RectTransform content,
            Button[] orders, Button other, Button cancel, Button close)
        {
            spawner = playerSpawner;
            director = haul;
            details = order;
            careerText = career;
            runningText = running;
            list = scroll;
            rows = content;
            orderButtons = orders;
            listButton = other;
            cancelButton = cancel;
            closeButton = close;
        }

        private void Awake()
        {
            for (int i = 0; i < orderButtons.Length; i++)
            {
                int order = i;
                orderButtons[i].onClick.AddListener(() => details.Show(shown[order]));
            }
            listButton.onClick.AddListener(() =>
            {
                contracts = !contracts;
                rows.anchoredPosition = Vector2.zero;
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

        public override void Shown()
        {
            sure = false;
            Show();
        }

        private void Show()
        {
            Career career = CareerStore.Current;
            bool busy = director.Job != null;
            shown = contracts ? director.Board() : HaulOrder.All;
            for (int i = 0; i < orderButtons.Length; i++)
            {
                orderButtons[i].gameObject.SetActive(i < shown.Length);
                if (i < shown.Length)
                    orderButtons[i].GetComponentInChildren<Text>(true).text = UiText.Row(shown[i], career, spawner.Truck.Spec.ratedCargoKg, director.Refusal(shown[i]));
            }
            rows.sizeDelta = new Vector2(rows.sizeDelta.x, shown.Length * UiPlan.OrderRow);
            list.SetActive(!busy);
            listButton.gameObject.SetActive(!busy);
            listButton.GetComponentInChildren<Text>(true).text = contracts ? "MISSIONS" : "CONTRACTS";
            cancelButton.gameObject.SetActive(busy);
            if (busy) cancelButton.GetComponentInChildren<Text>(true).text = sure ? $"SURE? PAY {UiText.Rupees(career.Penalty(director.Job, JobFailure.GivenUp))}" : "GIVE UP";
            careerText.text = UiText.Standing(career);
            runningText.text = busy ? "UNDER WAY: " + UiText.Running(director.Job, director.Job.Gone(spawner.Truck.Cargo)) : string.Empty;
        }
    }
}
