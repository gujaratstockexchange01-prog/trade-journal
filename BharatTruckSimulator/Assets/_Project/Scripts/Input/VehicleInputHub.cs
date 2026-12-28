using System;
using UnityEngine;

namespace BharatTruck.Input
{
    /// <summary>Merges every input source into one steer/throttle/brake reading.</summary>
    public sealed class VehicleInputHub : MonoBehaviour
    {
        [SerializeField] private TouchSteeringWheel steeringWheel;
        [SerializeField] private TouchPedal throttlePedal;
        [SerializeField] private TouchPedal brakePedal;
        [SerializeField] private KeyboardVehicleInput keyboard;

        public float Steer { get; private set; }
        public float Throttle { get; private set; }
        public float Brake { get; private set; }

        /// <summary>Raised by the keyboard shortcuts; HUD buttons call the same handlers directly.</summary>
        public event Action DirectionTogglePressed;
        public event Action CameraSwitchPressed;
        public event Action ResetPressed;

        public void Configure(TouchSteeringWheel wheel, TouchPedal throttle, TouchPedal brake, KeyboardVehicleInput keys)
        {
            steeringWheel = wheel;
            throttlePedal = throttle;
            brakePedal = brake;
            keyboard = keys;
        }

        private void Update()
        {
            float steer = steeringWheel != null ? steeringWheel.Value : 0f;
            float throttle = throttlePedal != null ? throttlePedal.Value : 0f;
            float brake = brakePedal != null ? brakePedal.Value : 0f;

            if (keyboard != null)
            {
                keyboard.Sample(out float keySteer, out float keyThrottle, out float keyBrake);
                steer += keySteer;
                throttle = Mathf.Max(throttle, keyThrottle);
                brake = Mathf.Max(brake, keyBrake);

                if (keyboard.DirectionToggleDown) DirectionTogglePressed?.Invoke();
                if (keyboard.CameraSwitchDown) CameraSwitchPressed?.Invoke();
                if (keyboard.ResetDown) ResetPressed?.Invoke();
            }

            Steer = Mathf.Clamp(steer, -1f, 1f);
            Throttle = Mathf.Clamp01(throttle);
            Brake = Mathf.Clamp01(brake);
        }
    }
}
