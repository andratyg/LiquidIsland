using System;
using Microsoft.Win32;

namespace Tyg
{
    // Windows runs its own 3-finger swipe beside Tyg's, so both switchers showed.
    // No API changes it live; Windows reads this value at sign-in. Tyg turns it off
    // while its gestures are on and gives back the old value only when they go off,
    // never on exit: a shutdown that restores it would undo it before the next sign-in.
    static class WinSwipe
    {
        internal static string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\PrecisionTouchPad";
        const string Value = "ThreeFingerSlideEnabled";
        // Old value Tyg gives back: a number, or "default" when it was unset
        const string SavedKey = "touchpad.winslide";

        // True when Tyg just turned Windows' swipe off (worth telling the user once)
        internal static bool Own(Settings s)
        {
            if (s.Has(SavedKey)) return false;
            int? now = Read();
            // Already off, by the user: nothing of ours to give back later
            if (now == 0) return false;
            s.Set(SavedKey, now.HasValue ? now.Value.ToString() : "default");
            s.Save();
            Write(0);
            Log.Write("touchpad: Windows 3-finger swipe off, was " + s.Get(SavedKey, ""));
            return true;
        }

        internal static void Release(Settings s)
        {
            string saved = s.Get(SavedKey, "");
            if (saved.Length == 0) return;
            int old;
            if (saved == "default") Delete();
            else if (int.TryParse(saved, out old)) Write(old);
            s.Remove(SavedKey);
            s.Save();
            Log.Write("touchpad: Windows 3-finger swipe back to " + saved);
        }

        internal static bool Owned(Settings s) { return s.Has(SavedKey); }

        static int? Read()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    object v = k == null ? null : k.GetValue(Value);
                    return v is int ? (int?)(int)v : null;
                }
            }
            catch (Exception) { return null; }
        }

        static void Write(int v)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(KeyPath)) k.SetValue(Value, v, RegistryValueKind.DWord); }
            catch (Exception ex) { Log.Write("touchpad: " + ex.Message); }
        }

        static void Delete()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(KeyPath, true)) if (k != null) k.DeleteValue(Value, false); }
            catch (Exception ex) { Log.Write("touchpad: " + ex.Message); }
        }
    }
}
