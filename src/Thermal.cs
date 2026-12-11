using System;
using System.Collections.Generic;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;

namespace Tyg
{
    // Laptop temperature without Admin: ACPI thermal zones (PDH), richer with NVML or a running LibreHardwareMonitor/OpenHardwareMonitor
    sealed class Thermal : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQuery(IntPtr dataSource, IntPtr userData, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounter(IntPtr query, string fullCounterPath, IntPtr userData, out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint bufSize, ref uint itemCount, IntPtr itemBuffer);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr module);

        [StructLayout(LayoutKind.Sequential)]
        struct PdhItemDouble { public IntPtr Name; public int CStatus; public double Value; }

        const uint PDH_FMT_DOUBLE = 0x00000200, PDH_MORE_DATA = 0x800007D2;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvCount(out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvHandle(uint index, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvTemp(IntPtr device, int sensor, out uint temp);

        readonly object gate = new object();
        IntPtr pdhQuery, pdhCounter;
        bool pdhMissing;
        IntPtr nvLib;
        NvTemp nvTemp;
        readonly List<IntPtr> nvDevices = new List<IntPtr>();
        bool nvTried;
        DateTime wmiRetryUtc = DateTime.MinValue, nvLastUtc = DateTime.MinValue;
        string wmiNs;
        int pending;
        volatile bool disposed;

        // Read the elevated CPU sensor helper first; status of its last answer (-1: not running)
        public static volatile bool Driver;
        public static int DriverStatus = -1;

        // NaN while unknown; Celsius
        public double CpuC = double.NaN, GpuC = double.NaN;
        public string CpuFrom = "", GpuFrom = "";
        public DateTime ReadUtc = DateTime.MinValue;

        public bool HasCpu { get { return !double.IsNaN(CpuC); } }
        public bool HasGpu { get { return !double.IsNaN(GpuC); } }
        public bool Any { get { return HasCpu || HasGpu; } }

        // What a single figure shows: the laptop (CPU/board) first, GPU when that's all there is
        public double MainC { get { return HasCpu ? CpuC : GpuC; } }

        // Hottest part, named, for warnings
        public double HotC(out string part)
        {
            if (HasGpu && (!HasCpu || GpuC > CpuC)) { part = "GPU"; return GpuC; }
            part = "CPU";
            return CpuC;
        }

        public void Reset()
        {
            CpuC = GpuC = double.NaN;
            CpuFrom = GpuFrom = "";
            ReadUtc = DateTime.MinValue;
        }

        // Reads off the UI thread; one at a time. gpuOk: NVML may wake a sleeping dGPU, so callers pass false on battery
        public void Sample(bool gpuOk)
        {
            if (disposed) return;
            if (System.Threading.Interlocked.CompareExchange(ref pending, 1, 0) != 0) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try { lock (gate) { if (!disposed) Read(gpuOk); } }
                catch (Exception ex) { Log.Write("thermal: " + ex.Message); }
                finally { System.Threading.Interlocked.Exchange(ref pending, 0); }
            });
        }

