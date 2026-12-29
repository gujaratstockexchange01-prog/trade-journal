using System;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>The trucks and paint colours offered in the garage.</summary>
    public sealed class TruckCatalogue : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id, type, note;
            public int wheels;
            public TruckConfig config;
            public TruckController prefab;
            public string Name => config.displayName;
        }

        public Entry[] trucks = Array.Empty<Entry>();
        public Color[] paints = Array.Empty<Color>();
    }
}
