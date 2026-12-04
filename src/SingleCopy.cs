using System;
using System.Runtime.InteropServices;

namespace Tyg
{
    // One island per sign-in; a second launch wakes the first instead
    static class SingleCopy
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool ChangeWindowMessageFilterEx(IntPtr h, int msg, int action, IntPtr info);

        public static readonly int ShowMsg = RegisterWindowMessage("TygShowSelf");
        // Test copies answer only launches of their own folder
        public static readonly IntPtr Key = new IntPtr(KeyOf(Settings.MutexName));

        // Stable across processes, unlike a randomized string hash
        internal static int KeyOf(string name)
        {
            int h = 17;
            foreach (char c in name) h = unchecked(h * 31 + c);
            return h & 0x7fffffff;
        }

        // Called by the launch that lost the mutex
        public static void Wake()
        {
            if (ShowMsg != 0) PostMessage(new IntPtr(0xFFFF), ShowMsg, Key, IntPtr.Zero);
        }

        // An admin island still hears a normal launch
        public static void Listen(IntPtr hwnd)
        {
            if (ShowMsg == 0) return;
            try { ChangeWindowMessageFilterEx(hwnd, ShowMsg, 1, IntPtr.Zero); }
            catch (EntryPointNotFoundException) { }
        }

        public static bool Is(int msg, IntPtr w)
        {
            return ShowMsg != 0 && msg == ShowMsg && w == Key;
        }
    }
}
