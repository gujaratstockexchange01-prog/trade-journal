using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>The player's choices for time, weather, sound and controls, kept on the phone apart from the career.</summary>
    public static class LookSettings
    {
        /// <summary>Off, low, full.</summary>
        public static readonly float[] Volumes = { 0f, 0.45f, 1f };

        public static TimeChoice Time { get => (TimeChoice)Read("time", 4, 0); set => Write("time", (int)value); }
        public static WeatherChoice Weather { get => (WeatherChoice)Read("weather", 4, 0); set => Write("weather", (int)value); }
        public static HornKind Horn { get => (HornKind)Read("horn", 2, 0); set => Write("horn", (int)value); }
        public static int Volume { get => Read("volume", 2, 2); set => Write("volume", value); }

        /// <summary>Steering with the wheel (0) or two arrow buttons (1).</summary>
        public static int Steering { get => Read("steering", 1, 0); set => Write("steering", value); }
        /// <summary>Small, normal or large driving controls: an index into UiPlan.ButtonSizes.</summary>
        public static int ButtonSize { get => Read("buttons", UiPlan.ButtonSizes.Length - 1, 1); set => Write("buttons", value); }
        /// <summary>The camera view used last.</summary>
        public static int View { get => Read("view", 4, 0); set => Write("view", value); }

        /// <summary>The clock when the game was left.</summary>
        public static float Hour
        {
            get => Mathf.Repeat(PlayerPrefs.GetFloat("look.hour", 9f), 24f);
            set => PlayerPrefs.SetFloat("look.hour", value);
        }

        private static int Read(string key, int most, int usual) => Mathf.Clamp(PlayerPrefs.GetInt("look." + key, usual), 0, most);

        private static void Write(string key, int value)
        {
            PlayerPrefs.SetInt("look." + key, value);
            PlayerPrefs.Save();
        }
    }
}
