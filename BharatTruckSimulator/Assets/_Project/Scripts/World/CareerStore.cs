using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Holds the player's career while the game runs, and keeps it on the phone in two copies.</summary>
    public static class CareerStore
    {
        private const string Key = "career.save", CopyKey = "career.copy";
        private static Career current;

        public static Career Current => current ??= Load();

        // The editor can start play mode without reloading scripts.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => current = null;

        private static Career Load()
        {
            Career career = Career.Read(PlayerPrefs.GetString(Key, null), PlayerPrefs.GetString(CopyKey, null));
            if (career != null) return career;
            // Games from before the career kept these values one by one.
            return PlayerPrefs.HasKey("haul.trips") || GarageStore.Truck.Length > 0
                ? Career.FromEarlierStage(PlayerPrefs.GetInt("haul.money", Career.StartingMoney), PlayerPrefs.GetInt("haul.trips"), PlayerPrefs.GetFloat("haul.tonnes"), GarageStore.Truck)
                : new Career();
        }

        /// <summary>Writes the career now. withCopy: also the second copy, at moments that matter (money, orders, trucks).</summary>
        public static void Save(bool withCopy = true)
        {
            string text = Current.ToText();
            PlayerPrefs.SetString(Key, text);
            if (withCopy) PlayerPrefs.SetString(CopyKey, text);
            PlayerPrefs.Save();
        }

        /// <summary>Starts from a saved text instead of the stored one; null starts a new career. Used by the tests.</summary>
        public static void Replace(string text)
        {
            current = Career.Read(text) ?? new Career();
            Save();
        }
    }
}
