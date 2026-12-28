using UnityEngine;
using UnityEngine.EventSystems;

namespace BharatTruck.Input
{
    /// <summary>On-screen pedal that ramps up while held and releases quickly.</summary>
    public sealed class TouchPedal : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        [SerializeField, Min(0.1f)] private float pressPerSecond = 3f;
        [SerializeField, Min(0.1f)] private float releasePerSecond = 6f;

        private int activePointer = NoPointer;
        private const int NoPointer = int.MinValue;

        public float Value { get; private set; }
        public bool IsPressed => activePointer != NoPointer;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsPressed) activePointer = eventData.pointerId;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId == activePointer) activePointer = NoPointer;
        }

        private void Update()
        {
            float target = IsPressed ? 1f : 0f;
            float rate = IsPressed ? pressPerSecond : releasePerSecond;
            Value = Mathf.MoveTowards(Value, target, rate * Time.unscaledDeltaTime);
            transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.92f, Value);
        }

        private void OnDisable() => Release();

        // Android can swallow the pointer-up when a call or notification takes focus.
        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) Release();
        }

        private void Release()
        {
            activePointer = NoPointer;
            Value = 0f;
        }
    }
}
