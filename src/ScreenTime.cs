using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Tyg
{
    // Seconds per app per local day. Keys starting with ':' are counters, not apps.
    sealed class ScreenTally
    {
        public const string FocusKey = ":focus";
        public readonly Dictionary<string, Dictionary<string, double>> Days = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
        public readonly HashSet<string> Dirty = new HashSet<string>(StringComparer.Ordinal);
        // exe to the name shown for it
        public readonly Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // A day's saved text, or null; so a day not in memory is read before it is added to
        readonly Func<string, string> read;

        public ScreenTally(Func<string, string> read) { this.read = read; }

        public static string Key(DateTime local) { return local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public Dictionary<string, double> Day(string key)
        {
            Dictionary<string, double> d;
            if (Days.TryGetValue(key, out d)) return d;
            string text = null;
            try { if (read != null) text = read(key); }
            catch (Exception ex) { Log.Write("screen time read: " + ex.Message); }
            d = text != null ? Parse(text, Names) : new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Days[key] = d;
            return d;
        }

        // Seconds that ended at end; the part before midnight belongs to the day before
        public void Add(string app, DateTime end, double seconds)
        {
            if (string.IsNullOrEmpty(app) || app[0] == ':' || seconds <= 0) return;
            var start = end.AddSeconds(-seconds);
            if (start.Date != end.Date)
            {
                double before = (end.Date - start).TotalSeconds;
                Put(Key(start), app, before);
                Put(Key(end), app, seconds - before);
            }
            else Put(Key(end), app, seconds);
        }

        public void Count(string day, string counter) { Put(day, counter, 1); }

        void Put(string day, string key, double s)
        {
            if (s <= 0) return;
            var d = Day(day);
            double v;
            d.TryGetValue(key, out v);
            d[key] = v + s;
            Dirty.Add(day);
        }

        // Only today stays in memory once saved
        public void Forget(string keep)
        {
            var drop = new List<string>();
            foreach (var k in Days.Keys) if (k != keep && !Dirty.Contains(k)) drop.Add(k);
            foreach (var k in drop) Days.Remove(k);
        }

        public static double Total(Dictionary<string, double> day)
        {
            double t = 0;
            foreach (var kv in day) if (kv.Key.Length > 0 && kv.Key[0] != ':') t += kv.Value;
            return t;
        }

        public static int Counter(Dictionary<string, double> day, string key)
        {
            double v;
            return day.TryGetValue(key, out v) ? (int)Math.Round(v) : 0;
        }

        // Apps by time over the given days, most first
        public static List<KeyValuePair<string, double>> Top(IEnumerable<Dictionary<string, double>> days, int n)
        {
            var sum = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in days)
                foreach (var kv in d)
                {
                    if (kv.Key.Length == 0 || kv.Key[0] == ':') continue;
                    double v;
                    sum.TryGetValue(kv.Key, out v);
                    sum[kv.Key] = v + kv.Value;
                }
            var list = new List<KeyValuePair<string, double>>(sum);
            list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list;
        }

        // exe, whole seconds and the shown name, tab separated, most used first
        public static string Format(Dictionary<string, double> day, Dictionary<string, string> names)
        {
            var list = new List<KeyValuePair<string, double>>(day);
            list.Sort((a, b) => b.Value != a.Value ? b.Value.CompareTo(a.Value) : string.CompareOrdinal(a.Key, b.Key));
            var sb = new StringBuilder();
            foreach (var kv in list)
            {
                long s = (long)Math.Round(kv.Value);
                if (s <= 0) continue;
                string name;
                sb.Append(Clean(kv.Key)).Append('\t').Append(s.ToString(CultureInfo.InvariantCulture));
                if (kv.Key[0] != ':' && names != null && names.TryGetValue(kv.Key, out name) && !string.IsNullOrEmpty(name)) sb.Append('\t').Append(Clean(name));
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        public static Dictionary<string, double> Parse(string text, Dictionary<string, string> names)
        {
            var d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var raw in (text ?? "").Split('\n'))
            {
                var parts = raw.TrimEnd('\r').Split('\t');
                if (parts.Length < 2 || parts[0].Length == 0) continue;
                double s;
                if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out s) || s <= 0) continue;
                double v;
                d.TryGetValue(parts[0], out v);
                // A day has 86400 seconds; anything more is a damaged file
                d[parts[0]] = Math.Min(86400, v + s);
                if (parts.Length > 2 && parts[2].Length > 0 && names != null && !names.ContainsKey(parts[0])) names[parts[0]] = parts[2];
            }
            return d;
        }

        static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        // Day files keepDays old or more; other files in the folder are left alone
        public static List<string> Expired(IEnumerable<string> files, DateTime today, int keepDays)
        {
            var old = new List<string>();
            foreach (var f in files)
            {
                DateTime d;
                if (f.Length != 14 || !f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) continue;
                if (!DateTime.TryParseExact(f.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) continue;
                if ((today.Date - d).TotalDays >= keepDays) old.Add(f);
            }
            return old;
        }
    }

    // A week for the report window
    sealed class ScreenWeek
    {
        public DateTime[] Days = new DateTime[7];
        public double[] Totals = new double[7];
        public List<KeyValuePair<string, double>> Top = new List<KeyValuePair<string, double>>();
        public int Focus;
        public double Total;
    }

    // screentime.on (off until switched on): seconds per app from the window in front, per
    // day in waktu-layar, kept 30 days
    partial class Island
    {
        const int ScreenTickMs = 5000, ScreenIdleCut = 120, ScreenKeepDays = 30, ScreenMaxGap = 30;
        readonly System.Windows.Forms.Timer screenTimer = new System.Windows.Forms.Timer { Interval = ScreenTickMs };
        ScreenTally screenTally;
        bool screenWired;
        DateTime screenLast;
        int screenSavedMs;
        string screenCleaned;
        IntPtr screenSeenWnd;
        string screenSeenExe;
        // Yesterday's total, read once per day for the card
        string screenYesterdayKey;
        double screenYesterday;
        ScreenTimeWindow screenWindow;
        // Any Tyg in front is Tyg's own time, a second copy included
        static readonly string ownExe = Path.GetFileName(Application.ExecutablePath).ToLowerInvariant();

        bool ScreenTimeOn { get { return settings.GetBool("screentime.on", false); } }
        static string ScreenDir { get { return Path.Combine(Settings.Dir, "waktu-layar"); } }

        // Seconds of a dt-long interval to count: none while away or after a long gap (sleep),
        // and only up to two minutes after the last input
        internal static double ScreenCredit(double dt, double idle, bool away)
        {
            if (away || dt <= 0 || dt > ScreenMaxGap) return 0;
            return Math.Max(0, Math.Min(dt, dt - idle + ScreenIdleCut));
        }

        // 45m, 3j 12m (3h 12m), <1m
        internal static string ScreenDuration(double seconds)
        {
            int m = (int)(seconds / 60);
            if (m < 1) return "<1m";
            if (m < 60) return m + "m";
            return (m / 60) + (Lang.English ? "h " : "j ") + (m % 60) + "m";
        }

        internal static string ScreenVsYesterday(double today, double yesterday)
        {
            if (yesterday < 60) return Lang.T("Belum ada catatan kemarin");
            if (today >= yesterday + 60) return Lang.F("{0} lebih lama dari kemarin", ScreenDuration(today - yesterday));
            return Lang.F("Kemarin {0}", ScreenDuration(yesterday));
        }

        static string ReadScreenDay(string key)
        {
            string path = Path.Combine(ScreenDir, key + ".txt");
            return File.Exists(path) ? File.ReadAllText(path, Encoding.UTF8) : null;
        }

        void SyncScreenTime()
        {
            if (!screenWired)
            {
                screenWired = true;
                screenTimer.Tick += delegate { ScreenTick(); };
            }
            if (ScreenTimeOn)
            {
                if (screenTally == null) screenTally = new ScreenTally(ReadScreenDay);
                screenLast = DateTime.Now;
                screenSavedMs = Environment.TickCount;
                CleanScreenTime();
                screenTimer.Start();
            }
            else
            {
                screenTimer.Stop();
                SaveScreenTime();
            }
        }

        void ScreenTick()
        {
            var now = DateTime.Now;
            double dt = (now - screenLast).TotalSeconds;
            screenLast = now;
            string app = dormant ? null : FrontExe();
            double s = ScreenCredit(dt, IdleSeconds(), app == null);
            if (s > 0) screenTally.Add(app, now, s);
            if (Environment.TickCount - screenSavedMs >= 60000) SaveScreenTime();
            if (expanded && page == PageHome) Kick();
            if (screenWindow != null && !screenWindow.IsDisposed && (int)(now.Second / 5) == 0) screenWindow.Reload();
        }

        // exe of the window in front; null for Tyg, the lock screen, or nothing
        string FrontExe()
        {
            IntPtr fg = Native.GetForegroundWindow();
            if (fg == IntPtr.Zero) return null;
            if (fg == screenSeenWnd) return screenSeenExe;
            screenSeenWnd = fg;
            screenSeenExe = null;
            uint pid;
            WindowPid(fg, out pid);
            if (pid == 0 || pid == ownPid) return null;
            string path = ProcessPath(pid);
            string exe = path.Length > 0 ? Path.GetFileName(path).ToLowerInvariant() : "";
            if (exe == FrameHost) { exe = HostedExe(fg, pid); path = ""; }
            if (exe.Length == 0 || exe == FrameHost || exe == "lockapp.exe" || exe == ownExe || exe == "tyg.exe") return null;
            if (!screenTally.Names.ContainsKey(exe)) screenTally.Names[exe] = AppLabel(path, exe);
            screenSeenExe = exe;
            return exe;
        }

        static string ProcessPath(uint pid)
        {
            IntPtr h = OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return "";
            try
            {
                var sb = new StringBuilder(520);
                int size = sb.Capacity;
                return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : "";
            }
            finally { CloseHandle(h); }
        }

        static string AppLabel(string path, string exe)
        {
            try
            {
                if (path.Length > 0)
                {
                    string d = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrEmpty(d) && d.Trim().Length > 1) return d.Trim();
                }
            }
            catch (Exception) { }
            string bare = Path.GetFileNameWithoutExtension(exe);
            return bare.Length > 0 ? char.ToUpperInvariant(bare[0]) + bare.Substring(1) : exe;
        }

        static string ScreenName(ScreenTally tally, string exe)
        {
            string n;
            if (tally != null && tally.Names.TryGetValue(exe, out n) && n.Length > 0) return n;
            return AppLabel("", exe);
        }

        void SaveScreenTime()
        {
            screenSavedMs = Environment.TickCount;
            if (screenTally == null) return;
            if (screenTally.Dirty.Count > 0)
            {
                try
                {
                    Directory.CreateDirectory(ScreenDir);
                    foreach (var day in screenTally.Dirty)
                    {
                        string path = Path.Combine(ScreenDir, day + ".txt"), tmp = path + ".tmp";
                        File.WriteAllText(tmp, ScreenTally.Format(screenTally.Days[day], screenTally.Names), Encoding.UTF8);
                        if (File.Exists(path)) File.Replace(tmp, path, null);
                        else File.Move(tmp, path);
                    }
                    screenTally.Dirty.Clear();
                }
                catch (Exception ex) { Log.Write("screen time save: " + ex.Message); }
            }
            string today = ScreenTally.Key(DateTime.Now);
            screenTally.Forget(today);
            if (screenCleaned != today) CleanScreenTime();
        }

        void CleanScreenTime()
        {
            string today = ScreenTally.Key(DateTime.Now);
            screenCleaned = today;
            try
            {
                if (!Directory.Exists(ScreenDir)) return;
                var names = new List<string>();
                foreach (var f in Directory.GetFiles(ScreenDir, "*.txt")) names.Add(Path.GetFileName(f));
                foreach (var f in ScreenTally.Expired(names, DateTime.Now, ScreenKeepDays)) File.Delete(Path.Combine(ScreenDir, f));
            }
            catch (Exception ex) { Log.Write("screen time clean: " + ex.Message); }
        }

        internal void ClearScreenTime()
        {
            screenTally = ScreenTimeOn ? new ScreenTally(ReadScreenDay) : null;
            screenYesterdayKey = null;
            try { if (Directory.Exists(ScreenDir)) foreach (var f in Directory.GetFiles(ScreenDir, "*.txt")) File.Delete(f); }
            catch (Exception ex) { Log.Write("screen time clear: " + ex.Message); }
            if (screenWindow != null && !screenWindow.IsDisposed) screenWindow.Reload();
            Kick();
        }

        // A focus block ran to the end
        void ScreenFocusDone()
        {
            if (screenTally != null) screenTally.Count(ScreenTally.Key(DateTime.Now), ScreenTally.FocusKey);
        }

        void StopScreenTime()
        {
            screenTimer.Stop();
            if (screenTally != null && ScreenTimeOn) ScreenTick();
            SaveScreenTime();
            if (screenWindow != null && !screenWindow.IsDisposed) screenWindow.Close();
        }

        internal ScreenWeek ScreenWeekData()
        {
            var w = new ScreenWeek();
            var tally = screenTally ?? new ScreenTally(ReadScreenDay);
            var days = new List<Dictionary<string, double>>();
            var today = DateTime.Now.Date;
            for (int i = 0; i < 7; i++)
            {
                w.Days[i] = today.AddDays(i - 6);
                var d = tally.Day(ScreenTally.Key(w.Days[i]));
                days.Add(d);
                w.Totals[i] = ScreenTally.Total(d);
                w.Total += w.Totals[i];
                w.Focus += ScreenTally.Counter(d, ScreenTally.FocusKey);
            }
            foreach (var kv in ScreenTally.Top(days, 5)) w.Top.Add(new KeyValuePair<string, double>(ScreenName(tally, kv.Key), kv.Value));
            if (screenTally != null) screenTally.Forget(ScreenTally.Key(today));
            return w;
        }

        internal void OpenScreenTime()
        {
            if (screenWindow == null || screenWindow.IsDisposed)
            {
                screenWindow = new ScreenTimeWindow(this);
                screenWindow.Show();
            }
            else
            {
                screenWindow.Reload();
                if (screenWindow.WindowState == FormWindowState.Minimized) screenWindow.WindowState = FormWindowState.Normal;
                screenWindow.Activate();
            }
        }

        // Ringkasan: today's total, against yesterday, and the top three apps
        void DrawScreenCard(RectangleF r)
        {
            bool on = ScreenTimeOn && screenTally != null;
            CardBase(r, "homeScreen", HomeCard.Screen, on ? (Action)delegate { BeginInvoke(new Action(OpenScreenTime)); } : delegate { BeginInvoke(new Action(delegate { OpenPrefs("system"); })); });
            CardCaption(r, HomeGlyphs[(int)HomeCard.Screen], Lang.T("Waktu layar"));
            if (!on)
            {
                CardSetup(r, Lang.T("Waktu layar mati"), Lang.T("Klik untuk menyalakannya di Pengaturan"));
                return;
            }
            var now = DateTime.Now;
            var today = screenTally.Day(ScreenTally.Key(now));
            string yKey = ScreenTally.Key(now.AddDays(-1));
            if (screenYesterdayKey != yKey)
            {
                screenYesterdayKey = yKey;
                screenYesterday = ScreenTally.Total(screenTally.Day(yKey));
                screenTally.Forget(ScreenTally.Key(now));
            }
            double total = ScreenTally.Total(today);
            float left = r.Width * 0.44f;
            p.Text(ScreenDuration(total), Ink.Display(22f), p.T.Text, r.X + 16, r.Y + 52, left - 20, StringAlignment.Near);
            p.Text(ScreenVsYesterday(total, screenYesterday), Ink.Small(11f), p.T.Sub, r.X + 16, r.Y + 75, left - 20, StringAlignment.Near);
            var top = ScreenTally.Top(new[] { today }, 3);
            if (top.Count == 0) return;
            float x0 = r.X + left, w = r.Right - 16 - x0;
            float nameW = w * 0.42f, timeW = 44, barX = x0 + nameW + 6, barW = w - nameW - timeW - 12;
            double max = top[0].Value;
            for (int i = 0; i < top.Count; i++)
            {
                float cy = r.Y + 25 + i * 22;
                var sf = Ink.Small(11f);
                p.Text(ScreenName(screenTally, top[i].Key), sf, p.T.Text, x0, cy, nameW, StringAlignment.Near);
                if (barW > 8)
                {
                    var track = new RectangleF(barX, cy - 1.5f, barW, 3);
                    p.FillRound(track, 1.5f, p.T.Line);
                    p.FillRound(new RectangleF(barX, track.Y, Math.Max(3, (float)(barW * top[i].Value / max)), 3), 1.5f, i == 0 ? p.T.Accent : p.T.Progress);
                }
                p.TextRight(ScreenDuration(top[i].Value), sf, p.T.Sub, r.Right - 16, cy);
            }
        }
    }

    // The week: a bar per day, the apps used most, and focus blocks finished
    sealed class ScreenTimeWindow : KitWindow
    {
        static readonly string[] DayId = { "Min", "Sen", "Sel", "Rab", "Kam", "Jum", "Sab" };
        static readonly string[] DayEn = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
        readonly Island isle;
        ScreenWeek data;
        Font small, semi, big;

        public ScreenTimeWindow(Island isle)
        {
            this.isle = isle;
            Text = Lang.T("Waktu layar");
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ClientSize = new Size((int)(440 * Ui), (int)(512 * Ui));
            small = new Font("Segoe UI", 12f * Ui, GraphicsUnit.Pixel);
            semi = new Font("Segoe UI Semibold", 13f * Ui, GraphicsUnit.Pixel);
            big = new Font("Segoe UI Semibold", 28f * Ui, GraphicsUnit.Pixel);
            Reload();
        }

        public void Reload()
        {
            data = isle.ScreenWeekData();
            Invalidate();
        }

        RectangleF R(float x, float y, float w, float h) { return new RectangleF(x * Ui, y * Ui, w * Ui, h * Ui); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(KitInk.Window);
            KitInk.Smooth(g);
            if (data == null || small == null) return;
            float W = ClientSize.Width / Ui, pad = 24;

            KitInk.Draw(g, Lang.T("7 hari terakhir"), semi, KitInk.Sub, R(pad, 18, W - pad * 2, 20), ContentAlignment.MiddleLeft);
            KitInk.Draw(g, Island.ScreenDuration(data.Total), big, KitInk.Text, R(pad, 40, W - pad * 2, 38), ContentAlignment.MiddleLeft);
            KitInk.Draw(g, Lang.F("Rata-rata {0} per hari", Island.ScreenDuration(data.Total / 7)), small, KitInk.Sub, R(pad, 78, W - pad * 2, 18), ContentAlignment.MiddleLeft);

            // A bar per day, today in the accent colour
            double max = 3600;
            foreach (var t in data.Totals) max = Math.Max(max, t);
            float colW = (W - pad * 2) / 7f, chartTop = 124, chartH = 120;
            using (var faint = new SolidBrush(KitInk.Faint))
            using (var accent = new SolidBrush(KitInk.Accent))
            using (var line = new Pen(KitInk.Line, 1))
            {
                g.DrawLine(line, pad * Ui, (chartTop + chartH) * Ui, (W - pad) * Ui, (chartTop + chartH) * Ui);
                for (int i = 0; i < 7; i++)
                {
                    float cx = pad + colW * i + colW / 2;
                    float h = (float)(chartH * data.Totals[i] / max);
                    if (data.Totals[i] > 0) h = Math.Max(3, h);
                    var bar = R(cx - 11, chartTop + chartH - h, 22, h);
                    if (h > 0) FillRound(g, i == 6 ? accent : faint, bar, 5 * Ui);
                    if (data.Totals[i] >= 60)
                        KitInk.Draw(g, Island.ScreenDuration(data.Totals[i]).Replace(" ", ""), small, KitInk.Sub, R(cx - colW / 2, chartTop + chartH - h - 18, colW, 16), ContentAlignment.MiddleCenter);
                    int dow = (int)data.Days[i].DayOfWeek;
                    KitInk.Draw(g, i == 6 ? Lang.T("Hari ini") : (Lang.English ? DayEn : DayId)[dow], i == 6 ? semi : small, i == 6 ? KitInk.Text : KitInk.Sub, R(cx - colW / 2, chartTop + chartH + 6, colW, 18), ContentAlignment.MiddleCenter);
                }

                float y = 290;
                KitInk.Draw(g, Lang.T("Aplikasi teratas"), semi, KitInk.Sub, R(pad, y, W - pad * 2, 20), ContentAlignment.MiddleLeft);
                y += 28;
                if (data.Top.Count == 0) KitInk.Draw(g, Lang.T("Belum ada catatan"), small, KitInk.Sub, R(pad, y, W - pad * 2, 20), ContentAlignment.MiddleLeft);
                double topMax = data.Top.Count > 0 ? data.Top[0].Value : 1;
                float nameW = (W - pad * 2) * 0.38f, timeW = 64, barX = pad + nameW + 8, barW = W - pad * 2 - nameW - timeW - 16;
                for (int i = 0; i < data.Top.Count; i++)
                {
                    KitInk.Draw(g, data.Top[i].Key, small, KitInk.Text, R(pad, y, nameW, 20), ContentAlignment.MiddleLeft);
                    FillRound(g, faint, R(barX, y + 8, barW, 4), 2 * Ui);
                    FillRound(g, i == 0 ? accent : faint, R(barX, y + 8, Math.Max(4, (float)(barW * data.Top[i].Value / topMax)), 4), 2 * Ui);
                    KitInk.Draw(g, Island.ScreenDuration(data.Top[i].Value), small, KitInk.Sub, R(W - pad - timeW, y, timeW, 20), ContentAlignment.MiddleRight);
                    y += 28;
                }

                KitInk.Draw(g, data.Focus == 0 ? Lang.T("Belum ada sesi fokus yang selesai minggu ini") : Lang.F("{0} sesi fokus selesai", data.Focus), small, KitInk.Sub, R(pad, 474, W - pad * 2, 20), ContentAlignment.MiddleLeft);
            }
        }

        static void FillRound(Graphics g, Brush b, RectangleF r, float radius)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(b, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (small != null) small.Dispose();
                if (semi != null) semi.Dispose();
                if (big != null) big.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
