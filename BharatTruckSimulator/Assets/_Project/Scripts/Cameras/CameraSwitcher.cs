using UnityEngine;

namespace BharatTruck.Cameras
{
    public enum CameraMode { Chase, Cabin, Top, Far, Bumper }

    /// <summary>Drives one camera through the chase, cabin, top, far and bumper views, and turns it when the player looks around.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraSwitcher : MonoBehaviour
    {
        [SerializeField] private Vector3 chaseOffset = new Vector3(0f, 4.6f, -11.5f);
        [SerializeField] private Vector3 chaseLookOffset = new Vector3(0f, 2f, 2f);
        [SerializeField] private float chaseSharpness = 5f;
        [SerializeField] private float topHeight = 28f;
        [SerializeField] private float exteriorFov = 60f;
        [SerializeField] private float cabinFov = 70f;

        private const float FarTimes = 1.55f;

        private Camera cam;
        private Transform target;
        private Transform cabinMount;
        private float chaseYaw, orbitYaw = 145f;
        private Vector3 bumper;

        public CameraMode Mode { get; private set; } = CameraMode.Chase;

        /// <summary>Degrees the player looks to the right of straight ahead.</summary>
        public float Look { get; set; }

        /// <summary>True while circling the parked truck in the garage.</summary>
        public bool IsOrbiting { get; private set; }

        private void Awake() => cam = GetComponent<Camera>();

        public void SetTarget(Transform newTarget, Transform newCabinMount)
        {
            target = newTarget;
            cabinMount = newCabinMount;
            bumper = FrontOf(newTarget);
            SnapToTarget();
        }

        public void SwitchNext() => SetMode((CameraMode)(((int)Mode + 1) % 5));

        public void SetMode(CameraMode mode)
        {
            Mode = mode;
            Look = 0f;
            SnapToTarget();
        }

        public void SetOrbit(bool on)
        {
            IsOrbiting = on;
            SnapToTarget();
        }

        public void Orbit(float degrees) => orbitYaw += degrees;

        public void SnapToTarget()
        {
            if (target == null) return;
            chaseYaw = target.eulerAngles.y;
            Apply();
        }

        /// <summary>Just ahead of the truck's foremost part, 1.2 m above its origin.</summary>
        private static Vector3 FrontOf(Transform truck)
        {
            float front = 0f;
            foreach (MeshRenderer part in truck.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds box = part.localBounds;
                Matrix4x4 toTruck = truck.worldToLocalMatrix * part.transform.localToWorldMatrix;
                for (int corner = 0; corner < 8; corner++)
                {
                    var way = new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2) * 2 - 1);
                    front = Mathf.Max(front, toTruck.MultiplyPoint3x4(box.center + Vector3.Scale(box.extents, way)).z);
                }
            }
            return new Vector3(0f, 1.2f, front + 0.2f);
        }

        private void LateUpdate()
        {
            if (target == null) return;
            chaseYaw = Mathf.LerpAngle(chaseYaw, target.eulerAngles.y, 1f - Mathf.Exp(-chaseSharpness * Time.deltaTime));
            Apply();
        }

        private void Apply()
        {
            if (cam == null) cam = GetComponent<Camera>();
            if (IsOrbiting)
            {
                cam.fieldOfView = 45f;
                Quaternion around = Quaternion.Euler(9f, target.eulerAngles.y + orbitYaw, 0f);
                transform.SetPositionAndRotation(target.position + Vector3.up * 1.6f + around * new Vector3(0f, 0f, -13.5f), around);
                return;
            }
            cam.fieldOfView = Mode == CameraMode.Cabin || Mode == CameraMode.Bumper ? cabinFov : exteriorFov;

            switch (Mode)
            {
                case CameraMode.Cabin when cabinMount != null:
                    transform.SetPositionAndRotation(cabinMount.position, target.rotation * Quaternion.Euler(0f, Look, 0f) * Quaternion.Inverse(target.rotation) * cabinMount.rotation);
                    break;
                case CameraMode.Bumper:
                    transform.SetPositionAndRotation(target.TransformPoint(bumper), target.rotation * Quaternion.Euler(4f, Look, 0f));
                    break;
                case CameraMode.Top:
                    transform.SetPositionAndRotation(target.position + Vector3.up * topHeight,
                        Quaternion.Euler(90f, chaseYaw, 0f));
                    break;
                default:
                    // Only yaw follows the truck, so pitch and roll on bumps do not shake the view.
                    Quaternion yaw = Quaternion.Euler(0f, chaseYaw + Look, 0f);
                    Vector3 position = target.position + yaw * chaseOffset * (Mode == CameraMode.Far ? FarTimes : 1f);
                    Vector3 lookAt = target.position + yaw * chaseLookOffset;
                    if (Physics.Raycast(position + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 40f,
                            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        position.y = Mathf.Max(position.y, hit.point.y + 1f);
                    transform.SetPositionAndRotation(position, Quaternion.LookRotation(lookAt - position));
                    break;
            }
        }
    }
}
