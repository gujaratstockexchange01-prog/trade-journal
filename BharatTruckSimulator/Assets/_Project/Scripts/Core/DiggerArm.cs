using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    /// <summary>Angles of an excavator in radians: slew, boom and stick up from level, bucket curl from hanging.</summary>
    public struct ArmPose { public float Yaw, Boom, Stick, Curl; public bool Full; }

    /// <summary>Moves an excavator between its heap and a truck. All positions are relative to the ground between its tracks.</summary>
    public sealed class DiggerArm
    {
        public const float Boom = 4.7f, Stick = 3.2f, ShoulderY = 1.9f, ShoulderZ = 1.05f;
        /// <summary>Closest distance from the slew axis at which it can drop into a truck.</summary>
        public const float NearReach = 3.2f;

        private readonly float homeYaw, homeReach;
        /// <summary>Lifts bricks and bags on a pallet instead of digging.</summary>
        public bool Pallet;

        public DiggerArm(float heapX, float heapZ)
        {
            homeYaw = (float)Math.Atan2(heapX, heapZ);
            homeReach = (float)Math.Sqrt(heapX * heapX + heapZ * heapZ) - 1.2f;
        }

        private float Clearance => Pallet ? 2.1f : 1.5f;

        /// <summary>Furthest distance at which it can still hold the bucket clear of this height.</summary>
        public float FarReach(float top)
        {
            float up = top + Clearance - ShoulderY, arm = Boom + Stick - 0.05f;
            return ShoulderZ + (float)Math.Sqrt(Math.Max(0f, arm * arm - up * up));
        }

        public bool TryRest(out ArmPose pose) => TryPose(homeYaw, homeReach, 2.6f, 0.3f, out pose);

        /// <summary>k: 0 to 1 through one bucket. x, z: where to drop; top: height the bucket must clear.</summary>
        public bool TryWork(float k, float x, float z, float top, out ArmPose pose)
        {
            float yaw = (float)Math.Atan2(x, z) - homeYaw, reach = (float)Math.Sqrt(x * x + z * z);
            float turn = (float)Math.Atan2(Math.Sin(yaw), Math.Cos(yaw));
            float swing = MathUtil.SmoothStep(0.2f, 0.52f, k) * (1f - MathUtil.SmoothStep(0.7f, 1f, k));
            float lift = MathUtil.SmoothStep(0.12f, 0.4f, k) * (1f - MathUtil.SmoothStep(0.78f, 1f, k));
            float low = 1.75f - 0.5f * (float)Math.Sin(MathUtil.Clamp01(k / 0.2f) * Math.PI);
            float curl = k < 0.5f ? MathUtil.Lerp(-0.35f, 0.15f, MathUtil.SmoothStep(0.03f, 0.15f, k))
                : MathUtil.Lerp(0.15f, 1.5f, MathUtil.SmoothStep(0.52f, 0.62f, k)) * (1f - MathUtil.SmoothStep(0.75f, 0.95f, k));
            bool reached = TryPose(homeYaw + turn * swing, MathUtil.Lerp(homeReach, reach, swing),
                MathUtil.Lerp(low, top + Clearance, lift), Pallet ? 0f : curl, out pose);
            pose.Full = k > 0.13f && k < 0.61f;
            return reached;
        }

        /// <summary>Bucket pin this far from the slew axis and this high above the ground.</summary>
        private static bool TryPose(float yaw, float reach, float height, float curl, out ArmPose pose)
        {
            pose = new ArmPose { Yaw = yaw, Curl = curl };
            return TryReach(reach - ShoulderZ, height - ShoulderY, out pose.Boom, out pose.Stick);
        }

        /// <summary>Two-link arm: boom angle from level and stick angle from the boom that put the wrist forward, up from the shoulder.</summary>
        public static bool TryReach(float forward, float up, out float boom, out float stick)
        {
            float d2 = forward * forward + up * up, d = (float)Math.Sqrt(d2);
            boom = stick = 0f;
            if (d > Boom + Stick - 0.02f || d < Boom - Stick + 0.02f) return false;
            boom = (float)(Math.Atan2(up, forward) + Math.Acos((Boom * Boom + d2 - Stick * Stick) / (2f * Boom * d)));
            stick = (float)(Math.Acos((Boom * Boom + Stick * Stick - d2) / (2f * Boom * Stick)) - Math.PI);
            return true;
        }

        /// <summary>
        /// Points in the bay (metres right and forward of its middle) this digger can reach, spread along the bed.
        /// toDigger turns a point in truck space into metres from the slew axis.
        /// </summary>
        public List<Vec3> DropPoints(CargoBay bay, Func<Vec3, Vec3> toDigger)
        {
            var points = new List<Vec3>();
            foreach (float along in new[] { 0f, 0.42f, -0.42f })
            foreach (float across in new[] { 0f, 0.4f, -0.4f })
            {
                var point = new Vec3(across * bay.halfWidth, 0f, along * bay.halfLength);
                Vec3 at = toDigger(new Vec3(point.X, bay.floorY + bay.wallHeight, bay.centreZ + point.Z));
                float distance = (float)Math.Sqrt(at.X * at.X + at.Z * at.Z);
                if (distance > FarReach(at.Y) || distance < NearReach) continue;
                points.Add(point);
                break;
            }
            return points;
        }
    }
}
