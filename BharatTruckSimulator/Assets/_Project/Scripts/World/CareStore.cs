using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Remembers the diesel and condition of each truck.</summary>
    public static class CareStore
    {
        private const string FuelKey = "care.fuel.", ConditionKey = "care.condition.";

        public static TruckCare Load(string truckId) =>
            new TruckCare { Fuel = PlayerPrefs.GetFloat(FuelKey + truckId, 100f), Condition = PlayerPrefs.GetFloat(ConditionKey + truckId, 100f) };

        public static void Forget(string truckId)
        {
            PlayerPrefs.DeleteKey(FuelKey + truckId);
            PlayerPrefs.DeleteKey(ConditionKey + truckId);
        }

        public static void Save(string truckId, TruckCare care)
        {
            PlayerPrefs.SetFloat(FuelKey + truckId, care.Fuel);
            PlayerPrefs.SetFloat(ConditionKey + truckId, care.Condition);
        }
    }
}
