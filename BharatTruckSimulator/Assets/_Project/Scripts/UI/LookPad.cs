using BharatTruck.Cameras;
using BharatTruck.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BharatTruck.UI
{
    /// <summary>The free part of the screen: a finger dragged over it looks around.</summary>
    public sealed class LookPad : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField] private CameraSwitcher cameras;

        private const int NoPointer = int.MinValue;
        private readonly LookAround look = new LookAround();
        private int finger = NoPointer;
        private float unitsPerPixel = 1f;

        public void Configure(CameraSwitcher switcher) => cameras = switcher;

        private void Start() => unitsPerPixel = 1f / Mathf.Max(0.01f, GetComponentInParent<CanvasScaler>().transform.localScale.x);

        public void OnPointerDown(PointerEventData pointer)
        {
            if (finger == NoPointer) finger = pointer.pointerId;
        }

        public void OnDrag(PointerEventData pointer)
        {
            if (pointer.pointerId == finger) look.Drag(pointer.delta.x * unitsPerPixel);
        }

        public void OnPointerUp(PointerEventData pointer)
        {
            if (pointer.pointerId == finger) finger = NoPointer;
        }

        private void Update()
        {
            look.Step(Time.deltaTime, finger != NoPointer);
            cameras.Look = look.Yaw;
        }

        private void OnDisable()
        {
            finger = NoPointer;
            look.Reset();
            cameras.Look = 0f;
        }

        // Android can swallow the pointer-up when a call or notification takes focus.
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) finger = NoPointer;
        }
    }
}
