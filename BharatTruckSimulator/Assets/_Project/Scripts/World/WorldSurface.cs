using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>Surface lookup for the streamed ground and roads of the open world.</summary>
    public sealed class WorldSurface : GroundSurface
    {
        private OpenWorld world;

        public void Configure(OpenWorld owner) => world = owner;

        public override SurfaceType At(Vector3 worldPoint) => world.SurfaceAt(worldPoint);
    }
}