        void Read(bool gpuOk)
        {
            var now = DateTime.UtcNow;
            double cpu = double.NaN, gpu = double.NaN;
            string cpuFrom = "", gpuFrom = "";

            // 0. Tyg's own elevated sensor helper: the CPU's digital sensor, like HWMonitor shows
            if (Driver)
            {
                double c;
                if (CpuSensor.TryRead(out c, out DriverStatus)) { cpu = c; cpuFrom = "PawnIO"; }
            }
            else DriverStatus = -1;

            // 1. A hardware monitor the user already runs knows the real sensors
            if (now >= wmiRetryUtc)
            {
                double wcpu = double.NaN;
                if (!ReadWmi(ref wcpu, ref gpu))
                {
                    wmiNs = null;
                    wmiRetryUtc = now.AddSeconds(60);
                }
                else
                {
                    string src = wmiNs.EndsWith("LibreHardwareMonitor", StringComparison.Ordinal) ? "LibreHardwareMonitor" : "OpenHardwareMonitor";
                    if (double.IsNaN(cpu) && !double.IsNaN(wcpu)) { cpu = wcpu; cpuFrom = src; }
                    if (!double.IsNaN(gpu)) gpuFrom = src;
                }
            }

            // 2. ACPI thermal zones: in plain Windows, no Admin
            if (double.IsNaN(cpu))
            {
                cpu = ReadAcpi();
                if (!double.IsNaN(cpu)) cpuFrom = "ACPI";
            }

            // 3. NVIDIA driver; every 10 s, and only when allowed
            if (double.IsNaN(gpu) && gpuOk)
            {
                if ((now - nvLastUtc).TotalSeconds >= 10 || double.IsNaN(GpuC))
                {
                    nvLastUtc = now;
                    gpu = ReadNvml();
                    if (!double.IsNaN(gpu)) gpuFrom = "NVIDIA";
                }
                else { gpu = GpuC; gpuFrom = GpuFrom; }
            }

            CpuC = cpu;
            GpuC = gpu;
            CpuFrom = cpuFrom;
            GpuFrom = gpuFrom;
            ReadUtc = now;
        }

        static bool Sane(double c) { return !double.IsNaN(c) && c > 5 && c < 125; }

