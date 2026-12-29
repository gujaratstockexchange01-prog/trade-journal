using System;
using System.Collections.Generic;
using BharatTruck.Core;
using BharatTruck.Vehicle;
using UnityEngine;

namespace BharatTruck.World
{
    /// <summary>One digger in a work yard. The angles come from <see cref="DiggerArm"/>; this only moves the parts.</summary>
    public sealed class Excavator : MonoBehaviour
    {
        [Serializable]
        public sealed class Rig
        {
            public Transform top, boom, stick, bucket;
            public GameObject scoop, scoopFill, hook, pallet;
            [Tooltip("Coloured like the material: bucket fill, pallet and the heap beside the digger.")]
            public Renderer[] coloured;
            public Transform heap;
        }

        [SerializeField] private Rig rig;
        private DiggerArm arm;
        private Material own;

        public void Configure(Rig parts) => rig = parts;

        private void Awake()
        {
            Vector3 heap = rig.heap.position - transform.position;
            arm = new DiggerArm(heap.x, heap.z);
            own = new Material(rig.coloured[0].sharedMaterial);
            foreach (Renderer part in rig.coloured) part.sharedMaterial = own;
            SetMaterial(CargoKind.Sand);
        }

        private void OnDestroy() => Destroy(own);

        public void SetMaterial(CargoKind kind)
        {
            arm.Pallet = HaulYard.OnPallets(kind);
            rig.scoop.SetActive(!arm.Pallet);
            rig.hook.SetActive(arm.Pallet);
            own.color = CargoPile.ColourOf(CargoMaterial.Of(kind));
            Rest();
        }

        /// <summary>Points in the truck's bay that the bucket can reach.</summary>
        public List<Vec3> DropPoints(TruckController truck) => arm.DropPoints(truck.Spec.bay, p => FromHere(truck.PointAt(p)));

        public void Rest()
        {
            if (arm.TryRest(out ArmPose pose)) Show(pose);
        }

        /// <summary>progress: 0 to 1 through one bucket; target: rim of the body above the drop point.</summary>
        public void Work(float progress, Vector3 target)
        {
            Vec3 at = FromHere(target);
            if (arm.TryWork(progress, at.X, at.Z, at.Y, out ArmPose pose)) Show(pose);
        }

        private Vec3 FromHere(Vector3 world)
        {
            Vector3 p = world - transform.position;
            return new Vec3(p.x, p.y, p.z);
        }

        private void Show(in ArmPose pose)
        {
            rig.top.localRotation = Quaternion.Euler(0f, pose.Yaw * Mathf.Rad2Deg, 0f);
            rig.boom.localRotation = Quaternion.Euler(-pose.Boom * Mathf.Rad2Deg, 0f, 0f);
            rig.stick.localRotation = Quaternion.Euler(-pose.Stick * Mathf.Rad2Deg, 0f, 0f);
            // The bucket hangs down whatever the arm does.
            rig.bucket.localRotation = Quaternion.Euler((pose.Boom + pose.Stick + pose.Curl) * Mathf.Rad2Deg, 0f, 0f);
            rig.scoopFill.SetActive(pose.Full && !arm.Pallet);
            rig.pallet.SetActive(pose.Full && arm.Pallet);
        }
    }
}
