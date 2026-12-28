using UnityEngine;

namespace BharatTruck.Settings
{
    public enum GraphicsTier { Low = 0, Medium = 1, High = 2 }

    /// <summary>Picks a graphics tier for the device, applies it and remembers the player's choice.</summary>
    public sealed class GraphicsQualityManager : MonoBehaviour
    {
        private const string PrefKey = "graphics.tier";

        public GraphicsTier Current { get; private set; }

        private void Awake()
        {
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            GraphicsTier detected = Detect(SystemInfo.systemMemorySize, SystemInfo.graphicsMemorySize, SystemInfo.processorCount);
            Apply((GraphicsTier)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, (int)detected), 0, 2));
        }

        public static GraphicsTier Detect(int systemMemoryMb, int graphicsMemoryMb, int cpuCores)
        {
            if (systemMemoryMb < 3500 || cpuCores < 6) return GraphicsTier.Low;
            if (systemMemoryMb < 7000 || graphicsMemoryMb < 1500) return GraphicsTier.Medium;
            return GraphicsTier.High;
        }

        public void CycleTier()
        {
            Apply((GraphicsTier)(((int)Current + 1) % 3));
            PlayerPrefs.SetInt(PrefKey, (int)Current);
            PlayerPrefs.Save();
        }

        public void Apply(GraphicsTier tier)
        {
            Current = tier;
            int index = System.Array.IndexOf(QualitySettings.names, tier.ToString());
            if (index < 0)
                Debug.LogWarning($"Quality level '{tier}' is missing. Run Bharat Truck > Set Up Project.");
            else
                QualitySettings.SetQualityLevel(index, true);
            // vSync must be off for targetFrameRate to apply.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = tier == GraphicsTier.Low ? 30 : 60;
        }
    }
}
