using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Tyg
{
    enum TouchpadAction
    {
        None,
        StepLeft,
        StepRight,
        Commit,
        Cancel,
        TaskView,
        ShowDesktop
    }

    // Pure state machine turning normalized 3-finger Precision Touchpad frames into window/desktop gestures
    sealed class TouchpadTracker
    {
        public const float OpenThreshold = 0.045f;
        public const float StepSpan = 0.065f;
        public const float VerticalThreshold = 0.075f;
        public const double ReleaseDebounceMs = 45.0;
        public const double IdleLiftMs = 95.0;
        public const double HybridGapMs = 15.0;

        readonly object sync = new object();
        bool tracking, horizontalActive, verticalFired;
        float startX, startY, stepAnchorX;
        DateTime lastThreeUtc = DateTime.MinValue;
        DateTime lowCountUtc = DateTime.MinValue;

        public bool Active { get { lock (sync) return tracking; } }
        public bool HorizontalActive { get { lock (sync) return horizontalActive; } }

        public void Reset()
        {
            lock (sync) ResetUnlocked();
        }

        public void ClearHorizontal()
        {
            lock (sync)
            {
                horizontalActive = false;
                tracking = false;
                lowCountUtc = DateTime.MinValue;
            }
        }

        void ResetUnlocked()
        {
            tracking = false;
            horizontalActive = false;
            verticalFired = false;
            lastThreeUtc = DateTime.MinValue;
            lowCountUtc = DateTime.MinValue;
        }

        public TouchpadAction Feed(int contactCount, float normX, float normY, DateTime nowUtc)
        {
            lock (sync)
            {
                if (contactCount == 3)
            {
                lowCountUtc = DateTime.MinValue;
                lastThreeUtc = nowUtc;
                if (!tracking)
                {
                    tracking = true;
                    horizontalActive = false;
                    verticalFired = false;
                    startX = normX;
                    startY = normY;
                    stepAnchorX = normX;
                    return TouchpadAction.None;
                }

                float dxTotal = normX - startX;
                float dyTotal = normY - startY;

                if (!horizontalActive && !verticalFired)
                {
                    if (Math.Abs(dyTotal) >= VerticalThreshold && Math.Abs(dyTotal) > Math.Abs(dxTotal) * 1.35f)
                    {
                        verticalFired = true;
                        return dyTotal < 0 ? TouchpadAction.TaskView : TouchpadAction.ShowDesktop;
                    }
                    if (Math.Abs(dxTotal) >= OpenThreshold && Math.Abs(dxTotal) >= Math.Abs(dyTotal))
                    {
                        horizontalActive = true;
                        stepAnchorX = normX;
                        return dxTotal > 0 ? TouchpadAction.StepRight : TouchpadAction.StepLeft;
                    }
                    return TouchpadAction.None;
                }

                if (horizontalActive)
                {
                    float stepDelta = normX - stepAnchorX;
                    if (stepDelta >= StepSpan)
                    {
                        stepAnchorX += StepSpan;
                        return TouchpadAction.StepRight;
                    }
                    if (stepDelta <= -StepSpan)
                    {
                        stepAnchorX -= StepSpan;
                        return TouchpadAction.StepLeft;
                    }
                }
                return TouchpadAction.None;
            }

            if (!tracking) return TouchpadAction.None;

            // Hybrid PTP controllers send 0 in continuation packets within a few milliseconds
            if (contactCount == 0 && (nowUtc - lastThreeUtc).TotalMilliseconds < HybridGapMs)
                return TouchpadAction.None;

            // 4+ fingers transitions cleanly without acting on leftover 3-finger state
            if (contactCount > 3)
            {
                bool wasHoriz = horizontalActive;
                ResetUnlocked();
                return wasHoriz ? TouchpadAction.Cancel : TouchpadAction.None;
            }

            // Fingers lifted (< 3): commit horizontally once brief transition settles
            if (lowCountUtc == DateTime.MinValue) lowCountUtc = nowUtc;
            if ((nowUtc - lowCountUtc).TotalMilliseconds >= ReleaseDebounceMs)
            {
                bool wasHoriz = horizontalActive;
                ResetUnlocked();
                return wasHoriz ? TouchpadAction.Commit : TouchpadAction.None;
            }
            return TouchpadAction.None;
            }
        }

        public TouchpadAction PollTimeout(DateTime nowUtc)
        {
            lock (sync)
            {
                if (!tracking) return TouchpadAction.None;
                bool settledLift = lowCountUtc != DateTime.MinValue && (nowUtc - lowCountUtc).TotalMilliseconds >= ReleaseDebounceMs;
                if (settledLift || (nowUtc - lastThreeUtc).TotalMilliseconds >= IdleLiftMs)
                {
                    bool wasHoriz = horizontalActive;
                    ResetUnlocked();
                    return wasHoriz ? TouchpadAction.Commit : TouchpadAction.None;
                }
                return TouchpadAction.None;
            }
        }
    }

    // Reads Windows Precision Touchpad HID packets via RIDEV_INPUTSINK without blocking cursor/scroll
    sealed class TouchpadHost
    {
        const int WM_INPUT = 0x00FF, WM_TIMER = 0x0113, WM_DESTROY = 0x0002, WM_QUIT = 0x0012;
        const int RID_INPUT = 0x10000003;
        const int RIM_TYPEHID = 2;
        const uint RIDI_PREPARSEDDATA = 0x20000005;
        const int RIDEV_REMOVE = 0x00000001, RIDEV_INPUTSINK = 0x00000100;
        const ushort UsagePageGeneric = 0x01, UsageX = 0x30, UsageY = 0x31;
        const ushort UsagePageDigitizer = 0x0D, UsageTouchPad = 0x05, UsageTipSwitch = 0x42, UsageContactCount = 0x54;
        const uint HIDP_STATUS_SUCCESS = 0x00110000;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE
        {
            public ushort UsagePage, Usage;
            public int Flags;
            public IntPtr Target;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTHEADER
        {
            public int Type, Size;
            public IntPtr Device, WParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HIDP_CAPS
        {
            public ushort Usage, UsagePage, InputReportByteLength, OutputReportByteLength, FeatureReportByteLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)]
            public ushort[] Reserved;
            public ushort NumberLinkCollectionNodes, NumberInputButtonCaps, NumberInputValueCaps, NumberInputDataIndices;
            public ushort NumberOutputButtonCaps, NumberOutputValueCaps, NumberOutputDataIndices;
            public ushort NumberFeatureButtonCaps, NumberFeatureValueCaps, NumberFeatureDataIndices;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        struct HIDP_VALUE_CAPS
        {
            [FieldOffset(0)] public ushort UsagePage;
            [FieldOffset(2)] public byte ReportID;
            [FieldOffset(3)] [MarshalAs(UnmanagedType.I1)] public bool IsAlias;
            [FieldOffset(4)] public ushort BitField;
            [FieldOffset(6)] public ushort LinkCollection;
            [FieldOffset(8)] public ushort LinkUsage;
            [FieldOffset(10)] public ushort LinkUsagePage;
            [FieldOffset(12)] [MarshalAs(UnmanagedType.I1)] public bool IsRange;
            [FieldOffset(13)] [MarshalAs(UnmanagedType.I1)] public bool IsStringRange;
            [FieldOffset(14)] [MarshalAs(UnmanagedType.I1)] public bool IsDesignatorRange;
            [FieldOffset(15)] [MarshalAs(UnmanagedType.I1)] public bool IsAbsolute;
            [FieldOffset(16)] [MarshalAs(UnmanagedType.I1)] public bool HasNull;
            [FieldOffset(17)] public byte Reserved;
            [FieldOffset(18)] public ushort BitSize;
            [FieldOffset(20)] public ushort ReportCount;
            [FieldOffset(32)] public uint UnitsExp;
            [FieldOffset(36)] public uint Units;
            [FieldOffset(40)] public int LogicalMin;
            [FieldOffset(44)] public int LogicalMax;
            [FieldOffset(48)] public int PhysicalMin;
            [FieldOffset(52)] public int PhysicalMax;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            [FieldOffset(60)] public ushort StringMin;
            [FieldOffset(62)] public ushort StringMax;
            [FieldOffset(64)] public ushort DesignatorMin;
            [FieldOffset(66)] public ushort DesignatorMax;
            [FieldOffset(68)] public ushort DataIndexMin;
            [FieldOffset(70)] public ushort DataIndexMax;
            [FieldOffset(56)] public ushort Usage;
        }

        [StructLayout(LayoutKind.Explicit, Size = 72)]
        struct HIDP_BUTTON_CAPS
        {
            [FieldOffset(0)] public ushort UsagePage;
            [FieldOffset(2)] public byte ReportID;
            [FieldOffset(3)] [MarshalAs(UnmanagedType.I1)] public bool IsAlias;
            [FieldOffset(4)] public ushort BitField;
            [FieldOffset(6)] public ushort LinkCollection;
            [FieldOffset(8)] public ushort LinkUsage;
            [FieldOffset(10)] public ushort LinkUsagePage;
            [FieldOffset(12)] [MarshalAs(UnmanagedType.I1)] public bool IsRange;
            [FieldOffset(13)] [MarshalAs(UnmanagedType.I1)] public bool IsStringRange;
            [FieldOffset(14)] [MarshalAs(UnmanagedType.I1)] public bool IsDesignatorRange;
            [FieldOffset(15)] [MarshalAs(UnmanagedType.I1)] public bool IsAbsolute;
            [FieldOffset(56)] public ushort UsageMin;
            [FieldOffset(58)] public ushort UsageMax;
            [FieldOffset(56)] public ushort Usage;
        }

        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASSEX
        {
            public int cbSize, style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground;
            public string lpszMenuName, lpszClassName;
            public IntPtr hIconSm;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool UnregisterClass(string cls, IntPtr inst);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowEx(int ex, string cls, string name, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out Native.MSG msg, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern bool DispatchMessage(ref Native.MSG msg);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint id, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr fn);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr h, IntPtr id);
        [DllImport("user32.dll")] static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devs, uint num, int size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw, int cmd, IntPtr data, ref uint size, int headerSize);
        [DllImport("user32.dll")] static extern uint GetRawInputDeviceInfo(IntPtr dev, uint cmd, IntPtr data, ref uint size);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

        [DllImport("hid.dll")] static extern uint HidP_GetCaps(IntPtr preparsed, out HIDP_CAPS caps);
        [DllImport("hid.dll")] static extern uint HidP_GetValueCaps(ushort reportType, [Out] HIDP_VALUE_CAPS[] caps, ref ushort len, IntPtr preparsed);
        [DllImport("hid.dll")] static extern uint HidP_GetButtonCaps(ushort reportType, [Out] HIDP_BUTTON_CAPS[] caps, ref ushort len, IntPtr preparsed);
        [DllImport("hid.dll")]
        static extern uint HidP_GetUsageValue(ushort reportType, ushort usagePage, ushort linkCol, ushort usage, out uint val, IntPtr preparsed, byte[] report, int len);
        [DllImport("hid.dll")]
        static extern uint HidP_GetUsages(ushort reportType, ushort usagePage, ushort linkCol, [Out] ushort[] usages, ref uint len, IntPtr preparsed, byte[] report, int lenReport);

        sealed class DevCaps : IDisposable
        {
            public IntPtr Preparsed;
            public bool Valid, HasTipSwitch;
            public byte ReportId;
            public ushort CountCol, FirstCol;
            public ushort[] Cols;
            public int MinX, SpanX, MinY, SpanY;
            public ushort BitsX, BitsY;

            public void Dispose()
            {
                if (Preparsed != IntPtr.Zero) { Marshal.FreeHGlobal(Preparsed); Preparsed = IntPtr.Zero; }
            }
        }

        public event Action<TouchpadAction> ActionTriggered;

        readonly TouchpadTracker tracker = new TouchpadTracker();
        readonly Dictionary<IntPtr, DevCaps> devs = new Dictionary<IntPtr, DevCaps>();
        readonly ushort[] tipUsages = new ushort[16];
        readonly ManualResetEvent ready = new ManualResetEvent(false);

        Thread thread;
        uint threadId;
        IntPtr hwnd;
        WndProc proc;

        public void Start()
        {
            if (thread != null) return;
            ready.Reset();
            thread = new Thread(Loop) { IsBackground = true, Name = "TygTouchpad" };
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
            tracker.Reset();
        }

        public void Reset() { tracker.Reset(); }
        public void ClearHorizontal() { tracker.ClearHorizontal(); }

        void Loop()
        {
            threadId = GetCurrentThreadId();
            IntPtr inst = GetModuleHandle(null);
            const string clsName = "TygTouchpadSink";
            proc = WindowProc;
            var wc = new WNDCLASSEX
            {
                cbSize = Marshal.SizeOf(typeof(WNDCLASSEX)),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc),
                hInstance = inst,
                lpszClassName = clsName
            };
            RegisterClassEx(ref wc);
            hwnd = CreateWindowEx(0, clsName, "", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, inst, IntPtr.Zero);
            if (hwnd != IntPtr.Zero)
            {
                var rid = new[]
                {
                    new RAWINPUTDEVICE { UsagePage = UsagePageDigitizer, Usage = UsageTouchPad, Flags = RIDEV_INPUTSINK, Target = hwnd }
                };
                if (!RegisterRawInputDevices(rid, 1, Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                    Log.Write("touchpad raw input: " + Marshal.GetLastWin32Error());
                SetTimer(hwnd, (IntPtr)1, 35, IntPtr.Zero);
            }
            ready.Set();

            Native.MSG m;
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);

            if (hwnd != IntPtr.Zero)
            {
                KillTimer(hwnd, (IntPtr)1);
                var rm = new[] { new RAWINPUTDEVICE { UsagePage = UsagePageDigitizer, Usage = UsageTouchPad, Flags = RIDEV_REMOVE, Target = IntPtr.Zero } };
                RegisterRawInputDevices(rm, 1, Marshal.SizeOf(typeof(RAWINPUTDEVICE)));
                DestroyWindow(hwnd);
                hwnd = IntPtr.Zero;
            }
            UnregisterClass(clsName, inst);
            foreach (var d in devs.Values) d.Dispose();
            devs.Clear();
        }

        IntPtr WindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            if (msg == WM_INPUT) ReadRawInput(l);
            else if (msg == WM_TIMER)
            {
                var act = tracker.PollTimeout(DateTime.UtcNow);
                if (act != TouchpadAction.None) Emit(act);
                return IntPtr.Zero;
            }
            else if (msg == WM_DESTROY) return IntPtr.Zero;
            return DefWindowProc(h, msg, w, l);
        }

        void ReadRawInput(IntPtr rawHandle)
        {
            uint size = 0;
            int hdrSize = Marshal.SizeOf(typeof(RAWINPUTHEADER));
            if (GetRawInputData(rawHandle, RID_INPUT, IntPtr.Zero, ref size, hdrSize) != 0 || size < hdrSize + 8) return;
            IntPtr buf = Marshal.AllocHGlobal((int)size);
            try
            {
                if (GetRawInputData(rawHandle, RID_INPUT, buf, ref size, hdrSize) != size) return;
                var hdr = (RAWINPUTHEADER)Marshal.PtrToStructure(buf, typeof(RAWINPUTHEADER));
                if (hdr.Type != RIM_TYPEHID) return;
                DevCaps caps = GetCaps(hdr.Device);
                if (caps == null || !caps.Valid) return;

                int dwSizeHid = Marshal.ReadInt32(buf, hdrSize);
                int dwCount = Marshal.ReadInt32(buf, hdrSize + 4);
                if (dwSizeHid <= 0 || dwCount <= 0 || hdrSize + 8 + (long)dwSizeHid * dwCount > size) return;

                var report = new byte[dwSizeHid];
                var now = DateTime.UtcNow;
                for (int i = 0; i < dwCount; i++)
                {
                    Marshal.Copy(new IntPtr(buf.ToInt64() + hdrSize + 8 + i * dwSizeHid), report, 0, dwSizeHid);
                    if (caps.ReportId != 0 && report[0] != caps.ReportId) continue;
                    uint rawCnt, rawX, rawY;
                    if (HidP_GetUsageValue(0, UsagePageDigitizer, caps.CountCol, UsageContactCount, out rawCnt, caps.Preparsed, report, dwSizeHid) != HIDP_STATUS_SUCCESS)
                        continue;
                    float nx = 0f, ny = 0f;
                    if (rawCnt == 3)
                    {
                        ushort col = ActiveContactCol(caps, report, dwSizeHid);
                        if (HidP_GetUsageValue(0, UsagePageGeneric, col, UsageX, out rawX, caps.Preparsed, report, dwSizeHid) != HIDP_STATUS_SUCCESS) continue;
                        if (HidP_GetUsageValue(0, UsagePageGeneric, col, UsageY, out rawY, caps.Preparsed, report, dwSizeHid) != HIDP_STATUS_SUCCESS) continue;
                        int sx = SignExtend(rawX, caps.BitsX, caps.MinX);
                        int sy = SignExtend(rawY, caps.BitsY, caps.MinY);
                        nx = (float)(sx - caps.MinX) / caps.SpanX;
                        ny = (float)(sy - caps.MinY) / caps.SpanY;
                    }
                    var act = tracker.Feed((int)rawCnt, nx, ny, now);
                    if (act != TouchpadAction.None) Emit(act);
                }
            }
            catch (Exception ex) { Log.Write("touchpad read: " + ex.Message); }
            finally { Marshal.FreeHGlobal(buf); }
        }

        ushort ActiveContactCol(DevCaps caps, byte[] report, int len)
        {
            if (caps.HasTipSwitch && caps.Cols != null)
            {
                foreach (ushort col in caps.Cols)
                {
                    uint cnt = (uint)tipUsages.Length;
                    if (HidP_GetUsages(0, UsagePageDigitizer, col, tipUsages, ref cnt, caps.Preparsed, report, len) != HIDP_STATUS_SUCCESS) continue;
                    for (uint i = 0; i < cnt; i++)
                        if (tipUsages[i] == UsageTipSwitch) return col;
                }
            }
            return caps.FirstCol;
        }

        static int SignExtend(uint raw, ushort bits, int logicalMin)
        {
            if (logicalMin < 0 && bits > 0 && bits < 32 && (raw & (1u << (bits - 1))) != 0)
                return (int)(raw | (~0u << bits));
            return (int)raw;
        }

        DevCaps GetCaps(IntPtr dev)
        {
            DevCaps d;
            if (devs.TryGetValue(dev, out d)) return d;
            d = new DevCaps();
            devs[dev] = d;
            uint pSize = 0;
            if (GetRawInputDeviceInfo(dev, RIDI_PREPARSEDDATA, IntPtr.Zero, ref pSize) != 0 || pSize == 0) return d;
            IntPtr pp = Marshal.AllocHGlobal((int)pSize);
            try
            {
                if (GetRawInputDeviceInfo(dev, RIDI_PREPARSEDDATA, pp, ref pSize) == uint.MaxValue) { Marshal.FreeHGlobal(pp); return d; }
                HIDP_CAPS caps;
                if (HidP_GetCaps(pp, out caps) != HIDP_STATUS_SUCCESS || caps.NumberInputValueCaps == 0) { Marshal.FreeHGlobal(pp); return d; }
                ushort n = caps.NumberInputValueCaps;
                var list = new HIDP_VALUE_CAPS[n];
                if (HidP_GetValueCaps(0, list, ref n, pp) != HIDP_STATUS_SUCCESS) { Marshal.FreeHGlobal(pp); return d; }

                bool hasCnt = false;
                ushort cntCol = 0;
                byte repId = 0;
                for (int i = 0; i < n; i++)
                {
                    var v = list[i];
                    if (!v.IsRange && v.UsagePage == UsagePageDigitizer && v.Usage == UsageContactCount)
                    {
                        hasCnt = true;
                        cntCol = v.LinkCollection;
                        repId = v.ReportID;
                        break;
                    }
                }

                var xByCol = new Dictionary<ushort, HIDP_VALUE_CAPS>();
                var yByCol = new Dictionary<ushort, HIDP_VALUE_CAPS>();
                for (int i = 0; i < n; i++)
                {
                    var v = list[i];
                    if (v.IsRange || !v.IsAbsolute) continue;
                    if (repId != 0 && v.ReportID != repId) continue;
                    if (v.UsagePage == UsagePageGeneric && v.Usage == UsageX) xByCol[v.LinkCollection] = v;
                    else if (v.UsagePage == UsagePageGeneric && v.Usage == UsageY) yByCol[v.LinkCollection] = v;
                }

                var cols = new List<ushort>();
                foreach (var col in xByCol.Keys)
                    if (col > 0 && yByCol.ContainsKey(col)) cols.Add(col);
                cols.Sort();
                if (cols.Count == 0 && xByCol.ContainsKey(0) && yByCol.ContainsKey(0))
                    cols.Add(0);

                if (!hasCnt || cols.Count == 0) { Marshal.FreeHGlobal(pp); return d; }
                ushort bestCol = cols[0];
                var xc = xByCol[bestCol];
                var yc = yByCol[bestCol];
                int spanX = xc.LogicalMax - xc.LogicalMin;
                int spanY = yc.LogicalMax - yc.LogicalMin;
                if (spanX <= 0 || spanY <= 0) { Marshal.FreeHGlobal(pp); return d; }

                bool hasTip = false;
                if (caps.NumberInputButtonCaps > 0)
                {
                    ushort bn = caps.NumberInputButtonCaps;
                    var blist = new HIDP_BUTTON_CAPS[bn];
                    if (HidP_GetButtonCaps(0, blist, ref bn, pp) == HIDP_STATUS_SUCCESS)
                    {
                        for (int i = 0; i < bn; i++)
                        {
                            var b = blist[i];
                            if (repId != 0 && b.ReportID != repId) continue;
                            bool match = b.IsRange ? (b.UsageMin <= UsageTipSwitch && UsageTipSwitch <= b.UsageMax) : (b.Usage == UsageTipSwitch);
                            if (b.UsagePage == UsagePageDigitizer && match) { hasTip = true; break; }
                        }
                    }
                }

                d.Preparsed = pp;
                d.ReportId = repId;
                d.CountCol = cntCol;
                d.FirstCol = bestCol;
                d.Cols = cols.ToArray();
                d.HasTipSwitch = hasTip;
                d.MinX = xc.LogicalMin;
                d.SpanX = spanX;
                d.BitsX = xc.BitSize;
                d.MinY = yc.LogicalMin;
                d.SpanY = spanY;
                d.BitsY = yc.BitSize;
                d.Valid = true;
                return d;
            }
            catch (Exception)
            {
                if (d.Preparsed == IntPtr.Zero) Marshal.FreeHGlobal(pp);
                return d;
            }
        }

        void Emit(TouchpadAction act)
        {
            var h = ActionTriggered;
            if (h != null) h(act);
        }
    }

    partial class Island
    {
        TouchpadHost touchpad;

        bool WantsTouchpadGestures()
        {
            return !DockWindow.Dry && WantsTouchpadSetting() && !CompanionOwns(Companion.TouchpadCap);
        }

        internal bool WantsTouchpadSetting()
        {
            string mode = settings.Get("dockbar.touchpad", "auto");
            if (mode == "off") return false;
            if (mode == "always") return true;
            return DockBarOn && settings.GetBool("dockbar.replace", false);
        }

        void ApplyTouchpad()
        {
            bool want = WantsTouchpadGestures();
            SyncWinSwipe();
            if (want && touchpad == null)
            {
                touchpad = new TouchpadHost();
                touchpad.ActionTriggered += act =>
                {
                    try { BeginInvoke(new Action(delegate { HandleTouchpad(act); })); }
                    catch (Exception) { }
                };
                touchpad.Start();
            }
            else if (!want && touchpad != null)
            {
                touchpad.Stop();
                touchpad = null;
            }
        }

        void HandleTouchpad(TouchpadAction act)
        {
            if (dormant) return;
            switch (act)
            {
                case TouchpadAction.StepRight:
                    if (altTab != null) altTab.TouchStep(1);
                    break;
                case TouchpadAction.StepLeft:
                    if (altTab != null) altTab.TouchStep(-1);
                    break;
                case TouchpadAction.Commit:
                    if (altTab != null) altTab.TouchCommit();
                    break;
                case TouchpadAction.Cancel:
                    if (altTab != null) altTab.TouchCancel();
                    break;
                case TouchpadAction.TaskView:
                    if (altTab != null && altTab.TouchActive) altTab.TouchCancel();
                    StartKey.SendWinKey(0x09);
                    break;
                case TouchpadAction.ShowDesktop:
                    if (altTab != null && altTab.TouchActive) altTab.TouchCancel();
                    else ShellApp.Verb("ToggleDesktop");
                    break;
            }
        }

        // Test copies never touch the real Windows setting
        void SyncWinSwipe()
        {
            if (Settings.TestMode || DockWindow.Dry) return;
            if (!WantsTouchpadSetting()) { WinSwipe.Release(settings); return; }
            if (WinSwipe.Own(settings))
                ShowInfo('\0', Lang.T("Gestur 3 jari dipegang Tyg"), Lang.T("Pengalih Windows hilang setelah keluar-masuk akun"), true);
        }

        internal void ClearTouchpadHorizontal()
        {
            if (touchpad != null) touchpad.ClearHorizontal();
        }
    }
}
