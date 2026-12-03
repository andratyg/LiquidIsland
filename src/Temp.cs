using System;
using System.IO;
using System.Text;

namespace Tyg
{
    // Laptop temperature: where it shows, and the overheat warning
    partial class Island
    {
        readonly Thermal thermal = new Thermal();

        public static readonly int[] TempCooldowns = { 1, 3, 5, 10 };
        // Must cool this far under the limit before a new episode can start
        const int TempHysteresis = 3;

        bool TempWarnOn { get { return settings.GetBool("temp.warn", true); } }
        int TempLimit { get { return Math.Max(70, Math.Min(95, settings.GetInt("temp.limit", 85))); } }
        int TempCooldown { get { int m = settings.GetInt("temp.cooldown", 5); return Array.IndexOf(TempCooldowns, m) >= 0 ? m : 5; } }

        bool TempInSlot { get { return settings.Get("idle.left", "") == "temp" || settings.Get("idle.right", "") == "temp"; } }

        // Places that show a figure; each needs a faster read than the warning alone
        bool WantsTempShown
        {
            get
            {
                return (dockWin != null && WantsDockWidget("temp"))
                    || (topBar != null && TopBarOn && settings.GetBool("bar.temp", false))
                    || TempInSlot
                    || (expanded && page == PageHome && Array.IndexOf(homeCards, HomeCard.System) >= 0)
                    || (prefs != null && !prefs.IsDisposed);
            }
        }

        bool tempActive, tempOver;
        int tempHotReads;
        DateTime tempNextUtc = DateTime.MinValue, tempWarnedUtc = DateTime.MinValue, tempCountedRead = DateTime.MinValue;
        string tempShownSig = "";

        // Once a second from ClockTick; true when the idle slot needs a redraw
        bool TempTick(DateTime nowUtc)
        {
            Thermal.Fahrenheit = settings.Get("temp.unit", "c") == "f";
            bool shown = WantsTempShown, warn = TempWarnOn;
            if (!shown && !warn)
            {
                if (tempActive) { tempActive = false; tempOver = false; tempHotReads = 0; thermal.Idle(); }
                return false;
            }
            tempActive = true;
            if (nowUtc >= tempNextUtc)
            {
                tempNextUtc = nowUtc.AddSeconds(shown ? 3 : 10);
                thermal.Sample(onAc || !hasBattery);
            }
            if (warn) TempWarnCheck(nowUtc);
            else { tempOver = false; tempHotReads = 0; }
            string sig = thermal.Any ? Thermal.Format(thermal.MainC) : "";
            if (sig == tempShownSig) return false;
            tempShownSig = sig;
            return current == View.Idle && TempInSlot;
        }

        void TempWarnCheck(DateTime nowUtc)
        {
            if (!thermal.Any || thermal.ReadUtc == tempCountedRead) return;
            tempCountedRead = thermal.ReadUtc;
            string part;
            double c = thermal.HotC(out part);
            int limit = TempLimit;
            // Hysteresis: an episode ends only once it cools a few degrees under the limit
            if (c < limit - TempHysteresis) { tempOver = false; tempHotReads = 0; return; }
            if (!tempOver)
            {
                if (c < limit) { tempHotReads = 0; return; }
                // Two reads in a row: a short spike is not a warning
                if (++tempHotReads < 2) return;
                tempOver = true;
            }
            // Start of an episode, then a reminder while still at the limit, never more often than the chosen pause
            if (c < limit || (nowUtc - tempWarnedUtc).TotalMinutes < TempCooldown) return;
            tempWarnedUtc = nowUtc;
            ShowTempWarn(part, c, false);
        }

        void ShowTempWarn(string part, double c, bool test)
        {
            var t = ShowToast(View.Info, 6, 3, false, test);
            if (t != null)
            {
                t.Glyph = IcoAlert;
                t.Kind = 2;
                t.Title = Lang.F("{0} panas: {1}", part, Thermal.Format(c));
                t.Detail = test ? Lang.T("Contoh peringatan suhu") : Lang.F("Di atas batas {0}. Beri jeda atau cek ventilasi", Thermal.Format(TempLimit));
            }
            if (!settings.GetBool("temp.sound", false)) return;
            if (!test && (Native.DoNotDisturb() || MeetingOn || PrompterOn)) return;
            string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Exclamation.wav");
            if (File.Exists(wav)) PlaySound(wav, IntPtr.Zero, 0x0001 | 0x0002 | 0x20000);
        }

        // Settings button: the real look and sound, with today's reading when there is one
        public void TestTempWarn()
        {
            string part = "CPU";
            double c = TempLimit + 2;
            if (thermal.Any) c = thermal.HotC(out part);
            ShowTempWarn(part, c, true);
        }

        // One line for tooltips and Settings: each part with where it came from
        public string TempTip()
        {
            if (!thermal.Any) return Lang.T("Sensor suhu belum terbaca");
            var sb = new StringBuilder();
            if (thermal.HasCpu) sb.Append("CPU ").Append(Thermal.Format(thermal.CpuC)).Append(" (").Append(thermal.CpuFrom).Append(')');
            if (thermal.HasGpu)
            {
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append("GPU ").Append(Thermal.Format(thermal.GpuC)).Append(" (").Append(thermal.GpuFrom).Append(')');
            }
            return sb.ToString();
        }

        // Color for a figure: warm 10 under the limit, hot at it
        public System.Drawing.Color TempColor(double c, Tone t)
        {
            if (double.IsNaN(c)) return t.Text;
            int limit = TempLimit;
            return c >= limit ? t.Negative : c >= limit - 10 ? t.Warning : t.Text;
        }
    }
}