        double ReadAcpi()
        {
            if (pdhMissing) return double.NaN;
            if (pdhQuery == IntPtr.Zero)
            {
                if (PdhOpenQuery(IntPtr.Zero, IntPtr.Zero, out pdhQuery) != 0) { ClosePdh(); pdhMissing = true; return double.NaN; }
                // Tenths of a kelvin; older builds only have whole kelvin
                if (PdhAddEnglishCounter(pdhQuery, @"\Thermal Zone Information(*)\High Precision Temperature", IntPtr.Zero, out pdhCounter) != 0)
                {
                    if (PdhAddEnglishCounter(pdhQuery, @"\Thermal Zone Information(*)\Temperature", IntPtr.Zero, out pdhCounter) != 0) { ClosePdh(); pdhMissing = true; return double.NaN; }
                    precise = false;
                }
                else precise = true;
            }
            if (PdhCollectQueryData(pdhQuery) != 0) { ClosePdh(); return double.NaN; }
            uint size = 0, count = 0;
            uint rc = PdhGetFormattedCounterArray(pdhCounter, PDH_FMT_DOUBLE, ref size, ref count, IntPtr.Zero);
            if (rc != PDH_MORE_DATA || size == 0 || count == 0) return double.NaN;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(pdhCounter, PDH_FMT_DOUBLE, ref size, ref count, buf) != 0) return double.NaN;
                int stride = Marshal.SizeOf(typeof(PdhItemDouble));
                var names = new List<string>();
                var temps = new List<double>();
                for (int i = 0; i < (int)count; i++)
                {
                    var item = (PdhItemDouble)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * stride), typeof(PdhItemDouble));
                    if (item.CStatus != 0 || item.Value <= 0) continue;
                    double c = (precise ? item.Value / 10.0 : item.Value) - 273.15;
                    if (!Sane(c)) continue;
                    names.Add(item.Name != IntPtr.Zero ? Marshal.PtrToStringUni(item.Name) ?? i.ToString() : i.ToString());
                    temps.Add(c);
                }
                return PickZone(zones, names, temps, DateTime.UtcNow);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        bool precise;

        // Per-zone history: some firmware (MSI among others) leaves a zone frozen at an old peak or a fixed figure
        sealed class Zone { public double Last; public DateTime SeenUtc, ChangedUtc; }
        readonly Dictionary<string, Zone> zones = new Dictionary<string, Zone>(StringComparer.OrdinalIgnoreCase);

        // A zone that has not moved for this long while another zone has is treated as stale
        static readonly TimeSpan ZoneStale = TimeSpan.FromSeconds(90);

        // Hottest zone that still moves; all zones when none has moved yet (single-zone laptops, or the first 90 s)
        static double PickZone(Dictionary<string, Zone> state, IList<string> names, IList<double> temps, DateTime now)
        {
            double liveBest = double.NaN, movedBest = double.NaN, anyBest = double.NaN;
            for (int i = 0; i < names.Count; i++)
            {
                double c = temps[i];
                Zone z;
                if (!state.TryGetValue(names[i], out z)) { z = new Zone { Last = c, SeenUtc = now, ChangedUtc = now }; state[names[i]] = z; }
                else if (Math.Abs(c - z.Last) >= 0.05) { z.Last = c; z.ChangedUtc = now; }
                if (double.IsNaN(anyBest) || c > anyBest) anyBest = c;
                bool moved = z.ChangedUtc > z.SeenUtc;
                if (moved && (double.IsNaN(movedBest) || c > movedBest)) movedBest = c;
                if (moved && now - z.ChangedUtc < ZoneStale && (double.IsNaN(liveBest) || c > liveBest)) liveBest = c;
            }
            // Moving now, else ever moved (a calm spell), else nothing to tell them apart
            return !double.IsNaN(liveBest) ? liveBest : !double.IsNaN(movedBest) ? movedBest : anyBest;
        }

        void ClosePdh()
        {
            if (pdhQuery != IntPtr.Zero) { PdhCloseQuery(pdhQuery); pdhQuery = IntPtr.Zero; pdhCounter = IntPtr.Zero; }
        }

        static readonly string[] WmiSpaces = { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" };
        static readonly string[] CpuPreferred = { "CPU Package", "Core (Tctl/Tdie)", "Core (Tctl)", "Core Max", "CPU Core", "Core Average" };

        bool ReadWmi(ref double cpu, ref double gpu)
        {
            foreach (var ns in wmiNs != null ? new[] { wmiNs } : WmiSpaces)
            {
                try
                {
                    var scope = new ManagementScope(ns, new ConnectionOptions { Timeout = TimeSpan.FromSeconds(2) });
                    scope.Connect();
                    var q = new ObjectQuery("SELECT Identifier, Name, Value FROM Sensor WHERE SensorType='Temperature'");
                    double cpuBest = double.NaN, cpuAny = double.NaN, gpuBest = double.NaN, gpuAny = double.NaN;
                    int cpuRank = int.MaxValue;
                    bool seen = false;
                    using (var s = new ManagementObjectSearcher(scope, q, new EnumerationOptions { Timeout = TimeSpan.FromSeconds(2), ReturnImmediately = true, Rewindable = false }))
                    using (var res = s.Get())
                    {
                        foreach (ManagementBaseObject o in res)
                        {
                            using (o)
                            {
                                seen = true;
                                string id = (Convert.ToString(o["Identifier"]) ?? "").ToLowerInvariant();
                                string name = Convert.ToString(o["Name"]) ?? "";
                                double v;
                                try { v = Convert.ToDouble(o["Value"]); } catch (Exception) { continue; }
                                if (!Sane(v)) continue;
                                if (id.Contains("cpu"))
                                {
                                    int rank = Array.FindIndex(CpuPreferred, x => name.StartsWith(x, StringComparison.OrdinalIgnoreCase));
                                    if (rank >= 0 && rank < cpuRank) { cpuRank = rank; cpuBest = v; }
                                    if (double.IsNaN(cpuAny) || v > cpuAny) cpuAny = v;
                                }
                                else if (id.Contains("gpu"))
                                {
                                    if (name.StartsWith("GPU Core", StringComparison.OrdinalIgnoreCase) && (double.IsNaN(gpuBest) || v > gpuBest)) gpuBest = v;
                                    if (double.IsNaN(gpuAny) || v > gpuAny) gpuAny = v;
                                }
                            }
                        }
                    }
                    if (!seen) continue;
                    wmiNs = ns;
                    cpu = !double.IsNaN(cpuBest) ? cpuBest : cpuAny;
                    gpu = !double.IsNaN(gpuBest) ? gpuBest : gpuAny;
                    return !double.IsNaN(cpu) || !double.IsNaN(gpu);
                }
                catch (ManagementException) { }
                catch (UnauthorizedAccessException) { }
                catch (COMException) { }
            }
            return false;
        }

        double ReadNvml()
        {
            if (!nvTried)
            {
                nvTried = true;
                string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
                string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                foreach (var path in new[] { Path.Combine(sys, "nvml.dll"), Path.Combine(pf, @"NVIDIA Corporation\NVSMI\nvml.dll") })
                {
                    if (!File.Exists(path)) continue;
                    nvLib = LoadLibrary(path);
                    if (nvLib != IntPtr.Zero) break;
                }
                if (nvLib == IntPtr.Zero) return double.NaN;
                try
                {
                    var init = Fn<NvInit>("nvmlInit_v2");
                    var cnt = Fn<NvCount>("nvmlDeviceGetCount_v2");
                    var handle = Fn<NvHandle>("nvmlDeviceGetHandleByIndex_v2");
                    nvTemp = Fn<NvTemp>("nvmlDeviceGetTemperature");
                    uint n;
                    if (init == null || cnt == null || handle == null || nvTemp == null || init() != 0 || cnt(out n) != 0) { CloseNvml(); return double.NaN; }
                    for (uint i = 0; i < n && i < 8; i++)
                    {
                        IntPtr d;
                        if (handle(i, out d) == 0) nvDevices.Add(d);
                    }
                    if (nvDevices.Count == 0) { CloseNvml(); return double.NaN; }
                }
                catch (Exception ex) { Log.Write("nvml: " + ex.Message); CloseNvml(); return double.NaN; }
            }
            if (nvTemp == null) return double.NaN;
            double best = double.NaN;
            foreach (var d in nvDevices)
            {
                uint t;
                // NVML_TEMPERATURE_GPU
                if (nvTemp(d, 0, out t) == 0 && Sane(t) && (double.IsNaN(best) || t > best)) best = t;
            }
            return best;
        }

        T Fn<T>(string name) where T : class
        {
            IntPtr p = GetProcAddress(nvLib, name);
            return p == IntPtr.Zero ? null : (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        void CloseNvml()
        {
            if (nvLib == IntPtr.Zero) return;
            try
            {
                if (nvTemp != null)
                {
                    var shut = Fn<NvInit>("nvmlShutdown");
                    if (shut != null) shut();
                }
            }
            catch (Exception) { }
            FreeLibrary(nvLib);
            nvLib = IntPtr.Zero;
            nvTemp = null;
            nvDevices.Clear();
        }

        // Stop reading: close handles so nothing stays open while unused
        public void Idle()
        {
            Reset();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                lock (gate)
                {
                    ClosePdh();
                    CloseNvml();
                    zones.Clear();
                    CpuSensor.Close();
                    nvTried = false;
                    wmiNs = null;
                    wmiRetryUtc = DateTime.MinValue;
                    Reset();
                }
            });
        }

        public void Dispose()
        {
            disposed = true;
            if (!System.Threading.Monitor.TryEnter(gate, 500)) return;
            try { ClosePdh(); CloseNvml(); CpuSensor.Close(); }
            finally { System.Threading.Monitor.Exit(gate); }
        }

        // Shown figures

        public static bool Fahrenheit;

        public static int Shown(double c) { return (int)Math.Round(Fahrenheit ? c * 9 / 5 + 32 : c); }

        public static string Format(double c) { return double.IsNaN(c) ? "–" : Shown(c) + (Fahrenheit ? "°F" : "°C"); }
    }
}
