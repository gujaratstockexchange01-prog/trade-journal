using BharatTruck.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>How to drive and how to earn.</summary>
    public sealed class HelpPanel : ScreenPanel
    {
        [SerializeField] private Button closeButton;

        public override GameScreen Screen => GameScreen.Help;

        public void Configure(Button close) => closeButton = close;

        private void Awake() => closeButton.onClick.AddListener(Close);
    }
}
