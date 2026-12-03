using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Tyg
{
    // Hybrid C# + Rust (docs/superpowers/plans/2026-12-03-rust-hybrid-roadmap.md):
    // with rust.input=1, tyg-rs.exe runs beside Tyg and takes over the input features it claims.
    // Our own hooks stay in place until it has answered, and come back if it goes away.
    sealed class Companion
    {
        public const int Protocol = 1;
        public const int TouchpadCap = 1, AltTabCap = 2;
        const string WindowClass = "TygCompanion";
        const int WM_CLOSE = 0x0010, SMTO_ABORTIFHUNG = 0x0002;
        const double HelloSeconds = 5;
        static readonly IntPtr HwndMessage = new IntPtr(-3);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, int msg, IntPtr w, IntPtr l, int flags, int timeout, out IntPtr result);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly System.Windows.Forms.Timer watch = new System.Windows.Forms.Timer { Interval = 100 };
        Process proc;
        IntPtr hwnd;
        DateTime helloDeadline;
        int claims;
        bool missingLogged;

        // Claims changed; raised on the UI thread
        public event Action Changed;

        public Companion() { watch.Tick += delegate { Tick(); }; }

        public bool Owns(int cap) { return (claims & cap) != 0; }

        public bool Running { get { return proc != null; } }

        // Hello reply: protocol in the high word, claimed features in the low word.
        // Another protocol (an older or newer tyg-rs.exe) claims nothing.
        public static int ClaimsFrom(long reply)
        {
            if (((reply >> 16) & 0xffff) != Protocol) return 0;
            return (int)(reply & 0xffff);
        }

        // Shipped beside Tyg.exe; during development the cargo release build is used
        public static string FindExe(string exeDir)
        {
            foreach (var p in new[] { Path.Combine(exeDir, "tyg-rs.exe"), Path.Combine(exeDir, "rust", "target", "release", "tyg-rs.exe") })
                if (File.Exists(p)) return p;
            return null;
        }

        public void Apply(bool wanted)
        {
            if (wanted && proc == null) Launch();
            else if (!wanted && proc != null) Stop(true);
        }

        void Launch()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            string exe = FindExe(dir);
            if (exe == null)
            {
                if (!missingLogged) Log.Write("companion: tyg-rs.exe not found beside Tyg.exe");
                missingLogged = true;
                return;
            }
            try
            {
                var psi = new ProcessStartInfo(exe, "--companion --parent " + Process.GetCurrentProcess().Id)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(exe)
                };
                proc = Process.Start(psi);
            }
            catch (Exception ex)
            {
                Log.Write("companion start: " + ex.Message);
                proc = null;
                return;
            }
            hwnd = IntPtr.Zero;
            helloDeadline = DateTime.UtcNow.AddSeconds(HelloSeconds);
            watch.Interval = 100;
            watch.Start();
        }

        void Tick()
        {
            if (proc == null) { watch.Stop(); return; }
            bool exited;
            try { exited = proc.HasExited; }
            catch (Exception) { exited = true; }
            if (exited)
            {
                int code = -1;
                try { code = proc.ExitCode; }
                catch (Exception) { }
                Log.Write("companion exited (" + code + "), Tyg hooks take over");
                Forget();
                SetClaims(0, true);
                return;
            }
            if (hwnd != IntPtr.Zero) return;
            hwnd = Find(proc.Id);
            if (hwnd != IntPtr.Zero)
            {
                IntPtr reply;
                int hello = RegisterWindowMessage("TygCompanionHello");
                if (SendMessageTimeout(hwnd, hello, new IntPtr(Protocol), IntPtr.Zero, SMTO_ABORTIFHUNG, 1000, out reply) == IntPtr.Zero) reply = IntPtr.Zero;
                int got = ClaimsFrom(reply.ToInt64());
                Log.Write("companion ready, reply 0x" + reply.ToInt64().ToString("x") + ", claims " + got);
                // After the handshake only exits matter
                watch.Interval = 1000;
                SetClaims(got, true);
                return;
            }
            if (DateTime.UtcNow > helloDeadline)
            {
                Log.Write("companion: no answer in " + HelloSeconds + " s, stopped");
                Stop(true);
            }
        }

        static IntPtr Find(int pid)
        {
            IntPtr after = IntPtr.Zero;
            while (true)
            {
                IntPtr h = FindWindowEx(HwndMessage, after, WindowClass, null);
                if (h == IntPtr.Zero) return IntPtr.Zero;
                uint owner;
                GetWindowThreadProcessId(h, out owner);
                if (owner == pid) return h;
                after = h;
            }
        }

        // notify=false on app exit: no hook comes back while Tyg is closing
        public void Stop(bool notify)
        {
            watch.Stop();
            if (proc != null)
            {
                try
                {
                    if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    if (!proc.WaitForExit(500)) proc.Kill();
                }
                catch (Exception) { }
            }
            Forget();
            SetClaims(0, notify);
        }

        void Forget()
        {
            watch.Stop();
            if (proc != null) proc.Dispose();
            proc = null;
            hwnd = IntPtr.Zero;
        }

        void SetClaims(int next, bool notify)
        {
            if (next == claims) return;
            claims = next;
            var h = Changed;
            if (notify && h != null) h();
        }
    }

    partial class Island
    {
        Companion companion;

        internal bool CompanionWanted() { return CompanionWanted(DockWindow.Dry, settings); }

        // Dry pilot runs never launch it, like Alt-Tab and the touchpad
        internal static bool CompanionWanted(bool dry, Settings s)
        {
            return !dry && s.GetBool("rust.input", false);
        }

        bool CompanionOwns(int cap) { return companion != null && companion.Owns(cap); }

        void ApplyCompanion()
        {
            if (companion == null)
            {
                companion = new Companion();
                companion.Changed += delegate { ApplyAltTab(); ApplyTouchpad(); };
            }
            companion.Apply(CompanionWanted());
        }

        void ShutCompanion()
        {
            if (companion != null) companion.Stop(false);
        }
    }
}
