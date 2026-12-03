using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tyg
{
    // Rest in a corner for a moment, with no button held, and the corner's action runs once
    sealed class CornerDwell
    {
        public const int DwellMs = 250;
        int corner = -1, heldMs;
        bool fired;

        // One poll: the corner to run now, or -1. Leaving the corner arms it again.
        public int Step(int at, bool pressed, bool blocked, int dtMs)
        {
            if (at != corner)
            {
                corner = at;
                heldMs = 0;
                fired = false;
            }
            if (at < 0 || fired) return -1;
            // A drag into the corner, or a fullscreen app, starts the wait over
            if (pressed || blocked) { heldMs = 0; return -1; }
            heldMs += dtMs;
            if (heldMs < DwellMs) return -1;
            fired = true;
            return at;
        }
    }

    // corners.tl, .tr, .bl, .br: hot corners. The pointer is read 20 times a second, only
    // while a corner has an action; no global mouse hook.
    partial class Island
    {
        internal static readonly string[] CornerKeys = { "corners.tl", "corners.tr", "corners.bl", "corners.br" };
        internal static readonly string[] CornerActs = { "none", "desktop", "taskview", "lock", "start", "shelf", "focus", "screensaver" };
        internal static readonly string[] CornerActNames = { "Tidak ada", "Tampilkan desktop", "Task View", "Kunci layar", "Menu Start", "Buka rak", "Mulai fokus", "Screensaver" };
        const int CornerPollMs = 50;
        // Square at each corner in px at 100%: a pointer pushed into the corner stops inside it
        const int CornerZone = 3;

        readonly System.Windows.Forms.Timer cornerTimer = new System.Windows.Forms.Timer { Interval = CornerPollMs };
        readonly CornerDwell cornerDwell = new CornerDwell();
        bool cornerWired;
        Rectangle[] cornerMons;
        int cornerMonsMs;
        CornerRipple cornerRipple;

        [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] static extern IntPtr CornerDefProc(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool CornerSpi(int action, int param, out int value, int ini);

        internal static string CornerAct(string v) { return Array.IndexOf(CornerActs, v) >= 0 ? v : "none"; }

        // 0 top left, 1 top right, 2 bottom left, 3 bottom right, or -1. Only outer corners:
        // where another monitor carries on, the pointer is passing through
        internal static int CornerAt(Point c, Rectangle mon, Rectangle[] all, int size)
        {
            if (!mon.Contains(c)) return -1;
            bool left = c.X < mon.Left + size, right = c.X >= mon.Right - size;
            bool top = c.Y < mon.Top + size, bottom = c.Y >= mon.Bottom - size;
            if (!(left || right) || !(top || bottom)) return -1;
            var side = new Point(left ? mon.Left - 1 : mon.Right, c.Y);
            var edge = new Point(c.X, top ? mon.Top - 1 : mon.Bottom);
            foreach (var m in all) if (m.Contains(side) || m.Contains(edge)) return -1;
            return (top ? 0 : 2) + (left ? 0 : 1);
        }

        // Top corners give way to the top bar on its monitor (its menus and the hidden bar's
        // trigger live there) and to an island placed in the corner
        internal static bool CornerYields(int corner, Point c, Rectangle mon, Rectangle barMon, Rectangle island)
        {
            if (corner > 1) return false;
            return barMon == mon || island.Contains(c);
        }

        bool AnyCorner()
        {
            foreach (var k in CornerKeys) if (CornerAct(settings.Get(k, "none")) != "none") return true;
            return false;
        }

        void SyncCorners()
        {
            if (!cornerWired)
            {
                cornerWired = true;
                cornerTimer.Tick += delegate { CornerTick(); };
            }
            if (AnyCorner() && !DockWindow.Dry) cornerTimer.Start();
            else cornerTimer.Stop();
        }

        internal void SetCorner(string key, string act)
        {
            settings.Set(key, CornerAct(act));
            settings.Save();
            SyncCorners();
        }

        void CornerTick()
        {
            // Locked or screen off: the dwell keeps its state, so a corner that locked the
            // PC does not lock it again right after unlocking
            if (dormant) return;
            var c = Cursor.Position;
            int now = Environment.TickCount;
            if (cornerMons == null || now - cornerMonsMs > 2000)
            {
                var screens = Screen.AllScreens;
                cornerMons = new Rectangle[screens.Length];
                for (int i = 0; i < screens.Length; i++) cornerMons[i] = screens[i].Bounds;
                cornerMonsMs = now;
            }
            var mon = Rectangle.Empty;
            foreach (var m in cornerMons) if (m.Contains(c)) { mon = m; break; }
            int at = mon.IsEmpty ? -1 : CornerAt(c, mon, cornerMons, Math.Max(2, (int)Math.Round(CornerZone * scale)));
            if (at >= 0 && (CornerAct(settings.Get(CornerKeys[at], "none")) == "none"
                || CornerYields(at, c, mon, topBar != null ? topBar.Monitor : Rectangle.Empty, Bounds))) at = -1;
            int fire = cornerDwell.Step(at, Control.MouseButtons != MouseButtons.None, fullscreen, CornerPollMs);
            if (fire >= 0) RunCorner(fire, mon);
        }

        void RunCorner(int corner, Rectangle mon)
        {
            string act = CornerAct(settings.Get(CornerKeys[corner], "none"));
            Log.Write("corner: " + CornerKeys[corner] + " " + act);
            try
            {
                if (cornerRipple == null || cornerRipple.IsDisposed) cornerRipple = new CornerRipple();
                cornerRipple.Play(corner, mon, scale, Ink.Base.Accent);
                switch (act)
                {
                    case "desktop": ShellApp.Verb("ToggleDesktop"); break;
                    case "taskview": StartKey.SendWinKey(0x09); break;
                    case "lock": SessionPower.Lock(); break;
                    case "start": Taskbar.Win(0); break;
                    case "shelf":
                        SetSegment(PageShelf, 0, true);
                        Show(PageShelf);
                        break;
                    case "focus":
                        if (timerKind != TimerKind.Focus) StartFocus(25);
                        break;
                    case "screensaver": StartScreenSaver(); break;
                }
            }
            catch (Exception ex) { Log.Write("corner: " + ex.Message); }
        }

        // The Windows screensaver; with none set, the screen turns off instead
        void StartScreenSaver()
        {
            int active;
            if (CornerSpi(0x10, 0, out active, 0) && active != 0) CornerDefProc(Handle, 0x112, (IntPtr)0xF140, IntPtr.Zero);
            else CornerDefProc(Handle, 0x112, (IntPtr)0xF170, (IntPtr)2);
        }

        void StopCorners()
        {
            cornerTimer.Stop();
            if (cornerRipple != null && !cornerRipple.IsDisposed) cornerRipple.Dispose();
            cornerRipple = null;
        }
    }

    // A small glass ripple out of the corner that ran: the only sign a hidden action fired.
    // Click-through and never focused.
    sealed class CornerRipple : Form
    {
        const float Seconds = 0.45f, StillSeconds = 0.3f, SizeDip = 110;
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 16 };
        readonly Stopwatch clock = new Stopwatch();
        DibCanvas surface;
        Bitmap canvas;
        int px, corner;
        float scale = 1;
        Color tint;
        Point origin;

        public CornerRipple()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Tyg corner";
            frames.Tick += delegate { Frame(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                // WS_EX_TRANSPARENT: clicks reach whatever is under it
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | 0x20;
                return cp;
            }
        }

        public void Play(int at, Rectangle mon, float dpiScale, Color color)
        {
            corner = at;
            scale = dpiScale;
            tint = color;
            int size = (int)Math.Ceiling(SizeDip * scale);
            if (surface == null || size != px)
            {
                Free();
                px = size;
                surface = new DibCanvas(px, px);
                canvas = surface.Wrap();
            }
            origin = new Point(corner % 2 == 0 ? mon.Left : mon.Right - px, corner < 2 ? mon.Top : mon.Bottom - px);
            if (!IsHandleCreated) CreateHandle();
            clock.Restart();
            Frame();
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
            frames.Start();
        }

        void Frame()
        {
            if (surface == null) { frames.Stop(); return; }
            bool still = Anim.Reduced;
            float t = (float)clock.Elapsed.TotalSeconds / (still ? StillSeconds : Seconds);
            if (t >= 1)
            {
                frames.Stop();
                Native.ShowWindow(Handle, Native.SW_HIDE);
                return;
            }
            float fade = 1 - t;
            var c = new PointF(corner % 2 == 0 ? 0 : px, corner < 2 ? 0 : px);
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (still) Glow(g, c, px * 0.7f, (int)(90 * fade));
                else
                {
                    // Ring grows out of the corner and fades as it goes
                    float r = (12 + Ease.OutCubic(t) * (SizeDip - 16)) * scale;
                    Glow(g, c, r, (int)(70 * fade));
                    using (var pen = new Pen(Color.FromArgb((int)(200 * fade), tint), 2f * scale))
                        g.DrawEllipse(pen, c.X - r, c.Y - r, r * 2, r * 2);
                    float r2 = r - 2.5f * scale;
                    if (r2 > 1)
                        using (var pen = new Pen(Color.FromArgb((int)(110 * fade), 255, 255, 255), 1f * scale))
                            g.DrawEllipse(pen, c.X - r2, c.Y - r2, r2 * 2, r2 * 2);
                }
                g.Flush(FlushIntention.Sync);
            }
            var dst = new Native.POINT(origin.X, origin.Y);
            var size = new Native.SIZE(px, px);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, surface.Dc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        void Glow(Graphics g, PointF c, float r, int alpha)
        {
            if (alpha <= 0 || r < 1) return;
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(c.X - r, c.Y - r, r * 2, r * 2);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterPoint = c;
                    brush.CenterColor = Color.FromArgb(alpha, tint);
                    brush.SurroundColors = new[] { Color.FromArgb(0, tint) };
                    g.FillPath(brush, path);
                }
            }
        }

        void Free()
        {
            if (canvas != null) canvas.Dispose();
            if (surface != null) surface.Dispose();
            canvas = null;
            surface = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frames.Dispose();
                Free();
            }
            base.Dispose(disposing);
        }
    }
}
