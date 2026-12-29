using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Remembers what the player has earned and carried.</summary>
    public static class HaulStore
    {
        private const string MoneyKey = "haul.money", TripsKey = "haul.trips", TonnesKey = "haul.tonnes";

        public static int Money => PlayerPrefs.GetInt(MoneyKey, 0);
        public static int Trips => PlayerPrefs.GetInt(TripsKey, 0);
        public static float Tonnes => PlayerPrefs.GetFloat(TonnesKey, 0f);

        public static void Add(float rupees, float kg)
        {
            PlayerPrefs.SetInt(MoneyKey, Money + Mathf.RoundToInt(rupees));
            PlayerPrefs.SetInt(TripsKey, Trips + 1);
            PlayerPrefs.SetFloat(TonnesKey, Tonnes + kg / 1000f);
            PlayerPrefs.Save();
        }
    }
}
