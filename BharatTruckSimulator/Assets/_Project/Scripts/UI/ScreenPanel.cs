using BharatTruck.Core;
using UnityEngine;

namespace BharatTruck.UI
{
    /// <summary>A screen that covers the driving controls. ScreenDirector shows and hides it.</summary>
    public abstract class ScreenPanel : MonoBehaviour
    {
        [SerializeField] protected ScreenDirector screens;

        public abstract GameScreen Screen { get; }

        public void ConfigureScreens(ScreenDirector director) => screens = director;

        public void Open() => screens.Open(Screen);
        /// <summary>Back to the screen below, or to the road.</summary>
        public void Close() => screens.Close();

        /// <summary>Called each time the screen has been opened, or has come back to the top.</summary>
        public virtual void Shown() { }
        /// <summary>Called each time the screen has gone.</summary>
        public virtual void Hidden() { }
    }
}
