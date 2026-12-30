using System.Collections.Generic;

namespace BharatTruck.Core
{
    public enum GameScreen { Menu, Drive, Pause, Orders, Order, Result, Map, Garage, Settings, Help }

    /// <summary>Which screen is open and what lies under it. The lowest one is always the main menu or the road.</summary>
    public sealed class ScreenFlow
    {
        private readonly List<GameScreen> open = new List<GameScreen> { GameScreen.Menu };

        public GameScreen Now => open[open.Count - 1];
        public bool Driving => Now == GameScreen.Drive;
        /// <summary>True when the game stands still. The main menu and the garage show a living scene.</summary>
        public bool Frozen => Now != GameScreen.Drive && Now != GameScreen.Menu && Now != GameScreen.Garage;

        /// <summary>Opens a screen above the others. One that is already open further down comes back to the top.</summary>
        public void Open(GameScreen screen)
        {
            if (screen == GameScreen.Menu || screen == GameScreen.Drive)
            {
                open.Clear();
                open.Add(screen);
                return;
            }
            int at = open.IndexOf(screen);
            if (at < 0) open.Add(screen);
            else open.RemoveRange(at + 1, open.Count - at - 1);
        }

        /// <summary>Closes the top screen. The main menu and the road stay.</summary>
        public void Close()
        {
            if (open.Count > 1) open.RemoveAt(open.Count - 1);
        }

        /// <summary>The Back key: closes a screen, or pauses the drive. False at the main menu, where the player leaves the game.</summary>
        public bool Back()
        {
            if (Now == GameScreen.Menu) return false;
            if (Driving) Open(GameScreen.Pause);
            else Close();
            return true;
        }

        /// <summary>A phone call or another app came to the front.</summary>
        public void Interrupted()
        {
            if (Driving) Open(GameScreen.Pause);
        }
    }
}
