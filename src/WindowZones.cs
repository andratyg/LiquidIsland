using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tyg
{
    // zones.on (off by default; Windows has Snap): drag a window while holding Shift, and
    // glass zones show on that monitor; let go over one and the window fills it
    partial class Island
    {
        internal static readonly string[] ZoneLayouts = { "halves", "thirds", "grid", "focus" };
        internal static readonly string[] ZoneLayoutNames = { "Dua bagian", "Tiga kolom", "Empat kotak", "Fokus 2/3" };
        const int ZoneGapDip = 8, ZoneFitMs = 180;

        IntPtr zoneHook;
        Native.WinEventProc zoneProc;
        readonly System.Windows.Forms.Timer zoneTimer = new System.Windows.Forms.Timer { Interval = 16 };
        readonly System.Windows.Forms.Timer zoneFitTimer = new System.Windows.Forms.Timer { Interval = 15 };
        bool zoneWired;
        IntPtr zoneWnd, zoneFitWnd;
        int zonePick = -1;
        Rectangle[] zoneRects;
        Rectangle zoneWork, zoneFitFrom, zoneFitTo;
        readonly Stopwatch zoneFitClock = new Stopwatch();
        ZoneOverlay zoneOverlay;

        [DllImport("user32.dll", EntryPoint = "GetAsyncKeyState")] static extern short ZoneKey(int vk);
        [DllImport("user32.dll", EntryPoint = "IsZoomed")] static extern bool ZoneZoomed(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint = "IsIconic")] static extern bool ZoneIconic(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint = "IsWindow")] static extern bool ZoneAlive(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern IntPtr ZoneSend(IntPtr hwnd, int msg, IntPtr w, IntPtr l, int flags, int timeout, out IntPtr result);
        [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")] static extern int ZoneDwmRect(IntPtr hwnd, int attr, out Native.RECT rect, int size);

        internal static string ZoneLayout(string v) { return Array.IndexOf(ZoneLayouts, v) >= 0 ? v : "halves"; }

        // Zones in the work area, gap px apart and from the edges; the last row and column
        // take the rounding remainder so nothing is lost
        internal static Rectangle[] ZoneRects(string layout, Rectangle work, int gap)
        {
            switch (ZoneLayout(layout))
            {
                case "thirds": return Split(work, gap, new[] { 1f / 3, 1f / 3, 1f / 3 }, 1);
                case "grid": return Split(work, gap, new[] { 0.5f, 0.5f }, 2);
                case "focus": return Split(work, gap, new[] { 2f / 3, 1f / 3 }, 1);
                default: return Split(work, gap, new[] { 0.5f, 0.5f }, 1);
            }
        }

        static Rectangle[] Split(Rectangle work, int gap, float[] cols, int rows)
        {
            int innerW = work.Width - gap * (cols.Length + 1), innerH = work.Height - gap * (rows + 1);
            var xs = new int[cols.Length + 1];
            float acc = 0;
            for (int i = 0; i < cols.Length; i++)
            {
                xs[i] = (int)Math.Round(acc * innerW);
                acc += cols[i];
            }
            xs[cols.Length] = innerW;
            var list = new Rectangle[cols.Length * rows];
            for (int r = 0; r < rows; r++)
            {
                int y0 = r * innerH / rows, y1 = (r + 1) * innerH / rows;
                for (int c = 0; c < cols.Length; c++)
                    list[r * cols.Length + c] = new Rectangle(work.Left + gap * (c + 1) + xs[c], work.Top + gap * (r + 1) + y0, xs[c + 1] - xs[c], y1 - y0);
            }
            return list;
        }

        // Zone under the pointer; in a gap, the nearest one; off the work area, none
        internal static int ZoneAt(Point c, Rectangle work, Rectangle[] zones)
        {
            if (zones == null || !work.Contains(c)) return -1;
            int best = -1;
            long bestD = long.MaxValue;
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                long dx = c.X < z.Left ? z.Left - c.X : c.X >= z.Right ? c.X - z.Right + 1 : 0;
                long dy = c.Y < z.Top ? z.Top - c.Y : c.Y >= z.Bottom ? c.Y - z.Bottom + 1 : 0;
                long d = dx * dx + dy * dy;
                if (d < bestD) { bestD = d; best = i; }
            }
            return best;
        }

        // Window rect whose visible frame fills the zone: Windows 10 and 11 windows carry an
        // invisible resize border around what is drawn
        internal static Rectangle FrameFit(Rectangle zone, Rectangle window, Rectangle frame)
        {
            if (frame.Width <= 0 || frame.Height <= 0) return zone;
            int l = frame.Left - window.Left, t = frame.Top - window.Top, r = window.Right - frame.Right, b = window.Bottom - frame.Bottom;
            return Rectangle.FromLTRB(zone.Left - l, zone.Top - t, zone.Right + r, zone.Bottom + b);
        }

        // WM_NCHITTEST on the grab point: the borders and corners mean a resize
        internal static bool ZoneResizeHit(int ht) { return ht >= 10 && ht <= 17; }

        void SyncZones()
        {
            if (!zoneWired)
            {
                zoneWired = true;
                zoneTimer.Tick += delegate { ZoneTick(); };
                zoneFitTimer.Tick += delegate { ZoneFitStep(); };
            }
            bool want = settings.GetBool("zones.on", false) && !DockWindow.Dry;
            if (want && zoneHook == IntPtr.Zero)
            {
                zoneProc = OnZoneEvent;
                zoneHook = Native.SetWinEventHook(0x0A, 0x0B, IntPtr.Zero, zoneProc, 0, 0, 0);
            }
            else if (!want && zoneHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(zoneHook);
                zoneHook = IntPtr.Zero;
                EndZones(false);
            }
        }

        internal void SetZones(bool on, string layout)
        {
            settings.Set("zones.on", on);
            settings.Set("zones.layout", ZoneLayout(layout));
            settings.Save();
            SyncZones();
        }

        // EVENT_SYSTEM_MOVESIZESTART / END
        void OnZoneEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || hwnd == IntPtr.Zero) return;
            if (evt == 0x0A) BeginZones(hwnd);
            else if (evt == 0x0B && hwnd == zoneWnd) EndZones(true);
        }

        bool ZoneCandidate(IntPtr hwnd)
        {
            uint pid;
            WindowPid(hwnd, out pid);
            if (pid == ownPid) return false;
            // Tool windows, windows that cannot be resized, maximized or minimized ones
            if ((Native.GetWindowLong(hwnd, -20) & Native.WS_EX_TOOLWINDOW) != 0) return false;
            if ((Native.GetWindowLong(hwnd, -16) & 0x40000) == 0) return false;
            if (ZoneZoomed(hwnd) || ZoneIconic(hwnd)) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return false;
            // Fullscreen: covers its whole monitor
            var mon = Screen.FromHandle(hwnd).Bounds;
            if (r.Left <= mon.Left && r.Top <= mon.Top && r.Right >= mon.Right && r.Bottom >= mon.Bottom) return false;
            // A grab on the border is a resize, not a move
            var c = Cursor.Position;
            IntPtr ht;
            if (ZoneSend(hwnd, 0x84, IntPtr.Zero, (IntPtr)((c.Y << 16) | (c.X & 0xFFFF)), 0x2, 50, out ht) != IntPtr.Zero && ZoneResizeHit(ht.ToInt32())) return false;
            return true;
        }

        void BeginZones(IntPtr hwnd)
        {
            if (!ZoneCandidate(hwnd)) return;
            zoneFitTimer.Stop();
            zoneWnd = hwnd;
            zonePick = -1;
            zoneRects = null;
            zoneTimer.Start();
        }

        bool ShiftDown { get { return (ZoneKey(0x10) & 0x8000) != 0; } }

        void ZoneTick()
        {
            if (zoneWnd == IntPtr.Zero || !ZoneAlive(zoneWnd)) { EndZones(false); return; }
            if (!ShiftDown)
            {
                zonePick = -1;
                if (zoneOverlay != null) zoneOverlay.Fade();
                return;
            }
            var c = Cursor.Position;
            var work = Screen.FromPoint(c).WorkingArea;
            if (zoneRects == null || work != zoneWork)
            {
                zoneWork = work;
                zoneRects = ZoneRects(settings.Get("zones.layout", "halves"), work, Math.Max(2, (int)Math.Round(ZoneGapDip * scale)));
                if (zoneOverlay == null || zoneOverlay.IsDisposed) zoneOverlay = new ZoneOverlay();
                zoneOverlay.Present(work, zoneRects, scale, Ink.Base.Accent);
            }
            else if (!zoneOverlay.Showing) zoneOverlay.Present(work, zoneRects, scale, Ink.Base.Accent);
            zonePick = ZoneAt(c, work, zoneRects);
            zoneOverlay.Pick(zonePick);
        }

        void EndZones(bool drop)
        {
            zoneTimer.Stop();
            var hwnd = zoneWnd;
            int pick = zonePick;
            var rects = zoneRects;
            zoneWnd = IntPtr.Zero;
            zonePick = -1;
            zoneRects = null;
            if (zoneOverlay != null && !zoneOverlay.IsDisposed) zoneOverlay.Fade();
            if (!drop || pick < 0 || rects == null || hwnd == IntPtr.Zero) return;
            var zone = rects[pick];
            // After Windows has finished its own move
            BeginInvoke(new Action(delegate { FitToZone(hwnd, zone); }));
        }

        void FitToZone(IntPtr hwnd, Rectangle zone)
        {
            if (!ZoneAlive(hwnd) || ZoneZoomed(hwnd) || ZoneIconic(hwnd)) return;
            Native.RECT w, f;
            if (!Native.GetWindowRect(hwnd, out w)) return;
            var win = Rectangle.FromLTRB(w.Left, w.Top, w.Right, w.Bottom);
            var frame = ZoneDwmRect(hwnd, 9, out f, Marshal.SizeOf(typeof(Native.RECT))) == 0 ? Rectangle.FromLTRB(f.Left, f.Top, f.Right, f.Bottom) : Rectangle.Empty;
            var to = FrameFit(zone, win, frame);
            Log.Write("zones: fit " + to);
            if (Anim.Reduced)
            {
                PlaceZoneWindow(hwnd, to);
                return;
            }
            zoneFitWnd = hwnd;
            zoneFitFrom = win;
            zoneFitTo = to;
            zoneFitClock.Restart();
            ZoneFitStep();
            zoneFitTimer.Start();
        }

        void ZoneFitStep()
        {
            float t = Math.Min(1f, (float)zoneFitClock.Elapsed.TotalMilliseconds / ZoneFitMs);
            if (zoneFitWnd == IntPtr.Zero || !ZoneAlive(zoneFitWnd)) { zoneFitTimer.Stop(); return; }
            float k = Ease.OutCubic(t);
            var a = zoneFitFrom;
            var b = zoneFitTo;
            var r = Rectangle.FromLTRB(
                (int)Math.Round(a.Left + (b.Left - a.Left) * k), (int)Math.Round(a.Top + (b.Top - a.Top) * k),
                (int)Math.Round(a.Right + (b.Right - a.Right) * k), (int)Math.Round(a.Bottom + (b.Bottom - a.Bottom) * k));
            PlaceZoneWindow(zoneFitWnd, t >= 1 ? b : r);
            if (t >= 1)
            {
                zoneFitTimer.Stop();
                zoneFitWnd = IntPtr.Zero;
            }
        }

        static void PlaceZoneWindow(IntPtr hwnd, Rectangle r)
        {
            // SWP_NOZORDER | SWP_NOACTIVATE
            Native.SetWindowPos(hwnd, IntPtr.Zero, r.X, r.Y, r.Width, r.Height, 0x0004 | 0x0010);
        }

        void StopZones()
        {
            if (zoneHook != IntPtr.Zero) Native.UnhookWinEvent(zoneHook);
            zoneHook = IntPtr.Zero;
            zoneTimer.Stop();
            zoneFitTimer.Stop();
            if (zoneOverlay != null && !zoneOverlay.IsDisposed) zoneOverlay.Dispose();
            zoneOverlay = null;
        }
    }

    // Glass zones over the work area while a window is dragged with Shift. Click-through,
    // never focused; drawn only while something changes.
    sealed class ZoneOverlay : Form
    {
        const float FadeMs = 120, PickMs = 140;
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 16 };
        readonly Stopwatch clock = new Stopwatch();
        DibCanvas surface;
        Bitmap canvas;
        Rectangle work;
        Rectangle[] zones = new Rectangle[0];
        float[] glow = new float[0], glowFrom = new float[0];
        float scale = 1, fade, fadeFrom, fadeTo;
        int pick = -1;
        Color tint;
        public bool Showing { get; private set; }

        public ZoneOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Tyg zones";
            frames.Tick += delegate { Frame(); };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST | 0x20;
                return cp;
            }
        }

        public void Present(Rectangle area, Rectangle[] rects, float dpiScale, Color accent)
        {
            work = area;
            zones = rects;
            scale = dpiScale;
            tint = accent;
            glow = new float[rects.Length];
            glowFrom = new float[rects.Length];
            pick = -1;
            if (surface == null || surface.Width != area.Width || surface.Height != area.Height)
            {
                Free();
                surface = new DibCanvas(area.Width, area.Height);
                canvas = surface.Wrap();
            }
            if (!IsHandleCreated) CreateHandle();
            Showing = true;
            Animate(1);
            Native.ShowWindow(Handle, Native.SW_SHOWNOACTIVATE);
        }

        public void Pick(int i)
        {
            if (i == pick) return;
            pick = i;
            Animate(fadeTo);
        }

        public void Fade()
        {
            if (!Showing) return;
            Showing = false;
            pick = -1;
            Animate(0);
        }

        void Animate(float to)
        {
            fadeFrom = fade;
            fadeTo = to;
            for (int i = 0; i < glow.Length; i++) glowFrom[i] = glow[i];
            clock.Restart();
            Frame();
            frames.Start();
        }

        void Frame()
        {
            if (surface == null) { frames.Stop(); return; }
            bool still = Anim.Reduced;
            float ms = (float)clock.Elapsed.TotalMilliseconds;
            float tf = still ? 1 : Math.Min(1, ms / FadeMs), tp = still ? 1 : Math.Min(1, ms / PickMs);
            fade = fadeFrom + (fadeTo - fadeFrom) * Ease.OutCubic(tf);
            for (int i = 0; i < glow.Length; i++)
            {
                float want = i == pick ? 1 : 0;
                glow[i] = glowFrom[i] + (want - glowFrom[i]) * Ease.OutCubic(tp);
            }
            Draw();
            if (tf >= 1 && tp >= 1)
            {
                frames.Stop();
                if (fadeTo == 0) Native.ShowWindow(Handle, Native.SW_HIDE);
            }
        }

        void Draw()
        {
            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                float radius = 14 * scale;
                for (int i = 0; i < zones.Length; i++)
                {
                    var z = zones[i];
                    var r = new RectangleF(z.X - work.X, z.Y - work.Y, z.Width, z.Height);
                    float k = glow[i];
                    using (var path = Round(r, radius))
                    {
                        // Frosted base, warmed by the accent under the pointer
                        using (var fill = new SolidBrush(Mix(Color.FromArgb(70, 20, 20, 24), Color.FromArgb(95, tint), k)))
                            g.FillPath(fill, path);
                        using (var edge = new Pen(Mix(Color.FromArgb(90, 255, 255, 255), Color.FromArgb(230, tint), k), (1.2f + 1.3f * k) * scale))
                            g.DrawPath(edge, path);
                    }
                }
                g.Flush(FlushIntention.Sync);
            }
            var dst = new Native.POINT(work.X, work.Y);
            var size = new Native.SIZE(work.Width, work.Height);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = (byte)Math.Max(0, Math.Min(255, (int)(255 * fade))), AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, surface.Dc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        static Color Mix(Color a, Color b, float k)
        {
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * k), (int)(a.R + (b.R - a.R) * k),
                (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
        }

        static GraphicsPath Round(RectangleF r, float radius)
        {
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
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
