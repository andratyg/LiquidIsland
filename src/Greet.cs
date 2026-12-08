using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    // Charger glow on the power toast, and the greeting after time away
    partial class Island
    {
        const double SweepSeconds = 0.9, RingSeconds = 0.7;
        const double GreetGapHours = 3, AwayHours = 1;
        DateTime chargeFxUtc = DateTime.MinValue;
        // Last greeting and last lock, UTC
        DateTime greetUtc = DateTime.MinValue, lockedUtc = DateTime.MinValue;

        bool ChargeFxOn { get { return settings.GetBool("island.chargefx", true) && !Anim.Reduced; } }

        // Light sweep across the pill: 0..1 left to right (right to left when unplugged), -1 when over
        internal static float ChargeSweep(double seconds, bool reverse)
        {
            if (seconds < 0 || seconds >= SweepSeconds) return -1;
            float t = Ease.InOutCubic((float)(seconds / SweepSeconds));
            return reverse ? 1 - t : t;
        }

        // Ring around the battery: 0..1 through each pulse, -1 once all have played
        internal static float ChargeRing(double seconds, int pulses)
        {
            if (seconds < 0 || seconds >= RingSeconds * pulses) return -1;
            return (float)((seconds % RingSeconds) / RingSeconds);
        }

        static int RingPulses(string kind) { return kind == "full" ? 2 : 1; }

        bool ChargeFxMoving(DateTime now)
        {
            if (current != View.Power || chargeFxUtc == DateTime.MinValue) return false;
            double s = (now - chargeFxUtc).TotalSeconds;
            return s < Math.Max(SweepSeconds, RingSeconds * 2);
        }

        // Drawn over the power toast; the sweep stays inside the straight part of the pill
        void DrawChargeFx(float w, float h, float batteryX, DateTime now)
        {
            string kind = toast != null ? toast.Data as string : null;
            if (!ChargeFxOn || chargeFxUtc == DateTime.MinValue || (kind != "plug" && kind != "unplug" && kind != "full")) return;
            double s = (now - chargeFxUtc).TotalSeconds;
            bool plugged = kind != "unplug";
            var glow = plugged ? p.T.Positive : p.T.Sub;
            var g = p.G;

            float sweep = ChargeSweep(s, !plugged);
            if (sweep >= 0)
            {
                float band = h * 1.6f, left = h / 2, right = w - h / 2;
                float cx = left - band / 2 + sweep * (right - left + band);
                var state = g.Save();
                g.SetClip(new RectangleF(left, 0, right - left, h));
                // Fades in and out so the band never pops at the ends
                int peak = (int)(70 * Math.Sin(Math.PI * Math.Min(1, s / SweepSeconds)));
                var bandRect = new RectangleF(cx - band / 2, 0, band, h);
                using (var brush = new LinearGradientBrush(bandRect, Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal))
                {
                    var blend = new ColorBlend(3);
                    blend.Colors = new[] { Color.FromArgb(0, glow), Color.FromArgb(Math.Max(0, peak), glow), Color.FromArgb(0, glow) };
                    blend.Positions = new[] { 0f, 0.5f, 1f };
                    brush.InterpolationColors = blend;
                    g.FillRectangle(brush, bandRect);
                }
                g.Restore(state);
            }

            float ring = ChargeRing(s, RingPulses(kind));
            if (ring >= 0)
            {
                // Grows out of the battery when plugged in, closes on it when unplugged
                float k = plugged ? ring : 1 - ring;
                float bx = batteryX + 14, cy = h / 2, r = 8 + k * Math.Min(14, h / 2 - 6);
                int alpha = (int)(150 * (1 - ring));
                using (var pen = new Pen(Color.FromArgb(alpha, glow), 1.6f))
                    g.DrawEllipse(pen, bx - r, cy - r, r * 2, r * 2);
            }
        }

        // Pagi until 11, siang until 15, sore until 18, then malam (Lang keys)
        internal static string DayWord(int hour)
        {
            return hour >= 4 && hour < 11 ? "Pagi" : hour >= 11 && hour < 15 ? "Siang" : hour >= 15 && hour < 18 ? "Sore" : "Malam";
        }

        // Once per 3 hours; after an unlock only when away for an hour or more
        internal static bool GreetDue(bool on, bool unlock, DateTime nowUtc, DateTime lastUtc, DateTime lockedUtc)
        {
            if (!on) return false;
            if (lastUtc != DateTime.MinValue && (nowUtc - lastUtc).TotalHours < GreetGapHours) return false;
            if (unlock && (lockedUtc == DateTime.MinValue || (nowUtc - lockedUtc).TotalHours < AwayHours)) return false;
            return true;
        }

        // Weather, then the next class within 3 hours; the time when neither is known
        string GreetDetail()
        {
            string weatherText = WeatherLine();
            var next = NextClass();
            string cls = next != null && (next.Start - DateTime.Now).TotalHours < 3 ? Lang.F("{0} pukul {1}", next.Title, Fmt.Hm(next.Start)) : null;
            if (weatherText != null && cls != null) return weatherText + " · " + cls;
            return weatherText ?? cls ?? Fmt.Hm(DateTime.Now);
        }

        // Start of Tyg: the greeting always shows
        void GreetAtStart()
        {
            greetUtc = DateTime.UtcNow;
            int hour = DateTime.Now.Hour;
            ShowInfo('\0', Greeting(Lang.T(DayWord(hour))), Fmt.Hm(DateTime.Now), true);
            if (settings.GetBool("island.greet", true)) EyesReact(EyeMood.Surprised, 0);
        }

        // Back at the desk after an hour or more
        void GreetOnUnlock()
        {
            var nowUtc = DateTime.UtcNow;
            if (!GreetDue(settings.GetBool("island.greet", true), true, nowUtc, greetUtc, lockedUtc)) return;
            if (fullscreen || hiddenByUser || RapatOn || ScreenRecShown || Sharing) return;
            greetUtc = nowUtc;
            int hour = DateTime.Now.Hour;
            ShowInfo(hour >= 18 || hour < 4 ? Ink.IcoQuiet : Ink.IcoSun, Greeting(Lang.T(DayWord(hour))), GreetDetail());
            EyesReact(EyeMood.Surprised, 0);
            PlayGreetingVoice();
        }
    }
}
