using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Tyg
{
    // Focus extras: auto cycles, today's tally, a nudge when a distracting app comes up
    partial class Island
    {
        // Length of the running focus block, for the next cycle
        TimeSpan focusLen = TimeSpan.FromMinutes(25);
        // Focus blocks done in a row; every fourth earns the long break
        int focusRound;
        int focusStrays;
        readonly Dictionary<string, DateTime> strayUtc = new Dictionary<string, DateTime>();

        bool FocusCycle { get { return settings.GetBool("focus.cycle", false); } }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

        // Called by StartTimer for a fresh focus block
        void FocusBegan(TimeSpan span, bool fromCycle)
        {
            focusLen = span;
            focusStrays = 0;
            strayUtc.Clear();
            if (!fromCycle) focusRound = 0;
        }

        // A block ran to the end: count it for today, pick the break
        int FocusFinished()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (settings.Get("focus.day", "") != today)
            {
                settings.Set("focus.day", today);
                settings.Set("focus.n", 0);
                settings.Set("focus.min", 0);
            }
            settings.Set("focus.n", settings.GetInt("focus.n", 0) + 1);
            settings.Set("focus.min", settings.GetInt("focus.min", 0) + (int)Math.Round(focusLen.TotalMinutes));
            settings.Save();
            focusRound++;
            ScreenFocusDone();
            int rest = Math.Max(1, settings.GetInt("focus.break", 5));
            if (FocusCycle && focusRound % 4 == 0) rest = Math.Max(rest, settings.GetInt("focus.long", 15));
            return rest;
        }

        // "Hari ini 3 sesi · 75 menit"
        string FocusToday()
        {
            if (settings.Get("focus.day", "") != DateTime.Now.ToString("yyyy-MM-dd")) return "";
            int n = settings.GetInt("focus.n", 0);
            return n == 0 ? "" : Lang.F("Hari ini {0} sesi · {1} menit", n, settings.GetInt("focus.min", 0));
        }

        string FocusStrayText()
        {
            return focusStrays == 0 ? "" : Lang.F("{0}x tergoda buka aplikasi lain", focusStrays);
        }

        // Break over: next block starts by itself when cycling
        bool FocusNextCycle(DateTime now)
        {
            if (!FocusCycle) return false;
            timerKind = TimerKind.Focus;
            timerPaused = false;
            timerStartUtc = now;
            timerEndUtc = now + focusLen;
            FocusBegan(focusLen, true);
            ShowInfo('\0', Lang.F("Fokus sesi {0}", focusRound + 1), Lang.T("selesai ") + Fmt.Hm(timerEndUtc.ToLocalTime()), true);
            return true;
        }

        // Front window changed: nudge once a minute per app while focusing
        void FocusGuard(IntPtr hwnd)
        {
            if (timerKind != TimerKind.Focus || timerPaused || !settings.GetBool("focus.guard", false)) return;
            string[] list = CommaList(settings.Get("focus.apps", ""));
            if (list.Length == 0 || hwnd == IntPtr.Zero) return;
            uint pid;
            WindowPid(hwnd, out pid);
            if (pid == ownPid) return;
            string exe = ExeOf(pid);
            if (exe == FrameHost) exe = HostedExe(hwnd, pid);
            var sb = new StringBuilder(512);
            GetWindowText(hwnd, sb, sb.Capacity);
            string title = sb.ToString();
            string hit = FocusMatch(list, exe, title);
            if (hit == null) return;
            DateTime last;
            var now = DateTime.UtcNow;
            if (strayUtc.TryGetValue(hit, out last) && (now - last).TotalSeconds < 60) return;
            strayUtc[hit] = now;
            focusStrays++;
            EyesReact(EyeMood.Happy, 0);
            ShowInfo('\0', Lang.F("Lagi fokus · {0}", hit), Lang.F("sisa {0}", TimerClock()), true);
        }

        // Entry "discord" or "discord.exe" matches the app; anything else also the window title (sites in a browser)
        static string FocusMatch(string[] list, string exe, string title)
        {
            string stem = exe.EndsWith(".exe", StringComparison.Ordinal) ? exe.Substring(0, exe.Length - 4) : exe;
            foreach (var raw in list)
            {
                string item = raw.Trim().ToLowerInvariant();
                if (item.Length < 2) continue;
                if (item == exe || item == stem) return raw.Trim();
                if (!item.EndsWith(".exe", StringComparison.Ordinal) && title.IndexOf(item, StringComparison.OrdinalIgnoreCase) >= 0) return raw.Trim();
            }
            return null;
        }
    }
}
