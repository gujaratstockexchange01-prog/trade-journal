using System;
using System.Collections.Generic;

namespace BharatTruck.Core
{
    /// <summary>One thing on a screen: its place from the top left corner of its area, and the size of its letters.</summary>
    public readonly struct UiBox
    {
        public readonly string Name;
        public readonly float Left, Top, Width, Height;
        public readonly int Font;
        /// <summary>Something the player presses.</summary>
        public readonly bool Press;

        public UiBox(string name, float left, float top, float width, float height, int font = 0, bool press = false)
        {
            Name = name; Left = left; Top = top; Width = width; Height = height; Font = font; Press = press;
        }

        public float Right => Left + Width;
        public float Bottom => Top + Height;
        public bool Overlaps(in UiBox other) => Left < other.Right - 0.5f && other.Left < Right - 0.5f && Top < other.Bottom - 0.5f && other.Top < Bottom - 0.5f;
    }

    /// <summary>
    /// Where everything stands on every screen. Kept free of Unity, so tests can check each phone size for overlaps, lost
    /// buttons and letters that are too small. One unit is a third of a dp on a 360 dp high phone.
    /// </summary>
    public static class UiPlan
    {
        /// <summary>The canvas is never smaller than this; wider or higher screens get more room.</summary>
        public const float Width = 1920f, Height = 1080f;
        /// <summary>Menus are drawn on a sheet of this size, made smaller when a notch leaves less room.</summary>
        public const float SheetWidth = 1800f, SheetHeight = 1000f;
        public const int SmallestFont = 30;
        public static readonly float[] ButtonSizes = { 0.85f, 1f, 1.15f };

        public static float SheetScale(float width, float height) => Math.Min(1f, Math.Min(width / SheetWidth, height / SheetHeight));

        /// <summary>The driving controls for an area of this size. scale: the player's button size.</summary>
        public static List<UiBox> Hud(float width, float height, float scale, bool arrows, bool manual)
        {
            const float edge = 40f, gap = 20f, corner = 25f;
            var list = new List<UiBox>();
            // Large buttons get a little smaller where they would reach the dashboard.
            const float dial = 250f, meters = 310f, cluster = dial + 10f + meters;
            float k = Math.Min(scale, (width - cluster - 2f * edge - 4f * gap) / 970f), wheel = 380f * k, floor = height - edge, small = 100f * Math.Max(1f, k);

            if (arrows)
            {
                float one = (wheel - gap) * 0.5f;
                list.Add(new UiBox("SteerLeft", edge, floor - 230f * k, one, 230f * k, 70, true));
                list.Add(new UiBox("SteerRight", edge + one + gap, floor - 230f * k, one, 230f * k, 70, true));
            }
            else list.Add(new UiBox("SteeringWheel", edge, floor - wheel, wheel, wheel, 0, true));

            float gas = width - edge - 200f * k, brake = gas - gap - 220f * k, right = brake;
            list.Add(new UiBox("Throttle", gas, floor - 320f * k, 200f * k, 320f * k, 44, true));
            list.Add(new UiBox("Brake", brake, floor - 240f * k, 220f * k, 240f * k, 44, true));
            list.Add(new UiBox("DirectionButton", brake, floor - 240f * k - 15f - small, 220f * k, small, 34, true));
            if (manual)
            {
                right = brake - gap - 170f * k;
                list.Add(new UiBox("Clutch", right, floor - 240f * k, 170f * k, 240f * k, 32, true));
                list.Add(new UiBox("ShiftDownButton", right, floor - 240f * k - 15f - small, 170f * k, small, 32, true));
                list.Add(new UiBox("ShiftUpButton", gas, floor - 320f * k - 15f - small, 200f * k, small, 32, true));
            }

            // Dial and meters in the middle of the screen, or of the room that the thumbs leave.
            float left = edge + wheel, from = left + (right - left - cluster) * 0.5f, middle = (width - cluster) * 0.5f;
            float room = Math.Max(0f, right - left - cluster - 2f * gap) * 0.5f;
            float x = MathUtil.Clamp(middle, from - room, from + room);
            list.Add(new UiBox("Dial", x, height - 20f - dial, dial, dial));
            list.Add(new UiBox("Meters", x + dial + 10f, height - 20f - dial, meters, dial));
            list.Add(new UiBox("ActionButton", x + 40f, height - 20f - dial - 130f, cluster - 80f, 115f, 38, true));

            list.Add(new UiBox("MiniMap", corner, corner, 280f, 280f, 0, true));
            float at = width - corner;
            Row(corner, ("PauseButton", 140f), ("CameraButton", 260f), ("HornButton", 170f));
            Row(corner + 115f, ("LightsButton", 220f), ("DifferentialButton", 230f), ("TransmissionButton", 180f));
            Row(corner + 230f, ("TipButton", 260f));

            float navLeft = corner + 280f + gap, navRight = width - corner - 650f - gap;
            list.Add(new UiBox("WayText", navLeft, corner, navRight - navLeft, 115f, 32));
            list.Add(new UiBox("HintText", navLeft, corner + 120f, navRight - navLeft, 45f, 32));
            list.Add(new UiBox("MessageText", navLeft, corner + 170f, navRight - navLeft, 95f, 34));
            return list;

            void Row(float top, params (string Name, float Width)[] buttons)
            {
                at = width - corner;
                foreach ((string name, float size) in buttons)
                {
                    at -= size;
                    list.Add(new UiBox(name, at, top, size, 100f, 32, true));
                    at -= 10f;
                }
            }
        }

