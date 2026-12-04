using System;

namespace Tyg
{
    // How the Alt+Tab switcher looks, read from settings.ini
    sealed class AltTabLook
    {
        public const string Cards = "cards", Icons = "icons", Grid = "grid";
        public const string Rise = "rise", Fade = "fade", Zoom = "zoom", None = "none";
        public const string Center = "center", Top = "top", Bottom = "bottom";
        public const string OnWindow = "window", OnCursor = "cursor", OnPrimary = "primary";

        public const int DefaultSize = 100, MinSize = 70, MaxSize = 140;
        public const int DefaultRadius = 22, MaxRadius = 32;
        public const int DefaultPerRow = 6, MinPerRow = 3, MaxPerRow = 10;

        public static readonly string[] Keys =
        {
            "dockbar.alttab.layout", "dockbar.alttab.size", "dockbar.alttab.radius", "dockbar.alttab.anim",
            "dockbar.alttab.pos", "dockbar.alttab.monitor", "dockbar.alttab.perrow",
        };

        public string Layout = Cards, Motion = Rise, Place = Center, Screen = OnWindow;
        public int Size = DefaultSize, Radius = DefaultRadius, PerRow = DefaultPerRow;

        public float Scale { get { return Size / 100f; } }

        public static AltTabLook From(Settings s)
        {
            var look = new AltTabLook();
            if (s == null) return look;
            look.Layout = Pick(s.Get("dockbar.alttab.layout", Cards), Cards, Icons, Grid);
            look.Motion = Pick(s.Get("dockbar.alttab.anim", Rise), Rise, Fade, Zoom, None);
            look.Place = Pick(s.Get("dockbar.alttab.pos", Center), Center, Top, Bottom);
            look.Screen = Pick(s.Get("dockbar.alttab.monitor", OnWindow), OnWindow, OnCursor, OnPrimary);
            look.Size = Clamp(s.GetInt("dockbar.alttab.size", DefaultSize), MinSize, MaxSize);
            look.Radius = Clamp(s.GetInt("dockbar.alttab.radius", DefaultRadius), 0, MaxRadius);
            look.PerRow = Clamp(s.GetInt("dockbar.alttab.perrow", DefaultPerRow), MinPerRow, MaxPerRow);
            return look;
        }

        // Up/Down in a grid: one row, wrapping inside the same column
        public static int GridStep(int count, int cols, int cur, int dir)
        {
            if (count <= 0) return -1;
            if (cols <= 1 || count <= cols)
            {
                int idx = (cur + dir) % count;
                return idx < 0 ? idx + count : idx;
            }
            int next = cur + dir * cols;
            if (next >= count) return cur % cols;
            if (next < 0)
            {
                next = (count - 1) / cols * cols + cur % cols;
                if (next >= count) next -= cols;
            }
            return next;
        }

        static string Pick(string value, params string[] allowed)
        {
            foreach (var a in allowed)
                if (string.Equals(a, (value ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) return a;
            return allowed[0];
        }

        static int Clamp(int v, int min, int max) { return Math.Max(min, Math.Min(max, v)); }
    }
}
