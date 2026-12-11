using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tyg
{
    // Frame clock from the monitor's own vertical blank.
    // DwmFlush sometimes sleeps through two refreshes; the kernel vblank event does not.
    // A worker thread waits on the driver so a dark or sleeping screen never stalls the UI.
    sealed class VBlank : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct OpenFromHdc { public IntPtr Hdc; public uint Adapter; public uint LuidLow; public int LuidHigh; public uint Source; }
        [StructLayout(LayoutKind.Sequential)]
        struct WaitEvent { public uint Adapter; public uint Device; public uint Source; }
        [StructLayout(LayoutKind.Sequential)]
        struct CloseAdapter { public uint Adapter; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfoEx
        {
            public int Size;
            public int L, T, R, B, WL, WT, WR, WB;
            public uint Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromHdc(ref OpenFromHdc a);
        [DllImport("gdi32.dll")] static extern int D3DKMTWaitForVerticalBlankEvent(ref WaitEvent w);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CloseAdapter c);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateDC(string driver, string device, string output, IntPtr mode);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfoEx info);

        // Longer than two refreshes at 50 Hz: past this the caller falls back
        const int TimeoutMs = 45;
        const int GiveUpAfter = 8, RetryMs = 10000;

        readonly AutoResetEvent tick = new AutoResetEvent(false);
        readonly ManualResetEvent wanted = new ManualResetEvent(false);
        readonly Port port = new Port();
        Thread worker;
        volatile bool stop;
        volatile IntPtr monitor;
        // Misses in a row; after GiveUpAfter, DwmFlush for a while, then try again.
        // A sleeping or unplugged screen must not switch the clock off for good.
        int failures, retryAt;
        volatile bool dead;

        public bool Broken { get { return dead || (failures >= GiveUpAfter && Environment.TickCount - retryAt < 0); } }

        // Blocks until the next vertical blank; false means use DwmFlush instead
        public bool Wait(IntPtr hwnd)
        {
            if (Broken || stop) return false;
            if (failures >= GiveUpAfter) failures = 0;
            monitor = MonitorFromWindow(hwnd, 2);
            if (worker == null)
            {
                worker = new Thread(Run) { IsBackground = true, Name = "vblank", Priority = ThreadPriority.AboveNormal };
                worker.Start();
            }
            wanted.Set();
            if (tick.WaitOne(TimeoutMs)) { failures = 0; return true; }
            if (++failures >= GiveUpAfter) retryAt = Environment.TickCount + RetryMs;
            return false;
        }

        // Nothing animates: the worker sleeps instead of waking every refresh
        public void Rest()
        {
            wanted.Reset();
        }

        void Run()
        {
            try
            {
                while (!stop)
                {
                    wanted.WaitOne();
                    if (stop) break;
                    // Driver refused: retry after a refresh's worth
                    if (!port.Wait(monitor)) { Thread.Sleep(16); continue; }
                    tick.Set();
                }
            }
            catch (Exception ex) { Log.Write("vblank: " + ex.Message); dead = true; }
            finally { port.Close(); }
        }

        // One adapter handle, reopened when the monitor changes.
        // Blocks the calling thread, so only worker threads use it directly.
        internal sealed class Port
        {
            IntPtr monitor;
            uint adapter, source;
            int misses;

            public bool Wait(IntPtr m)
            {
                if (m == IntPtr.Zero || misses > 30) return false;
                if (m != monitor || adapter == 0)
                {
                    Close();
                    monitor = m;
                    var info = new MonitorInfoEx();
                    info.Size = Marshal.SizeOf(typeof(MonitorInfoEx));
                    if (!GetMonitorInfo(m, ref info)) { misses++; return false; }
                    Open(info.Device, out adapter, out source);
                    if (adapter == 0) { misses++; return false; }
                }
                var w = new WaitEvent { Adapter = adapter, Source = source };
                if (D3DKMTWaitForVerticalBlankEvent(ref w) == 0) { misses = 0; return true; }
                misses++;
                Close();
                return false;
            }

            // Port for a window's monitor, or the primary for a hidden one
            public bool WaitFor(IntPtr hwnd)
            {
                return Wait(MonitorFromWindow(hwnd, 1));
            }

            public void Close()
            {
                if (adapter == 0) return;
                var c = new CloseAdapter { Adapter = adapter };
                D3DKMTCloseAdapter(ref c);
                adapter = 0;
            }
        }

        // One precise wake instead of one per refresh. A WinForms timer rounds 33 ms up to 47,
        // so 30 fps areas used to wait on every vsync; this sleeps once, and any message ends it.
        internal sealed class Sleeper
        {
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWaitableTimerExW(IntPtr attrs, string name, uint flags, uint access);
            [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(IntPtr timer, ref long due, int period, IntPtr routine, IntPtr arg, bool resume);
            [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr[] handles, uint ms, uint wake, uint flags);

            const uint HighResolution = 0x2, AllAccess = 0x1F0003, QsAllInput = 0x04FF, InputAvailable = 0x4;
            readonly IntPtr[] handle = new IntPtr[1];
            bool tried;

            // False when the system has no high-resolution timer (before Windows 10 1803)
            public bool Sleep(double seconds)
            {
                if (!tried)
                {
                    tried = true;
                    handle[0] = CreateWaitableTimerExW(IntPtr.Zero, null, HighResolution, AllAccess);
                }
                if (handle[0] == IntPtr.Zero) return false;
                long due = -(long)(seconds * 1e7);
                if (due >= 0) return true;
                if (!SetWaitableTimer(handle[0], ref due, 0, IntPtr.Zero, IntPtr.Zero, false)) return false;
                MsgWaitForMultipleObjectsEx(1, handle, (uint)Math.Ceiling(seconds * 1000) + 20, QsAllInput, InputAvailable);
                return true;
            }
        }

        static void Open(string name, out uint adapter, out uint source)
        {
            adapter = 0;
            source = 0;
            IntPtr dc = CreateDC(null, name, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) return;
            try
            {
                var a = new OpenFromHdc { Hdc = dc };
                if (D3DKMTOpenAdapterFromHdc(ref a) == 0) { adapter = a.Adapter; source = a.Source; }
            }
            finally { DeleteDC(dc); }
        }

        public void Dispose()
        {
            stop = true;
            wanted.Set();
            if (worker != null) worker.Join(200);
        }
    }
}
