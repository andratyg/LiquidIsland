using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class VerifyAll
{
    static int failures;

    static void Check(bool cond, string name)
    {
        if (cond) Console.WriteLine("PASS: " + name);
        else { Console.Error.WriteLine("FAIL: " + name); failures++; }
    }

    static T Field<T>(object o, string name)
    {
        var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static);
        if (f == null) throw new MissingFieldException(o.GetType().Name, name);
        return (T)f.GetValue(o);
    }

    static void SetField(object o, string name, object val)
    {
        var f = o.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (f == null) throw new MissingFieldException(o.GetType().Name, name);
        f.SetValue(o, val);
    }

    static T GetProp<T>(object o, string name)
    {
        var p = o.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (p == null) throw new MissingMemberException(o.GetType().Name, name);
        return (T)p.GetValue(o, null);
    }

    static object Invoke(object o, string name, params object[] args)
    {
        foreach (var m in o.GetType().GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            if (m.Name == name && m.GetParameters().Length == args.Length)
                return m.Invoke(o, args);
        throw new MissingMethodException(o.GetType().Name, name);
    }

    static object InvokeStatic(Type t, string name, params object[] args)
    {
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            if (m.Name == name && m.GetParameters().Length == args.Length)
                return m.Invoke(null, args);
        throw new MissingMethodException(t.Name, name);
    }

    [STAThread]
    static int Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : Path.GetFullPath("Tyg.exe");
        string tempTygDir = Path.Combine(Path.GetTempPath(), "tyg_ci_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempTygDir);
        Environment.SetEnvironmentVariable("TYG_DIR", tempTygDir);
        try
        {
            var asm = Assembly.LoadFrom(exe);

            TestStartKey(asm);
            TestStartFind(asm);
            TestAutoStart(asm);
            TestTelemetry(asm);
            TestNotes(asm, tempTygDir);
            TestTopBarAndSettings(asm);
            TestUpdate(asm);
            TestAltTab(asm);
            TestTouchpad(asm);
            TestBatteryBolt(asm);
            TestIslandMotion(asm);
            TestVolumeKeys(asm);
            TestNativeOsd(asm);
            TestLyricTiming(asm);
            TestWinXMenu(asm);

            Console.WriteLine("Summary: " + failures + " failure(s)");
            return failures == 0 ? 0 : 1;
        }
        finally
        {
            Environment.SetEnvironmentVariable("TYG_DIR", null);
            try { Directory.Delete(tempTygDir, true); } catch (Exception) { }
        }
    }

    static void TestStartKey(Assembly asm)
    {
        Console.WriteLine("--- StartKey ---");
        var bf = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        var skType = asm.GetType("Tyg.StartKey", true);
        var keyInfoType = skType.GetNestedType("KeyInfo", BindingFlags.NonPublic | BindingFlags.Public);
        var onKey = skType.GetMethod("OnKey", bf);
        var resetState = skType.GetMethod("ResetState", bf);
        var fWinDown = skType.GetField("winDown", bf);
        var fUsed = skType.GetField("used", bf);
        var fPassed = skType.GetField("passed", bf);
        var fEaten = skType.GetField("eaten", bf);
        var evPressed = skType.GetEvent("Pressed", bf);

        object sk = FormatterServices.GetUninitializedObject(skType);
        int pressedCount = 0;
        Action<string> onPressed = delegate { pressedCount++; };
        evPressed.AddEventHandler(sk, onPressed);

        SendHookKey(sk, onKey, keyInfoType, 0x100, 0x5B); // LWin DOWN
        Check((bool)fWinDown.GetValue(sk), "StartKey: LWin DOWN sets winDown=true");

        Thread.Sleep(80);
        uint[] letters = { 0x53, 0x41, 0x4E, 0x57, 0x58, 0x54 }; // S, A, N, W, X, T
        foreach (uint vk in letters)
        {
            IntPtr ret = SendHookKey(sk, onKey, keyInfoType, 0x100, vk);
            Check(ret == IntPtr.Zero && !(bool)fWinDown.GetValue(sk) && (int)fEaten.GetValue(sk) == 0,
                "StartKey: letter 0x" + vk.ToString("X2") + " passes through after missed Win UP");
        }
        Check(pressedCount == 0, "StartKey: no Tyg Start shortcut fired during Chrome-like typing");

        fWinDown.SetValue(sk, false);
        fEaten.SetValue(sk, 0x53);
        IntPtr retEaten = SendHookKey(sk, onKey, keyInfoType, 0x100, 0x53);
        Check(retEaten == IntPtr.Zero && (int)fEaten.GetValue(sk) == 0, "StartKey: stale eaten cleared when !winDown");

        fWinDown.SetValue(sk, true); fUsed.SetValue(sk, true); fPassed.SetValue(sk, true); fEaten.SetValue(sk, 0x53);
        resetState.Invoke(sk, null);
        Check(!(bool)fWinDown.GetValue(sk) && !(bool)fUsed.GetValue(sk) && !(bool)fPassed.GetValue(sk) && (int)fEaten.GetValue(sk) == 0,
            "StartKey: ResetState clears all latch fields");

        var dwType = asm.GetType("Tyg.Island+DockWindow", true);
        var dw = FormatterServices.GetUninitializedObject(dwType);
        dwType.GetField("startKey", bf).SetValue(dw, sk);
        fWinDown.SetValue(sk, true); fEaten.SetValue(sk, 0x41);
        dwType.GetMethod("ResetKeys", bf).Invoke(dw, null);
        Check(!(bool)fWinDown.GetValue(sk) && (int)fEaten.GetValue(sk) == 0, "StartKey: DockWindow.ResetKeys resets StartKey");
    }

    static IntPtr SendHookKey(object sk, MethodInfo onKey, Type keyInfoType, int wm, uint vk)
    {
        object k = Activator.CreateInstance(keyInfoType);
        keyInfoType.GetField("Vk").SetValue(k, vk);
        keyInfoType.GetField("Extra").SetValue(k, IntPtr.Zero);
        IntPtr ptr = Marshal.AllocHGlobal(Marshal.SizeOf(keyInfoType));
        try
        {
            Marshal.StructureToPtr(k, ptr, false);
            return (IntPtr)onKey.Invoke(sk, new object[] { 0, (IntPtr)wm, ptr });
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    static void TestStartFind(Assembly asm)
    {
        Console.WriteLine("--- StartFind ---");
        var idxType = asm.GetType("Tyg.IndexSearch", true);

        var comLike = new COMException("Windows Search service is disabled", unchecked((int)0x80070422));
        var wrapped = new TargetInvocationException(comLike);
        string detail = (string)InvokeStatic(idxType, "ErrorDetail", wrapped);
        Check(detail.Contains("COMException") && detail.Contains("80070422"), "StartFind: ErrorDetail unwraps TargetInvocationException");

        string clean = (string)InvokeStatic(idxType, "Term", "laporan '2026%*  akhir");
        Check(clean == "laporan 2026 akhir", "StartFind: Term sanitizes quotes and SQL wildcards");

        string temp = Path.Combine(Path.GetTempPath(), "tyg_find_test_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            Directory.CreateDirectory(Path.Combine(temp, "Kerja"));
            Directory.CreateDirectory(Path.Combine(temp, ".git"));
            Directory.CreateDirectory(Path.Combine(temp, "node_modules"));
            File.WriteAllText(Path.Combine(temp, "catatan-laporan.txt"), "ok");
            File.WriteAllText(Path.Combine(temp, "Kerja", "Laporan Final 2026.pdf"), "ok");
            File.WriteAllText(Path.Combine(temp, ".git", "laporan-hidden.txt"), "skip");
            File.WriteAllText(Path.Combine(temp, "node_modules", "laporan-dep.js"), "skip");

            var found = InvokeStatic(idxType, "FallbackFind", "laporan", new[] { temp }, null);
            var count = (int)found.GetType().GetProperty("Count").GetValue(found, null);
            var itemProp = found.GetType().GetProperty("Item");
            var names = new List<string>();
            for (int i = 0; i < count; i++)
            {
                object f = itemProp.GetValue(found, new object[] { i });
                names.Add(Field<string>(f, "Name"));
            }
            Check(count == 2 && names[0] == "Laporan Final 2026.pdf" && names.Contains("catatan-laporan.txt"),
                "StartFind: FallbackFind finds matching files, ranks word-start first, and skips .git/node_modules");

            bool aborted = false;
            try { InvokeStatic(idxType, "FallbackFind", "laporan", new[] { temp }, (Func<bool>)delegate { return true; }); }
            catch (TargetInvocationException tex) { aborted = tex.InnerException != null && tex.InnerException.GetType().Name == "StaleException"; }
            Check(aborted, "StartFind: FallbackFind aborts cleanly when superseded");
        }
        finally { try { Directory.Delete(temp, true); } catch (Exception) { } }
    }

    static void TestAutoStart(Assembly asm)
    {
        Console.WriteLine("--- AutoStart ---");
        var autoType = asm.GetType("Tyg.AutoStart", true);
        Check((bool)InvokeStatic(autoType, "ParseApproved", new object[] { null }), "AutoStart: null StartupApproved defaults to enabled");
        Check((bool)InvokeStatic(autoType, "ParseApproved", new byte[] { 2, 0, 0, 0 }), "AutoStart: 0x02 StartupApproved is enabled");
        Check(!(bool)InvokeStatic(autoType, "ParseApproved", new byte[] { 3, 0, 0, 0 }), "AutoStart: 0x03 StartupApproved is disabled");

        string subRoot = @"Software\TygAutoStartTest_" + Guid.NewGuid().ToString("N");
        string runPath = subRoot + @"\Run";
        string appPath = subRoot + @"\StartupApproved";
        try
        {
            InvokeStatic(autoType, "SetEnabled", true, @"C:\Old\Tyg.exe", runPath, appPath);
            Check((string)InvokeStatic(autoType, "Command", runPath) == "\"C:\\Old\\Tyg.exe\"" &&
                  (bool)InvokeStatic(autoType, "GetEnabled", runPath, appPath) &&
                  !(bool)InvokeStatic(autoType, "BlockedByWindows", runPath, appPath),
                "AutoStart: SetEnabled writes quoted path and reports enabled");

            bool moved = (bool)InvokeStatic(autoType, "SyncPath", @"D:\Moved\Tyg.exe", runPath, appPath);
            bool same = (bool)InvokeStatic(autoType, "SyncPath", @"D:\Moved\Tyg.exe", runPath, appPath);
            Check(moved && !same && (string)InvokeStatic(autoType, "Command", runPath) == "\"D:\\Moved\\Tyg.exe\"",
                "AutoStart: SyncPath updates moved exe path once");

            Check((string)InvokeStatic(autoType, "ExeOf", @"""C:\A B\Tyg.exe"" --x") == @"C:\A B\Tyg.exe" &&
                  (string)InvokeStatic(autoType, "ExeOf", @"C:\Apps\Tyg.exe --x") == @"C:\Apps\Tyg.exe",
                "AutoStart: ExeOf reads quoted and bare Run commands");

            string tempExe = Path.Combine(Path.GetTempPath(), "TygAutoStartTest_" + Guid.NewGuid().ToString("N") + ".exe");
            string liveExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "notepad.exe");
            try
            {
                File.WriteAllText(tempExe, "");
                // A test copy in %TEMP% never takes the entry
                bool tookTemp = (bool)InvokeStatic(autoType, "SyncPath", tempExe, runPath, appPath);
                Check(!tookTemp && (string)InvokeStatic(autoType, "Command", runPath) == @"""D:\Moved\Tyg.exe""",
                    "AutoStart: SyncPath ignores a copy running from %TEMP%");

                // The registered exe still exists: a second copy elsewhere leaves it alone
                InvokeStatic(autoType, "SetEnabled", true, liveExe, runPath, appPath);
                bool stole = (bool)InvokeStatic(autoType, "SyncPath", @"E:\Copy\Tyg.exe", runPath, appPath);
                Check(!stole && (string)InvokeStatic(autoType, "Command", runPath) == "\"" + liveExe + "\"",
                    "AutoStart: SyncPath keeps an entry whose exe still exists");

                // Registered in %TEMP%: the real copy takes it back even though the temp file exists
                InvokeStatic(autoType, "SetEnabled", true, tempExe, runPath, appPath);
                bool rescued = (bool)InvokeStatic(autoType, "SyncPath", @"D:\Moved\Tyg.exe", runPath, appPath);
                Check(rescued && (string)InvokeStatic(autoType, "Command", runPath) == @"""D:\Moved\Tyg.exe""",
                    "AutoStart: SyncPath moves an entry off %TEMP% to the real copy");
            }
            finally { try { File.Delete(tempExe); } catch (Exception) { } }

            using (var appKey = Registry.CurrentUser.CreateSubKey(appPath))
                appKey.SetValue("Tyg", new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }, RegistryValueKind.Binary);
            bool skippedWhenBlocked = !(bool)InvokeStatic(autoType, "SyncPath", @"E:\Other\Tyg.exe", runPath, appPath);
            Check(!(bool)InvokeStatic(autoType, "GetEnabled", runPath, appPath) &&
                  (bool)InvokeStatic(autoType, "BlockedByWindows", runPath, appPath) &&
                  skippedWhenBlocked,
                "AutoStart: detects Windows StartupApproved block and skips SyncPath");

            InvokeStatic(autoType, "SetEnabled", true, @"D:\Moved\Tyg.exe", runPath, appPath);
            Check((bool)InvokeStatic(autoType, "GetEnabled", runPath, appPath) &&
                  !(bool)InvokeStatic(autoType, "BlockedByWindows", runPath, appPath),
                "AutoStart: SetEnabled clears Windows StartupApproved block");

            InvokeStatic(autoType, "SetEnabled", false, null, runPath, appPath);
            Check((string)InvokeStatic(autoType, "Command", runPath) == null &&
                  !(bool)InvokeStatic(autoType, "GetEnabled", runPath, appPath),
                "AutoStart: SetEnabled(false) removes startup entries cleanly");
        }
        finally
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(subRoot, false); } catch (Exception) { }
        }
    }

    static void TestTelemetry(Assembly asm)
    {
        Console.WriteLine("--- Telemetry ---");
        var statsType = asm.GetType("Tyg.SystemStats", true);
        var stats = Activator.CreateInstance(statsType);

        Invoke(stats, "Sample", true, true);
        Thread.Sleep(250);
        Invoke(stats, "Sample", true, true);

        int cpu = Field<int>(stats, "CpuPct");
        int ram = Field<int>(stats, "RamPct");
        double ramUsed = Field<double>(stats, "RamUsedGb");
        double ramTotal = Field<double>(stats, "RamTotalGb");
        int gpu = Field<int>(stats, "GpuPct");
        Check(cpu >= 0 && ram > 0 && ramUsed > 0 && ramTotal > 0, "Telemetry: CPU and RAM GB valid");
        Check(gpu >= -1 && gpu <= 100, "Telemetry: GPU range safe on both hardware and VM");

        string pairCompact = (string)InvokeStatic(statsType, "FormatRamPair", 14.14, 15.98, true);
        string pairFull = (string)InvokeStatic(statsType, "FormatRamPair", 14.14, 15.98, false);
        Check(pairCompact == "14,1/16G" && pairFull == "14,1 / 16 GB", "Telemetry: FormatRamPair compact and full");

        string missingMap = "TygTestRtssMissing_" + Guid.NewGuid().ToString("N");
        Invoke(stats, "SampleFps", null, missingMap, true);
        Check(Field<int>(stats, "RtssFps") == -1, "Telemetry: missing RTSS falls back to -1");

        string liveMap = "TygTestRtssLive_" + Guid.NewGuid().ToString("N");
        using (var mmf = MemoryMappedFile.CreateNew(liveMap, 4096))
        using (var acc = mmf.CreateViewAccessor(0, 4096, MemoryMappedFileAccess.ReadWrite))
        {
            acc.Write(0, (uint)0x53535452);
            acc.Write(4, (uint)0x0002000E);
            acc.Write(8, (uint)284);
            acc.Write(12, (uint)20);
            acc.Write(16, (uint)1);
            uint now = unchecked((uint)Environment.TickCount);
            long s0 = 20;
            acc.Write(s0 + 0, (uint)Process.GetCurrentProcess().Id);
            byte[] pathBytes = Encoding.Default.GetBytes("C:\\Games\\EldenRing.exe\0");
            acc.WriteArray(s0 + 4, pathBytes, 0, Math.Min(pathBytes.Length, 260));
            acc.Write(s0 + 268, unchecked(now - 1000));
            acc.Write(s0 + 272, now);
            acc.Write(s0 + 276, (uint)144);
            acc.Write(s0 + 280, (uint)6944);

            Invoke(stats, "SampleFps", null, liveMap, true);
            Check(Field<int>(stats, "RtssFps") == 144 &&
                  Math.Abs(Field<double>(stats, "FrameTimeMs") - 6.944) < 0.01 &&
                  Field<string>(stats, "RtssApp") == "EldenRing",
                "Telemetry: RTSS shared memory live slot parsed");

            acc.Write(s0 + 272, unchecked(now - 5000));
            Invoke(stats, "SampleFps", null, liveMap, true);
            Check(Field<int>(stats, "RtssFps") == -1, "Telemetry: expired RTSS slot rejected");
        }

        var islandType = asm.GetType("Tyg.Island", true);
        var ids = (string[])islandType.GetField("DockWidgetIds", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        var names = (string[])islandType.GetField("DockWidgetNames", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        Check(ids.Length == names.Length && Array.IndexOf(ids, "temp") >= 0, "Telemetry: DockWidgetIds/Names count parity");
        Check(!(bool)InvokeStatic(islandType, "DockWidgetDefault", "temp"), "Thermal: Dock temperature widget is opt-in");
        var slotIds = (string[])islandType.GetField("SlotIds", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        var slotNames = (string[])islandType.GetField("SlotNames", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        Check(slotIds.Length == slotNames.Length && Array.IndexOf(slotIds, "temp") >= 0, "Thermal: idle slot offers laptop temperature");
        Check((bool)InvokeStatic(islandType, "IsPortable", "bar.temp") && (bool)InvokeStatic(islandType, "IsPortable", "dockbar.w.temp") &&
              (bool)InvokeStatic(islandType, "IsPortable", "temp.warn") && (bool)InvokeStatic(islandType, "IsPortable", "temp.unit") &&
              (bool)InvokeStatic(islandType, "IsPortable", "temp.limit") && (bool)InvokeStatic(islandType, "IsPortable", "temp.cooldown") &&
              (bool)InvokeStatic(islandType, "IsPortable", "temp.sound"), "Thermal: temperature settings are portable");

        var thermalType = asm.GetType("Tyg.Thermal", true);
        var fahr = thermalType.GetField("Fahrenheit", BindingFlags.Public | BindingFlags.Static);
        fahr.SetValue(null, false);
        bool celsiusOk = (string)InvokeStatic(thermalType, "Format", 78.4) == "78°C" && (string)InvokeStatic(thermalType, "Format", double.NaN) == "–";
        fahr.SetValue(null, true);
        bool fahrOk = (string)InvokeStatic(thermalType, "Format", 100.0) == "212°F" && (int)InvokeStatic(thermalType, "Shown", 85.0) == 185;
        fahr.SetValue(null, false);
        Check(celsiusOk && fahrOk, "Thermal: Celsius and Fahrenheit formatting");

        var thermal = Activator.CreateInstance(thermalType, true);
        Invoke(thermal, "Sample", false);
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (Field<DateTime>(thermal, "ReadUtc") == DateTime.MinValue && DateTime.UtcNow < deadline) System.Threading.Thread.Sleep(50);
        bool any = GetProp<bool>(thermal, "Any");
        double main = GetProp<double>(thermal, "MainC");
        Check(Field<DateTime>(thermal, "ReadUtc") != DateTime.MinValue && (!any || (main > 5 && main < 125)), "Thermal: live read completes without Admin; value sane when present");
        Console.WriteLine("  thermal: " + (any ? main.ToString("0.0") + " C via " + Field<string>(thermal, "CpuFrom") + Field<string>(thermal, "GpuFrom") : "no sensor"));
        ((IDisposable)thermal).Dispose();
        ((IDisposable)stats).Dispose();
    }

    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

    static void TestNativeOsd(Assembly asm)
    {
        Console.WriteLine("--- Windows brightness pop-up ---");
        var osd = asm.GetType("Tyg.NativeOsd", true);
        const string host = "XamlExplorerHostIslandWindow";
        var screen = new Rectangle(0, 0, 1280, 800);
        Func<string, int, int, Rectangle, Rectangle, bool> looks = (cls, title, ex, win, scr) => (bool)InvokeStatic(osd, "Looks", cls, title, ex, win, scr);
        // As measured on Windows 11 at 150%: shown at 169x61, grown to 235x63, centred above the taskbar
        Check(looks(host, 0, 0x8200088, new Rectangle(555, 691, 169, 61), screen) && looks(host, 0, 0x8200088, new Rectangle(523, 689, 235, 63), screen),
              "Brightness pop-up: explorer's untitled flyout low in the centre is the pop-up");
        Check(looks(host, 0, 0x8200088, new Rectangle(1280 + 795, 980, 330, 80), new Rectangle(1280, 0, 1920, 1080)),
              "Brightness pop-up: found on a second screen too");
        Check(!looks(host, 14, 0x200088, screen, screen), "Brightness pop-up: Task Switching is left alone");
        Check(!looks("Shell_TrayWnd", 0, 0x8200088, new Rectangle(523, 689, 235, 63), screen) && !looks(host, 3, 0x8200088, new Rectangle(523, 689, 235, 63), screen),
              "Brightness pop-up: other classes and titled windows are left alone");
        Check(!looks(host, 0, 0x200088, new Rectangle(523, 689, 235, 63), screen) && !looks(host, 0, 0x8000080, new Rectangle(523, 689, 235, 63), screen),
              "Brightness pop-up: windows that take focus or sit below others are left alone");
        Check(!looks(host, 0, 0x8200088, new Rectangle(523, 40, 235, 63), screen) && !looks(host, 0, 0x8200088, new Rectangle(900, 689, 235, 63), screen)
              && !looks(host, 0, 0x8200088, new Rectangle(240, 420, 800, 340), screen) && !looks(host, 0, 0x8200088, Rectangle.Empty, screen),
              "Brightness pop-up: flyouts up top, off centre, large or empty are left alone");
        // Live: a window of this process is never taken for explorer's
        using (var f = new Form { ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(523, 689, 235, 63) })
            Check(!(bool)InvokeStatic(osd, "Is", f.Handle), "Brightness pop-up: windows outside explorer are never hidden");
        var islandType = asm.GetType("Tyg.Island", true);
        Check((bool)InvokeStatic(islandType, "IsPortable", "osd.hide"), "Brightness pop-up: setting is portable");
        Check(islandType.GetMethod("ApplyNativeOsd") != null && islandType.GetMethod("StopNativeOsd", BindingFlags.Instance | BindingFlags.NonPublic) != null,
              "Brightness pop-up: the hook follows the setting and stops with the island");
    }

    static void TestLyricTiming(Assembly asm)
    {
        Console.WriteLine("--- Lyric timing ---");
        var islandType = asm.GetType("Tyg.Island", true);
        Func<double, bool, double, double> wait = (w, deadline, power) => (double)InvokeStatic(islandType, "PowerWait", w, deadline, power);
        Check(Math.Abs(wait(4.0, true, 1.5) - 4.0) < 1e-9 && Math.Abs(wait(0.8, true, 1.5) - 0.8) < 1e-9,
              "Lyric timing: battery saver never pushes a line due in 4 s to 6 s");
        Check(Math.Abs(wait(1 / 60.0, true, 1.5) - 1.5 / 60) < 1e-9 && Math.Abs(wait(1.0, false, 1.5) - 1.5) < 1e-9,
              "Lyric timing: battery saver still slows frame rates and periodic ticks");
        Check(Math.Abs(wait(4.0, true, 1) - 4.0) < 1e-9 && Math.Abs(wait(1 / 60.0, false, 1) - 1 / 60.0) < 1e-9,
              "Lyric timing: without battery saver waits are untouched");

        var infoType = asm.GetType("Tyg.MediaInfo", true);
        var media = asm.GetType("Tyg.MediaService", true);
        var now = DateTime.UtcNow;
        Func<double, object> at = pos =>
        {
            var m = Activator.CreateInstance(infoType);
            infoType.GetField("Present").SetValue(m, true);
            infoType.GetField("Playing").SetValue(m, true);
            infoType.GetField("Key").SetValue(m, "Lagu|Penyanyi|Spotify");
            infoType.GetField("DurationMs").SetValue(m, 200000.0);
            infoType.GetField("PositionMs").SetValue(m, pos);
            infoType.GetField("PositionAtUtc").SetValue(m, now);
            return m;
        };
        Func<object, object, bool> differs = (a, b) => (bool)InvokeStatic(media, "Differs", a, b);
        Check(differs(at(60000), at(60400)) && differs(at(60000), at(59600)),
              "Lyric timing: a 0.4 s correction from the player reaches the lyrics");
        Check(!differs(at(60000), at(60100)), "Lyric timing: tiny jitter does not wake the island");
    }

    static void TestVolumeKeys(Assembly asm)
    {
        Console.WriteLine("--- Volume keys ---");
        var islandType = asm.GetType("Tyg.Island", true);
        Func<uint, int?> step = vk => (int?)InvokeStatic(islandType, "VolumeKeyStep", vk);
        Check(step(0xAF) == 1 && step(0xAE) == -1 && step(0xAD) == 0 && step(0x41) == null && step(0xB3) == null,
              "Volume keys: up, down and mute map to a step; other keys and media keys do not");
        Func<uint, bool, bool, bool> takes = (vk, ready, shown) => (bool)InvokeStatic(islandType, "TakesVolumeKey", vk, ready, shown);
        Check(takes(0xAF, true, true) && takes(0xAD, true, true), "Volume keys: taken while the island can show the change");
        Check(!takes(0xAF, false, true) && !takes(0xAE, true, false) && !takes(0x41, true, true),
              "Volume keys: left to Windows without a speaker or with the island out of sight");
        Check((bool)InvokeStatic(islandType, "IsPortable", "keys.volume"), "Volume keys: setting is portable");
        var watcher = asm.GetType("Tyg.VolumeWatcher", true);
        Check(watcher.GetMethod("Step", new[] { typeof(int) }) != null && watcher.GetProperty("Ready") != null, "Volume keys: watcher steps the speaker and says when it can");

        // Live hook on F24, which nothing uses: a vendor tool's injected key is seen only when asked for
        var keyThread = asm.GetType("Tyg.KeyThread", true);
        var filterType = keyThread.GetNestedType("Filter", BindingFlags.Public | BindingFlags.NonPublic);
        foreach (bool injected in new[] { true, false })
        {
            int seen = 0;
            Func<uint, bool, bool> fn = (vk, up) => { if (vk != 0x87) return false; Interlocked.Increment(ref seen); return true; };
            var filter = Delegate.CreateDelegate(filterType, fn.Target, fn.Method);
            var kt = Activator.CreateInstance(keyThread, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { "verify keys", filter, injected }, null);
            keyThread.GetMethod("Start").Invoke(kt, null);
            keybd_event(0x87, 0, 0, IntPtr.Zero);
            keybd_event(0x87, 0, 2, IntPtr.Zero);
            var until = DateTime.UtcNow.AddSeconds(2);
            while (seen < 2 && DateTime.UtcNow < until) Thread.Sleep(20);
            if (!injected) Thread.Sleep(200);
            keyThread.GetMethod("Stop").Invoke(kt, null);
            Check(injected ? seen == 2 : seen == 0, injected ? "Volume keys: hook takes injected keys when asked" : "Volume keys: other hooks still skip injected keys");
        }
    }

    // Leaving the island: the shrink glides in instead of wobbling past its size
    static void TestIslandMotion(Assembly asm)
    {
        Console.WriteLine("--- Island motion ---");
        var islandType = asm.GetType("Tyg.Island", true);
        Func<bool, bool, float> zeta = (mini, growing) => (float)InvokeStatic(islandType, "ShrinkDamping", mini, growing);
        Check(zeta(false, true) < 0.8f && zeta(false, false) >= 0.9f && zeta(true, false) >= 0.9f,
              "Island: grows with a little bounce, shrinks back without one");
        // Simulated panel collapse 460 -> 200 at the shrink tuning
        double k = 190, d = 2 * zeta(false, false) * Math.Sqrt(k), x = 460, v = 0, low = 460;
        for (int i = 0; i < 1000; i++) { double a = k * (200 - x) - d * v; v += a * 0.002; x += v * 0.002; low = Math.Min(low, x); }
        Check(200 - low < 1.0, "Island: panel collapse overshoots by under a pixel");
    }

    // The charging bolt was drawn in the background color, so it vanished over an empty battery
    static void TestBatteryBolt(Assembly asm)
    {
        Console.WriteLine("--- Battery bolt ---");
        var toneT = asm.GetType("Tyg.Tone", true);
        var painterT = asm.GetType("Tyg.Painter", true);
        Func<string, float, int> boltLight = (toneName, level) =>
        {
            var tone = toneT.GetMethod(toneName, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
            var bg = (Color)toneT.GetField("Bg").GetValue(tone);
            var text = (Color)toneT.GetField("Text").GetValue(tone);
            using (var bmp = new Bitmap(48, 30))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(bg);
                var p = Activator.CreateInstance(painterT, true);
                painterT.GetField("G").SetValue(p, g);
                painterT.GetField("T").SetValue(p, tone);
                painterT.GetMethod("Battery").Invoke(p, new object[] { 6f, 15f, level, text, true });
                // Brightness on the bolt's middle stroke, against the background's
                int best = -1;
                int bgL = (int)(bg.GetBrightness() * 255);
                for (int y = 13; y <= 17; y++)
                    for (int x = 18; x <= 22; x++)
                    {
                        int l = (int)(bmp.GetPixel(x, y).GetBrightness() * 255);
                        if (best < 0 || Math.Abs(l - bgL) > Math.Abs(best - bgL)) best = l;
                    }
                return Math.Abs(best - bgL);
            }
        };
        Check(boltLight("Dark", 0.1f) > 120 && boltLight("Paper", 0.1f) > 120, "Battery: charging bolt stands out over a nearly empty battery, dark and light");
        Check(boltLight("Dark", 0.95f) > 60 && boltLight("Paper", 0.95f) > 60, "Battery: charging bolt stays cut out of a full bar");
    }

    static void TestWinXMenu(Assembly asm)
    {
        Console.WriteLine("--- Win+X menu ---");
        var power = asm.GetType("Tyg.SessionPower", true);
        Func<bool, int?, int?, bool> shows = (allowed, policy, ticked) => (bool)InvokeStatic(power, "ShowsHibernateFor", allowed, policy, ticked);
        Check(shows(true, null, 1) && shows(true, 1, 0) && !shows(true, null, null) && !shows(true, 0, 1) && !shows(false, 1, 1),
              "Win+X: Hibernate shows only when hibernation is on and ticked in Power Options (policy wins)");
        bool live = (bool)power.GetProperty("ShowsHibernate").GetValue(null, null);
        Check(true, "Win+X: hibernate check reads this PC without error");
        Console.WriteLine("  hibernate in power menu here: " + live);

        var keys = asm.GetType("Tyg.MenuKeys", true);
        var menu = (ContextMenuStrip)Activator.CreateInstance(asm.GetType("Tyg.KeyMenu", true), true);
        string clicked = "";
        // Set is generic: call it through the closed method
        var set = keys.GetMethod("Set").MakeGenericMethod(typeof(ToolStripMenuItem));
        Func<string, char, ToolStripMenuItem> keyed = (text, key) => (ToolStripMenuItem)set.Invoke(null, new object[] { new ToolStripMenuItem(text, null, delegate { clicked += key; }), key });
        menu.Items.Add(keyed("Terminal", 'i'));
        var sub = keyed("Matikan atau keluar", 'U');
        sub.DropDownItems.Add(keyed("Matikan", 'U'));
        sub.DropDownItems.Add(keyed("Hibernasi", 'H'));
        menu.Items.Add(sub);
        Func<Keys, object> find = k => InvokeStatic(keys, "Find", menu.Items, k);
        Check(find(Keys.I) == menu.Items[0] && find(Keys.U) == sub && sub.ShortcutKeyDisplayString == "U" && menu.Items[0].Tag is char && (char)menu.Items[0].Tag == 'I',
              "Win+X: letters find their item, case-free, and show at the right");
        Check(find(Keys.U | Keys.Shift) == null && find(Keys.Q) == null && find(Keys.F24) == null, "Win+X: other keys and Shift+letter stay with the menu");
        Check((bool)InvokeStatic(keys, "Press", menu, Keys.I) && clicked == "i", "Win+X: a letter runs its item");
        Check(InvokeStatic(keys, "Find", sub.DropDownItems, Keys.H) == sub.DropDownItems[1], "Win+X: letters work inside the power submenu (U, then H)");
        menu.Dispose();
    }

    static void TestNotes(Assembly asm, string expectedTygDir)
    {
        Console.WriteLine("--- Notes ---");
        var settingsType = asm.GetType("Tyg.Settings", true);
        string actualDir = (string)settingsType.GetField("Dir", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        bool testMode = (bool)settingsType.GetProperty("TestMode", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
        Check(testMode && string.Equals(Path.GetFullPath(actualDir), Path.GetFullPath(expectedTygDir), StringComparison.OrdinalIgnoreCase),
            "Notes: Settings.Dir isolated inside temporary TYG_DIR");

        var inkType = asm.GetType("Tyg.Ink", true);
        inkType.GetMethod("Init", BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        inkType.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static).Invoke(null, new object[] { false });

        var islandType = asm.GetType("Tyg.Island", true);
        var noteBoxType = asm.GetType("Tyg.Island+NoteBox", true);
        var settings = Activator.CreateInstance(settingsType);
        var island = FormatterServices.GetUninitializedObject(islandType);
        SetField(island, "settings", settings);
        SetField(island, "shelf", Activator.CreateInstance(typeof(List<>).MakeGenericType(asm.GetType("Tyg.ShelfItem", true))));
        SetField(island, "toastTimer", new System.Windows.Forms.Timer());

        var box = (Form)Activator.CreateInstance(noteBoxType, island, new List<string> { "rak" }, "rak");
        box.StartPosition = FormStartPosition.Manual;
        box.Location = new Point(-2000, -2000);
        var h = box.Handle;
        Invoke(box, "Relayout");
        Check(GetProp<int>(box, "RowCount") == 0, "Notes: starts empty in clean TYG_DIR");

        Invoke(box, "Commit");
        Check(GetProp<int>(box, "RowCount") == 0 && GetProp<string>(box, "CurrentStatus") == "Ketik catatan terlebih dahulu",
            "Notes: empty Commit warns without saving");

        Field<TextBox>(box, "box").Text = "Catatan pertama";
        Invoke(box, "Commit");
        Check(GetProp<int>(box, "RowCount") == 1 && GetProp<string>(box, "CurrentStatus") == "Tersimpan",
            "Notes: Commit saves first note");

        Invoke(island, "SaveNote", "Catatan kedua\nBaris dua", "rak", false);
        Invoke(island, "SaveNote", "Catatan ketiga multi baris untuk pengujian render NoteBox.", "rak", false);
        Invoke(box, "RefreshNotes", false);
        Check(GetProp<int>(box, "RowCount") == 3 && (int)Invoke(island, "NotesCount") == 3,
            "Notes: RefreshNotes shows all 3 entries newest-first");

        using (var bmp = RenderBox(box)) Check(bmp.Width > 0 && bmp.Height > 0, "Notes: offscreen render succeeds");

        var entries = Field<object>(box, "entries");
        var itemProp = entries.GetType().GetProperty("Item");
        Invoke(box, "DeleteEntry", itemProp.GetValue(entries, new object[] { 1 }));
        Check(GetProp<int>(box, "RowCount") == 2 && GetProp<string>(box, "CurrentStatus") == "Catatan dihapus",
            "Notes: DeleteEntry deletes selected note and updates status");

        box.Dispose();
    }

    static Bitmap RenderBox(Form box)
    {
        var bmp = new Bitmap(box.Width, box.Height);
        using (var g = Graphics.FromImage(bmp))
        {
            Invoke(box, "OnPaintBackground", new PaintEventArgs(g, new Rectangle(0, 0, box.Width, box.Height)));
            var seg = Field<Control>(box, "seg");
            foreach (Control c in box.Controls)
            {
                if (c == seg || c.Width <= 0 || c.Height <= 0 || c is TextBox) continue;
                using (var sub = new Bitmap(c.Width, c.Height))
                using (var sg = Graphics.FromImage(sub))
                {
                    if (!(c is Button)) Invoke(c, "OnPaintBackground", new PaintEventArgs(sg, new Rectangle(0, 0, c.Width, c.Height)));
                    Invoke(c, "OnPaint", new PaintEventArgs(sg, new Rectangle(0, 0, c.Width, c.Height)));
                    g.DrawImage(sub, c.Left, c.Top);
                }
            }
        }
        return bmp;
    }

    static void TestTopBarAndSettings(Assembly asm)
    {
        Console.WriteLine("--- TopBar & Settings ---");
        var islandType = asm.GetType("Tyg.Island", true);
        var settingsType = asm.GetType("Tyg.Settings", true);
        var dockType = asm.GetType("Tyg.Island+DockWindow", true);
        var topBarType = asm.GetType("Tyg.Island+TopBar", true);
        var statsType = asm.GetType("Tyg.SystemStats", true);
        var inkType = asm.GetType("Tyg.Ink", true);
        var painterType = asm.GetType("Tyg.Painter", true);

        var settings = Activator.CreateInstance(settingsType);
        var island = FormatterServices.GetUninitializedObject(islandType);
        SetField(island, "settings", settings);

        Invoke(settings, "Set", "desk", (object)"bar");
        Invoke(settings, "Set", "dockbar.w.system", (object)true);
        Invoke(settings, "Set", "dockbar.w.gpu", (object)true);
        Invoke(settings, "Set", "dockbar.w.fps", (object)true);
        Invoke(settings, "Set", "dockbar.topwidgets", (object)false);
        Invoke(settings, "Set", "bar.system", (object)false);
        Invoke(settings, "Set", "bar.gpu", (object)false);
        Invoke(settings, "Set", "bar.fps", (object)false);
        Check(!GetProp<bool>(island, "DockWidgetsShown") && !GetProp<bool>(island, "WantsSystem") && !GetProp<bool>(island, "WantsGpu") && !GetProp<bool>(island, "WantsFps"),
            "TopBar matrix: Bar defaults hide Dock widgets");

        Invoke(settings, "Set", "bar.system", (object)true);
        Invoke(settings, "Set", "bar.fps", (object)true);
        Check(GetProp<bool>(island, "WantsSystem") && !GetProp<bool>(island, "WantsGpu") && GetProp<bool>(island, "WantsFps"),
            "TopBar matrix: bar.* flags control Wants*");

        Invoke(settings, "Set", "bar.system", (object)false);
        Invoke(settings, "Set", "bar.fps", (object)false);
        Invoke(settings, "Set", "dockbar.topwidgets", (object)true);
        Check(GetProp<bool>(island, "DockWidgetsShown") && GetProp<bool>(island, "WantsSystem") && GetProp<bool>(island, "WantsGpu") && GetProp<bool>(island, "WantsFps"),
            "TopBar matrix: dockbar.topwidgets=1 shows Dock widgets in Bar mode");

        Invoke(settings, "Set", "desk", (object)"biasa");
        Invoke(settings, "Set", "dockbar.topwidgets", (object)false);
        Check(GetProp<bool>(island, "DockWidgetsShown"), "TopBar matrix: Biasa shows Dock widgets");

        var theme = inkType.GetField("Base", BindingFlags.Public | BindingFlags.Static).GetValue(null);
        var stats = Activator.CreateInstance(statsType);
        SetField(stats, "CpuPct", 24);
        SetField(stats, "RamPct", 88);
        SetField(stats, "RamUsedGb", 14.1);
        SetField(stats, "RamTotalGb", 16.0);
        SetField(stats, "GpuPct", 95);
        SetField(stats, "DisplayHz", 60);
        SetField(stats, "DisplayW", 1920);
        SetField(stats, "DisplayH", 1200);
        SetField(stats, "RtssFps", -1);

        var dock = FormatterServices.GetUninitializedObject(dockType);
        SetField(dock, "sysStats", stats);
        SetField(dock, "netDown", 2457600.0);
        SetField(dock, "netUp", 327680.0);

        using (var bmp = new Bitmap(680, 40))
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var painter = Activator.CreateInstance(painterType);
            SetField(painter, "G", g);
            SetField(painter, "T", theme);
            SetField(dock, "p", painter);

            var topBar = FormatterServices.GetUninitializedObject(topBarType);
            SetField(topBar, "g", g);
            SetField(topBar, "p", painter);
            SetField(topBar, "isle", island);
            SetField(topBar, "dock", dock);
            SetField(topBar, "scale", 1f);
            SetField(topBar, "hits", new List<KeyValuePair<RectangleF, string>>());
            SetField(topBar, "acts", new Dictionary<string, Action>());
            SetField(topBar, "spots", new Dictionary<string, Rectangle>());

            float x = 654f, cy = 17f, minRight = 40f;
            x = (float)Invoke(topBar, "DrawNet", x, cy, 34f);
            x = (float)Invoke(topBar, "DrawFps", x, cy, 34f, minRight);
            x = (float)Invoke(topBar, "DrawGpu", x, cy, 34f, minRight);
            x = (float)Invoke(topBar, "DrawSystem", x, cy, 34f, minRight);
            float guarded = (float)Invoke(topBar, "DrawSystem", x, cy, 34f, x - 10f);
            Check(x < 654f && guarded == x, "TopBar: telemetry draws and respects minRight overflow guard");

            string sysTip = (string)Invoke(dock, "WidgetTip", "w_system");
            string gpuTip = (string)Invoke(dock, "WidgetTip", "w_gpu");
            string fpsTip = (string)Invoke(dock, "WidgetTip", "w_fps");
            Check(sysTip.Contains("14,1 / 16 GB") && gpuTip.Contains("95%") && fpsTip.Contains("60 Hz"),
                "TopBar: WidgetTip formats System, GPU, and FPS/Hz strings");

            // Traffic light dots & ShowMenus / ShowWinBtns flags
            Check(GetProp<bool>(topBar, "ShowWinBtns") && GetProp<bool>(topBar, "ShowMenus"),
                "TopBar: bar.winbtns and bar.menus default to true");
            Invoke(settings, "Set", "bar.menus", (object)false);
            Check(!GetProp<bool>(topBar, "ShowMenus"), "TopBar: bar.menus=false hides text menus");
            Invoke(settings, "Set", "bar.winbtns", (object)false);
            Check(!GetProp<bool>(topBar, "ShowWinBtns"), "TopBar: bar.winbtns=false hides window dots");

            var barActs = Field<Dictionary<string, Action>>(topBar, "acts");
            var barHits = Field<List<KeyValuePair<RectangleF, string>>>(topBar, "hits");
            barActs.Clear();
            barHits.Clear();
            SetField(topBar, "frontH", IntPtr.Zero);
            float endNone = (float)Invoke(topBar, "DrawWinBtns", 44f, cy, 34f, 300f);
            Check(endNone > 44f && barHits.Count == 3 && !barActs.ContainsKey("win:close"),
                "TopBar: DrawWinBtns renders inactive dots with no click actions on Desktop");

            using (var dummy = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), Size = new Size(120, 80) })
            {
                IntPtr dh = dummy.Handle;
                barActs.Clear();
                barHits.Clear();
                SetField(topBar, "frontH", dh);
                SetField(topBar, "hotId", "win:close");
                float endLive = (float)Invoke(topBar, "DrawWinBtns", 44f, cy, 34f, 300f);
                float endClipped = (float)Invoke(topBar, "DrawWinBtns", 280f, cy, 34f, 300f);
                Check(endLive > 44f && endClipped == 280f &&
                      barActs.ContainsKey("win:close") && barActs.ContainsKey("win:min") && barActs.ContainsKey("win:max"),
                    "TopBar: DrawWinBtns binds close/min/max actions for active window and respects maxRight");
            }

            // Verify DockRows UI switches for bar.* actually persist changes into Settings
            var dryField = dockType.GetField("Dry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            bool prevDry = (bool)dryField.GetValue(null);
            dryField.SetValue(null, true);
            try
            {
                var prefsWinType = asm.GetType("Tyg.Island+PrefsWindow", true);
                var kitRowType = asm.GetType("Tyg.KitRow", true);
                var settingsObj = Field<object>(island, "settings");
                Invoke(settingsObj, "Set", "desk", "bar");
                using (var pw = (Form)Activator.CreateInstance(prefsWinType, island))
                {
                    Action<string> cap = delegate { };
                    var rowListType = typeof(List<>).MakeGenericType(kitRowType);
                    var typedList = Activator.CreateInstance(rowListType);
                    var typedAdd = Delegate.CreateDelegate(typeof(Action<>).MakeGenericType(kitRowType), typedList, rowListType.GetMethod("Add"));

                    SetField(pw, "building", false);
                    Invoke(pw, "DockRows", cap, typedAdd);

                    var byTitle = new Dictionary<string, CheckBox>();
                    foreach (var r in (System.Collections.IEnumerable)typedList)
                    {
                        string title = Field<string>(r, "Title");
                        var ctrl = Field<Control>(r, "Field") as CheckBox;
                        if (!string.IsNullOrEmpty(title) && ctrl != null) byTitle[title] = ctrl;
                    }

                    byTitle["Menu aplikasi di bar atas"].Checked = false;
                    byTitle["Tombol jendela macOS"].Checked = false;
                    byTitle["Disk di bar atas"].Checked = false;
                    byTitle["Kecepatan internet di bar atas"].Checked = false;
                    byTitle["Sistem di bar atas"].Checked = true;
                    byTitle["GPU di bar atas"].Checked = true;
                    byTitle["FPS / Layar di bar atas"].Checked = true;

                    Check(!(bool)Invoke(settingsObj, "GetBool", "bar.menus", true) &&
                          !(bool)Invoke(settingsObj, "GetBool", "bar.winbtns", true) &&
                          !(bool)Invoke(settingsObj, "GetBool", "bar.disk", true) &&
                          !(bool)Invoke(settingsObj, "GetBool", "bar.net", true) &&
                          (bool)Invoke(settingsObj, "GetBool", "bar.system", false) &&
                          (bool)Invoke(settingsObj, "GetBool", "bar.gpu", false) &&
                          (bool)Invoke(settingsObj, "GetBool", "bar.fps", false),
                        "TopBar: all 7 bar.* switches in PrefsDock persist toggled values to Settings");
                }
            }
            finally
            {
                dryField.SetValue(null, prevDry);
            }
        }
        ((IDisposable)stats).Dispose();
    }

    static void TestUpdate(Assembly asm)
    {
        Console.WriteLine("--- Update ---");
        var islandType = asm.GetType("Tyg.Island", true);
        var jsonType = asm.GetType("Tyg.Json", true);
        var settingsType = asm.GetType("Tyg.Settings", true);
        var topBarType = asm.GetType("Tyg.Island+TopBar", true);
        var dockType = asm.GetType("Tyg.Island+DockWindow", true);

        // 1. Verify ReadAsset parses valid GitHub Release JSON and rejects tampered URL/digest
        string hex64 = "f9b153fc26ec7eaee436f73993b69938e8eb18956c2d860364ebaf6aea927e0f";
        string okJson = "{\"tag_name\":\"v2.6.5\",\"html_url\":\"https://github.com/andratyg/LiquidIsland/releases/tag/v2.6.5\",\"assets\":[{\"name\":\"Tyg.exe\",\"browser_download_url\":\"https://github.com/andratyg/LiquidIsland/releases/download/v2.6.5/Tyg.exe\",\"digest\":\"sha256:" + hex64 + "\",\"updated_at\":\"2026-12-02T08:52:19Z\"}]}";
        object parsedOk = InvokeStatic(jsonType, "Parse", okJson);
        var readAsset = islandType.GetMethod("ReadAsset", BindingFlags.NonPublic | BindingFlags.Static);
        var argsOk = new object[] { parsedOk, null, null, DateTime.MinValue };
        readAsset.Invoke(null, argsOk);
        Check((string)argsOk[1] == "https://github.com/andratyg/LiquidIsland/releases/download/v2.6.5/Tyg.exe" &&
              (string)argsOk[2] == hex64 && (DateTime)argsOk[3] != DateTime.MinValue,
            "Update: ReadAsset parses valid GitHub release URL, SHA-256 digest, and timestamp");

        string badUrlJson = "{\"assets\":[{\"name\":\"Tyg.exe\",\"browser_download_url\":\"https://evil.example/Tyg.exe\",\"digest\":\"sha256:" + hex64 + "\"}]}";
        var argsBadUrl = new object[] { InvokeStatic(jsonType, "Parse", badUrlJson), null, null, DateTime.MinValue };
        readAsset.Invoke(null, argsBadUrl);
        Check(argsBadUrl[1] == null && argsBadUrl[2] == null, "Update: ReadAsset rejects non-repo download URL");

        string badDigestJson = "{\"assets\":[{\"name\":\"Tyg.exe\",\"browser_download_url\":\"https://github.com/andratyg/LiquidIsland/releases/download/v2.6.5/Tyg.exe\",\"digest\":\"sha256:short\"}]}";
        var argsBadDigest = new object[] { InvokeStatic(jsonType, "Parse", badDigestJson), null, null, DateTime.MinValue };
        readAsset.Invoke(null, argsBadDigest);
        Check(argsBadDigest[1] == null && argsBadDigest[2] == null, "Update: ReadAsset rejects invalid SHA-256 digest");

        // 2. Verify UpdateText states on uninitialized Island
        var settings = Activator.CreateInstance(settingsType);
        var island = FormatterServices.GetUninitializedObject(islandType);
        SetField(island, "settings", settings);
        Check((string)Invoke(island, "UpdateText") == "Dicocokkan lewat SHA-256 dengan rilis di GitHub",
            "Update: initial UpdateText string matches");
        SetField(island, "newVersion", "2.6.5.1");
        Check((string)Invoke(island, "UpdateText") == "Tyg 2.6.5.1 tersedia",
            "Update: UpdateText announces new version");

        // 3. Verify TopBar does not pre-dispose on Close() or throw ObjectDisposedException on Shutdown()
        var dryField = dockType.GetField("Dry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        bool prevDry = (bool)dryField.GetValue(null);
        dryField.SetValue(null, true);
        try
        {
            var netType = asm.GetType("Tyg.NetWatcher", true);
            var diskType = asm.GetType("Tyg.SystemStats+Disk", true);
            SetField(island, "monitorPx", new Rectangle(0, 0, 800, 600));
            SetField(island, "net", Activator.CreateInstance(netType));
            SetField(island, "vol", 0.5f);

            var dock = FormatterServices.GetUninitializedObject(dockType);
            SetField(dock, "disks", Array.CreateInstance(diskType, 0));
            SetField(dock, "netDown", -1.0);

            var bar = (Form)Activator.CreateInstance(topBarType, island, dock);
            SetField(bar, "registered", true);
            var h = bar.Handle;
            bar.Close();
            Check(!bar.IsDisposed, "Update: Close() ignores non-Shutdown close on TopBar");

            bar.Dispose();
            Invoke(bar, "Shutdown");
            Check(!Field<bool>(bar, "registered"), "Update: TopBar.Shutdown after Dispose does not throw and resets registered");

            // 4. Verify ParseRelease and ChooseInstallTarget upgrade stale cached release to newer release
            string newerJson = "{\"tag_name\":\"v2.6.6.2\",\"html_url\":\"https://github.com/andratyg/LiquidIsland/releases/tag/v2.6.6.2\",\"assets\":[{\"name\":\"Tyg.exe\",\"browser_download_url\":\"https://github.com/andratyg/LiquidIsland/releases/download/v2.6.6.2/Tyg.exe\",\"digest\":\"sha256:" + hex64 + "\",\"updated_at\":\"2026-12-02T15:10:00Z\"}]}";
            object cachedRel = InvokeStatic(islandType, "ParseRelease", okJson, "2.6.4", hex64, DateTime.MinValue);
            object freshRel = InvokeStatic(islandType, "ParseRelease", newerJson, "2.6.4", hex64, DateTime.MinValue);
            object pickedFresh = InvokeStatic(islandType, "ChooseInstallTarget", cachedRel, freshRel);
            object pickedFallback = InvokeStatic(islandType, "ChooseInstallTarget", cachedRel, null);
            Check(pickedFresh != null && Field<string>(pickedFresh, "Tag") == "2.6.6.2" &&
                  pickedFallback != null && Field<string>(pickedFallback, "Tag") == "2.6.5",
                "Update: ChooseInstallTarget prefers fresh latest release and falls back to cached release");
        }
        finally
        {
            dryField.SetValue(null, prevDry);
        }
    }

    static void TestAltTab(Assembly asm)
    {
        Console.WriteLine("--- Alt+Tab ---");
        var watchType = asm.GetType("Tyg.AppWatch", true);
        var winType = asm.GetType("Tyg.DockWin", true);
        var hostType = asm.GetType("Tyg.Island+AltTabHost", true);
        var keyType = asm.GetType("Tyg.AltTabKey", true);
        var itemType = asm.GetType("Tyg.AltTabItem", true);
        var cardType = asm.GetType("Tyg.Island+AltTabCard", true);
        var dictParkType = asm.GetType("Tyg.DesktopPark", true);
        var startKeyType = asm.GetType("Tyg.StartKey", true);
        var islandType = asm.GetType("Tyg.Island", true);
        var settingsType = asm.GetType("Tyg.Settings", true);
        var dockType = asm.GetType("Tyg.Island+DockWindow", true);

        // 1. Per-window MRU ordering keeps 2 Chrome windows as 2 distinct cards
        var w1 = Activator.CreateInstance(winType);
        SetField(w1, "H", new IntPtr(101));
        SetField(w1, "Exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        SetField(w1, "Title", "GitHub - Google Chrome");
        SetField(w1, "Used", 10L);
        SetField(w1, "Seen", 1L);

        var w2 = Activator.CreateInstance(winType);
        SetField(w2, "H", new IntPtr(102));
        SetField(w2, "Exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe");
        SetField(w2, "Title", "Docs - Google Chrome");
        SetField(w2, "Used", 30L);
        SetField(w2, "Seen", 2L);

        var w3 = Activator.CreateInstance(winType);
        SetField(w3, "H", new IntPtr(103));
        SetField(w3, "Exe", @"C:\Windows\notepad.exe");
        SetField(w3, "Title", "notes.txt - Notepad");
        SetField(w3, "Used", 20L);
        SetField(w3, "Seen", 3L);

        var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(winType));
        list.Add(w1);
        list.Add(w2);
        list.Add(w3);
        InvokeStatic(watchType, "SortSwitchOrder", list, new IntPtr(102));
        Check(list.Count == 3 &&
              Field<IntPtr>(list[0], "H") == new IntPtr(102) &&
              Field<IntPtr>(list[1], "H") == new IntPtr(103) &&
              Field<IntPtr>(list[2], "H") == new IntPtr(101),
            "AltTab: SortSwitchOrder keeps both Chrome windows separate and orders MRU");

        // 2. Initial selection and cyclic index stepping
        Check((int)InvokeStatic(hostType, "InitialIndex", 3, false) == 1 &&
              (int)InvokeStatic(hostType, "InitialIndex", 3, true) == 2 &&
              (int)InvokeStatic(hostType, "InitialIndex", 1, false) == 0 &&
              (int)InvokeStatic(hostType, "StepIndex", 3, 2, 1) == 0 &&
              (int)InvokeStatic(hostType, "StepIndex", 3, 0, -1) == 2,
            "AltTab: InitialIndex and cyclic StepIndex match Alt+Tab behavior");

        // 3. AltTabKey state machine: Alt+Tab, Shift+Tab, Arrows, Esc, Alt release, non-interference
        const int WM_KEYDOWN = 0x100, WM_KEYUP = 0x101, WM_SYSKEYDOWN = 0x104;
        const int VkTab = 0x09, VkReturn = 0x0D, VkEscape = 0x1B, VkLeft = 0x25, VkRight = 0x27, VkLAlt = 0xA4;
        var key = Activator.CreateInstance(keyType);
        var now = DateTime.UtcNow;

        object dAltDown = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkLAlt, 0x20, false, false, false, true, now);
        Check(!Field<bool>(dAltDown, "Swallow") && Field<object>(dAltDown, "Cmd").ToString() == "None",
            "AltTab: pressing Left Alt alone is never swallowed");

        object dAltD = Invoke(key, "OnKey", WM_SYSKEYDOWN, 0x44, 0x20, false, false, false, true, now.AddMilliseconds(5));
        Check(!Field<bool>(dAltD, "Swallow") && Field<object>(dAltD, "Cmd").ToString() == "None",
            "AltTab: Alt+D passes through to browser uninterrupted");

        object dCtrlAltTab = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkTab, 0x20, true, false, false, true, now.AddMilliseconds(8));
        Check(!Field<bool>(dCtrlAltTab, "Swallow") && !GetProp<bool>(key, "MenuOpen"),
            "AltTab: Ctrl+Alt+Tab does not hijack hotkey");

        object dOpen = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkTab, 0x20, false, false, false, true, now.AddMilliseconds(10));
        Check(Field<bool>(dOpen, "Swallow") && Field<object>(dOpen, "Cmd").ToString() == "OpenNext" && GetProp<bool>(key, "MenuOpen"),
            "AltTab: Alt+Tab opens switcher cleanly");

        object dTabUp = Invoke(key, "OnKey", WM_KEYUP, VkTab, 0x20, false, false, false, true, now.AddMilliseconds(25));
        Check(Field<bool>(dTabUp, "Swallow") && Field<object>(dTabUp, "Cmd").ToString() == "None",
            "AltTab: Tab release while switching is swallowed cleanly");

        object dPrev = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkTab, 0x20, false, true, false, true, now.AddMilliseconds(40));
        object dRight = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkRight, 0x20, false, false, false, true, now.AddMilliseconds(50));
        object dLeft = Invoke(key, "OnKey", WM_SYSKEYDOWN, VkLeft, 0x20, false, false, false, true, now.AddMilliseconds(60));
        Check(Field<object>(dPrev, "Cmd").ToString() == "Prev" &&
              Field<object>(dRight, "Cmd").ToString() == "Next" &&
              Field<object>(dLeft, "Cmd").ToString() == "Prev",
            "AltTab: Shift+Tab and arrows navigate switcher items");
        object dUp = Invoke(key, "OnKey", WM_SYSKEYDOWN, 0x26, 0x20, false, false, false, true, now.AddMilliseconds(62));
        object dDown = Invoke(key, "OnKey", WM_SYSKEYDOWN, 0x28, 0x20, false, false, false, true, now.AddMilliseconds(64));
        Check(Field<object>(dUp, "Cmd").ToString() == "Up" && Field<object>(dDown, "Cmd").ToString() == "Down" && Field<bool>(dUp, "Swallow"),
            "AltTab: Up and Down arrows move between rows");

        object dAltUp = Invoke(key, "OnKey", WM_KEYUP, VkLAlt, 0, false, false, false, false, now.AddMilliseconds(80));
        Check(!Field<bool>(dAltUp, "Swallow") && Field<object>(dAltUp, "Cmd").ToString() == "Commit" && !GetProp<bool>(key, "MenuOpen"),
            "AltTab: releasing Alt emits Commit without swallowing Alt KEYUP");

        // Alt+Tab -> Esc cancels without committing
        Invoke(key, "OnKey", WM_SYSKEYDOWN, VkLAlt, 0x20, false, false, false, true, now.AddMilliseconds(100));
        Invoke(key, "OnKey", WM_SYSKEYDOWN, VkTab, 0x20, false, false, false, true, now.AddMilliseconds(110));
        object dEsc = Invoke(key, "OnKey", WM_KEYDOWN, VkEscape, 0, false, false, false, true, now.AddMilliseconds(120));
        Check(Field<bool>(dEsc, "Swallow") && Field<object>(dEsc, "Cmd").ToString() == "Cancel" && !GetProp<bool>(key, "MenuOpen"),
            "AltTab: Esc cancels switcher cleanly");

        // Enter while open commits
        Invoke(key, "OnKey", WM_SYSKEYDOWN, VkTab, 0x20, false, false, false, true, now.AddMilliseconds(130));
        object dEnter = Invoke(key, "OnKey", WM_KEYDOWN, VkReturn, 0, false, false, false, true, now.AddMilliseconds(140));
        Check(Field<bool>(dEnter, "Swallow") && Field<object>(dEnter, "Cmd").ToString() == "Commit" && !GetProp<bool>(key, "MenuOpen"),
            "AltTab: Enter commits selection cleanly");

        // Keeper unpark must NOT swallow Left Alt (0x12)
        var park = FormatterServices.GetUninitializedObject(dictParkType);
        SetField(park, "parked", true);
        bool parkEatAlt = (bool)Invoke(park, "OnKeeperKey", WM_SYSKEYDOWN, new IntPtr(0x12), IntPtr.Zero);
        Check(!parkEatAlt && !Field<bool>(park, "parked"),
            "AltTab: DesktopPark lets Left Alt through while unparking desktop focus");

        var startKey = FormatterServices.GetUninitializedObject(startKeyType);
        SetField(startKey, "parked", true);
        bool skEatAlt = (bool)Invoke(startKey, "OnKeeperKey", WM_SYSKEYDOWN, new IntPtr(0x12), IntPtr.Zero);
        Check(!skEatAlt && !Field<bool>(startKey, "parked"),
            "AltTab: StartKey lets Left Alt through while unparking desktop focus");

        // 4. Dry offscreen AltTabCard layout and rendering (including overflow > 6 cards)
        var dryField = dockType.GetField("Dry", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        bool prevDry = (bool)dryField.GetValue(null);
        dryField.SetValue(null, true);
        try
        {
            var settings = Activator.CreateInstance(settingsType);
            var island = FormatterServices.GetUninitializedObject(islandType);
            SetField(island, "settings", settings);

            var card = (Form)Activator.CreateInstance(cardType, island, null);
            var itemsList = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            for (int i = 0; i < 8; i++)
            {
                var it = Activator.CreateInstance(itemType);
                SetField(it, "Win", i % 2 == 0 ? w1 : w3);
                SetField(it, "Key", "key:" + (i % 2));
                SetField(it, "AppName", i % 2 == 0 ? "Google Chrome" : "Notepad");
                SetField(it, "Title", "Window " + i);
                itemsList.Add(it);
            }
            Invoke(card, "SetupDryLayout", 1920, 1.0f, itemsList, 1);
            Check(GetProp<int>(card, "VisibleCount") == 6 &&
                  GetProp<int>(card, "SelectedIndex") == 1 &&
                  GetProp<float>(card, "CapsuleWidthDip") > 1200f,
                "AltTab: AltTabCard caps visible cards cleanly at 6 and renders offscreen");
            Check(GetProp<int>(card, "VisibleRows") == 2 && GetProp<float>(card, "CapsuleHeightDip") > 2 * 154f,
                "AltTab: more windows than fit in a row wrap down into a second row");
            Invoke(card, "MoveRow", 1);
            bool downOk = GetProp<int>(card, "SelectedIndex") == 7;
            Invoke(card, "MoveRow", -1);
            Check(downOk && GetProp<int>(card, "SelectedIndex") == 1, "AltTab: Down and Up move a row in the grid");
            Invoke(card, "MoveSel", 6);
            Check(GetProp<int>(card, "SelectedIndex") == 7,
                "AltTab: AltTabCard MoveSel updates selection across scrolled overflow cards");

            Func<int, int, int, int, int> rowTarget = (count, cols, cur, dir) => (int)InvokeStatic(cardType, "RowTarget", count, cols, cur, dir);
            Check(rowTarget(8, 6, 1, 1) == 7 && rowTarget(8, 6, 3, 1) == 7 && rowTarget(8, 6, 7, 1) == 7 && rowTarget(8, 6, 7, -1) == 1 &&
                  rowTarget(8, 6, 0, -1) == 0 && rowTarget(13, 6, 11, 1) == 12 && rowTarget(12, 6, 5, 1) == 11,
                "AltTab: row moves land below a gap on the last card, and stop at the top and bottom");
            Check((int)InvokeStatic(cardType, "ColumnsFor", 1536f) == 6 && (int)InvokeStatic(cardType, "ColumnsFor", 600f) == 2 &&
                  (int)InvokeStatic(cardType, "RowsFor", 1080f) == 4 && (int)InvokeStatic(cardType, "RowsFor", 720f) == 3 && (int)InvokeStatic(cardType, "RowsFor", 200f) == 1,
                "AltTab: up to 6 cards a row and 4 rows, fewer on small screens");

            // 30 windows: 5 rows, 4 in view, the rest scroll
            var many = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(itemType));
            for (int i = 0; i < 30; i++)
            {
                var it = Activator.CreateInstance(itemType);
                SetField(it, "Win", w1);
                SetField(it, "Key", "key:" + i);
                SetField(it, "AppName", "App " + i);
                SetField(it, "Title", "Window " + i);
                many.Add(it);
            }
            var bigCard = (Form)Activator.CreateInstance(cardType, island, null);
            Invoke(bigCard, "SetupDryLayout", 1920, 1.0f, many, 0);
            Invoke(bigCard, "SelectAt", 29);
            Check(GetProp<int>(bigCard, "VisibleRows") == 4 && GetProp<int>(bigCard, "SelectedIndex") == 29 && GetProp<float>(bigCard, "CapsuleHeightDip") < 1080f,
                "AltTab: rows past the screen scroll instead of growing the switcher");
            bigCard.Dispose();

            // Stationary cursor during open/rise animation must not overwrite selection
            Point initCursor = Field<Point>(card, "lastCursorScreen");
            Invoke(card, "HandleMouseMoveScreen", initCursor, new Point(30, 50));
            Check(GetProp<int>(card, "SelectedIndex") == 7,
                "AltTab: synthetic mousemove at stationary cursor does not hijack selection");
            Invoke(card, "HandleMouseMoveScreen", new Point(initCursor.X + 20, initCursor.Y + 10), new Point(250, 50));
            Check(GetProp<int>(card, "SelectedIndex") != 7,
                "AltTab: real cursor movement onto another card updates selection");

            // Shared Dock icon must remain valid (undisposed) after AltTabHost.Shutdown
            var dock = FormatterServices.GetUninitializedObject(dockType);
            var sharedBmp = new Bitmap(16, 16);
            var dockIcons = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);
            dockIcons["exe:c:\\program files\\google\\chrome\\application\\chrome.exe"] = sharedBmp;
            SetField(dock, "icons", dockIcons);
            SetField(island, "dockWin", dock);
            var host = Activator.CreateInstance(hostType, island);
            Invoke(host, "EnsureIcon", w1, "exe:c:\\program files\\google\\chrome\\application\\chrome.exe");

            // Grouping modes: Per window (win) keeps 2 Chrome windows; Per app (app) collapses with WinCount=2
            var watchInstance = Activator.CreateInstance(watchType);
            var perWinItems = (System.Collections.IList)Invoke(host, "BuildItems", watchInstance, list, false);
            var perAppItems = (System.Collections.IList)Invoke(host, "BuildItems", watchInstance, list, true);
            Check(perWinItems.Count == 3 && perAppItems.Count == 2 &&
                  Field<int>(perAppItems[0], "WinCount") == 2 &&
                  Field<IntPtr>(Field<object>(perAppItems[0], "Win"), "H") == new IntPtr(102),
                "AltTab: BuildItems supports both Per jendela (3 cards) and Per aplikasi (2 cards with WinCount=2)");

            // Portable export list includes desk, bar.*, dockbar.alttab, dockbar.alttab.group, and dockbar.touchpad
            Check((bool)InvokeStatic(islandType, "IsPortable", "desk") &&
                  (bool)InvokeStatic(islandType, "IsPortable", "dockbar.alttab") &&
                  (bool)InvokeStatic(islandType, "IsPortable", "dockbar.alttab.group") &&
                  (bool)InvokeStatic(islandType, "IsPortable", "dockbar.touchpad") &&
                  (bool)InvokeStatic(islandType, "IsPortable", "bar.menus"),
                "SettingsIO: desk, bar.*, dockbar.alttab, dockbar.alttab.group, and dockbar.touchpad are portable");

            Invoke(host, "Shutdown");
            bool bmpAlive = false;
            try { bmpAlive = sharedBmp.Width == 16; } catch (Exception) { bmpAlive = false; }
            Check(bmpAlive, "AltTab: AltTabHost.Shutdown does not dispose shared DockWindow icons");
            sharedBmp.Dispose();

            Invoke(card, "CloseNow");
            card.Dispose();
        }
        finally
        {
            dryField.SetValue(null, prevDry);
        }
    }

    static void TestTouchpad(Assembly asm)
    {
        Console.WriteLine("--- Precision Touchpad 3-finger ---");
        var trackerType = asm.GetType("Tyg.TouchpadTracker", true);
        var islandType = asm.GetType("Tyg.Island", true);
        var settingsType = asm.GetType("Tyg.Settings", true);

        var tr = Activator.CreateInstance(trackerType);
        var t0 = new DateTime(2026, 12, 3, 4, 0, 0, DateTimeKind.Utc);

        // 1. Horizontal 3-finger right swipe opens switcher, steps repeatedly, survives hybrid 0-packet, and reverses left
        Check(Invoke(tr, "Feed", 3, 0.50f, 0.50f, t0).ToString() == "None" &&
              GetProp<bool>(tr, "Active") && !GetProp<bool>(tr, "HorizontalActive"),
            "Touchpad: initial 3-finger contact arms tracker without firing early");
        Check(Invoke(tr, "Feed", 3, 0.56f, 0.50f, t0.AddMilliseconds(10)).ToString() == "StepRight" &&
              GetProp<bool>(tr, "HorizontalActive"),
            "Touchpad: rightward 3-finger swipe emits StepRight past OpenThreshold");
        Check(Invoke(tr, "Feed", 3, 0.63f, 0.50f, t0.AddMilliseconds(20)).ToString() == "StepRight",
            "Touchpad: continued rightward drag emits subsequent StepRight");
        Check(Invoke(tr, "Feed", 0, 0f, 0f, t0.AddMilliseconds(25)).ToString() == "None" &&
              GetProp<bool>(tr, "HorizontalActive"),
            "Touchpad: hybrid controller 0-count packet inside HybridGapMs does not drop horizontal tracking");
        Check(Invoke(tr, "Feed", 3, 0.55f, 0.50f, t0.AddMilliseconds(35)).ToString() == "StepLeft",
            "Touchpad: reversing direction while holding 3 fingers emits StepLeft");

        // 2. Releasing fingers debounces briefly and emits Commit
        Check(Invoke(tr, "Feed", 0, 0f, 0f, t0.AddMilliseconds(55)).ToString() == "None" &&
              GetProp<bool>(tr, "Active"),
            "Touchpad: first release frame waits for ReleaseDebounceMs");
        Check(Invoke(tr, "Feed", 0, 0f, 0f, t0.AddMilliseconds(105)).ToString() == "Commit" &&
              !GetProp<bool>(tr, "Active") && !GetProp<bool>(tr, "HorizontalActive"),
            "Touchpad: settled liftoff emits Commit and resets state");

        // 3. Fast flick followed by silent liftoff commits via PollTimeout
        var t1 = t0.AddSeconds(2);
        Invoke(tr, "Feed", 3, 0.60f, 0.50f, t1);
        Check(Invoke(tr, "Feed", 3, 0.54f, 0.50f, t1.AddMilliseconds(10)).ToString() == "StepLeft",
            "Touchpad: leftward 3-finger swipe emits StepLeft");
        Check(Invoke(tr, "PollTimeout", t1.AddMilliseconds(120)).ToString() == "Commit" &&
              !GetProp<bool>(tr, "Active"),
            "Touchpad: PollTimeout commits fast flick cleanly after IdleLiftMs");

        // 4. Adding a 4th finger mid-swipe cancels horizontal switch cleanly
        var t2 = t0.AddSeconds(4);
        Invoke(tr, "Feed", 3, 0.50f, 0.50f, t2);
        Invoke(tr, "Feed", 3, 0.56f, 0.50f, t2.AddMilliseconds(10));
        Check(Invoke(tr, "Feed", 4, 0.56f, 0.50f, t2.AddMilliseconds(25)).ToString() == "Cancel" &&
              !GetProp<bool>(tr, "Active") && !GetProp<bool>(tr, "HorizontalActive"),
            "Touchpad: 4-finger transition cancels open horizontal gesture without committing");

        // 5. Upward 3-finger swipe fires TaskView once; downward fires ShowDesktop once; neither emits Commit on lift
        var t3 = t0.AddSeconds(6);
        Invoke(tr, "Feed", 3, 0.50f, 0.60f, t3);
        Check(Invoke(tr, "Feed", 3, 0.50f, 0.51f, t3.AddMilliseconds(15)).ToString() == "TaskView" &&
              Invoke(tr, "Feed", 3, 0.50f, 0.42f, t3.AddMilliseconds(30)).ToString() == "None" &&
              Invoke(tr, "Feed", 0, 0f, 0f, t3.AddMilliseconds(100)).ToString() == "None" &&
              Invoke(tr, "PollTimeout", t3.AddMilliseconds(220)).ToString() == "None",
            "Touchpad: upward 3-finger swipe fires TaskView once and ignores lift");

        var t4 = t0.AddSeconds(8);
        Invoke(tr, "Feed", 3, 0.50f, 0.40f, t4);
        Check(Invoke(tr, "Feed", 3, 0.50f, 0.49f, t4.AddMilliseconds(15)).ToString() == "ShowDesktop" &&
              Invoke(tr, "Feed", 0, 0f, 0f, t4.AddMilliseconds(90)).ToString() == "None",
            "Touchpad: downward 3-finger swipe fires ShowDesktop once");

        // 6. WantsTouchpadSetting mode matrix: auto follows dockbar.on + dockbar.replace; always/off override cleanly
        var settings = Activator.CreateInstance(settingsType);
        var island = FormatterServices.GetUninitializedObject(islandType);
        SetField(island, "settings", settings);

        Invoke(settings, "Set", "dockbar.touchpad", (object)"auto");
        Invoke(settings, "Set", "dockbar.on", (object)true);
        Invoke(settings, "Set", "dockbar.replace", (object)true);
        bool autoWhenReplaced = (bool)Invoke(island, "WantsTouchpadSetting");

        Invoke(settings, "Set", "dockbar.replace", (object)false);
        bool autoWithoutReplace = (bool)Invoke(island, "WantsTouchpadSetting");

        Invoke(settings, "Set", "dockbar.touchpad", (object)"always");
        Invoke(settings, "Set", "dockbar.on", (object)false);
        bool alwaysWhenDockOff = (bool)Invoke(island, "WantsTouchpadSetting");

        Invoke(settings, "Set", "dockbar.touchpad", (object)"off");
        Invoke(settings, "Set", "dockbar.on", (object)true);
        Invoke(settings, "Set", "dockbar.replace", (object)true);
        bool offEvenWhenReplaced = (bool)Invoke(island, "WantsTouchpadSetting");

        Check(autoWhenReplaced, "Touchpad: WantsTouchpadSetting auto returns true when DockBarOn and dockbar.replace=1");
        Check(!autoWithoutReplace, "Touchpad: WantsTouchpadSetting auto returns false when dockbar.replace=0");
        Check(alwaysWhenDockOff, "Touchpad: WantsTouchpadSetting always returns true even with Dock off");
        Check(!offEvenWhenReplaced, "Touchpad: WantsTouchpadSetting off returns false even when replacing taskbar");
    }
}
