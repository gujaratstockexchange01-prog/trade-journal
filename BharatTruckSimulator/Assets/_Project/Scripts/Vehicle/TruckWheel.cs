using System;
using UnityEngine;

namespace BharatTruck.Vehicle
{
    /// <summary>A physics wheel paired with its visible mesh.</summary>
    [Serializable]
    public sealed class TruckWheel
    {
        public WheelCollider collider;
        public Transform visual;
        public bool isLeft;
        public bool steers;
        public bool drives;

        public void ApplyConfig(TruckConfig config)
        {
            collider.radius = config.drivetrain.wheelRadius;
            collider.mass = config.wheelMassKg;
            collider.suspensionDistance = config.suspensionDistance;
            collider.forceAppPointDistance = 0.1f;
            collider.suspensionSpring = new JointSpring
            {
                spring = config.springRate,
                damper = config.damperRate,
                targetPosition = 0.5f
            };

            WheelFrictionCurve forward = collider.forwardFriction;
            forward.stiffness = config.forwardStiffness;
            collider.forwardFriction = forward;

            WheelFrictionCurve sideways = collider.sidewaysFriction;
            sideways.stiffness = config.sidewaysStiffness;
            collider.sidewaysFriction = sideways;
        }

        public void SyncVisual()
        {
            if (visual == null) return;
            collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
            visual.SetPositionAndRotation(position, rotation);
        }
    }
}
