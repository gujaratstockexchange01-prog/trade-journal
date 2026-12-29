using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Surface lookup for one terrain tile of the off-road valley.</summary>
    public sealed class OffroadSurface : GroundSurface
    {
        [SerializeField] private OffroadArea area;

        public void Configure(OffroadArea owner) => area = owner;

        public override SurfaceType At(Vector3 worldPoint) => area.SurfaceAt(worldPoint);
    }
}
