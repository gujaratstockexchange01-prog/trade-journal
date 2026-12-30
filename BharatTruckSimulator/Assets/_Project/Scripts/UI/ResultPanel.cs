using BharatTruck.Core;
using BharatTruck.World;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>What a delivery earned, or why an order failed.</summary>
    public sealed class ResultPanel : ScreenPanel
    {
        [SerializeField] private HaulDirector haul;
        [SerializeField] private Text title, text;
        [SerializeField] private Image[] stars;
        [SerializeField] private Button nextButton, closeButton;

        private static readonly Color Won = new Color(1f, 0.76f, 0.2f), Missed = new Color(1f, 1f, 1f, 0.16f);

        public override GameScreen Screen => GameScreen.Result;

        public void Configure(HaulDirector director, Text heading, Text slip, Image[] three, Button next, Button close)
        {
            haul = director;
            title = heading;
            text = slip;
            stars = three;
            nextButton = next;
            closeButton = close;
        }

        private void Awake()
        {
            nextButton.onClick.AddListener(() =>
            {
                Close();
                screens.Open(GameScreen.Orders);
            });
            closeButton.onClick.AddListener(screens.Drive);
        }

        public override void Shown()
        {
            HaulJob job = haul.LastJob;
            if (job == null) return;
            bool failed = haul.LastFailure != JobFailure.None;
            title.text = failed ? "ORDER FAILED" : "DELIVERED!";
            text.text = failed ? $"{job.Order.Name}\n{HaulDirector.Reason(haul.LastFailure)}\nPENALTY {UiText.Rupees(haul.LastPenalty)}" : UiText.Slip(job, haul.Receipt, haul.News);
            for (int i = 0; i < stars.Length; i++) stars[i].color = !failed && i < haul.News.Stars ? Won : Missed;
        }
    }
}
