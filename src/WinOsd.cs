using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Tyg
{
    // The Windows brightness and volume pop-up: explorer shows it on Fn keys Tyg cannot catch,
    // so Tyg hides the window the moment it shows and its own HUD stands in
    partial class Island
    {
        const uint EventObjectShow = 0x8002, SkipOwnProcess = 2;

        IntPtr osdHook;
        Native.WinEventProc osdProc;

        bool NativeOsdHidden { get { return settings.GetBool("osd.hide", true); } }

        public void ApplyNativeOsd()
        {
            if (NativeOsdHidden && osdHook == IntPtr.Zero)
            {
                osdProc = OnWindowShown;
                // Out of context: calls arrive on this thread, Tyg's own windows skipped
                osdHook = Native.SetWinEventHook(EventObjectShow, EventObjectShow, IntPtr.Zero, osdProc, 0, 0, SkipOwnProcess);
            }
            else if (!NativeOsdHidden) StopNativeOsd();
        }

        void StopNativeOsd()
        {
            if (osdHook == IntPtr.Zero) return;
            Native.UnhookWinEvent(osdHook);
            osdHook = IntPtr.Zero;
        }

        void OnWindowShown(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
            // Island out of sight: its HUD cannot show either, so Windows keeps its pop-up
            if (fullscreen || hiddenByUser) return;
            if (NativeOsd.Is(hwnd)) NativeOsd.Hide(hwnd);
        }
    }

    static class NativeOsd
    {
        public const string HostClass = "XamlExplorerHostIslandWindow";
        const int ExNoActivate = 0x08000000, ExToolWindow = 0x80, ExTopmost = 0x8;

        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);

        public static bool Is(IntPtr hwnd)
        {
            var cls = new StringBuilder(64);
            if (Native.GetClassName(hwnd, cls, cls.Capacity) == 0 || cls.ToString() != HostClass) return false;
            // Explorer's own: the dock makes a Shell_TrayWnd too, the desktop window is explorer's alone
            uint pid, shellPid;
            GetWindowThreadProcessId(hwnd, out pid);
            GetWindowThreadProcessId(GetShellWindow(), out shellPid);
            if (pid == 0 || pid != shellPid) return false;
            Native.RECT r;
            if (!Native.GetWindowRect(hwnd, out r)) return false;
            var win = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            return Looks(cls.ToString(), GetWindowTextLength(hwnd), Native.GetWindowLong(hwnd, -20), win, Screen.FromRectangle(win).Bounds);
        }

        // Async: a busy explorer never holds up the island
        public static void Hide(IntPtr hwnd) { ShowWindowAsync(hwnd, 0); }

        // Same host class carries Task Switching (titled, full screen) and other shell surfaces;
        // the pop-up is the untitled, no-activate topmost tool window, small and centred low on its screen
        public static bool Looks(string cls, int titleLength, int exStyle, Rectangle win, Rectangle screen)
        {
            if (cls != HostClass || titleLength != 0) return false;
            const int need = ExNoActivate | ExToolWindow | ExTopmost;
            if ((exStyle & need) != need) return false;
            if (win.Width <= 0 || win.Height <= 0 || win.Width > screen.Width / 2 || win.Height > screen.Height / 4) return false;
            if (Math.Abs((win.Left + win.Right) - (screen.Left + screen.Right)) > 8) return false;
            return win.Top >= screen.Top + screen.Height / 2 && win.Bottom <= screen.Bottom;
        }
    }
}
