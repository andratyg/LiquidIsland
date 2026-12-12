using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Tyg
{
    // Windows taskbar out of the way while the dock replaces it; always undoable
    static class Taskbar
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string name);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

        // Explorer sends this after it restarts
        public static readonly int Created = RegisterWindowMessage("TaskbarCreated");

        static IntPtr hook, watchedMain;
        static Native.WinEventProc onShow;
        static IntPtr monitor;
        static readonly int ownPid = System.Diagnostics.Process.GetCurrentProcess().Id;
        static DateTime loggedUtc = DateTime.MinValue, stateFixUtc = DateTime.MinValue;

        // Decided when the event comes, not from a list kept since the last hide:
        // Explorer can make its bars again without telling anyone
        static bool IsMine(IntPtr h)
        {
            if (h == IntPtr.Zero) return false;
            var cls = new System.Text.StringBuilder(64);
            Native.GetClassName(h, cls, cls.Capacity);
            string c = cls.ToString();
            if (c != "Shell_TrayWnd" && c != "Shell_SecondaryTrayWnd") return false;
            int pid;
            GetWindowThreadProcessId(h, out pid);
            return pid != ownPid && (monitor == IntPtr.Zero || Native.MonitorFromWindow(h, 2) == monitor);
        }

        static List<IntPtr> Bars()
        {
            var list = new List<IntPtr>();
            IntPtr main = ExplorerBar();
            if (main != IntPtr.Zero) list.Add(main);
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_SecondaryTrayWnd", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) list.Add(h);
            return list;
        }

        // Bars on the dock's screen; the others stay
        static List<IntPtr> Mine()
        {
            var list = new List<IntPtr>();
            foreach (var h in Bars())
                if (monitor == IntPtr.Zero || Native.MonitorFromWindow(h, 2) == monitor) list.Add(h);
            return list;
        }

        static IntPtr ExplorerBar()
        {
            // Our tray stand-in shares the class; Explorer's is the visible-capable one
            for (IntPtr h = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Shell_TrayWnd", null); h != IntPtr.Zero; h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null))
            {
                int pid;
                GetWindowThreadProcessId(h, out pid);
                if (pid != ownPid) return h;
            }
            return IntPtr.Zero;
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, int flags, int timeoutMs, out IntPtr result);

        // SHAppBarMessage waits on Explorer with no time limit; ask first whether it answers at all
        static bool Answers(IntPtr bar)
        {
            IntPtr r;
            // WM_NULL, SMTO_BLOCK | SMTO_ABORTIFHUNG
            return SendMessageTimeout(bar, 0, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0002, 250, out r) != IntPtr.Zero;
        }

        static int GetState(IntPtr bar)
        {
            var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA)), hWnd = bar };
            return (int)Native.SHAppBarMessage(4, ref abd).ToInt64();
        }

        static void SetState(IntPtr bar, int state)
        {
            var abd = new Native.APPBARDATA { cbSize = Marshal.SizeOf(typeof(Native.APPBARDATA)), hWnd = bar, lParam = (IntPtr)state };
            Native.SHAppBarMessage(10, ref abd);
        }

        // Auto-hide frees the work area; hiding stops it peeking back
        public static void Hide(Settings s, IntPtr dockMonitor)
        {
            monitor = dockMonitor;
            IntPtr main = ExplorerBar();
            // Busy Explorer: the next Guard tick tries again
            if (main == IntPtr.Zero || !Answers(main)) return;
            if (!s.GetBool("dockbar.taskbar.hidden", false))
            {
                s.Set("dockbar.taskbar.state", GetState(main));
                s.Set("dockbar.taskbar.hidden", true);
                s.Save();
            }
            SetState(main, GetState(main) | 1);
            var mine = Mine();
            // The dock moved screens: the bar it left comes back
            foreach (var h in Bars())
                if (mine.Contains(h)) Native.ShowWindow(h, 0);
                else if (!IsWindowVisible(h)) Native.ShowWindow(h, 8);
            // Bars change after an Explorer restart: watch the current ones
            Unwatch();
            Watch(main);
        }

        // Explorer shows its bar for Start and flyouts: hide it again at once
        static void Watch(IntPtr main)
        {
            if (hook != IntPtr.Zero) return;
            int pid;
            GetWindowThreadProcessId(main, out pid);
            onShow = delegate (IntPtr h, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time)
            {
                if (obj == 0 && IsMine(hwnd)) Native.ShowWindow(hwnd, 0);
            };
            hook = Native.SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, onShow, (uint)pid, 0, 0);
            watchedMain = main;
        }

        static void Unwatch()
        {
            if (hook != IntPtr.Zero) Native.UnhookWinEvent(hook);
            hook = IntPtr.Zero;
            watchedMain = IntPtr.Zero;
            onShow = null;
        }

        // Once a second while replacing, even with the dock out of the way for a fullscreen app:
        // Explorer restarted unseen, the screen changed, auto-hide was reset, or the bar came back
        public static bool Guard(Settings s, IntPtr dockMonitor)
        {
            IntPtr main = ExplorerBar();
            if (main == IntPtr.Zero) return false;
            // Explorer busy or hung (often right after waking): skip this second rather than wait on it
            if (!Answers(main)) return false;
            string why = null;
            if (hook == IntPtr.Zero || main != watchedMain) why = "explorer changed";
            else if (dockMonitor != monitor) why = "screen changed";
            // Once a minute at most: a state Windows keeps refusing must not relayout Explorer every second
            else if ((GetState(main) & 1) == 0 && (DateTime.UtcNow - stateFixUtc).TotalSeconds >= 60) { stateFixUtc = DateTime.UtcNow; why = "auto-hide reset"; }
            if (why != null)
            {
                Hide(s, dockMonitor);
                Note(why);
                return true;
            }
            if (!Showing()) return false;
            Rehide();
            Note("shown by Windows");
            return true;
        }

        // Kept short in the log: what brought the bar back, and what was in front
        static void Note(string why)
        {
            var now = DateTime.UtcNow;
            if ((now - loggedUtc).TotalSeconds < 60) return;
            loggedUtc = now;
            var cls = new System.Text.StringBuilder(64);
            IntPtr fg = Native.GetForegroundWindow();
            if (fg != IntPtr.Zero) Native.GetClassName(fg, cls, cls.Capacity);
            Log.Write("taskbar: hidden again (" + why + "; front " + cls + ")");
        }

        public static void Restore(Settings s)
        {
            Unwatch();
            if (!s.GetBool("dockbar.taskbar.hidden", false)) return;
            IntPtr main = ExplorerBar();
            if (main != IntPtr.Zero) SetState(main, s.GetInt("dockbar.taskbar.state", 0));
            foreach (var h in Bars())
            {
                Native.ShowWindow(h, 8);
                Native.SetWindowPos(h, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            }
            s.Set("dockbar.taskbar.hidden", false);
            s.Save();
        }

        // Every bar visible, whatever Tyg remembered
        public static void ShowAll() { foreach (var h in Bars()) Native.ShowWindow(h, 8); }

        // Something showed it again
        public static bool Showing()
        {
            foreach (var h in Mine()) if (IsWindowVisible(h)) return true;
            return false;
        }

        public static void Rehide() { foreach (var h in Mine()) Native.ShowWindow(h, 0); }

        // Win, alone or with a key: Start, search, quick settings
        public static void Win(byte key)
        {
            const byte LWin = 0x5B;
            keybd_event(LWin, 0, 0, IntPtr.Zero);
            if (key != 0) { keybd_event(key, 0, 0, IntPtr.Zero); keybd_event(key, 0, 2, IntPtr.Zero); }
            keybd_event(LWin, 0, 2, IntPtr.Zero);
        }
    }
}
