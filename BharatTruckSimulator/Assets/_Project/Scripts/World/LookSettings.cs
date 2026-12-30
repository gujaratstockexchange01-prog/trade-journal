using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>The player's choices for time, weather and sound, kept on the phone apart from the career.</summary>
    public static class LookSettings
    {
        /// <summary>Off, low, full.</summary>
        public static readonly float[] Volumes = { 0f, 0.45f, 1f };

        public static TimeChoice Time { get => (TimeChoice)Read("time", 4, 0); set => Write("time", (int)value); }
        public static WeatherChoice Weather { get => (WeatherChoice)Read("weather", 4, 0); set => Write("weather", (int)value); }
        public static HornKind Horn { get => (HornKind)Read("horn", 2, 0); set => Write("horn", (int)value); }
        public static int Volume { get => Read("volume", 2, 2); set => Write("volume", value); }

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
