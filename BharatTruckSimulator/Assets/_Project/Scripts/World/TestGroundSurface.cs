using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Surface lookup for the generated test terrain: road, sand pit, uneven track, grass.</summary>
    public sealed class TestGroundSurface : GroundSurface
    {
        public override SurfaceType At(Vector3 worldPoint) => TestGroundShape.SurfaceAt(worldPoint.x, worldPoint.z);
    }
}
