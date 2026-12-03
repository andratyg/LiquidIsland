using System;
using System.Drawing;

namespace Tyg
{
    // accent=wallpaper, and the fade every accent change goes through
    partial class Island
    {
        public const string AccentWallpaper = "wallpaper";
        const int AccentFadeMs = 400;

        readonly System.Windows.Forms.Timer accentFade = new System.Windows.Forms.Timer { Interval = 33 };
        Color accentFrom, accentTo;
        string accentTarget;
        int accentStartMs;
        bool accentFadeWired;
        // Wallpaper, monitor and light or dark the accent was taken for
        string wallAccentKey;

        // Monochrome is the text colour
        static Color AccentShown(string hex, Color text)
        {
            if (hex == null || hex.Length != 7 || hex[0] != '#') return text;
            int v;
            if (!int.TryParse(hex.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out v)) return text;
            return Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);
        }

        // Colour at t (0..1) of the way from a to b, eased out
        static Color AccentStep(Color from, Color to, float t)
        {
            return MixRound(from, to, Ease.OutCubic(t));
        }

        // Island, Dock and Bar atas move to the new accent over 400 ms
        void FadeAccent(string hex)
        {
            if (!accentFadeWired)
            {
                accentFadeWired = true;
                accentFade.Tick += delegate { AccentFadeTick(); };
            }
            accentFrom = Ink.Base.Accent;
            accentTo = AccentShown(hex, Ink.Base.Text);
            accentTarget = hex ?? "";
            if (Anim.Reduced || accentFrom.ToArgb() == accentTo.ToArgb() || !IsHandleCreated)
            {
                accentFade.Stop();
                Ink.SetAccent(accentTarget);
                AccentRepaint(true);
                return;
            }
            accentStartMs = Environment.TickCount;
            accentFade.Start();
        }

        void AccentFadeTick()
        {
            float t = (Environment.TickCount - accentStartMs) / (float)AccentFadeMs;
            bool done = t >= 1;
            if (done)
            {
                accentFade.Stop();
                Ink.SetAccent(accentTarget);
            }
            else Ink.SetAccent(HexOf(AccentStep(accentFrom, accentTo, t)));
            AccentRepaint(done);
        }

        void AccentRepaint(bool last)
        {
            Kick();
            if (dockWin != null) dockWin.Redraw();
            RefreshTopBar();
            // Alt-Tab shows for a moment at most: only the final colour
            if (last) AltTabChanged();
        }

        // Most colourful part of this monitor's desktop picture. Wallpaper.Key is cheap
        // and cached for 3 s, so this runs every minute to follow slideshows.
        void WallAccent(bool force)
        {
            if (settings.Get("accent", "") != AccentWallpaper) { wallAccentKey = null; return; }
            var mon = monitorPx;
            if (mon.Width <= 0 || mon.Height <= 0) return;
            string key = Wallpaper.Key(mon) + "|" + Ink.Light;
            if (!force && key == wallAccentKey) return;
            wallAccentKey = key;
            string hex = "";
            try
            {
                float lo, hi;
                using (var shot = Wallpaper.Cut(mon, mon, 64, 36, out lo, out hi))
                    if (shot != null) hex = CoverAccent(shot, Ink.Base.Bg);
            }
            catch (Exception ex) { Log.Write("wallpaper accent: " + ex.Message); }
            FadeAccent(hex);
        }

        // WM_SETTINGCHANGE with SPI_SETDESKWALLPAPER
        void OnWallpaperChanged()
        {
            Wallpaper.Forget();
            WallAccent(false);
        }
    }
}
