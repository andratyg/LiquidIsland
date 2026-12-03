using System;
using System.Globalization;

namespace Tyg
{
    // Idle side slots: clock, date, battery, weather, laptop temperature
    partial class Island
    {
        public static readonly string[] SlotIds = { "", "clock", "date", "battery", "weather", "temp" };
        public static readonly string[] SlotNames = { "Kosong", "Jam", "Tanggal", "Baterai", "Cuaca", "Suhu laptop" };

        string SlotText(string key)
        {
            switch (settings.Get(key, ""))
            {
                case "clock": return Fmt.Hm(DateTime.Now);
                case "date": return DateTime.Now.ToString("ddd d", Lang.English ? CultureInfo.InvariantCulture : new CultureInfo("id-ID"));
                case "battery": return hasBattery ? battery + "%" : "";
                case "weather": return weather != null ? weather.Temp + "°" : "";
                // With the unit, unlike the weather's bare degrees
                case "temp": return thermal.Any ? Thermal.Format(thermal.MainC) : "";
            }
            return "";
        }

        float SlotWidth(string key)
        {
            string t = SlotText(key);
            if (t.Length == 0) return 0;
            float m = p.G == null ? t.Length * 7.5f : p.Measure(t, Ink.Semi(12f));
            return m + 22;
        }

        // Clock and date need a minute tick
        bool SlotsTimed()
        {
            string l = settings.Get("idle.left", ""), r = settings.Get("idle.right", "");
            return l == "clock" || l == "date" || r == "clock" || r == "date";
        }
    }
}
