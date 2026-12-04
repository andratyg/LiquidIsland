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
        Up,
        Down,
        First,
        Last,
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
                if (Perf.On && k.Vk == VkTab && (w.ToInt32() == WM_KEYDOWN || w.ToInt32() == WM_SYSKEYDOWN)) Perf.Mark("hook.tab");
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
                case VkUp:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Up };
                case VkRight:
                    return new AltTabDecision { Swallow = true, Cmd = AltTabCmd.Next };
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
            // Hybrid: the Rust companion runs it once it has claimed Alt-Tab
            bool want = !DockWindow.Dry && settings.GetBool("dockbar.alttab", true) && !CompanionOwns(Companion.AltTabCap);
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
            else if (want && altTab != null)
            {
                altTab.Changed(false, false);
            }
        }

        // Tracks foreground transitions even when Bottom Dock is turned off
        void AltTabForeground(IntPtr hwnd)
        {
            if (altTab != null) altTab.OnForeground(hwnd);
        }

        internal void AltTabChanged()
        {
            AltTabChanged(false, false);
        }

        internal void AltTabChanged(bool refreshItems, bool replayAnim)
        {
            if (altTab != null) altTab.Changed(refreshItems, replayAnim);
        }

        internal void PreviewAltTab()
        {
            if (altTab != null && !DockWindow.Dry && settings.GetBool("dockbar.alttab", true))
                altTab.OpenPreview();
        }

        internal void SetAltTabSetting(string key, object value, bool replayAnim)
        {
            settings.Set(key, value);
            settings.Save();
            AltTabChanged(string.Equals(key, "dockbar.alttab.group", StringComparison.OrdinalIgnoreCase), replayAnim);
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
        readonly System.Windows.Forms.Timer previewTimer = new System.Windows.Forms.Timer { Interval = 2800 };

        AltTabCard card;
        // The last card, hidden; reused by the next open (see AltTabCard.CloseNow)
        AltTabCard parked;
        public Form CardForm { get { return card; } }
        public bool TouchActive { get { return touchMode && card != null && !card.IsDisposed && !card.Leaving; } }
        DateTime openUtc = DateTime.MinValue;
        bool closing, touchMode, previewMode;

        public AltTabHost(Island isle)
        {
            this.isle = isle;
            key.Triggered += cmd =>
            {
                try { isle.BeginInvoke(new Action(delegate { HandleCmd(cmd); })); }
                catch (Exception) { }
            };
            altGuard.Tick += delegate { GuardTick(); };
            previewTimer.Tick += delegate
            {
                previewTimer.Stop();
                if (!previewMode) return;
                previewMode = false;
                if (card != null && !card.IsDisposed && !card.Leaving) card.Dismiss();
            };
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
            previewMode = false;
            previewTimer.Stop();
            key.ResetState();
            CancelCard();
        }

        public void Shutdown()
        {
            closing = true;
            touchMode = false;
            previewMode = false;
            altGuard.Stop();
            altGuard.Dispose();
            previewTimer.Stop();
            previewTimer.Dispose();
            key.Stop();
            if (card != null && !card.IsDisposed) card.CloseNow();
            card = null;
            if (parked != null && !parked.IsDisposed) parked.Dispose();
            parked = null;
            foreach (var b in icons.Values) if (b != null) b.Dispose();
            icons.Clear();
        }

        public void Changed()
        {
            Changed(false, false);
        }

        public void Changed(bool refreshItems, bool replayAnim)
        {
            if (card == null || card.IsDisposed) return;
            if (refreshItems && card.Visible && !card.Leaving)
            {
                IntPtr fg = RootOf(GetForegroundWindow());
                var w = ActiveWatch();
                var list = w.SwitchOrder(fg);
                if (list.Count > 0)
                {
                    bool byApp = isle.settings.Get("dockbar.alttab.group", "win") == "app";
                    card.ReplaceItems(BuildItems(w, list, byApp));
                }
            }
            card.Changed(replayAnim);
            if (previewMode && card.Visible && !card.Leaving) BumpPreview();
        }

        internal void BumpPreview()
        {
            if (!previewMode) return;
            previewTimer.Stop();
            previewTimer.Start();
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
            if (card == null || card.IsDisposed || card.Leaving || touchMode || previewMode) { altGuard.Stop(); return; }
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
            Perf.Mark("at.ui");
            if (closing) return;
            switch (cmd)
            {
                case AltTabCmd.OpenNext: Open(false); break;
                case AltTabCmd.OpenPrev: Open(true); break;
                case AltTabCmd.Next: StepCard(1); break;
                case AltTabCmd.Prev: StepCard(-1); break;
                case AltTabCmd.Up: StepRow(-1); break;
                case AltTabCmd.Down: StepRow(1); break;
                case AltTabCmd.First: JumpCard(0); break;
                case AltTabCmd.Last: JumpCard(int.MaxValue); break;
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

        public void OpenPreview()
        {
            if (closing) return;
            touchMode = false;
            Open(false, true);
        }

        void Open(bool prev, bool isPreview = false)
        {
            IntPtr fg = RootOf(GetForegroundWindow());
            var w = ActiveWatch();
            var list = w.SwitchOrder(fg);
            Perf.Mark("at.list");
            if (list.Count == 0) { key.CloseMenuState(); previewMode = false; return; }

            bool byApp = isle.settings.Get("dockbar.alttab.group", "win") == "app";
            var items = BuildItems(w, list, byApp);
            Perf.Mark("at.items");
            int sel = isPreview ? Math.Min(items.Count - 1, items.Count > 1 ? 1 : 0) : InitialIndex(items.Count, prev);
            openUtc = DateTime.UtcNow;
            previewMode = isPreview;

            if (card == null || card.IsDisposed)
            {
                card = parked != null && !parked.IsDisposed ? parked : new AltTabCard(isle, this);
                parked = null;
            }
            Perf.Mark("at.card");
            card.OpenItems(items, sel, fg, isPreview);
            if (isPreview)
            {
                altGuard.Stop();
                previewTimer.Stop();
                previewTimer.Start();
            }
            else
            {
                previewTimer.Stop();
                altGuard.Start();
            }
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

        void StepRow(int dir)
        {
            if (card == null || card.IsDisposed) { Open(dir < 0); return; }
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
            previewMode = false;
            previewTimer.Stop();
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
            previewTimer.Stop();
            touchMode = false;
            previewMode = false;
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
            previewTimer.Stop();
            touchMode = false;
            previewMode = false;
            if (card == null || card.IsDisposed) return;
            var sel = card.SelectedWindow;
            if ((DateTime.UtcNow - openUtc).TotalMilliseconds < 70) card.CloseNow();
            else card.Dismiss();
            if (sel != null && sel.H != IntPtr.Zero)
            {
                ActiveWatch().Activated(sel.H);
                ShellApp.Activate(sel.H);
                isle.UiSound(UiCue.Switch);
            }
        }

        internal void CancelFromCard()
        {
            altGuard.Stop();
            previewTimer.Stop();
            touchMode = false;
            previewMode = false;
            key.CloseMenuState();
            isle.ClearTouchpadHorizontal();
            CancelCard();
        }

        void CancelCard()
        {
            altGuard.Stop();
            previewTimer.Stop();
            touchMode = false;
            previewMode = false;
            if (card != null && !card.IsDisposed) card.Dismiss();
        }

        internal void CloseWindowItem(AltTabItem item)
        {
            if (item == null || item.Win == null || item.Win.H == IntPtr.Zero) return;
            ShellApp.Close(item.Win.H);
        }

        internal void CardClosed(AltTabCard c)
        {
            if (card == c)
            {
                card = null;
                if (!c.IsDisposed) parked = c;
            }
            altGuard.Stop();
            previewTimer.Stop();
            touchMode = false;
            previewMode = false;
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

        readonly Island isle;
        readonly AltTabHost host;
        readonly Painter p = new Painter();
        // Ticks on the monitor's refresh, not the 15.6 ms timer grid
        readonly Island.PacedTimer frames = new Island.PacedTimer();

        // The card is hidden, not closed, between opens, and keeps its DWM thumbnails per
        // window: a new window plus fresh thumbnails cost 10 to 25 ms on every Alt-Tab.
        // Two idle minutes give the thumbnails and the canvas back.
        sealed class ThumbRef { public IntPtr Id; public Native.SIZE Size; }
        readonly Dictionary<IntPtr, ThumbRef> thumbCache = new Dictionary<IntPtr, ThumbRef>();
        // First frame of an open: no DWM calls. The first one waits for DWM's next frame
        // (8 to 17 ms); that frame is nearly transparent anyway, so thumbnails come one
        // message later
        bool thumbsHeld;
        readonly System.Windows.Forms.Timer idleRelease = new System.Windows.Forms.Timer { Interval = 120000 };
        readonly Spring open = new Spring(0, 1, 1, 0.002f);
        readonly Spring selX = new Spring(0, 1, 1, 0.15f);
        readonly Spring selY = new Spring(0, 1, 1, 0.15f);
        readonly Spring scroll = new Spring(0, 1, 1, 0.15f);
        readonly List<KeyValuePair<RectangleF, string>> hits = new List<KeyValuePair<RectangleF, string>>();

        AltTabLook look = new AltTabLook();
        List<AltTabItem> items = new List<AltTabItem>();
        IntPtr lastFgWindow;
        int sel, visibleCount = 1, cols = 1, totalRows = 1, visibleRows = 1;
        float outerPadX = 16f, outerPadTop = 14f, outerPadBottom = 10f;
        float cellW = 196f, cellH = 154f, gap = 10f, footerH = 32f;
        string hotId;
        float scale = 1f, dipW = 240f, dipH = 200f;
        int cw, ch, baseY;
        long lastStep;
        bool glassWanted, leaving, previewMode;
        Point lastCursorScreen = new Point(int.MinValue, int.MinValue);

        DibCanvas surface;
        Bitmap canvas;
        Graphics g;
        DockFrost frost;
        DockPlate plate;

        public bool Leaving { get { return leaving; } }
        public DockWin SelectedWindow { get { return sel >= 0 && sel < items.Count ? items[sel].Win : null; } }
        internal int VisibleCount { get { return visibleCount; } }
        internal int Columns { get { return cols; } }
        internal int VisibleRows { get { return visibleRows; } }
        internal int SelectedIndex { get { return sel; } }
        internal float CapsuleWidthDip { get { return dipW; } }
        internal float CapsuleHeightDip { get { return dipH; } }

        bool IconMode { get { return look.Layout == AltTabLook.Icons; } }
        bool GridMode { get { return look.Layout == AltTabLook.Grid; } }
        bool InstantMotion { get { return Anim.Reduced || look.Motion == AltTabLook.None; } }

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
            idleRelease.Tick += delegate
            {
                idleRelease.Stop();
                if (Visible) return;
                ReleaseThumbs();
                FreeCanvas();
            };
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

        public void ReplaceItems(List<AltTabItem> nextItems)
        {
            // Thumbnails stay cached per window; RegisterThumbs drops the ones no longer listed
            items = nextItems ?? new List<AltTabItem>();
            if (items.Count == 0) { CloseNow(); return; }
            sel = Math.Max(0, Math.Min(items.Count - 1, sel));
            hotId = null;
        }

        public void Changed(bool replayAnim = false)
        {
            if (IsDisposed) return;
            look = isle != null ? AltTabLook.From(isle.settings) : new AltTabLook();
            TuneMotion();
            UpdateAffinity();
            if (Visible && !leaving && items.Count > 0)
            {
                ApplySurfaceLayout(lastFgWindow, true, replayAnim);
                if (IconMode) foreach (var it in items) HideThumb(it);
                else RegisterThumbs();
                lastStep = Stopwatch.GetTimestamp();
                Render();
                if (!DockWindow.Dry && (!open.Settled || !selX.Settled || !selY.Settled || !scroll.Settled)) Animate();
                else frames.Stop();
                return;
            }
            if (glassWanted) StartFrost();
            else { StopFrost(); DisposePlate(); }
            if (Visible) Render();
        }

        public void Redraw()
        {
            if (!IsDisposed && Visible) Render();
        }

        public void OpenItems(List<AltTabItem> nextItems, int initialSel, IntPtr fgMonitorSource, bool isPreview = false)
        {
            leaving = false;
            previewMode = isPreview;
            look = isle != null ? AltTabLook.From(isle.settings) : new AltTabLook();
            idleRelease.Stop();
            items = nextItems ?? new List<AltTabItem>();
            if (items.Count == 0) { CloseNow(); return; }
            sel = Math.Max(0, Math.Min(items.Count - 1, initialSel));
            lastFgWindow = fgMonitorSource;
            hotId = null;
            lastCursorScreen = Cursor.Position;

            if (!IsHandleCreated) CreateHandle();
            UpdateAffinity();
            Perf.Mark("at.handle");
            ApplySurfaceLayout(fgMonitorSource, true, true);
            Perf.Mark("at.layout");

            thumbsHeld = !IconMode && !InstantMotion && !DockWindow.Dry;
            if (!IconMode && !thumbsHeld) RegisterThumbs();
            Perf.Mark("at.thumbs");
            lastStep = Stopwatch.GetTimestamp();
            Render();
            Perf.Mark("at.render");
            if (!Visible) Show();
            Perf.Mark("card.shown");
            if (thumbsHeld) BeginInvoke(new Action(ShowHeldThumbs));
            if (!DockWindow.Dry && !open.Settled) frames.Start();
            else frames.Stop();
        }

        void ApplySurfaceLayout(IntPtr monSource, bool snapSelection, bool resetOpen)
        {
            Rectangle work;
            Rectangle mon = TargetMonitorBounds(monSource, out work, out scale);
            ComputeLayout(mon.Width, mon.Height);
            int pw = (int)Math.Ceiling(dipW * scale);
            int ph = (int)Math.Ceiling(dipH * scale);
            int left;
            ComputePlacement(mon, work, pw, ph, out left);
            MakeCanvas(pw, ph);

            if (snapSelection || InstantMotion)
            {
                scroll.Snap(DesiredScrollFor(sel));
                selX.Snap(CellX(sel));
                selY.Snap(CellY(sel));
            }
            else
            {
                selX.Target = CellX(sel);
                selY.Target = CellY(sel);
                scroll.Target = DesiredScrollFor(sel);
            }

            if (resetOpen)
            {
                open.Snap(InstantMotion ? 1f : 0f);
                open.Target = 1f;
            }
            else if (InstantMotion)
            {
                open.Snap(1f);
            }

            Bounds = new Rectangle(left, baseY + Rise(), pw, ph);
            SyncGlass(left, pw, ph);
        }

        internal void SetupDryLayout(int monitorWidthPx, float dpiScale, List<AltTabItem> testItems, int initialSel)
        {
            SetupDryLayout(monitorWidthPx, Math.Max(720, monitorWidthPx * 9 / 16), dpiScale, testItems, initialSel);
        }

        internal void SetupDryLayout(int monitorWidthPx, int monitorHeightPx, float dpiScale, List<AltTabItem> testItems, int initialSel)
        {
            look = isle != null ? AltTabLook.From(isle.settings) : new AltTabLook();
            items = testItems ?? new List<AltTabItem>();
            scale = dpiScale;
            sel = items.Count > 0 ? Math.Max(0, Math.Min(items.Count - 1, initialSel)) : 0;
            lastCursorScreen = Cursor.Position;
            ComputeLayout(monitorWidthPx, monitorHeightPx);
            scroll.Snap(DesiredScrollFor(sel));
            selX.Snap(CellX(sel));
            selY.Snap(CellY(sel));
            open.Snap(1f);
            MakeCanvas((int)Math.Ceiling(dipW * scale), (int)Math.Ceiling(dipH * scale));
            Render();
        }

        void ComputePlacement(Rectangle mon, Rectangle work, int pw, int ph, out int left)
        {
            int margin = (int)Math.Round(12 * scale);
            left = mon.Left + (mon.Width - pw) / 2;
            if (look.Place == AltTabLook.Top)
                baseY = Math.Max(mon.Top + (int)Math.Round(48 * scale), work.Top + (int)Math.Round(18 * scale));
            else if (look.Place == AltTabLook.Bottom)
                baseY = Math.Min(mon.Bottom - margin - ph, work.Bottom - (int)Math.Round(18 * scale) - ph);
            else
                baseY = mon.Top + (int)Math.Round((mon.Height - ph) * 0.44f);

            left = Math.Max(mon.Left + margin, Math.Min(mon.Right - margin - pw, left));
            baseY = Math.Max(mon.Top + margin, Math.Min(mon.Bottom - margin - ph, baseY));
            if (DockWindow.Dry)
            {
                left = -32000;
                baseY = -32000;
            }
        }

        void SyncGlass(int left, int pw, int ph)
        {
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
        }

        Rectangle TargetMonitorBounds(IntPtr fgWindow, out Rectangle workBounds, out float monScale)
        {
            IntPtr mon = IntPtr.Zero;
            if (look.Screen == AltTabLook.OnCursor)
            {
                var cp = Cursor.Position;
                mon = Native.MonitorFromPoint(new Native.POINT(cp.X, cp.Y), 2);
            }
            else if (look.Screen == AltTabLook.OnPrimary)
            {
                mon = Native.MonitorFromPoint(new Native.POINT(0, 0), 1);
            }
            else
            {
                if (fgWindow != IntPtr.Zero) mon = Native.MonitorFromWindow(fgWindow, 2);
                if (mon == IntPtr.Zero && isle != null) mon = isle.ActiveMonitorHandle;
                if (mon == IntPtr.Zero)
                {
                    var cp = Cursor.Position;
                    mon = Native.MonitorFromPoint(new Native.POINT(cp.X, cp.Y), 2);
                }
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
            workBounds = new Rectangle(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top);
            return new Rectangle(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right - mi.rcMonitor.Left, mi.rcMonitor.Bottom - mi.rcMonitor.Top);
        }

        void ComputeLayout(int monitorWidthPx, int monitorHeightPx)
        {
            float u = look.Scale;
            outerPadX = 16f * u;
            outerPadTop = 14f * u;
            outerPadBottom = 10f * u;
            gap = 10f * u;
            footerH = 32f * u;
            cellW = (IconMode ? 92f : 196f) * u;
            cellH = (IconMode ? 96f : 154f) * u;

            float monDipW = monitorWidthPx / Math.Max(1f, scale);
            float monDipH = monitorHeightPx / Math.Max(1f, scale);
            int minCols = IconMode ? 3 : 2;
            int maxFitCols = Math.Max(minCols, (int)Math.Floor((monDipW - 72f - 2f * outerPadX + gap) / (cellW + gap)));
            int capCols = Math.Min(look.PerRow, maxFitCols);

            // Many windows wrap into rows, as in Windows. Cards and icons show up to
            // MaxRows rows and scroll past that; Grid fills what fits on screen.
            cols = Math.Max(1, Math.Min(Math.Max(1, items.Count), capCols));
            totalRows = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, items.Count) / cols));
            float availH = Math.Max(cellH, monDipH - 96f - outerPadTop - outerPadBottom - footerH);
            int fitRows = Math.Max(1, (int)Math.Floor((availH + gap) / (cellH + gap)));
            if (!GridMode) fitRows = Math.Min(MaxRows, fitRows);
            visibleRows = Math.Max(1, Math.Min(totalRows, fitRows));
            // Cards a row; rows in view are visibleRows
            visibleCount = cols;
            dipW = outerPadX * 2f + cols * cellW + Math.Max(0, cols - 1) * gap;
            dipH = outerPadTop + ViewH + footerH + outerPadBottom;
        }

        // Rows in view for cards and icons before the list scrolls
        internal const int MaxRows = 4;

        float ViewH { get { return visibleRows * cellH + Math.Max(0, visibleRows - 1) * gap; } }

        // Rows in view, a little wider for the selection ring
        RectangleF ViewRect { get { return RectangleF.FromLTRB(outerPadX - 2f, outerPadTop - 2f, dipW - outerPadX + 2f, outerPadTop + ViewH + 2f); } }

        float CellX(int i) { return outerPadX + (i % Math.Max(1, cols)) * (cellW + gap); }

        // Before scrolling
        float CellY(int i) { return outerPadTop + (i / Math.Max(1, cols)) * (cellH + gap); }

        float MaxScroll() { return Math.Max(0f, (totalRows - visibleRows) * (cellH + gap)); }

        float DesiredScrollFor(int i)
        {
            if (totalRows <= visibleRows) return 0f;
            float top = (i / Math.Max(1, cols)) * (cellH + gap);
            float bottom = top + cellH;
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

        // Up and down by a row; one row only: same as left and right.
        // Grid wraps within its column; cards and icons stop at the edge.
        public void MoveRow(int dir)
        {
            if (items.Count == 0 || leaving) return;
            if (totalRows <= 1) { MoveSel(dir); return; }
            int next = GridMode ? AltTabLook.GridStep(items.Count, cols, sel, dir) : RowTarget(items.Count, cols, sel, dir);
            if (next >= 0) SelectAt(next);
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
            if (clamped == sel && !InstantMotion) return;
            sel = clamped;
            selX.Target = CellX(sel);
            selY.Target = CellY(sel);
            scroll.Target = DesiredScrollFor(sel);
            if (InstantMotion)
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
            if (InstantMotion || !Visible || DockWindow.Dry) { CloseNow(); return; }
            open.Target = 0f;
            Animate();
        }

        // Hidden and kept for the next Alt-Tab; the host disposes it on shutdown
        public void CloseNow()
        {
            frames.Stop();
            StopFrost();
            DisposePlate();
            if (!IsDisposed && Visible) Hide();
            if (host != null) host.CardClosed(this);
            if (!IsDisposed)
            {
                idleRelease.Stop();
                idleRelease.Start();
                if (thumbCache.Count > 0 && IsHandleCreated) BeginInvoke(new Action(HideCachedThumbs));
            }
        }

        int Rise()
        {
            if (InstantMotion || look.Motion != AltTabLook.Rise) return 0;
            return (int)Math.Round((1f - open.Value) * 8f * scale * look.Scale);
        }

        float ZoomFactor(float fade)
        {
            if (InstantMotion || look.Motion != AltTabLook.Zoom) return 1f;
            return 0.88f + 0.12f * fade;
        }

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
            int wantY = baseY + Rise();
            if (Location.Y != wantY) Location = new Point(Location.X, wantY);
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
            var listed = new HashSet<IntPtr>();
            foreach (var it in items)
            {
                if (it.Win == null || it.Win.H == IntPtr.Zero) continue;
                listed.Add(it.Win.H);
                if (it.ThumbId != IntPtr.Zero) continue;
                ThumbRef t;
                if (thumbCache.TryGetValue(it.Win.H, out t))
                {
                    // A failed size query means the window is gone and its handle reused
                    if (DwmQueryThumbnailSourceSize(t.Id, out t.Size) == 0)
                    {
                        it.ThumbId = t.Id;
                        it.SrcSize = t.Size;
                        continue;
                    }
                    DwmUnregisterThumbnail(t.Id);
                    thumbCache.Remove(it.Win.H);
                }
                IntPtr id;
                if (DwmRegisterThumbnail(Handle, it.Win.H, out id) == 0 && id != IntPtr.Zero)
                {
                    t = new ThumbRef { Id = id };
                    DwmQueryThumbnailSourceSize(id, out t.Size);
                    thumbCache[it.Win.H] = t;
                    it.ThumbId = id;
                    it.SrcSize = t.Size;
                }
            }
            // Windows that closed or left the list
            List<IntPtr> gone = null;
            foreach (var h in thumbCache.Keys) if (!listed.Contains(h)) (gone ?? (gone = new List<IntPtr>())).Add(h);
            if (gone != null) foreach (var h in gone) ForgetThumb(h);
        }

        void ShowHeldThumbs()
        {
            thumbsHeld = false;
            if (IsDisposed || !Visible || leaving) return;
            RegisterThumbs();
            Render();
            Perf.Mark("at.live");
        }

        // After the card is hidden, so the window being switched to is not kept waiting
        void HideCachedThumbs()
        {
            if (IsDisposed || Visible || DockWindow.Dry) return;
            var props = new ThumbProps { Flags = 0x8, Visible = false };
            foreach (var t in thumbCache.Values) DwmUpdateThumbnailProperties(t.Id, ref props);
            foreach (var it in items) it.ThumbId = IntPtr.Zero;
        }

        void ForgetThumb(IntPtr hwnd)
        {
            ThumbRef t;
            if (!thumbCache.TryGetValue(hwnd, out t)) return;
            DwmUnregisterThumbnail(t.Id);
            thumbCache.Remove(hwnd);
            foreach (var it in items) if (it.ThumbId == t.Id) it.ThumbId = IntPtr.Zero;
        }

        void ReleaseThumbs()
        {
            foreach (var t in thumbCache.Values) DwmUnregisterThumbnail(t.Id);
            thumbCache.Clear();
            foreach (var it in items) it.ThumbId = IntPtr.Zero;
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

        float CapsuleRadius() { return Math.Min(Math.Min(dipW, dipH) * 0.45f, look.Radius * look.Scale); }
        float CardRadius() { return Math.Min(cellH * 0.45f, look.Radius * 0.64f * look.Scale); }
        float ThumbRadius(float thumbH) { return Math.Min(thumbH * 0.4f, look.Radius * 0.45f * look.Scale); }

        void Render()
        {
            if (g == null || IsDisposed) return;
            hits.Clear();
            bool glass = plate != null && glassWanted;
            p.T = glassWanted ? Ink.Base.OnGlass() : Ink.Base;
            p.HalfPx = 0.5f / scale;
            float fade = InstantMotion ? 1f : Ease.Clamp01(open.Value);
            float zoom = ZoomFactor(fade);
            p.Alpha = fade;

            g.ResetTransform();
            g.Clear(Color.Transparent);
            g.ScaleTransform(scale, scale);

            var zoomSave = g.Save();
            if (zoom < 0.999f)
            {
                g.TranslateTransform(dipW / 2f, dipH / 2f);
                g.ScaleTransform(zoom, zoom);
                g.TranslateTransform(-dipW / 2f, -dipH / 2f);
            }

            float u = look.Scale;
            var outer = new RectangleF(0.5f, 0.5f, dipW - 1f, dipH - 1f);
            using (var path = Ink.Round(outer, CapsuleRadius()))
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
                    new RectangleF(outer.X, outer.Y - 1f, outer.Width, 56f * u),
                    Color.FromArgb((int)(fade * (Ink.Light ? 72 : 24)), 255, 255, 255),
                    Color.FromArgb(0, 255, 255, 255), 90f))
                {
                    lg.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(lg, outer.X, outer.Y, outer.Width, 54f * u);
                }
                g.Restore(st);
                g.DrawPath(p.P(Color.FromArgb((int)(fade * (Ink.Light ? 78 : 48)), 255, 255, 255), 1f), path);
            }

            float sc = scroll.Value;
            // Rows scroll up and down in every layout
            float sx = 0f, sy = sc;
            float viewLeft = outerPadX;
            float viewRight = dipW - outerPadX;
            float viewTop = outerPadTop;
            float viewBottom = dipH - footerH - outerPadBottom;
            var cardClip = new RectangleF(viewLeft - 2f, viewTop - 2f, viewRight - viewLeft + 4f, viewBottom - viewTop + 4f);
            var listSave = g.Save();
            g.SetClip(cardClip, CombineMode.Intersect);

            float cr = CardRadius();
            if (items.Count > 0)
            {
                var hl = new RectangleF(selX.Value - sx, selY.Value - sy, cellW, cellH);
                p.FillRound(hl, cr, Ink.A(p.T.Text, Ink.Light ? 0.14f : 0.12f));
                p.StrokeRound(hl, cr, Ink.A(p.T.Accent, 0.90f), Math.Max(1.2f, 1.6f * u));
            }

            for (int i = 0; i < items.Count; i++)
            {
                float cx = CellX(i) - sx;
                float cy = CellY(i) - sy;
                if (cx + cellW <= viewLeft - 4f || cx >= viewRight + 4f || cy + cellH <= viewTop - 4f || cy >= viewBottom + 4f)
                {
                    HideThumb(items[i]);
                    continue;
                }
                if (IconMode)
                {
                    HideThumb(items[i]);
                    DrawIconTile(items[i], i, cx, cy, cr);
                }
                else
                {
                    DrawCard(items[i], i, cx, cy, viewLeft, viewTop, viewRight, viewBottom, fade, zoom, cr);
                }
            }
            g.Restore(listSave);

            DrawFooter(viewLeft, viewRight, viewBottom);
            g.Restore(zoomSave);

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

        RectangleF DrawCellShell(float x, float y, float radius, bool isSel, string cardHit, string closeHit, out bool hot)
        {
            hot = hotId == cardHit || hotId == closeHit;
            var rect = new RectangleF(x, y, cellW, cellH);
            if (!isSel)
            {
                p.FillRound(rect, radius, Ink.A(p.T.Text, hot ? 0.08f : 0.04f));
                if (hot) p.StrokeRound(rect, radius, Ink.A(p.T.Text, 0.24f), 1f);
            }
            return rect;
        }

        Bitmap DrawItemIcon(AltTabItem item, float iconX, float iconY, float iconSize, float fallbackRadius, float letterPx)
        {
            Bitmap icon = host != null ? host.IconFor(item.Key) : null;
            if (icon != null)
            {
                g.DrawImage(icon, new RectangleF(iconX, iconY, iconSize, iconSize));
                return icon;
            }
            p.FillRound(new RectangleF(iconX, iconY, iconSize, iconSize), fallbackRadius, Ink.A(p.T.Accent, 0.25f));
            string init = item.AppName.Length > 0 ? item.AppName.Substring(0, 1).ToUpperInvariant() : "?";
            p.Text(init, Ink.SmallSemi(letterPx), p.T.Text, iconX + iconSize / 2f, iconY + iconSize / 2f, iconSize, StringAlignment.Center);
            return null;
        }

        void DrawCloseHit(RectangleF cr, string closeHit, float iconPx)
        {
            bool closeHot = hotId == closeHit;
            if (closeHot) p.FillRound(cr, cr.Width / 2f, Ink.A(p.T.Negative, 0.25f));
            p.Icon('\uE711', iconPx, closeHot ? p.T.Negative : p.T.Sub, cr.X + cr.Width / 2f, cr.Y + cr.Height / 2f);
            hits.Add(new KeyValuePair<RectangleF, string>(cr, closeHit));
        }

        void DrawIconTile(AltTabItem item, int idx, float x, float y, float radius)
        {
            float u = look.Scale;
            bool isSel = idx == sel;
            string cardHit = "card:" + idx, closeHit = "close:" + idx;
            bool tileHot;
            var tileRect = DrawCellShell(x, y, radius, isSel, cardHit, closeHit, out tileHot);

            float iconSize = 44f * u;
            float fallbackR = Math.Min(iconSize * 0.35f, Math.Max(0f, radius * 0.7f));
            DrawItemIcon(item, x + (cellW - iconSize) / 2f, y + 14f * u, iconSize, fallbackR, 18f * u);

            if (item.WinCount > 1)
            {
                string cnt = item.WinCount.ToString();
                float badgeW = Math.Max(16f * u, p.Measure(cnt, Ink.SmallSemi(9.5f * u)) + 8f * u);
                float badgeH = 16f * u;
                var br = new RectangleF(x + 6f * u, y + 6f * u, badgeW, badgeH);
                p.FillRound(br, badgeH / 2f, Ink.A(p.T.Bg, 0.76f));
                p.StrokeRound(br, badgeH / 2f, Ink.A(p.T.Text, 0.22f), 1f);
                p.Text(cnt, Ink.SmallSemi(9.5f * u), p.T.Text, br.X + badgeW / 2f, br.Y + badgeH / 2f, badgeW, StringAlignment.Center);
            }

            if (isSel || tileHot)
            {
                float cs = 16f * u;
                DrawCloseHit(new RectangleF(x + cellW - cs - 5f * u, y + 5f * u, cs, cs), closeHit, 8.5f * u);
            }

            p.Text(item.AppName, Ink.SmallSemi(11f * u), isSel ? p.T.Text : p.T.Sub, x + cellW / 2f, y + cellH - 17f * u, cellW - 12f * u, StringAlignment.Center);
            hits.Insert(0, new KeyValuePair<RectangleF, string>(RectangleF.Intersect(tileRect, ViewRect), cardHit));
        }

        void DrawCard(AltTabItem item, int idx, float x, float y, float viewLeft, float viewTop, float viewRight, float viewBottom, float fade, float zoom, float radius)
        {
            float u = look.Scale;
            float cardPadX = 9f * u, headerH = 26f * u, thumbH = 96f * u;
            bool isSel = idx == sel;
            string cardHit = "card:" + idx, closeHit = "close:" + idx;
            bool cardHot;
            var cardRect = DrawCellShell(x, y, radius, isSel, cardHit, closeHit, out cardHot);

            float iconSize = 18f * u;
            float iconX = x + cardPadX;
            float iconY = y + (headerH - iconSize) / 2f + 1f * u;
            Bitmap icon = DrawItemIcon(item, iconX, iconY, iconSize, Math.Min(5f * u, Math.Max(0f, radius * 0.35f)), 10f * u);

            bool showClose = isSel || cardHot;
            float closeSize = 18f * u;
            float rightReserve = showClose ? closeSize + 6f * u : 4f * u;
            float appTextX = iconX + iconSize + 7f * u;
            float appTextW = Math.Max(20f * u, cellW - cardPadX * 2f - iconSize - 7f * u - rightReserve);
            string headLabel = item.WinCount > 1 ? item.AppName + " (" + item.WinCount + ")" : item.AppName;
            p.Text(headLabel, Ink.SmallSemi(11.5f * u), isSel ? p.T.Text : p.T.Sub, appTextX, y + headerH / 2f + 1f * u, appTextW, StringAlignment.Near);

            if (showClose)
                DrawCloseHit(new RectangleF(x + cellW - cardPadX - closeSize + 3f * u, y + 5f * u, closeSize, closeSize), closeHit, 9f * u);

            var thumbBox = new RectangleF(x + cardPadX, y + headerH + 2f * u, cellW - cardPadX * 2f, thumbH);
            float tr = ThumbRadius(thumbH);
            p.FillRound(thumbBox, tr, Ink.A(p.T.Bg, 0.42f));
            p.StrokeRound(thumbBox, tr, Ink.A(p.T.Text, isSel ? 0.22f : 0.10f), 1f);

            bool minimized = item.Win != null && item.Win.H != IntPtr.Zero && IsIconic(item.Win.H);
            bool hasLiveThumb = !DockWindow.Dry && item.ThumbId != IntPtr.Zero && item.SrcSize.CX > 1 && item.SrcSize.CY > 1 && !minimized;

            if (hasLiveThumb)
            {
                UpdateThumbRect(item, thumbBox, viewLeft, viewTop, viewRight, viewBottom, fade, zoom);
            }
            else
            {
                HideThumb(item);
                float big = 34f * u;
                float bx = thumbBox.X + (thumbBox.Width - big) / 2f;
                float by = thumbBox.Y + (thumbBox.Height - big) / 2f - (minimized ? 7f * u : 0f);
                if (icon != null) g.DrawImage(icon, new RectangleF(bx, by, big, big));
                else p.FillRound(new RectangleF(bx, by, big, big), Math.Min(9f * u, tr), Ink.A(p.T.Accent, 0.24f));

                if (minimized)
                    p.Text(Lang.T("Diperkecil"), Ink.Small(10f * u), p.T.Sub, thumbBox.X + thumbBox.Width / 2f, thumbBox.Bottom - 13f * u, thumbBox.Width - 12f * u, StringAlignment.Center);
            }

            float titleCy = thumbBox.Bottom + (y + cellH - thumbBox.Bottom) / 2f;
            p.Text(item.Title, Ink.SmallSemi(11f * u), isSel ? p.T.Text : p.T.Sub, x + cardPadX, titleCy, cellW - cardPadX * 2f, StringAlignment.Near);

            // Card rect first so close button (added above) wins reverse hit-testing.
            // Only the part in view: a card half under the edge stays out of reach.
            hits.Insert(0, new KeyValuePair<RectangleF, string>(RectangleF.Intersect(cardRect, ViewRect), cardHit));
        }

        void UpdateThumbRect(AltTabItem item, RectangleF box, float viewLeft, float viewTop, float viewRight, float viewBottom, float fade, float zoom)
        {
            float pad = 2f * look.Scale;
            float availW = box.Width - pad * 2f;
            float availH = box.Height - pad * 2f;
            float ratio = Math.Min(availW / item.SrcSize.CX, availH / item.SrcSize.CY);
            float dw = Math.Max(8f, item.SrcSize.CX * ratio);
            float dh = Math.Max(8f, item.SrcSize.CY * ratio);
            float dx = box.X + (box.Width - dw) / 2f;
            float dy = box.Y + (box.Height - dh) / 2f;

            float clipL = Math.Max(dx, viewLeft);
            float clipT = Math.Max(dy, viewTop);
            float clipR = Math.Min(dx + dw, viewRight);
            float clipB = Math.Min(dy + dh, viewBottom);
            if (clipR - clipL < 4f || clipB - clipT < 4f) { HideThumb(item); return; }

            float cx = dipW / 2f, cy = dipH / 2f;
            float destL = cx + (clipL - cx) * zoom;
            float destT = cy + (clipT - cy) * zoom;
            float destR = cx + (clipR - cx) * zoom;
            float destB = cy + (clipB - cy) * zoom;

            var props = new ThumbProps
            {
                Flags = 0x1 | 0x4 | 0x8 | 0x10,
                Dest = new Native.RECT
                {
                    Left = (int)Math.Round(destL * scale),
                    Top = (int)Math.Round(destT * scale),
                    Right = (int)Math.Round(destR * scale),
                    Bottom = (int)Math.Round(destB * scale)
                },
                Opacity = (byte)Math.Max(0, Math.Min(255, (int)(255f * fade))),
                Visible = true,
                ClientOnly = false
            };

            if (clipL > dx + 0.5f || clipR < dx + dw - 0.5f || clipT > dy + 0.5f || clipB < dy + dh - 0.5f)
            {
                props.Flags |= 0x2;
                float u0 = (clipL - dx) / dw, u1 = (clipR - dx) / dw;
                float v0 = (clipT - dy) / dh, v1 = (clipB - dy) / dh;
                props.Source = new Native.RECT
                {
                    Left = Math.Max(0, (int)Math.Floor(u0 * item.SrcSize.CX)),
                    Top = Math.Max(0, (int)Math.Floor(v0 * item.SrcSize.CY)),
                    Right = Math.Min(item.SrcSize.CX, (int)Math.Ceiling(u1 * item.SrcSize.CX)),
                    Bottom = Math.Min(item.SrcSize.CY, (int)Math.Ceiling(v1 * item.SrcSize.CY))
                };
            }

            DwmUpdateThumbnailProperties(item.ThumbId, ref props);
        }

        void HideThumb(AltTabItem item)
        {
            if (item == null || item.ThumbId == IntPtr.Zero || DockWindow.Dry || thumbsHeld) return;
            var props = new ThumbProps { Flags = 0x8, Visible = false };
            DwmUpdateThumbnailProperties(item.ThumbId, ref props);
        }

        void DrawFooter(float left, float right, float viewBottom)
        {
            if (items.Count == 0) return;
            float u = look.Scale;
            var cur = items[Math.Max(0, Math.Min(items.Count - 1, sel))];
            float cy = viewBottom + footerH / 2f + 2f * u;
            // Rows past the view: count and page buttons
            bool more = totalRows > visibleRows;
            string countTxt = more ? (sel + 1) + " / " + items.Count : "";
            float rightW = 0f;

            if (more)
            {
                float btn = 22f * u;
                var nextR = new RectangleF(right - btn, cy - btn / 2f, btn, btn);
                var prevR = new RectangleF(right - btn * 2f - 2f * u, cy - btn / 2f, btn, btn);
                bool prevHot = hotId == "page:prev", nextHot = hotId == "page:next";
                float btnRad = Math.Min(6f * u, CardRadius());
                p.FillRound(prevR, btnRad, Ink.A(p.T.Text, prevHot ? 0.14f : 0.06f));
                p.FillRound(nextR, btnRad, Ink.A(p.T.Text, nextHot ? 0.14f : 0.06f));
                p.Icon('\uE76B', 9.5f * u, prevHot ? p.T.Text : p.T.Sub, prevR.X + btn / 2f, prevR.Y + btn / 2f);
                p.Icon('\uE76C', 9.5f * u, nextHot ? p.T.Text : p.T.Sub, nextR.X + btn / 2f, nextR.Y + btn / 2f);
                hits.Add(new KeyValuePair<RectangleF, string>(prevR, "page:prev"));
                hits.Add(new KeyValuePair<RectangleF, string>(nextR, "page:next"));
                rightW = btn * 2f + 10f * u;
            }

            if (countTxt.Length > 0)
            {
                float cwTxt = p.Measure(countTxt, Ink.SmallSemi(11f * u));
                p.Text(countTxt, Ink.SmallSemi(11f * u), p.T.Sub, right - rightW, cy, cwTxt + 6f * u, StringAlignment.Far);
                rightW += cwTxt + 14f * u;
            }
            else
            {
                string hint = Lang.T(previewMode ? "Pratinjau · Esc tutup" : "Tab pilih · Esc batal");
                float hw = p.Measure(hint, Ink.Small(10.5f * u));
                if (dipW > 460f * u && (right - left - rightW - hw - 20f * u) >= 160f * u)
                {
                    p.Text(hint, Ink.Small(10.5f * u), p.T.Sub, right, cy, hw + 4f * u, StringAlignment.Far);
                    rightW = hw + 14f * u;
                }
            }

            string appLabel = cur.WinCount > 1 ? cur.AppName + " (" + cur.WinCount + ")" : cur.AppName;
            string label = cur.AppName == cur.Title ? appLabel : appLabel + "  ·  " + cur.Title;
            p.Text(label, Ink.SmallSemi(12f * u), p.T.Text, left + 2f * u, cy, Math.Max(40f * u, right - left - rightW - 6f * u), StringAlignment.Near);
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
            if (id == "page:prev") { MoveRow(-1); if (previewMode && host != null) host.BumpPreview(); return; }
            if (id == "page:next") { MoveRow(1); if (previewMode && host != null) host.BumpPreview(); return; }
            if (id.StartsWith("close:", StringComparison.Ordinal))
            {
                if (previewMode) { if (host != null) host.CancelFromCard(); return; }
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
                    if (previewMode)
                    {
                        if (e.Button == MouseButtons.Left) { SelectAt(idx); host.BumpPreview(); }
                        return;
                    }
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
            if (previewMode && host != null) host.BumpPreview();
        }

        void CloseCardAt(int idx)
        {
            var gone = items[idx];
            if (host != null) host.CloseWindowItem(gone);
            if (gone.Win != null) ForgetThumb(gone.Win.H);
            items.RemoveAt(idx);
            if (items.Count == 0)
            {
                if (host != null) host.CancelFromCard();
                return;
            }
            if (sel >= items.Count) sel = items.Count - 1;
            else if (idx < sel) sel--;
            ApplySurfaceLayout(IsHandleCreated ? Handle : IntPtr.Zero, false, false);
            Render();
            if (!DockWindow.Dry) Animate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frames.Dispose();
                idleRelease.Dispose();
                StopFrost();
                DisposePlate();
                ReleaseThumbs();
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
