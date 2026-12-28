using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>All tunable data for one truck. Add a new asset to add a new truck.</summary>
    [CreateAssetMenu(menuName = "Bharat Truck/Truck Config", fileName = "TruckConfig")]
    public sealed class TruckConfig : ScriptableObject
    {
        public string displayName = "Prototype 4x2";

        [Header("Body")]
        public float massKg = 12000f;
        public Vector3 centreOfMass = new Vector3(0f, 0.8f, 0f);
        public float dragCoefficientArea = 5.5f;

        [Header("Systems")]
        public DrivetrainSpec drivetrain = new DrivetrainSpec();
        public SteeringSpec steering = new SteeringSpec();
        [Range(0f, 1f)] public float frontBrakeShare = 0.55f;

        [Header("Wheels and suspension")]
        public float wheelMassKg = 120f;
        public float suspensionDistance = 0.3f;
        public float springRate = 380000f;
        public float damperRate = 32000f;
        public float forwardStiffness = 1.6f;
        public float sidewaysStiffness = 1.5f;
    }
}
