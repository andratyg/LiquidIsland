using System;
using System.Threading;

namespace Tyg
{
    // power.saver: auto (unplugged or Windows energy saver), on, off. While saving, live areas,
    // glass reads and the visualizer run less often, so the laptop stays cooler
    static class Saver
    {
        static volatile string mode = "auto";
        static volatile bool saving;
        static int readTick, read;

        public static string Clean(string v) { return v == "on" || v == "off" ? v : "auto"; }

        // From settings; takes effect on the next read
        public static string Mode
        {
            get { return mode; }
            set { mode = Clean(value); Interlocked.Exchange(ref read, 0); }
        }

        // ac: ACLineStatus (0 battery, 1 mains, 255 unknown); flag: SystemStatusFlag (1 energy saver)
        public static bool Decide(string mode, bool known, byte ac, byte flag)
        {
            if (mode == "on") return true;
            if (mode == "off") return false;
            return known && (ac == 0 || flag == 1);
        }

        // Read at most every 2 seconds; safe from any thread
        public static bool Saving
        {
            get
            {
                int now = Environment.TickCount;
                if (Volatile.Read(ref read) == 0 || unchecked(now - Volatile.Read(ref readTick)) > 2000)
                {
                    Native.SYSTEM_POWER_STATUS ps;
                    bool known = Native.GetSystemPowerStatus(out ps);
                    saving = Decide(mode, known, ps.ACLineStatus, ps.SystemStatusFlag);
                    Volatile.Write(ref readTick, now);
                    Volatile.Write(ref read, 1);
                }
                return saving;
            }
        }

        // Glass and Dock frost: look at the screen less often while saving
        public const int GlassBusyMs = 250, GlassSavingBusyMs = 600, GlassRestMs = 3000, GlassSavingRestMs = 6000;

        public static int GlassBusy(bool saving) { return saving ? GlassSavingBusyMs : GlassBusyMs; }

        // Unchanged backdrop: wait doubles per still look, up to the rest
        public static int GlassStill(int still, bool saving)
        {
            int ms = GlassBusy(saving) << Math.Min(4, Math.Max(0, still));
            return Math.Min(saving ? GlassSavingRestMs : GlassRestMs, ms);
        }

        // Panel plates: at most this often
        public static int PanelPlateMs(bool saving) { return saving ? 1000 : 400; }

        // Spectrum: one FFT per visualizer frame (24 fps, 16 fps while saving)
        public static int FftMs(bool saving) { return saving ? 63 : 42; }
    }
}
