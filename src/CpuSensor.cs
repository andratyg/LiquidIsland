using System;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace Tyg
{
    // Exact CPU temperature through the PawnIO driver. The driver only answers an Admin process, so a
    // small elevated copy of Tyg (scheduled task, one UAC at setup) reads it and the island reads shared memory.
    static class CpuSensor
    {
        public const string TaskName = @"Tyg\CPU Sensor";
        const string MapName = @"Local\TygCpuSensor";
        const string HelperMutex = @"Local\TygCpuSensorHelper";
        const int MapSize = 64, Magic = 0x53475954; // "TYGS"

        // Pinned official installer; anything else is refused
        public const string SetupUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe";
        public const string SetupSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";

        // Helper status, as published in shared memory
        public const int StOk = 0, StNoDriver = 1, StUnsupported = 2, StReadFailed = 3, StDenied = 4;

        // Admin-only folder: a copy here cannot be swapped by a normal process, unlike Tyg.exe in a user folder
        public static string HelperDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Tyg"); } }
        public static string HelperExe { get { return Path.Combine(HelperDir, "Tyg-sensor.exe"); } }
        public static bool Installed { get { return File.Exists(HelperExe); } }

        public static bool DriverInstalled
        {
            get
            {
                try
                {
                    using (var hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                    using (var k = hk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                        return k != null && k.GetValue("DisplayVersion") is string;
                }
                catch (Exception) { return false; }
            }
        }

        // ---- Island side: read what the helper published ----

        static MemoryMappedFile map;
        static MemoryMappedViewAccessor view;
        static DateTime kickUtc = DateTime.MinValue;

        // Latest figure; false when the helper is missing, stale or reports a problem (status says which)
        public static bool TryRead(out double c, out int status)
        {
            c = double.NaN;
            status = -1;
            try
            {
                if (view == null)
                {
                    map = MemoryMappedFile.OpenExisting(MapName, MemoryMappedFileRights.Read);
                    view = map.CreateViewAccessor(0, MapSize, MemoryMappedFileAccess.Read);
                }
                if (view.ReadInt32(0) != Magic) { Close(); return false; }
                status = view.ReadInt32(4);
                long ticks = view.ReadInt64(16);
                double age = (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalSeconds;
                // Helper gone: the name may linger while our view is open
                if (age > 8 || age < -2) { Close(); status = -1; return false; }
                if (status != StOk) return false;
                c = view.ReadDouble(8);
                return c > 5 && c < 125;
            }
            catch (FileNotFoundException) { Close(); return false; }
            catch (Exception) { Close(); return false; }
        }

        public static void Close()
        {
            if (view != null) { view.Dispose(); view = null; }
            if (map != null) { map.Dispose(); map = null; }
        }

        // Start the task when the helper is not publishing; at most once a minute, off the UI thread
        public static void Kick()
        {
            var now = DateTime.UtcNow;
            if ((now - kickUtc).TotalSeconds < 60) return;
            kickUtc = now;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { RunQuiet("schtasks.exe", "/Run /TN \"" + TaskName + "\""); }
                catch (Exception ex) { Log.Write("sensor kick: " + ex.Message); }
            });
        }

        // Elevated setup or removal; blocks until UAC and the work are done. Exit code: 0 ok, 3 ok but restart needed,
        // 1223 UAC declined, others failed
        public static int RunSetup(bool install)
        {
            string sid = WindowsIdentity.GetCurrent().User.Value;
            var psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--sensor-setup " + (install ? "install " : "remove ") + sid)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception ex) { return ex.NativeErrorCode == 1223 ? 1223 : 1; }
        }

        static int RunQuiet(string exe, string args)
        {
            var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(30000);
                return p.HasExited ? p.ExitCode : -1;
            }
        }

        // ---- Elevated setup: --sensor-setup install|remove <user SID> ----

        public static int Setup(string[] args)
        {
            if (args.Length < 3) return 2;
            bool install = args[1] == "install";
            SecurityIdentifier user;
            try { user = new SecurityIdentifier(args[2]); }
            catch (Exception) { return 2; }
            try
            {
                StopHelpers();
                RunQuiet("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F");
                if (!install)
                {
                    try { if (File.Exists(HelperExe)) File.Delete(HelperExe); } catch (Exception) { }
                    try { if (Directory.Exists(HelperDir) && Directory.GetFileSystemEntries(HelperDir).Length == 0) Directory.Delete(HelperDir); } catch (Exception) { }
                    return 0;
                }

                Directory.CreateDirectory(HelperDir);
                bool reboot = false;
                if (!DriverInstalled)
                {
                    int rc = InstallDriver();
                    if (rc == 3010) reboot = true;
                    else if (rc != 0 && !DriverInstalled) return 10;
                }

                File.Copy(Process.GetCurrentProcess().MainModule.FileName, HelperExe, true);

                string xml = Path.Combine(HelperDir, "task.xml");
                File.WriteAllText(xml, TaskXml(user.Value, HelperExe), Encoding.Unicode);
                int made = RunQuiet("schtasks.exe", "/Create /TN \"" + TaskName + "\" /XML \"" + xml + "\" /F");
                try { File.Delete(xml); } catch (Exception) { }
                if (made != 0) return 11;
                RunQuiet("schtasks.exe", "/Run /TN \"" + TaskName + "\"");
                return reboot ? 3 : 0;
            }
            catch (Exception ex)
            {
                Log.Write("sensor setup: " + ex);
                return 12;
            }
        }

        static void StopHelpers()
        {
            foreach (var p in Process.GetProcessesByName("Tyg-sensor"))
            {
                using (p)
                {
                    try { p.Kill(); p.WaitForExit(3000); } catch (Exception) { }
                }
            }
        }

        // Downloads the pinned installer into the Admin-only folder, checks its hash, runs it
        static int InstallDriver()
        {
            string path = Path.Combine(HelperDir, "PawnIO_setup.exe");
            try
            {
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
                using (var wc = new WebClient()) wc.DownloadFile(SetupUrl, path);
                string hash;
                using (var sha = SHA256.Create())
                using (var fs = File.OpenRead(path))
                    hash = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                if (hash != SetupSha256) { Log.Write("sensor setup: PawnIO installer hash mismatch " + hash); return 20; }
                using (var p = Process.Start(new ProcessStartInfo(path, "-install") { UseShellExecute = false }))
                {
                    p.WaitForExit();
                    return p.ExitCode;
                }
            }
            finally
            {
                try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
            }
        }

        static string Esc(string s) { return System.Security.SecurityElement.Escape(s); }

        // On logon, as the user with their highest rights, never stopped by battery or a time limit
        public static string TaskXml(string sid, string exe)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>Tyg: reads the CPU temperature sensor through the PawnIO driver.</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + Esc(sid) + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + Esc(sid) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
                "    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "    <Priority>7</Priority>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + Esc(exe) + "</Command><Arguments>--sensor</Arguments></Exec></Actions>\r\n" +
                "</Task>\r\n";
        }

        // ---- Elevated helper: --sensor ----

        public static int Helper()
        {
            bool created;
            using (var single = new Mutex(true, HelperMutex, out created))
            {
                if (!created) return 0;
                var sec = new MemoryMappedFileSecurity();
                var me = WindowsIdentity.GetCurrent().User;
                sec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(me, MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                sec.AddAccessRule(new AccessRule<MemoryMappedFileRights>(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), MemoryMappedFileRights.FullControl, AccessControlType.Allow));
                using (var mm = MemoryMappedFile.CreateOrOpen(MapName, MapSize, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, sec, HandleInheritability.None))
                using (var v = mm.CreateViewAccessor(0, MapSize, MemoryMappedFileAccess.ReadWrite))
                {
                    var start = DateTime.UtcNow;
                    DateTime lastIsland = start, retryUtc = DateTime.MinValue, checkUtc = DateTime.MinValue;
                    CpuReader reader = null;
                    var smooth = new Smoother(Window);
                    int status = StNoDriver;
                    try
                    {
                        while (true)
                        {
                            var now = DateTime.UtcNow;
                            if (reader == null && now >= retryUtc)
                            {
                                reader = CpuReader.Open(out status);
                                if (reader == null) retryUtc = now.AddSeconds(30);
                            }
                            double c = double.NaN;
                            if (reader != null)
                            {
                                double raw = reader.Read();
                                status = double.IsNaN(raw) ? StReadFailed : StOk;
                                c = smooth.Add(raw);
                            }
                            v.Write(4, status);
                            v.Write(8, c);
                            v.Write(16, now.Ticks);
                            v.Write(0, Magic);

                            // Lives only while the island runs and still wants it; a minute of grace at logon
                            if (now >= checkUtc)
                            {
                                checkUtc = now.AddSeconds(5);
                                if (IslandRunning()) lastIsland = now;
                                else if ((now - lastIsland).TotalSeconds > ((now - start).TotalSeconds < 120 ? 120 : 20)) break;
                                if (!Wanted()) break;
                            }
                            Thread.Sleep(SampleMs);
                        }
                    }
                    finally { if (reader != null) reader.Dispose(); }
                }
            }
            return 0;
        }

        // Package readings jump 20+ degrees within a second on bursty laptop chips; publish a short average
        const int SampleMs = 250, Window = 12;

        public sealed class Smoother
        {
            readonly double[] ring;
            int next, count;
            public Smoother(int size) { ring = new double[size]; }

            // Mean of the last readings; a failed read is skipped, NaN until the first good one
            public double Add(double c)
            {
                if (!double.IsNaN(c))
                {
                    ring[next] = c;
                    next = (next + 1) % ring.Length;
                    if (count < ring.Length) count++;
                }
                if (count == 0) return double.NaN;
                double sum = 0;
                for (int i = 0; i < count; i++) sum += ring[i];
                return sum / count;
            }
        }

        static bool IslandRunning()
        {
            Mutex m;
            try
            {
                if (!Mutex.TryOpenExisting(Settings.MutexName, MutexRights.Synchronize, out m)) return false;
                m.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }
        }

        static bool Wanted()
        {
            try { return new Settings().GetBool("temp.driver", false); }
            catch (Exception) { return true; }
        }
    }

    // PawnIO device with one module loaded
    sealed class PawnIo : IDisposable
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);

        const uint DeviceType = 41394u << 16;
        const uint LoadBinary = DeviceType | (0x821 << 2), ExecuteFn = DeviceType | (0x841 << 2);
        const int NameLength = 32;

        readonly SafeFileHandle handle;
        PawnIo(SafeFileHandle h) { handle = h; }

        // Null with lastError when the device will not open (no driver: 2/3, not Admin: 5) or the module is refused
        public static PawnIo Load(string resource, out int lastError)
        {
            lastError = 0;
            var h = CreateFile(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (h.IsInvalid) { lastError = Marshal.GetLastWin32Error(); h.Dispose(); return null; }
            byte[] bin;
            using (var s = typeof(PawnIo).Assembly.GetManifestResourceStream(resource))
            {
                if (s == null) { h.Dispose(); lastError = -1; return null; }
                using (var ms = new MemoryStream()) { s.CopyTo(ms); bin = ms.ToArray(); }
            }
            int ret;
            if (!DeviceIoControl(h, LoadBinary, bin, bin.Length, null, 0, out ret, IntPtr.Zero))
            {
                lastError = Marshal.GetLastWin32Error();
                h.Dispose();
                return null;
            }
            return new PawnIo(h);
        }

        public bool Execute(string fn, ulong input, out ulong output)
        {
            output = 0;
            var inBuf = new byte[NameLength + 8];
            var name = Encoding.ASCII.GetBytes(fn);
            Buffer.BlockCopy(name, 0, inBuf, 0, Math.Min(NameLength - 1, name.Length));
            Buffer.BlockCopy(BitConverter.GetBytes(input), 0, inBuf, NameLength, 8);
            var outBuf = new byte[8];
            int ret;
            if (!DeviceIoControl(handle, ExecuteFn, inBuf, inBuf.Length, outBuf, outBuf.Length, out ret, IntPtr.Zero) || ret < 8) return false;
            output = BitConverter.ToUInt64(outBuf, 0);
            return true;
        }

        public void Dispose() { handle.Dispose(); }
    }

    // Package temperature: Intel from MSRs, AMD Zen from the SMN thermal register (same math as LibreHardwareMonitor)
    sealed class CpuReader : IDisposable
    {
        readonly PawnIo io;
        readonly bool amd;
        readonly double offset;
        int tjMax;
        Mutex pci;

        CpuReader(PawnIo io, bool amd, double offset) { this.io = io; this.amd = amd; this.offset = offset; }

        public static CpuReader Open(out int status)
        {
            string vendor, id, name;
            Describe(out vendor, out id, out name);
            int family = Family(id);
            bool amd = vendor == "AuthenticAMD";
            string module;
            if (vendor == "GenuineIntel") module = "IntelMSR.bin";
            else if (amd && family >= 0x17 && family <= 0x1A) module = "AMDFamily17.bin";
            else { status = CpuSensor.StUnsupported; return null; }
            int err;
            var io = PawnIo.Load(module, out err);
            if (io == null)
            {
                status = err == 5 ? CpuSensor.StDenied : err == 2 || err == 3 ? CpuSensor.StNoDriver : CpuSensor.StUnsupported;
                return null;
            }
            status = CpuSensor.StOk;
            return new CpuReader(io, amd, amd ? AmdOffset(name) : 0);
        }

        // Older Ryzen report Tctl with a fixed offset over the real die temperature (k10temp table)
        public static double AmdOffset(string name)
        {
            if (name.Contains("1600X") || name.Contains("1700X") || name.Contains("1800X")) return -20;
            if (name.Contains("Threadripper 19") || name.Contains("Threadripper 29")) return -27;
            if (name.Contains("2700X")) return -10;
            return 0;
        }

        static void Describe(out string vendor, out string id, out string name)
        {
            vendor = id = name = "";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    if (k == null) return;
                    vendor = (k.GetValue("VendorIdentifier") as string ?? "").Trim();
                    id = (k.GetValue("Identifier") as string ?? "").Trim();
                    name = (k.GetValue("ProcessorNameString") as string ?? "").Trim();
                }
            }
            catch (Exception) { }
        }

        // "AMD64 Family 25 Model 80 Stepping 0" -> 25
        public static int Family(string id)
        {
            var parts = id.Split(' ');
            for (int i = 0; i + 1 < parts.Length; i++)
            {
                int f;
                if (parts[i] == "Family" && int.TryParse(parts[i + 1], out f)) return f;
            }
            return 0;
        }

        public double Read()
        {
            return amd ? ReadAmd() : ReadIntel();
        }

        double ReadIntel()
        {
            ulong v;
            if (tjMax == 0)
            {
                // IA32_TEMPERATURE_TARGET bits 23:16
                tjMax = io.Execute("ioctl_read_msr", 0x1A2, out v) ? (int)((v >> 16) & 0xFF) : 100;
                if (tjMax < 60 || tjMax > 130) tjMax = 100;
            }
            // IA32_PACKAGE_THERM_STATUS: bit 31 valid, bits 22:16 degrees under TjMax
            if (!io.Execute("ioctl_read_msr", 0x1B1, out v)) return double.NaN;
            return IntelPackage((uint)v, tjMax);
        }

        public static double IntelPackage(uint eax, int tjMax)
        {
            if ((eax & 0x80000000) == 0) return double.NaN;
            return tjMax - (double)((eax >> 16) & 0x7F);
        }

        double ReadAmd()
        {
            // Shared with other monitors that talk to the PCI bus
            if (pci == null)
            {
                try { pci = new Mutex(false, @"Global\Access_PCI"); }
                catch (Exception) { return double.NaN; }
            }
            bool held = false;
            try
            {
                try { held = pci.WaitOne(10); }
                catch (AbandonedMutexException) { held = true; }
                if (!held) return double.NaN;
                ulong raw;
                if (!io.Execute("ioctl_read_smn", 0x59800, out raw)) return double.NaN;
                return AmdTctl((uint)raw) + offset;
            }
            finally { if (held) pci.ReleaseMutex(); }
        }

        // THM_TCON_CUR_TMP: bits 31:21 in 1/8 degree; range select or TJ select means a -49 offset
        public static double AmdTctl(uint raw)
        {
            bool shifted = (raw & 0x80000) != 0 || (raw & 0x30000) == 0x30000;
            double t = (raw >> 21) * 0.125;
            return shifted ? t - 49 : t;
        }

        public void Dispose()
        {
            io.Dispose();
            if (pci != null) pci.Dispose();
        }
    }
}
