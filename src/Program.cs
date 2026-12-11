using System;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;

namespace Tyg
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            // Agent hook bridge: no window, no mutex
            if (args.Length > 0 && args[0] == "--relay") return Relay.Run(args);
            if (args.Length > 0 && args[0] == "--notify") return NotifyCommand.Run(args);
            if (args.Length > 0 && args[0] == "--run") return RunCommand.Run(args);
            if (args.Length > 0 && args[0] == "--statusline") return StatusLine.Run(args);
            if (args.Length > 0 && args[0] == "--restore") return RestoreDesk();
            // Elevated CPU sensor: the helper itself, and its one-time setup
            if (args.Length > 0 && args[0] == "--sensor") return CpuSensor.Helper();
            if (args.Length > 0 && args[0] == "--sensor-setup") return CpuSensor.Setup(args);
            return RunIsland();
        }

        // Taskbar back after Tyg stopped without giving it back
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int RestoreDesk()
        {
            var s = new Settings();
            Lang.English = s.Get("lang", "id") == "en";
            Taskbar.Restore(s);
            Taskbar.ShowAll();
            WinSwipe.Release(s);
            System.Windows.Forms.MessageBox.Show(Lang.T("Taskbar Windows sudah dikembalikan."), "Tyg");
            return 0;
        }

        // Old copy may still be closing after an update
        static bool Take(Mutex m)
        {
            try { return m.WaitOne(20000); }
            catch (AbandonedMutexException) { return true; }
        }

        // Relay path never loads WinForms
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int RunIsland()
        {
            // After an update: wait for the old copy to quit
            int old = 0;
            bool after = Environment.GetCommandLineArgs().Length > 2 && Environment.GetCommandLineArgs()[1] == "--after" && int.TryParse(Environment.GetCommandLineArgs()[2], out old);
            if (after)
            {
                try { using (var prev = System.Diagnostics.Process.GetProcessById(old)) prev.WaitForExit(15000); }
                catch (ArgumentException) { }
            }
            bool created;
            Mutex claim;
            try { claim = new Mutex(true, Settings.MutexName, out created); }
            catch (UnauthorizedAccessException) { SingleCopy.Wake(); return 0; } // an admin copy owns it
            catch (WaitHandleCannotBeOpenedException) { SingleCopy.Wake(); return 0; }
            using (var mutex = claim)
            {
                if (!created && !(after && Take(mutex))) { SingleCopy.Wake(); return 0; }
                // Full collections must not block a frame
                System.Runtime.GCSettings.LatencyMode = System.Runtime.GCLatencyMode.SustainedLowLatency;
                try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
                catch (EntryPointNotFoundException) { }
                Application.ThreadException += (s, e) => { Log.Write("ui: " + e.Exception); Reports.Error(e.Exception, false); };
                AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                {
                    Log.Write("fatal: " + e.ExceptionObject);
                    Reports.Error(e.ExceptionObject as Exception, true);
                    // Never leave the user without a taskbar
                    try { Taskbar.Restore(new Settings()); } catch (Exception) { }
                    try { WinFly.ReleaseNative(); } catch (Exception) { }
                };
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                // Opt in to .NET 4.8 accessibility, for screen reader notifications
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures", false);
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.2", false);
                AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures.3", false);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new Island());
            }
            return 0;
        }
    }
}
