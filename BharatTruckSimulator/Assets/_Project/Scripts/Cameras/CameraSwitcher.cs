using UnityEngine;

namespace BharatTruck.Cameras
{
    public enum CameraMode { Chase, Cabin, Top }

    /// <summary>Drives one camera through the chase, cabin and top views.</summary>
    [RequireComponent(typeof(Camera))]
    public sealed class CameraSwitcher : MonoBehaviour
    {
        [SerializeField] private Vector3 chaseOffset = new Vector3(0f, 4.6f, -11.5f);
        [SerializeField] private Vector3 chaseLookOffset = new Vector3(0f, 2f, 2f);
        [SerializeField] private float chaseSharpness = 5f;
        [SerializeField] private float topHeight = 28f;
        [SerializeField] private float exteriorFov = 60f;
        [SerializeField] private float cabinFov = 70f;

        private Camera cam;
        private Transform target;
        private Transform cabinMount;
        private float chaseYaw, orbitYaw = 145f;

        public CameraMode Mode { get; private set; } = CameraMode.Chase;

        /// <summary>True while circling the parked truck in the garage.</summary>
        public bool IsOrbiting { get; private set; }

        private void Awake() => cam = GetComponent<Camera>();

        public void SetTarget(Transform newTarget, Transform newCabinMount)
        {
            target = newTarget;
            cabinMount = newCabinMount;
            SnapToTarget();
        }

        public void SwitchNext() => SetMode((CameraMode)(((int)Mode + 1) % 3));

        public void SetMode(CameraMode mode)
        {
            Mode = mode;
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
            cam.fieldOfView = Mode == CameraMode.Cabin ? cabinFov : exteriorFov;

            switch (Mode)
            {
                case CameraMode.Cabin when cabinMount != null:
                    transform.SetPositionAndRotation(cabinMount.position, cabinMount.rotation);
                    break;
                case CameraMode.Top:
                    transform.SetPositionAndRotation(target.position + Vector3.up * topHeight,
                        Quaternion.Euler(90f, chaseYaw, 0f));
                    break;
                default:
                    // Only yaw follows the truck, so pitch and roll on bumps do not shake the view.
                    Quaternion yaw = Quaternion.Euler(0f, chaseYaw, 0f);
                    Vector3 position = target.position + yaw * chaseOffset;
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
