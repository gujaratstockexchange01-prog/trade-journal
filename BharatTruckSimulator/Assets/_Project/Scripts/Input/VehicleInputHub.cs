using System;
using UnityEngine;

namespace BharatTruck.Input
{
    /// <summary>Merges every input source into one steer/throttle/brake/clutch reading.</summary>
    public sealed class VehicleInputHub : MonoBehaviour
    {
        [SerializeField] private TouchSteeringWheel steeringWheel;
        [SerializeField] private TouchPedal throttlePedal;
        [SerializeField] private TouchPedal brakePedal;
        [SerializeField] private TouchPedal clutchPedal;
        [SerializeField] private TouchPedal steerLeft, steerRight;
        [SerializeField] private KeyboardVehicleInput keyboard;
        [Tooltip("How fast the clutch comes up after release, so a truck can pull away smoothly.")]
        [SerializeField, Min(0.1f)] private float clutchReleasePerSecond = 1f;

        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }
        /// <summary>1 = clutch pedal fully pressed.</summary>
        public float Clutch { get; private set; }

        /// <summary>Raised by the keyboard shortcuts; HUD buttons call the same handlers directly.</summary>
        public event Action DirectionTogglePressed;
        public event Action CameraSwitchPressed;
        public event Action ResetPressed;
        public event Action TransmissionPressed;
        public event Action<int> ShiftPressed;
        public event Action DifferentialPressed;
        public event Action LoadPressed;
        public event Action LightsPressed;
        public event Action TipPressed;
        public event Action ActionPressed;
        /// <summary>The Back key of the phone, or Escape.</summary>
        public event Action BackPressed;

        public void Configure(TouchSteeringWheel wheel, TouchPedal throttle, TouchPedal brake, TouchPedal clutch, KeyboardVehicleInput keys)
        {
            steeringWheel = wheel;
            throttlePedal = throttle;
            brakePedal = brake;
            clutchPedal = clutch;
            keyboard = keys;
        }

        public void ConfigureArrows(TouchPedal left, TouchPedal right)
        {
            steerLeft = left;
            steerRight = right;
        }

        private void Update()
        {
            float steer = steeringWheel != null ? steeringWheel.Value : 0f;
            if (steerRight != null) steer += steerRight.Value;
            if (steerLeft != null) steer -= steerLeft.Value;
            float throttle = throttlePedal != null ? throttlePedal.Value : 0f;
            float brake = brakePedal != null ? brakePedal.Value : 0f;
            float clutch = clutchPedal != null && clutchPedal.IsPressed ? 1f : 0f;

            if (keyboard != null)
            {
                keyboard.Sample(out float keySteer, out float keyThrottle, out float keyBrake);
                steer += keySteer;
                throttle = Mathf.Max(throttle, keyThrottle);
                brake = Mathf.Max(brake, keyBrake);
                clutch = Mathf.Max(clutch, keyboard.Clutch);

                if (keyboard.DirectionToggleDown) DirectionTogglePressed?.Invoke();
                if (keyboard.CameraSwitchDown) CameraSwitchPressed?.Invoke();
                if (keyboard.ResetDown) ResetPressed?.Invoke();
                if (keyboard.TransmissionDown) TransmissionPressed?.Invoke();
                if (keyboard.ShiftUpDown) ShiftPressed?.Invoke(1);
                if (keyboard.ShiftDownDown) ShiftPressed?.Invoke(-1);
                if (keyboard.DifferentialDown) DifferentialPressed?.Invoke();
                if (keyboard.LoadDown) LoadPressed?.Invoke();
                if (keyboard.LightsDown) LightsPressed?.Invoke();
                if (keyboard.TipDown) TipPressed?.Invoke();
                if (keyboard.ActionDown) ActionPressed?.Invoke();
                if (keyboard.BackDown) BackPressed?.Invoke();
            }

            Steer = Mathf.Clamp(steer, -1f, 1f);
            Throttle = Mathf.Clamp01(throttle);
            Brake = Mathf.Clamp01(brake);
            Clutch = clutch > 0f ? 1f : Mathf.MoveTowards(Clutch, 0f, clutchReleasePerSecond * Time.deltaTime);
        }
    }
}
