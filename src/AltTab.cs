using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Tyg
{
    enum AltTabCmd
    {
        None,
        OpenNext,
        OpenPrev,
        Next,
        Prev,
        First,
        Last,
        // A row up or down in the grid
        Up,
        Down,
        Commit,
        Cancel
    }

    struct AltTabDecision
    {
        public bool Swallow;
        public AltTabCmd Cmd;
    }

    // Dedicated LL keyboard hook for macOS-style Alt+Tab switching
    sealed class AltTabKey
    {
        const int WH_KEYBOARD_LL = 13;
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104, WM_SYSKEYUP = 0x105;
        const int WM_QUIT = 0x0012;
        const int VkTab = 0x09, VkReturn = 0x0D, VkShift = 0x10, VkCtrl = 0x11, VkEscape = 0x1B, VkSpace = 0x20;
        const int VkEnd = 0x23, VkHome = 0x24, VkLeft = 0x25, VkUp = 0x26, VkRight = 0x27, VkDown = 0x28;
        const int VkLWin = 0x5B, VkRWin = 0x5C, VkLAlt = 0xA4, VkRAlt = 0xA5;
        const int LlkhfAltDown = 0x20;

        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        struct HookKey
        {
            public int Vk, Scan, Flags, Time;
            public IntPtr Extra;
        }

        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern int GetMessage(out Native.MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint id, int msg, IntPtr w, IntPtr l);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);

        public event Action<AltTabCmd> Triggered;

        Thread thread;
        uint threadId;
        IntPtr hook;
        HookProc keep;
        readonly ManualResetEvent ready = new ManualResetEvent(false);

        bool altDown;
        DateTime altDownUtc = DateTime.MinValue;
        bool swallowNextTabUp;

        public bool MenuOpen { get; private set; }

        public void Start()
        {
            if (thread != null) return;
            ready.Reset();
            thread = new Thread(Loop) { IsBackground = true, Name = "TygAltTabKey" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            ready.WaitOne(2000);
        }

        public void Stop()
        {
            if (thread == null) return;
            if (threadId != 0) PostThreadMessage(threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
            thread.Join(500);
            thread = null;
            threadId = 0;
            ResetState();
        }

        public void ResetState()
        {
            altDown = false;
            MenuOpen = false;
            swallowNextTabUp = false;
        }

        public void CloseMenuState()
        {
            MenuOpen = false;
            altDown = Held(VkLAlt) || Held(VkRAlt);
        }

        void Loop()
        {
            threadId = GetCurrentThreadId();
            keep = RawHook;
            hook = SetWindowsHookEx(WH_KEYBOARD_LL, keep, GetModuleHandle(null), 0);
            if (hook == IntPtr.Zero) Log.Write("alttab key hook: " + Marshal.GetLastWin32Error());
            ready.Set();
            Native.MSG m;
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) { }
            if (hook != IntPtr.Zero) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }

        IntPtr RawHook(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                var k = (HookKey)Marshal.PtrToStructure(l, typeof(HookKey));
                bool otherAlt = k.Vk == VkLAlt ? Held(VkRAlt) : k.Vk == VkRAlt ? Held(VkLAlt) : (Held(VkLAlt) || Held(VkRAlt));
                var d = OnKey(w.ToInt32(), k.Vk, k.Flags, Held(VkCtrl), Held(VkShift), Held(VkLWin) || Held(VkRWin), otherAlt, DateTime.UtcNow);
                if (d.Cmd != AltTabCmd.None)
                {
                    var h = Triggered;
                    if (h != null) h(d.Cmd);
                }
                if (d.Swallow) return (IntPtr)1;
            }
            return CallNextHookEx(hook, code, w, l);
        }

        public AltTabDecision OnKey(int msg, int vk, int flags, bool ctrlHeld, bool shiftHeld, bool winHeld, bool altPhysHeld, DateTime nowUtc)
        {
            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            bool up = msg == WM_KEYUP || msg == WM_SYSKEYUP;
            bool sysAltFlag = (flags & LlkhfAltDown) != 0;

            if (vk == VkLAlt || vk == VkRAlt)
            {
                if (down)
                {
                    altDown = true;
                    altDownUtc = nowUtc;
                    return new AltTabDecision();
                }
                if (up)
                {
                    altDown = altPhysHeld;
                    if (MenuOpen && !altPhysHeld)
                    {
                        MenuOpen = false;
                        return new AltTabDecision { Swallow = false, Cmd = AltTabCmd.Commit };
                    }
                }
                return new AltTabDecision();
            }

            if (vk == VkTab && up && swallowNextTabUp)
            {
                swallowNextTabUp = false;
                return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.None };
            }

            if (!down) return new AltTabDecision();

            // Clear stale Alt flag if a previous key-up happened behind UAC/lock
            if (!MenuOpen && altDown && !altPhysHeld && !sysAltFlag && (nowUtc - altDownUtc).TotalSeconds > 0.04)
                altDown = false;

            if (!MenuOpen)
            {
                bool hasAlt = altDown || altPhysHeld || sysAltFlag;
                if (vk == VkTab && hasAlt && !ctrlHeld && !winHeld)
                {
                    MenuOpen = true;
                    swallowNextTabUp = true;
                    return new AltTabDecision { Swallow = true, Cmd = shiftHeld ? AltTabCmd.OpenPrev : AltTabCmd.OpenNext };
                }
                return new AltTabDecision();
            }

            switch (vk)
            {
                case VkTab:
                    swallowNextTabUp = true;
                    return new AltTabDecision { Swallow = true, Cmd = shiftHeld ? AltTabCmd.Prev : AltTabCmd.Next };
                case VkLeft:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Prev };
                case VkRight:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Next };
                case VkUp:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Up };
                case VkDown:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Down };
                case VkHome:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.First };
                case VkEnd:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Last };
                case VkReturn:
                case VkSpace:
                    MenuOpen = false;
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Commit };
                case VkEscape:
                    MenuOpen = false;
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Cancel };
                default:
                    return new AltTabDecision();
            }
        }

        static bool Held(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
    }

    partial class Island
    {
        AltTabHost altTab;

        internal AppWatch DockWatch { get { return dockWin != null ? dockWin.Watch : null; } }
        internal Bitmap DockIconOfKey(string key) { return dockWin != null ? dockWin.IconOfKey(key) : null; }
        internal IntPtr ActiveMonitorHandle { get { return monitorHandle; } }

        void ApplyAltTab()
        {
            bool want = !DockWindow.Dry && settings.GetBool("dockbar.alttab", true);
            if (want && altTab == null)
            {
                altTab = new AltTabHost(this);
                altTab.Start();
            }
            else if (!want && altTab != null)
            {
                altTab.Shutdown();
                altTab = null;
            }
        }

        // Tracks foreground transitions even when Bottom Dock is turned off
        void AltTabForeground(IntPtr hwnd)
        {
            if (altTab != null) altTab.OnForeground(hwnd);
        }

        internal void AltTabChanged()
        {
            if (altTab != null) altTab.Changed();
        }

        internal Form AltTabCardForm { get { return altTab != null ? altTab.CardForm : null; } }

        // Coordinates keyboard hook, window list, icon cache, and the glass switcher card
        sealed class AltTabHost
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);

        const int VkLAlt = 0xA4, VkRAlt = 0xA5;

        readonly Island isle;
        readonly AppWatch ownWatch = new AppWatch();
        readonly Dictionary<string, Bitmap> icons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
        readonly AltTabKey key = new AltTabKey();
        readonly System.Windows.Forms.Timer altGuard = new System.Windows.Forms.Timer { Interval = 35 };

        AltTabCard card;
        public Form CardForm { get { return card; } }
        public bool TouchActive { get { return touchMode && card != null && !card.IsDisposed && !card.Leaving; } }
        DateTime openUtc = DateTime.MinValue;
        bool closing, touchMode;

        public AltTabHost(Island isle)
        {
            this.isle = isle;
            key.Triggered += cmd =>
            {
                try { isle.BeginInvoke(new Action(delegate { HandleCmd(cmd); })); }
                catch (Exception) { }
            };
            altGuard.Tick += delegate { GuardTick(); };
        }

        public static int StepIndex(int count, int current, int delta)
        {
            if (count <= 0) return -1;
            int idx = (current + delta) % count;
            if (idx < 0) idx += count;
            return idx;
        }

        public static int InitialIndex(int count, bool prev)
        {
            if (count <= 0) return -1;
            if (count == 1) return 0;
            return prev ? count - 1 : 1;
        }

        public void Start() { key.Start(); }

        public void ResetKeys()
        {
            key.ResetState();
            CancelCard();
        }

        public void Shutdown()
        {
            closing = true;
            touchMode = false;
            altGuard.Stop();
            altGuard.Dispose();
            key.Stop();
            if (card != null && !card.IsDisposed) card.CloseNow();
            card = null;
            foreach (var b in icons.Values) if (b != null) b.Dispose();
            icons.Clear();
        }

        public void Changed()
        {
            if (card != null && !card.IsDisposed) card.Changed();
        }

        public void OnForeground(IntPtr hwnd)
        {
            if (closing || hwnd == IntPtr.Zero) return;
            IntPtr root = RootOf(hwnd);
            if (card != null && card.IsHandleCreated && root == card.Handle) return;
            if (isle.DockWatch == null)
            {
                ownWatch.Track(root);
                ownWatch.Activated(root);
            }
            // Clicking another window outside the card ends switching cleanly
            if (card != null && card.Visible && !card.Leaving)
            {
                key.CloseMenuState();
                CancelCard();
            }
        }

        void GuardTick()
        {
            if (card == null || card.IsDisposed || card.Leaving || touchMode) { altGuard.Stop(); return; }
            if ((DateTime.UtcNow - openUtc).TotalMilliseconds < 90) return;
            if (!AltHeld())
            {
                altGuard.Stop();
                key.CloseMenuState();
                CommitCard();
            }
        }

        static bool AltHeld()
        {
            return (GetAsyncKeyState(VkLAlt) & 0x8000) != 0 || (GetAsyncKeyState(VkRAlt) & 0x8000) != 0;
        }

        void HandleCmd(AltTabCmd cmd)
        {
            if (closing) return;
            switch (cmd)
            {
                case AltTabCmd.OpenNext: Open(false); break;
                case AltTabCmd.OpenPrev: Open(true); break;
                case AltTabCmd.Next: StepCard(1); break;
                case AltTabCmd.Prev: StepCard(-1); break;
                case AltTabCmd.First: JumpCard(0); break;
                case AltTabCmd.Last: JumpCard(int.MaxValue); break;
                case AltTabCmd.Up: RowCard(-1); break;
                case AltTabCmd.Down: RowCard(1); break;
                case AltTabCmd.Commit: CommitCard(); break;
                case AltTabCmd.Cancel: CancelCard(); break;
            }
        }

        AppWatch ActiveWatch() { return isle.DockWatch ?? ownWatch; }

        static IntPtr RootOf(IntPtr h)
        {
            if (h == IntPtr.Zero) return IntPtr.Zero;
            IntPtr r = GetAncestor(h, 2);
            return r != IntPtr.Zero ? r : h;
        }

        void Open(bool prev)
        {
            IntPtr fg = RootOf(GetForegroundWindow());
            var w = ActiveWatch();
            var list = w.SwitchOrder(fg);
            if (list.Count == 0) { key.CloseMenuState(); return; }

            bool byApp = isle.settings.Get("dockbar.alttab.group", "win") == "app";
            var items = BuildItems(w, list, byApp);
            int sel = InitialIndex(items.Count, prev);
            openUtc = DateTime.UtcNow;

            if (card == null || card.IsDisposed) card = new AltTabCard(isle, this);
            card.OpenItems(items, sel, fg);
            altGuard.Start();
        }

        internal List<AltTabItem> BuildItems(AppWatch w, IList<DockWin> list, bool groupByApp)
        {
            var items = new List<AltTabItem>(list.Count);
            Dictionary<string, AltTabItem> byApp = groupByApp ? new Dictionary<string, AltTabItem>(StringComparer.OrdinalIgnoreCase) : null;
            foreach (var win in list)
            {
                string k = AppWatch.KeyOf(win);
                if (byApp != null)
                {
                    AltTabItem existing;
                    if (byApp.TryGetValue(k, out existing))
                    {
                        existing.WinCount++;
                        continue;
                    }
                }
                string name = w.NameOf(win);
                var item = new AltTabItem
                {
                    Win = win,
                    Key = k,
                    AppName = name,
                    Title = string.IsNullOrEmpty(win.Title) ? name : win.Title,
                    WinCount = 1
                };
                if (byApp != null) byApp[k] = item;
                items.Add(item);
                EnsureIcon(win, k);
            }
            return items;
        }

        void EnsureIcon(DockWin win, string keyStr)
        {
            // Icons owned by DockWindow stay shared dynamically via IconFor without taking ownership
            if (isle.DockIconOfKey(keyStr) != null || icons.ContainsKey(keyStr)) return;
            icons[keyStr] = null;
            ThreadPool.QueueUserWorkItem(delegate
            {
                Bitmap bmp = AppWatch.LoadWinIcon("", win.AppId, win.Exe, win.Packaged, win.H, 64);
                try
                {
                    isle.BeginInvoke(new Action(delegate
                    {
                        if (closing) { if (bmp != null) bmp.Dispose(); return; }
                        icons[keyStr] = bmp;
                        if (card != null && !card.IsDisposed) card.Redraw();
                    }));
                }
                catch (Exception) { if (bmp != null) bmp.Dispose(); }
            });
        }

        public Bitmap IconFor(string keyStr)
        {
            Bitmap b = isle.DockIconOfKey(keyStr);
            if (b != null) return b;
            return icons.TryGetValue(keyStr, out b) ? b : null;
        }

        void StepCard(int delta)
        {
            if (card == null || card.IsDisposed) { Open(delta < 0); return; }
            card.MoveSel(delta);
        }

        void RowCard(int dir)
        {
            if (card == null || card.IsDisposed) return;
            card.MoveRow(dir);
        }

        void JumpCard(int index)
        {
            if (card == null || card.IsDisposed) return;
            card.SelectAt(index);
        }

        public void TouchStep(int dir)
        {
            if (closing) return;
            if (card == null || card.IsDisposed || card.Leaving)
            {
                touchMode = true;
                Open(dir < 0);
                if (card == null) touchMode = false;
                return;
            }
            touchMode = true;
            StepCard(dir);
        }

        public void TouchCommit()
        {
            if (!touchMode) return;
            touchMode = false;
            CommitCard();
        }

        public void TouchCancel()
        {
            if (!touchMode) return;
            touchMode = false;
            CancelCard();
        }

        internal void CommitWindow(DockWin win)
        {
            altGuard.Stop();
            touchMode = false;
            key.CloseMenuState();
            isle.ClearTouchpadHorizontal();
            if (card != null && !card.IsDisposed) card.Dismiss();
            if (win == null || win.H == IntPtr.Zero) return;
            ActiveWatch().Activated(win.H);
            ShellApp.Activate(win.H);
        }

        void CommitCard()
        {
            altGuard.Stop();
            touchMode = false;
            if (card == null || card.IsDisposed) return;
            var sel = card.SelectedWindow;
            if ((DateTime.UtcNow - openUtc).TotalMilliseconds < 70) card.CloseNow();
            else card.Dismiss();
            if (sel != null && sel.H != IntPtr.Zero)
            {
                ActiveWatch().Activated(sel.H);
                ShellApp.Activate(sel.H);
            }
        }

        internal void CancelFromCard()
        {
            altGuard.Stop();
            touchMode = false;
            key.CloseMenuState();
            isle.ClearTouchpadHorizontal();
            CancelCard();
        }

        void CancelCard()
        {
            altGuard.Stop();
            touchMode = false;
            if (card != null && !card.IsDisposed) card.Dismiss();
        }

        internal void CloseWindowItem(AltTabItem item)
        {
            if (item == null || item.Win == null || item.Win.H == IntPtr.Zero) return;
            ShellApp.Close(item.Win.H);
        }

        internal void CardClosed(AltTabCard c)
        {
            if (card == c) card = null;
            altGuard.Stop();
            touchMode = false;
            key.CloseMenuState();
            isle.ClearTouchpadHorizontal();
        }
        }

        // Floating macOS Liquid Glass capsule with 1 live DWM preview card per open window
        sealed class AltTabCard : Form
    {
        [StructLayout(LayoutKind.Sequential)] struct Margins { public int L, R, T, B; }

        [StructLayout(LayoutKind.Sequential)]
        struct ThumbProps
        {
            public int Flags;
            public Native.RECT Dest, Source;
            public byte Opacity;
            public bool Visible, ClientOnly;
        }

        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id, ref ThumbProps props);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id, out Native.SIZE size);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);

        const float OuterPadX = 16f, OuterPadTop = 14f, OuterPadBottom = 10f;
        const float CardW = 196f, CardH = 154f, CardGap = 10f, FooterH = 32f;
        const float CardPadX = 9f, HeaderH = 26f, ThumbH = 96f;

        readonly Island isle;
        readonly AltTabHost host;
        readonly Painter p = new Painter();
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 16 };
        readonly Spring open = new Spring(0, 1, 1, 0.002f);
        readonly Spring selX = new Spring(0, 1, 1, 0.15f);
        readonly Spring selY = new Spring(0, 1, 1, 0.15f);
        readonly Spring scroll = new Spring(0, 1, 1, 0.15f);
        readonly List<KeyValuePair<RectangleF, string>> hits = new List<KeyValuePair<RectangleF, string>>();

        List<AltTabItem> items = new List<AltTabItem>();
        // Cards per row, rows in view, rows in all
        int sel, visibleCount = 1, visibleRows = 1, rowCount = 1;
        string hotId;
        float scale = 1f, dipW = 240f, dipH = 200f;
        int cw, ch, baseY;
        long lastStep;
        bool glassWanted, leaving;
        Point lastCursorScreen = new Point(int.MinValue, int.MinValue);

        DibCanvas surface;
        Bitmap canvas;
        Graphics g;
        DockFrost frost;
        DockPlate plate;

        public bool Leaving { get { return leaving; } }
        public DockWin SelectedWindow { get { return sel >= 0 && sel < items.Count ? items[sel].Win : null; } }
        internal int VisibleCount { get { return visibleCount; } }
        internal int VisibleRows { get { return visibleRows; } }
        internal int SelectedIndex { get { return sel; } }
        internal float CapsuleWidthDip { get { return dipW; } }
        internal float CapsuleHeightDip { get { return dipH; } }

        public AltTabCard(Island isle, AltTabHost host)
        {
            this.isle = isle;
            this.host = host;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Tyg Alt+Tab";
            TuneMotion();
            frames.Tick += delegate { Step(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style = Native.WS_POPUP;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override void OnPaintBackground(PaintEventArgs e) { }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (surface == null) return;
            IntPtr hdc = e.Graphics.GetHdc();
            BitBlt(hdc, 0, 0, cw, ch, surface.Dc, 0, 0, 0x00CC0020);
            e.Graphics.ReleaseHdc(hdc);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var m = new Margins { L = -1, R = -1, T = -1, B = -1 };
            DwmExtendFrameIntoClientArea(Handle, ref m);
            int none = unchecked((int)0xFFFFFFFE), square = 1;
            DwmSetWindowAttribute(Handle, 34, ref none, 4);
            DwmSetWindowAttribute(Handle, 33, ref square, 4);
            UpdateAffinity();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_MOUSEACTIVATE) { m.Result = (IntPtr)Native.MA_NOACTIVATE; return; }
            base.WndProc(ref m);
        }

        void TuneMotion()
        {
            Springs.Interactive(open);
            Springs.Interactive(selX);
            Springs.Interactive(selY);
            Springs.Interactive(scroll);
        }

        bool GlassOn { get { return isle != null && isle.GlassOn && !isle.settings.GetBool("dockbar.capture", false); } }

        void UpdateAffinity()
        {
            glassWanted = GlassOn;
            if (IsHandleCreated) Native.SetWindowDisplayAffinity(Handle, glassWanted ? Native.WDA_EXCLUDEFROMCAPTURE : 0);
        }

        public void Changed()
        {
            TuneMotion();
            UpdateAffinity();
            if (glassWanted) StartFrost();
            else { StopFrost(); DisposePlate(); }
            if (Visible) Render();
        }

        public void Redraw()
        {
            if (!IsDisposed && Visible) Render();
        }

        public void OpenItems(List<AltTabItem> nextItems, int initialSel, IntPtr fgMonitorSource)
        {
            leaving = false;
            ClearThumbs();
            items = nextItems ?? new List<AltTabItem>();
            if (items.Count == 0) { CloseNow(); return; }
            sel = Math.Max(0, Math.Min(items.Count - 1, initialSel));
            hotId = null;
            lastCursorScreen = Cursor.Position;

            Rectangle mon = TargetMonitorBounds(fgMonitorSource, out scale);
            ComputeLayout(mon.Width, mon.Height);

            int pw = (int)Math.Ceiling(dipW * scale);
            int ph = (int)Math.Ceiling(dipH * scale);
            int left = mon.Left + (mon.Width - pw) / 2;
            baseY = mon.Top + (int)Math.Round((mon.Height - ph) * 0.44f);
            left = Math.Max(mon.Left + (int)(12 * scale), Math.Min(mon.Right - (int)(12 * scale) - pw, left));
            baseY = Math.Max(mon.Top + (int)(12 * scale), Math.Min(mon.Bottom - (int)(12 * scale) - ph, baseY));

            if (DockWindow.Dry)
            {
                left = -32000;
                baseY = -32000;
            }

            if (!IsHandleCreated) CreateHandle();
            UpdateAffinity();
            MakeCanvas(pw, ph);

            scroll.Snap(DesiredScrollFor(sel));
            selX.Snap(CardX(sel));
            selY.Snap(CardY(sel));
            open.Snap(Anim.Reduced ? 1f : 0f);
            open.Target = 1f;

            Bounds = new Rectangle(left, baseY + Rise(), pw, ph);
            if (!DockWindow.Dry && glassWanted)
            {
                StartFrost();
                frost.Request(new Rectangle(left, baseY, pw, ph), Ink.Base.Bg, Ink.Light, isle.LiquidOn);
            }
            else
            {
                StopFrost();
                DisposePlate();
            }

            RegisterThumbs();
            lastStep = Stopwatch.GetTimestamp();
            Render();
            if (!Visible) Show();
            if (!DockWindow.Dry && !open.Settled) frames.Start();
            else frames.Stop();
        }

        internal void SetupDryLayout(int monitorWidthPx, float dpiScale, List<AltTabItem> testItems, int initialSel)
        {
            items = testItems ?? new List<AltTabItem>();
            scale = dpiScale;
            sel = items.Count > 0 ? Math.Max(0, Math.Min(items.Count - 1, initialSel)) : 0;
            lastCursorScreen = Cursor.Position;
            ComputeLayout(monitorWidthPx, monitorWidthPx * 9 / 16);
            scroll.Snap(DesiredScrollFor(sel));
            selX.Snap(CardX(sel));
            selY.Snap(CardY(sel));
            open.Snap(1f);
            MakeCanvas((int)Math.Ceiling(dipW * scale), (int)Math.Ceiling(dipH * scale));
            Render();
        }

        Rectangle TargetMonitorBounds(IntPtr fgWindow, out float monScale)
        {
            IntPtr mon = IntPtr.Zero;
            if (fgWindow != IntPtr.Zero) mon = Native.MonitorFromWindow(fgWindow, 2);
            if (mon == IntPtr.Zero && isle != null) mon = isle.ActiveMonitorHandle;
            if (mon == IntPtr.Zero)
            {
                var cp = Cursor.Position;
                mon = Native.MonitorFromPoint(new Native.POINT(cp.X, cp.Y), 2);
            }

            var mi = new Native.MONITORINFO { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
            Native.GetMonitorInfo(mon, ref mi);
            monScale = 1f;
            try
            {
                uint dx, dy;
                if (Native.GetDpiForMonitor(mon, 0, out dx, out dy) == 0 && dx > 0) monScale = dx / 96f;
            }
            catch (Exception) { }
            return new Rectangle(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right - mi.rcMonitor.Left, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
        }

        // Many windows wrap into rows, as in Windows; past what fits on screen the rows scroll
        void ComputeLayout(int monitorWidthPx, int monitorHeightPx)
        {
            float monDipW = monitorWidthPx / Math.Max(1f, scale);
            float monDipH = monitorHeightPx / Math.Max(1f, scale);
            visibleCount = Math.Max(1, Math.Min(items.Count, ColumnsFor(monDipW)));
            rowCount = Math.Max(1, (items.Count + visibleCount - 1) / visibleCount);
            visibleRows = Math.Min(rowCount, RowsFor(monDipH));
            dipW = OuterPadX * 2f + visibleCount * CardW + Math.Max(0, visibleCount - 1) * CardGap;
            dipH = OuterPadTop + ViewH + FooterH + OuterPadBottom;
        }

        internal static int ColumnsFor(float monDipW)
        {
            int fit = (int)Math.Floor((monDipW - 72f - 2f * OuterPadX + CardGap) / (CardW + CardGap));
            return Math.Min(6, Math.Max(2, fit));
        }

        // Up to 4 rows, within most of the screen height
        internal static int RowsFor(float monDipH)
        {
            int fit = (int)Math.Floor((monDipH * 0.8f - OuterPadTop - FooterH - OuterPadBottom + CardGap) / (CardH + CardGap));
            return Math.Min(4, Math.Max(1, fit));
        }

        float ViewH { get { return visibleRows * CardH + Math.Max(0, visibleRows - 1) * CardGap; } }

        float CardX(int i) { return OuterPadX + (i % visibleCount) * (CardW + CardGap); }

        // Before scrolling
        float CardY(int i) { return OuterPadTop + (i / visibleCount) * (CardH + CardGap); }

        float MaxScroll()
        {
            return Math.Max(0f, (rowCount - visibleRows) * (CardH + CardGap));
        }

        float DesiredScrollFor(int i)
        {
            if (rowCount <= visibleRows) return 0f;
            float top = (i / visibleCount) * (CardH + CardGap);
            float bottom = top + CardH;
            float cur = scroll.Target;
            if (top < cur) cur = top;
            else if (bottom > cur + ViewH) cur = bottom - ViewH;
            return Math.Max(0f, Math.Min(MaxScroll(), cur));
        }

        public void MoveSel(int delta)
        {
            if (items.Count == 0 || leaving) return;
            SelectAt(AltTabHost.StepIndex(items.Count, sel, delta));
        }

        // Up and down by a row; one row only: same as left and right
        public void MoveRow(int dir)
        {
            if (items.Count == 0 || leaving) return;
            if (rowCount <= 1) { MoveSel(dir); return; }
            SelectAt(RowTarget(items.Count, visibleCount, sel, dir));
        }

        // Below a gap in the short last row: its last card. Past the top or bottom: stay
        internal static int RowTarget(int count, int cols, int current, int dir)
        {
            int next = current + dir * cols;
            if (next < 0) return current;
            if (next >= count) return current / cols < (count - 1) / cols ? count - 1 : current;
            return next;
        }

        public void SelectAt(int index)
        {
            if (items.Count == 0 || leaving) return;
            int clamped = index == int.MaxValue ? items.Count - 1 : Math.Max(0, Math.Min(items.Count - 1, index));
            if (clamped == sel && !Anim.Reduced) return;
            sel = clamped;
            selX.Target = CardX(sel);
            selY.Target = CardY(sel);
            scroll.Target = DesiredScrollFor(sel);
            if (Anim.Reduced)
            {
                selX.Snap(selX.Target);
                selY.Snap(selY.Target);
                scroll.Snap(scroll.Target);
            }
            Render();
            if (!DockWindow.Dry) Animate();
        }

        public void Dismiss()
        {
            if (IsDisposed) return;
            if (leaving) return;
            leaving = true;
            if (Anim.Reduced || !Visible || DockWindow.Dry) { CloseNow(); return; }
            open.Target = 0f;
            Animate();
        }

        public void CloseNow()
        {
            frames.Stop();
            StopFrost();
            DisposePlate();
            ClearThumbs();
            FreeCanvas();
            if (host != null) host.CardClosed(this);
            if (!IsDisposed) Close();
        }

        int Rise() { return Anim.Reduced ? 0 : (int)Math.Round((1f - open.Value) * 8f * scale); }

        void Animate()
        {
            if (frames.Enabled) return;
            lastStep = Stopwatch.GetTimestamp();
            frames.Start();
        }

        void Step()
        {
            float dt = Math.Min(0.05f, Anim.Dt(ref lastStep));
            open.Step(dt);
            if (leaving && open.Value < 0.04f) { CloseNow(); return; }
            selX.Step(dt);
            selY.Step(dt);
            scroll.Step(dt);
            Location = new Point(Location.X, baseY + Rise());
            Render();
            if (open.Settled && selX.Settled && selY.Settled && scroll.Settled) frames.Stop();
        }

        void StartFrost()
        {
            if (frost != null) return;
            frost = new DockFrost(pl =>
            {
                try { BeginInvoke(new Action(() => TakePlate(pl))); }
                catch (Exception) { pl.Dispose(); }
            });
            frost.Start();
        }

        void StopFrost()
        {
            if (frost == null) return;
            frost.Stop();
            frost = null;
        }

        void DisposePlate()
        {
            if (plate != null) { plate.Dispose(); plate = null; }
        }

        void TakePlate(DockPlate pl)
        {
            if (IsDisposed || !glassWanted) { pl.Dispose(); return; }
            DisposePlate();
            plate = pl;
            Render();
        }

        void RegisterThumbs()
        {
            if (DockWindow.Dry || !IsHandleCreated) return;
            foreach (var it in items)
            {
                if (it.Win == null || it.Win.H == IntPtr.Zero) continue;
                IntPtr id;
                if (DwmRegisterThumbnail(Handle, it.Win.H, out id) == 0 && id != IntPtr.Zero)
                {
                    it.ThumbId = id;
                    DwmQueryThumbnailSourceSize(id, out it.SrcSize);
                }
            }
        }

        void ClearThumbs()
        {
            foreach (var it in items)
            {
                if (it.ThumbId != IntPtr.Zero)
                {
                    DwmUnregisterThumbnail(it.ThumbId);
                    it.ThumbId = IntPtr.Zero;
                }
            }
        }

        void MakeCanvas(int w, int h)
        {
            if (cw == w && ch == h && surface != null) return;
            FreeCanvas();
            cw = Math.Max(1, w);
            ch = Math.Max(1, h);
            surface = new DibCanvas(cw, ch);
            canvas = surface.Wrap();
            g = Graphics.FromImage(canvas);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            p.G = g;
        }

        void FreeCanvas()
        {
            if (g == null) return;
            g.Dispose();
            canvas.Dispose();
            surface.Dispose();
            surface = null;
            canvas = null;
            g = null;
            p.G = null;
        }

        void Render()
        {
            if (g == null || IsDisposed) return;
            hits.Clear();
            bool glass = plate != null && glassWanted;
            p.T = glassWanted ? Ink.Base.OnGlass() : Ink.Base;
            p.HalfPx = 0.5f / scale;
            float fade = Ease.Clamp01(open.Value);
            p.Alpha = fade;

            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.ScaleTransform(scale, scale);

            var outer = new RectangleF(0.5f, 0.5f, dipW - 1f, dipH - 1f);
            using (var path = Ink.Round(outer, 22f))
            {
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                if (glass)
                {
                    var inner = g.Save();
                    g.ResetTransform();
                    var o = Location;
                    var dst = new Rectangle(plate.Rect.X - o.X, plate.Rect.Y - o.Y + Rise(), plate.Rect.Width, plate.Rect.Height);
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetColorMatrix(new ColorMatrix { Matrix33 = fade });
                        g.DrawImage(plate.Text, dst, 0, 0, plate.Text.Width, plate.Text.Height, GraphicsUnit.Pixel, ia);
                    }
                    g.Restore(inner);
                }

                // Slightly deeper glass wash keeps both dark and light card titles crisp
                g.FillPath(p.B(Ink.A(Ink.Base.Bg, glass ? 0.46f : 0.96f)), path);
                using (var lg = new LinearGradientBrush(
                    new RectangleF(outer.X, outer.Y - 1f, outer.Width, 56f),
                    Color.FromArgb((int)(fade * (Ink.Light ? 72 : 24)), 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, outer.X, outer.Y, outer.Width, 54f);
                }
                g.Restore(st);
                g.DrawPath(p.P(Color.FromArgb((int)(fade * (Ink.Light ? 78 : 48)), 255, 255, 255), 1f), path);
            }

            float sc = scroll.Value;
            var view = new RectangleF(OuterPadX, OuterPadTop, dipW - OuterPadX * 2f, ViewH);
            var cardClip = RectangleF.Inflate(view, 2f, 2f);
            var listSave = g.Save();
            g.SetClip(cardClip, CombineMode.Intersect);

            // Sliding highlight capsule behind selected card
            if (items.Count > 0)
            {
                var hl = new RectangleF(selX.Value, selY.Value - sc, CardW, CardH);
                p.FillRound(hl, 14f, Ink.A(p.T.Text, Ink.Light ? 0.14f : 0.12f));
                p.StrokeRound(hl, 14f, Ink.A(p.T.Accent, 0.90f), 1.6f);
            }

            for (int i = 0; i < items.Count; i++)
            {
                float cy = CardY(i) - sc;
                if (cy + CardH <= view.Top - 4f || cy >= view.Bottom + 4f)
                {
                    HideThumb(items[i]);
                    continue;
                }
                DrawCard(items[i], i, CardX(i), cy, view, fade);
            }
            g.Restore(listSave);

            DrawFooter(view.Left, view.Right, fade);

            p.Alpha = 1f;
            g.Flush(FlushIntention.Sync);
            if (IsHandleCreated && !DockWindow.Dry)
            {
                using (var wg = CreateGraphics())
                {
                    IntPtr hdc = wg.GetHdc();
                    BitBlt(hdc, 0, 0, cw, ch, surface.Dc, 0, 0, 0x00CC0020);
                    wg.ReleaseHdc(hdc);
                }
            }
        }

        void DrawCard(AltTabItem item, int idx, float x, float y, RectangleF view, float fade)
        {
            bool isSel = idx == sel;
            string cardHit = "card:" + idx;
            string closeHit = "close:" + idx;
            bool cardHot = hotId == cardHit || hotId == closeHit;
            var cardRect = new RectangleF(x, y, CardW, CardH);

            if (!isSel)
            {
                p.FillRound(cardRect, 14f, Ink.A(p.T.Text, cardHot ? 0.08f : 0.04f));
                if (cardHot) p.StrokeRound(cardRect, 14f, Ink.A(p.T.Text, 0.24f), 1f);
            }

            // Header: app icon + app name + hover close button
            Bitmap icon = host != null ? host.IconFor(item.Key) : null;
            float iconSize = 18f;
            float iconX = x + CardPadX;
            float iconY = y + (HeaderH - iconSize) / 2f + 1f;
            if (icon != null)
            {
                g.DrawImage(icon, new RectangleF(iconX, iconY, iconSize, iconSize));
            }
            else
            {
                p.FillRound(new RectangleF(iconX, iconY, iconSize, iconSize), 5f, Ink.A(p.T.Accent, 0.25f));
                string init = item.AppName.Length > 0 ? item.AppName.Substring(0, 1).ToUpperInvariant() : "?";
                p.Text(init, Ink.SmallSemi(10f), p.T.Text, iconX + iconSize / 2f, iconY + iconSize / 2f, iconSize, StringAlignment.Center);
            }

            bool showClose = isSel || cardHot;
            float rightReserve = showClose ? 24f : 4f;
            float appTextX = iconX + iconSize + 7f;
            float appTextW = Math.Max(20f, CardW - CardPadX * 2f - iconSize - 7f - rightReserve);
            Color headInk = isSel ? p.T.Text : p.T.Sub;
            string headLabel = item.WinCount > 1 ? item.AppName + " (" + item.WinCount + ")" : item.AppName;
            p.Text(headLabel, Ink.SmallSemi(11.5f), headInk, appTextX, y + HeaderH / 2f + 1f, appTextW, StringAlignment.Near);

            if (showClose)
            {
                var cr = new RectangleF(x + CardW - 24f, y + 5f, 18f, 18f);
                bool closeHot = hotId == closeHit;
                if (closeHot) p.FillRound(cr, 9f, Ink.A(p.T.Negative, 0.25f));
                p.Icon('\uE711', 9f, closeHot ? p.T.Negative : p.T.Sub, cr.X + 9f, cr.Y + 9f);
                hits.Add(new KeyValuePair<RectangleF, string>(cr, closeHit));
            }

            // Center: live DWM preview frame (no overlays covering thumbnail area)
            var thumbBox = new RectangleF(x + CardPadX, y + HeaderH + 2f, CardW - CardPadX * 2f, ThumbH);
            p.FillRound(thumbBox, 10f, Ink.A(p.T.Bg, 0.42f));
            p.StrokeRound(thumbBox, 10f, Ink.A(p.T.Text, isSel ? 0.22f : 0.10f), 1f);

            bool minimized = item.Win != null && item.Win.H != IntPtr.Zero && IsIconic(item.Win.H);
            bool hasLiveThumb = !DockWindow.Dry && item.ThumbId != IntPtr.Zero && item.SrcSize.CX > 1 && item.SrcSize.CY > 1 && !minimized;

            if (hasLiveThumb)
            {
                UpdateThumbRect(item, thumbBox, view, fade);
            }
            else
            {
                HideThumb(item);
                float big = 34f;
                float bx = thumbBox.X + (thumbBox.Width - big) / 2f;
                float by = thumbBox.Y + (thumbBox.Height - big) / 2f - (minimized ? 7f : 0f);
                if (icon != null) g.DrawImage(icon, new RectangleF(bx, by, big, big));
                else p.FillRound(new RectangleF(bx, by, big, big), 9f, Ink.A(p.T.Accent, 0.24f));

                if (minimized)
                    p.Text(Lang.T("Diperkecil"), Ink.Small(10f), p.T.Sub, thumbBox.X + thumbBox.Width / 2f, thumbBox.Bottom - 13f, thumbBox.Width - 12f, StringAlignment.Center);
            }

            // Bottom of card: specific window title
            float titleCy = thumbBox.Bottom + (y + CardH - thumbBox.Bottom) / 2f;
            Color titleInk = isSel ? p.T.Text : p.T.Sub;
            p.Text(item.Title, Ink.SmallSemi(11f), titleInk, x + CardPadX, titleCy, CardW - CardPadX * 2f, StringAlignment.Near);

            // Card click zone (added after close button so hits are checked back-to-front or matched first-in-last-out; let's check top-most hit last!)
            // Only the part in view: a card half under the edge stays out of reach
            hits.Insert(0, new KeyValuePair<RectangleF, string>(RectangleF.Intersect(cardRect, view), cardHit));
        }

        void UpdateThumbRect(AltTabItem item, RectangleF box, RectangleF view, float fade)
        {
            float pad = 2f;
            float availW = box.Width - pad * 2f;
            float availH = box.Height - pad * 2f;
            float ratio = Math.Min(availW / item.SrcSize.CX, availH / item.SrcSize.CY);
            float dw = Math.Max(8f, item.SrcSize.CX * ratio);
            float dh = Math.Max(8f, item.SrcSize.CY * ratio);
            float dx = box.X + (box.Width - dw) / 2f;
            float dy = box.Y + (box.Height - dh) / 2f;

            // DWM draws above our clip: cut the thumbnail at the view's top and bottom by hand
            float clipT = Math.Max(dy, view.Top);
            float clipB = Math.Min(dy + dh, view.Bottom);
            if (clipB - clipT < 4f) { HideThumb(item); return; }

            var props = new ThumbProps
            {
                Flags = 0x1 | 0x4 | 0x8 | 0x10,
                Dest = new Native.RECT
                {
                    Left = (int)Math.Round(dx * scale),
                    Top = (int)Math.Round(clipT * scale),
                    Right = (int)Math.Round((dx + dw) * scale),
                    Bottom = (int)Math.Round(clipB * scale)
                },
                Opacity = (byte)Math.Max(0, Math.Min(255, (int)(255f * fade))),
                Visible = true,
                ClientOnly = false
            };

            if (clipT > dy + 0.5f || clipB < dy + dh - 0.5f)
            {
                props.Flags |= 0x2;
                float v0 = (clipT - dy) / dh;
                float v1 = (clipB - dy) / dh;
                props.Source = new Native.RECT
                {
                    Left = 0,
                    Top = Math.Max(0, (int)Math.Floor(v0 * item.SrcSize.CY)),
                    Right = item.SrcSize.CX,
                    Bottom = Math.Min(item.SrcSize.CY, (int)Math.Ceiling(v1 * item.SrcSize.CY))
                };
            }

            DwmUpdateThumbnailProperties(item.ThumbId, ref props);
        }

        static void HideThumb(AltTabItem item)
        {
            if (item == null || item.ThumbId == IntPtr.Zero || DockWindow.Dry) return;
            var props = new ThumbProps { Flags = 0x8, Visible = false };
            DwmUpdateThumbnailProperties(item.ThumbId, ref props);
        }

        void DrawFooter(float left, float right, float fade)
        {
            if (items.Count == 0) return;
            var cur = items[Math.Max(0, Math.Min(items.Count - 1, sel))];
            float cy = OuterPadTop + ViewH + FooterH / 2f + 2f;
            bool more = rowCount > visibleRows;
            string countTxt = more ? (sel + 1) + " / " + items.Count : "";
            float rightW = 0f;

            if (more)
            {
                var nextR = new RectangleF(right - 22f, cy - 11f, 22f, 22f);
                var prevR = new RectangleF(right - 46f, cy - 11f, 22f, 22f);
                bool prevHot = hotId == "page:prev", nextHot = hotId == "page:next";
                p.FillRound(prevR, 6f, Ink.A(p.T.Text, prevHot ? 0.14f : 0.06f));
                p.FillRound(nextR, 6f, Ink.A(p.T.Text, nextHot ? 0.14f : 0.06f));
                p.Icon('\uE76B', 9.5f, prevHot ? p.T.Text : p.T.Sub, prevR.X + 11f, prevR.Y + 11f);
                p.Icon('\uE76C', 9.5f, nextHot ? p.T.Text : p.T.Sub, nextR.X + 11f, nextR.Y + 11f);
                hits.Add(new KeyValuePair<RectangleF, string>(prevR, "page:prev"));
                hits.Add(new KeyValuePair<RectangleF, string>(nextR, "page:next"));
                rightW = 54f;
            }

            if (countTxt.Length > 0)
            {
                float cwTxt = p.Measure(countTxt, Ink.SmallSemi(11f));
                p.Text(countTxt, Ink.SmallSemi(11f), p.T.Sub, right - rightW, cy, cwTxt + 6f, StringAlignment.Far);
                rightW += cwTxt + 14f;
            }
            else
            {
                string hint = Lang.T("Tab pilih · Esc batal");
                float hw = p.Measure(hint, Ink.Small(10.5f));
                if (dipW > 460f)
                {
                    p.Text(hint, Ink.Small(10.5f), p.T.Sub, right, cy, hw + 4f, StringAlignment.Far);
                    rightW = hw + 14f;
                }
            }

            string appLabel = cur.WinCount > 1 ? cur.AppName + " (" + cur.WinCount + ")" : cur.AppName;
            string label = cur.AppName == cur.Title ? appLabel : appLabel + "  ·  " + cur.Title;
            p.Text(label, Ink.SmallSemi(12f), p.T.Text, left + 2f, cy, Math.Max(40f, right - left - rightW - 6f), StringAlignment.Near);
        }

        string HitAt(Point pt)
        {
            float x = pt.X / scale, y = pt.Y / scale;
            for (int i = hits.Count - 1; i >= 0; i--)
                if (hits[i].Key.Contains(x, y)) return hits[i].Value;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            HandleMouseMoveScreen(Cursor.Position, e.Location);
        }

        internal void HandleMouseMoveScreen(Point screenPos, Point clientPos)
        {
            // Ignore synthetic WM_MOUSEMOVE fired while the card rises underneath a stationary cursor
            if (screenPos == lastCursorScreen) return;
            lastCursorScreen = screenPos;
            string id = HitAt(clientPos);
            if (id != hotId)
            {
                hotId = id;
                if (id != null && id.StartsWith("card:", StringComparison.Ordinal))
                {
                    int idx;
                    if (int.TryParse(id.Substring(5), out idx) && idx >= 0 && idx < items.Count)
                        SelectAt(idx);
                }
                else Render();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hotId != null) { hotId = null; Render(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            string id = HitAt(e.Location);
            if (id == null) return;
            if (id == "page:prev") { MoveSel(-1); return; }
            if (id == "page:next") { MoveSel(1); return; }
            if (id.StartsWith("close:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(id.Substring(6), out idx) && idx >= 0 && idx < items.Count)
                    CloseCardAt(idx);
                return;
            }
            if (id.StartsWith("card:", StringComparison.Ordinal))
            {
                int idx;
                if (int.TryParse(id.Substring(5), out idx) && idx >= 0 && idx < items.Count && host != null)
                {
                    if (e.Button == MouseButtons.Middle) CloseCardAt(idx);
                    else if (e.Button == MouseButtons.Left) host.CommitWindow(items[idx].Win);
                }
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (items.Count <= 1) return;
            MoveSel(e.Delta < 0 ? 1 : -1);
        }

        void CloseCardAt(int idx)
        {
            var gone = items[idx];
            if (host != null) host.CloseWindowItem(gone);
            if (gone.ThumbId != IntPtr.Zero)
            {
                DwmUnregisterThumbnail(gone.ThumbId);
                gone.ThumbId = IntPtr.Zero;
            }
            items.RemoveAt(idx);
            if (items.Count == 0)
            {
                if (host != null) host.CancelFromCard();
                return;
            }
            if (sel >= items.Count) sel = items.Count - 1;
            else if (idx < sel) sel--;
            var monNow = TargetMonitorBounds(IsHandleCreated ? Handle : IntPtr.Zero, out scale);
            ComputeLayout(monNow.Width, monNow.Height);
            int pw = (int)Math.Ceiling(dipW * scale);
            int ph = (int)Math.Ceiling(dipH * scale);
            MakeCanvas(pw, ph);
            int left = Bounds.Left + (Bounds.Width - pw) / 2;
            Bounds = new Rectangle(left, baseY + Rise(), pw, ph);
            selX.Target = CardX(sel);
            selY.Target = CardY(sel);
            scroll.Target = DesiredScrollFor(sel);
            if (!DockWindow.Dry && glassWanted)
            {
                StartFrost();
                frost.Request(new Rectangle(left, baseY, pw, ph), Ink.Base.Bg, Ink.Light, isle.LiquidOn);
            }
            Render();
            if (!DockWindow.Dry) Animate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frames.Dispose();
                StopFrost();
                DisposePlate();
                ClearThumbs();
                FreeCanvas();
                p.Dispose();
            }
            base.Dispose(disposing);
        }
    }
    }

    sealed class AltTabItem
    {
        public DockWin Win;
        public string Key = "", AppName = "", Title = "";
        public int WinCount = 1;
        public IntPtr ThumbId;
        public Native.SIZE SrcSize;
    }
}