        public static readonly UiBox[] Menu =
        {
            new UiBox("Title", 60f, 30f, 1240f, 120f, 76), new UiBox("Subtitle", 60f, 155f, 1240f, 50f, 34),
            new UiBox("Go", 60f, 250f, 640f, 140f, 48, true), new UiBox("Orders", 60f, 410f, 640f, 120f, 40, true), new UiBox("Garage", 60f, 550f, 640f, 120f, 40, true),
            new UiBox("Settings", 60f, 690f, 640f, 120f, 40, true), new UiBox("Help", 60f, 830f, 640f, 120f, 40, true),
            new UiBox("Driver", 1080f, 500f, 660f, 450f, 36)
        };

        public static readonly UiBox[] Pause = Tiles(new List<UiBox>
        {
            new UiBox("Title", 60f, 25f, 1680f, 70f, 52), new UiBox("Line", 60f, 100f, 1680f, 110f, 34), new UiBox("Go", 60f, 230f, 1680f, 140f, 48, true)
        }, 9, 3, 395f, 160f, 20f, 36);

        public static readonly UiBox[] Settings = Tiles(new List<UiBox>
        {
            new UiBox("Title", 60f, 25f, 1680f, 80f, 48), new UiBox("Close", 600f, 840f, 600f, 130f, 48, true)
        }, 8, 2, 130f, 150f, 20f, 38);

        public static readonly UiBox[] Help =
        {
            new UiBox("Title", 60f, 25f, 1680f, 80f, 48), new UiBox("LeftText", 60f, 130f, 820f, 690f, 32), new UiBox("RightText", 920f, 130f, 820f, 690f, 32),
            new UiBox("Close", 600f, 840f, 600f, 130f, 48, true)
        };

        /// <summary>Orders and places are rows in a list that scrolls.</summary>
        public const float OrderRow = 165f, PlaceRow = 105f;

        /// <summary>One button of a list, measured from the top left corner of its content.</summary>
        public static UiBox Row(UiBox[] screen, int number, int columns, float height)
        {
            UiBox list = Find(screen, "List");
            float width = (list.Width - (columns + 1) * 10f) / columns;
            return new UiBox("Row" + number, 10f + number % columns * (width + 10f), 5f + number / columns * height, width, height - 10f, list.Font, true);
        }

