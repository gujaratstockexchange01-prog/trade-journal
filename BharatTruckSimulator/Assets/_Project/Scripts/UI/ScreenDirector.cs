using BharatTruck.Cameras;
using BharatTruck.Core;
using BharatTruck.Input;
using BharatTruck.World;
using UnityEngine;

namespace BharatTruck.UI
{
    /// <summary>Shows one screen at a time, stops the game behind the menus, and answers the Back key and phone calls.</summary>
    public sealed class ScreenDirector : MonoBehaviour
    {
        [SerializeField] private PlayerSpawner spawner;
        [SerializeField] private VehicleInputHub input;
        [SerializeField] private CameraSwitcher cameras;
        [SerializeField] private GameObject drivingControls;
        [SerializeField] private ScreenPanel[] panels;
        [SerializeField] private float menuTurnPerSecond = 5f;

        private readonly ScreenFlow flow = new ScreenFlow();
        private GameScreen? shown;

        public GameScreen Now => flow.Now;

        public void Configure(PlayerSpawner player, VehicleInputHub hub, CameraSwitcher switcher, GameObject driving, ScreenPanel[] all)
        {
            spawner = player;
            input = hub;
            cameras = switcher;
            drivingControls = driving;
            panels = all;
        }

        private void OnEnable() => input.BackPressed += Back;

        private void OnDisable()
        {
            input.BackPressed -= Back;
            Time.timeScale = 1f;
        }

        private void Start() => Apply();

        private void Update()
        {
            if (flow.Now == GameScreen.Menu) cameras.Orbit(menuTurnPerSecond * Time.unscaledDeltaTime);
        }

        public void Open(GameScreen screen)
        {
            flow.Open(screen);
            Apply();
        }

        public void Drive() => Open(GameScreen.Drive);

        public void Close()
        {
            flow.Close();
            Apply();
        }

        public void Back()
        {
            if (flow.Back()) Apply();
            else LeaveGame();
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            flow.Interrupted();
            Apply();
        }

        private void Apply()
        {
            GameScreen now = flow.Now;
            if (shown == now) return;
            ScreenPanel old = Of(shown), next = Of(now);
            shown = now;
            // Only one of these is ever active, so a press cannot reach a screen below.
            if (old != null)
            {
                old.gameObject.SetActive(false);
                old.Hidden();
            }
            drivingControls.SetActive(flow.Driving);
            spawner.ControlsLocked = !flow.Driving;
            cameras.SetOrbit(now == GameScreen.Menu || now == GameScreen.Garage);
            Time.timeScale = flow.Frozen ? 0f : 1f;
            if (next == null) return;
            next.gameObject.SetActive(true);
            next.Shown();
        }

        private ScreenPanel Of(GameScreen? screen) => screen == null ? null : System.Array.Find(panels, p => p.Screen == screen);

        /// <summary>The game goes to the background, as other Android apps do, and is still there later.</summary>
        private static void LeaveGame()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            activity.Call<bool>("moveTaskToBack", true);
#endif
        }
    }
}
