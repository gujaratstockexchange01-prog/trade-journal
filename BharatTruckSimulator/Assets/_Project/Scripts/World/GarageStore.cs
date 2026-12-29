using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Remembers the chosen truck and each truck's paint between sessions.</summary>
    public static class GarageStore
    {
        private const string TruckKey = "garage.truck", PaintKey = "garage.paint.";

        public static string Truck
        {
            get => PlayerPrefs.GetString(TruckKey, string.Empty);
            set => PlayerPrefs.SetString(TruckKey, value);
        }

        /// <returns>Index into the catalogue's paints, or -1 for the original colour.</returns>
        public static int Paint(string truckId) => PlayerPrefs.GetInt(PaintKey + truckId, -1);
        public static void SetPaint(string truckId, int paint) => PlayerPrefs.SetInt(PaintKey + truckId, paint);
        public static void Save() => PlayerPrefs.Save();

        public static void Forget(string truckId)
        {
            PlayerPrefs.DeleteKey(TruckKey);
            PlayerPrefs.DeleteKey(PaintKey + truckId);
        }
    }
}
