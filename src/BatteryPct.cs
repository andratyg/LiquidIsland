namespace Tyg
{
    // Battery percentage beside the battery icon in the Dock and the top bar
    partial class Island
    {
        // Room for "100%" beside the icon; fixed so nothing shifts as the number changes
        public const float BatteryPctW = 32;

        // Setting battery.percent: "off", "battery" (only while unplugged), "always"
        public static bool ShowsBatteryPercent(string mode, bool onAc)
        {
            return mode == "always" || (mode == "battery" && !onAc);
        }

        public bool BatteryPercentShown { get { return hasBattery && ShowsBatteryPercent(settings.Get("battery.percent", "off"), onAc); } }
    }
}
