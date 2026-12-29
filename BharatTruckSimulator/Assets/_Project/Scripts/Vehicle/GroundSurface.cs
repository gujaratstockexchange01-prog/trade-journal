using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>Tells tyres what a collider is made of. Colliders without one count as asphalt.</summary>
    public class GroundSurface : MonoBehaviour
    {
        [SerializeField] private SurfaceType surface = SurfaceType.Asphalt;

        public virtual SurfaceType At(Vector3 worldPoint) => surface;
    }
}
