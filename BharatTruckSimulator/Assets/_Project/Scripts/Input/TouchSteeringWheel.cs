using UnityEngine;
using UnityEngine.EventSystems;

namespace BharatTruck.Input
{
    /// <summary>Draggable, self-centring steering wheel. Value is -1 (left) to 1 (right).</summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class TouchSteeringWheel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        [SerializeField, Min(30f)] private float maxWheelAngle = 180f;
        [SerializeField, Min(30f)] private float returnDegreesPerSecond = 420f;

        private const int NoPointer = int.MinValue;
        private RectTransform rect;
        private int activePointer = NoPointer;
        private float wheelAngle;
        private float lastPointerAngle;

        public float Value => wheelAngle / maxWheelAngle;

        private void Awake() => rect = (RectTransform)transform;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (activePointer != NoPointer) return;
            activePointer = eventData.pointerId;
            lastPointerAngle = PointerAngle(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != activePointer) return;
            float angle = PointerAngle(eventData);
            // DeltaAngle handles the wrap at 180 degrees; clockwise drag steers right.
            wheelAngle = Mathf.Clamp(wheelAngle - Mathf.DeltaAngle(lastPointerAngle, angle), -maxWheelAngle, maxWheelAngle);
            lastPointerAngle = angle;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == activePointer) activePointer = NoPointer;
        }

        private void Update()
        {
            if (activePointer == NoPointer)
                wheelAngle = Mathf.MoveTowards(wheelAngle, 0f, returnDegreesPerSecond * Time.unscaledDeltaTime);
            rect.localEulerAngles = new Vector3(0f, 0f, -wheelAngle);
        }

        private void OnDisable()
        {
            activePointer = NoPointer;
            wheelAngle = 0f;
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) activePointer = NoPointer;
        }

        private float PointerAngle(PointerEventData eventData)
        {
            Vector2 centre = RectTransformUtility.WorldToScreenPoint(eventData.pressEventCamera, rect.position);
            Vector2 offset = eventData.position - centre;
            return Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg;
        }
    }
}
