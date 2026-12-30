using UnityEngine;
using UnityEngine.InputSystem;

namespace BharatTruck.Input
{
    /// <summary>Keyboard controls for the editor and for Android devices with a keyboard attached.</summary>
    public sealed class KeyboardVehicleInput : MonoBehaviour
    {
        public bool DirectionToggleDown => WasPressed(Key.R);
        public bool CameraSwitchDown => WasPressed(Key.C);
        public bool ResetDown => WasPressed(Key.Backspace);
        public bool TransmissionDown => WasPressed(Key.M);
        public bool ShiftUpDown => WasPressed(Key.E);
        public bool ShiftDownDown => WasPressed(Key.Q);
        public bool DifferentialDown => WasPressed(Key.F);
        public bool LoadDown => WasPressed(Key.L);
        public bool LightsDown => WasPressed(Key.N);
        public bool ActionDown => WasPressed(Key.G);
        /// <summary>Android sends its Back key as Escape.</summary>
        public bool BackDown => WasPressed(Key.Escape);
        public bool TipDown => WasPressed(Key.T);
        public float Clutch => IsHeld(Key.LeftShift, Key.RightShift) ? 1f : 0f;

        public void Sample(out float steer, out float throttle, out float brake)
        {
            steer = (IsHeld(Key.D, Key.RightArrow) ? 1f : 0f) - (IsHeld(Key.A, Key.LeftArrow) ? 1f : 0f);
            throttle = IsHeld(Key.W, Key.UpArrow) ? 1f : 0f;
            brake = IsHeld(Key.S, Key.DownArrow) || IsHeld(Key.Space, Key.Space) ? 1f : 0f;
        }

        private static bool IsHeld(Key a, Key b)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && (keyboard[a].isPressed || keyboard[b].isPressed);
        }

        private static bool WasPressed(Key key)
        {
            Keyboard keyboard = Keyboard.current;
            return keyboard != null && keyboard[key].wasPressedThisFrame;
        }
    }
}
