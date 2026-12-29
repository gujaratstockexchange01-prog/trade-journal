using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>All tunable data for one truck. The generated configs start from the model files and keep later edits.</summary>
    [CreateAssetMenu(menuName = "Bharat Truck/Truck Config", fileName = "TruckConfig")]
    public sealed class TruckConfig : ScriptableObject
    {
        public string displayName = "Prototype 4x2";
        public HeavyTruckSpec physics = new HeavyTruckSpec();
        [Tooltip("Index into the load presets when the truck spawns.")]
        public int startLoad = 1;
    }
}