        public static readonly UiBox[] Orders =
        {
            new UiBox("Career", 60f, 20f, 1680f, 95f, 32), new UiBox("List", 60f, 130f, 1680f, 705f, 32),
            new UiBox("Contracts", 60f, 855f, 520f, 120f, 40, true), new UiBox("GiveUp", 610f, 855f, 580f, 120f, 40, true), new UiBox("Close", 1220f, 855f, 520f, 120f, 40, true)
        };

        public static readonly UiBox[] Order =
        {
            new UiBox("Map", 50f, 50f, 900f, 900f), new UiBox("Title", 980f, 50f, 770f, 80f, 46), new UiBox("Text", 980f, 140f, 770f, 520f, 34),
            new UiBox("Go", 980f, 680f, 770f, 140f, 48, true), new UiBox("Close", 980f, 840f, 770f, 110f, 38, true)
        };

        public static readonly UiBox[] Result =
        {
            new UiBox("Title", 60f, 25f, 1680f, 90f, 56), new UiBox("Star0", 600f, 130f, 180f, 180f), new UiBox("Star1", 810f, 130f, 180f, 180f), new UiBox("Star2", 1020f, 130f, 180f, 180f),
            new UiBox("Text", 150f, 330f, 1500f, 490f, 36), new UiBox("Next", 200f, 840f, 680f, 130f, 44, true), new UiBox("Close", 920f, 840f, 680f, 130f, 44, true)
        };

        public static readonly UiBox[] Map =
        {
            new UiBox("Map", 50f, 50f, 900f, 900f), new UiBox("Title", 980f, 45f, 770f, 100f, 36), new UiBox("List", 980f, 155f, 770f, 675f, 30),
            new UiBox("ShowWay", 980f, 850f, 245f, 110f, 34, true), new UiBox("GoThere", 1242f, 850f, 245f, 110f, 34, true), new UiBox("Close", 1505f, 850f, 245f, 110f, 34, true)
        };

        public static readonly UiBox[] Garage = MakeGarage();

        private static UiBox[] MakeGarage()
        {
            var list = new List<UiBox>
            {
                new UiBox("Close", 20f, 10f, 280f, 100f, 34, true),
                new UiBox("Name", 40f, 135f, 560f, 70f, 42), new UiBox("Detail", 40f, 205f, 560f, 150f, 30),
                new UiBox("PreviousTruck", 20f, 720f, 140f, 130f, 60, true), new UiBox("DriveButton", 180f, 720f, 280f, 130f, 36, true), new UiBox("NextTruck", 480f, 720f, 140f, 130f, 60, true),
                new UiBox("Purse", 1220f, 20f, 540f, 90f, 32)
            };
            for (int i = 0; i < 4; i++) list.Add(new UiBox("Figure" + i, 40f, 365f + i * 82f, 560f, 48f, 32));
            for (int i = 0; i < 4; i++) list.Add(new UiBox("Bar" + i, 40f, 418f + i * 82f, 560f, 10f));
            for (int i = 0; i < 8; i++) list.Add(new UiBox("Goods" + i, 1220f, 122f + i * 107f, 540f, 99f, 30, true));
            for (int i = 0; i < 8; i++) list.Add(new UiBox("Paint" + i, 665f + i % 4 * 125f, 760f + i / 4 * 120f, 110f, 105f, 0, true));
            return list.ToArray();
        }

        private static UiBox[] Tiles(List<UiBox> list, int count, int columns, float top, float height, float gap, int font)
        {
            float width = (1680f - (columns - 1) * gap) / columns;
            for (int i = 0; i < count; i++)
                list.Add(new UiBox("Tile" + i, 60f + i % columns * (width + gap), top + i / columns * (height + gap), width, height, font, true));
            return list.ToArray();
        }

        public static UiBox Find(IEnumerable<UiBox> screen, string name)
        {
            foreach (UiBox box in screen)
                if (box.Name == name) return box;
            throw new ArgumentException("No such place on the screen: " + name);
        }
    }
}
