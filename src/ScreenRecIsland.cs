using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Tyg
{
    // Screen recording, iPhone style: 3-2-1, red dot and time on the island, click to stop
    partial class Island
    {
        const int ScreenRecHotkey = 24;
        // Below this the recording stops before the disk fills
        const long ScreenRecMinFree = 1L << 30;

        ScreenRecorder screenRec;
        // Counting down: encoder warming up, nothing captured yet
        ScreenRecorder screenRecPending;
        ManualResetEvent screenRecGo;
        volatile bool screenRecCancel;
        DateTime screenRecCountUtc;
        System.Windows.Forms.Timer screenRecTimer;
        bool screenRecSaving;

        bool ScreenRecOn { get { return screenRec != null; } }
        bool ScreenRecCounting { get { return screenRecPending != null; } }
        bool ScreenRecShown { get { return screenRec != null || screenRecPending != null || screenRecSaving; } }

        public static string ScreenRecDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "Tyg"); } }

        int ScreenRecCount { get { return settings.GetBool("screenrec.countdown", true) ? 3 : 0; } }

        // Hotkey: stop when running, cancel the countdown, start from the open picker,
        // else open the picker
        void ToggleScreenRec()
        {
            if (ScreenRecCounting) CancelScreenRec();
            else if (ScreenRecOn) StopScreenRec();
            else if (RecPickShown) StartFromPick();
            else OpenRecPick();
        }

        bool RecPickShown { get { return toast != null && toast.View == View.RecPick; } }

        bool RecPickWindow { get { return settings.Get("screenrec.area", "screen") == "window"; } }

        // Choices on the island itself: what to record, sound, then the red button
        void OpenRecPick()
        {
            if (ScreenRecShown) { if (screenRecSaving) ShowInfo(Ink.IcoCam, Lang.T("Video sebelumnya masih disimpan"), "", true); return; }
            if (hiddenByUser) ToggleHidden();
            expanded = false;
            var t = ShowToast(View.RecPick, 12, 3, true, true);
            if (t != null) t.Glyph = Ink.IcoCam;
            Kick();
        }

        void StartFromPick()
        {
            if (RecPickShown) DismissToast();
            StartScreenRec(RecPickWindow);
        }

        void SetRecPick(string key, string value)
        {
            settings.Set(key, value);
            settings.Save();
            // Choosing keeps the card up
            if (RecPickShown) ArmToast(12000);
            Kick();
        }

        void FlipRecPick(string key, bool fallback) { SetRecPick(key, settings.GetBool(key, fallback) ? "0" : "1"); }

        const float RecPickH = 108, RecSegPad = 26, RecIconD = 36, RecDotD = 44;

        float RecSegW(string s) { return (p.G == null ? 80 : p.Measure(s, Ink.Semi(13f))) + RecSegPad; }

        float RecPickWidth()
        {
            float seg = RecSegW(Lang.T("Seluruh layar")) + RecSegW(Lang.T("Jendela")) + 4;
            return Math.Max(340, 18 + seg + 14 + RecIconD * 2 + 6 + 18 + RecDotD + 18);
        }

        string RecPickHint()
        {
            string key = HotkeyText(ScreenRecHotkey);
            return key.Length > 0 ? Lang.F("{0} lagi untuk mulai", key) : Lang.T("Klik tombol merah untuk mulai");
        }

        void DrawRecPick(float w, float h)
        {
            float top = 30, row = h - 40;
            p.Icon(Ink.IcoCam, 14f, p.T.Negative, 26, top);
            p.Text(Lang.T("Rekam layar"), Ink.Semi(14f), p.T.Text, 42, top, w * 0.45f, StringAlignment.Near);
            IconButton(w - 30, top, 28, "recPickClose", Sym.Xmark, DismissToast, false);
            p.TextRight(RecPickHint(), Ink.Text(12f), p.T.Sub, w - 52, top);

            // Whole screen or window: a two-part switch
            bool win = RecPickWindow;
            string a = Lang.T("Seluruh layar"), b = Lang.T("Jendela");
            float wa = RecSegW(a), wb = RecSegW(b);
            var track = new RectangleF(18, row - 17, wa + wb + 4, 34);
            p.Module(track, 17, p.T.Fill);
            var ra = new RectangleF(track.X + 2, track.Y + 2, wa, 30);
            var rb = new RectangleF(ra.Right, track.Y + 2, wb, 30);
            var on = win ? rb : ra;
            p.FillRound(on, 15, Ink.A(p.T.Text, 0.16f));
            AddHit(ra, "recPickScreen", delegate { SetRecPick("screenrec.area", "screen"); });
            AddHit(rb, "recPickWindow", delegate { SetRecPick("screenrec.area", "window"); });
            p.TextCenter(a, Ink.Semi(13f), !win ? p.T.Text : Ink.Mix(p.T.Sub, p.T.Text, HoverK("recPickScreen")), ra.X + ra.Width / 2, row);
            p.TextCenter(b, Ink.Semi(13f), win ? p.T.Text : Ink.Mix(p.T.Sub, p.T.Text, HoverK("recPickWindow")), rb.X + rb.Width / 2, row);

            // Sound toggles: lit when on
            bool sys = settings.GetBool("screenrec.sound", true), mic = settings.GetBool("screenrec.mic", false) && micPresent;
            float x = track.Right + 14 + RecIconD / 2;
            IconButton(x, row, RecIconD, "recPickSound", sys ? Ink.IcoVol3 : Ink.IcoMute, delegate { FlipRecPick("screenrec.sound", true); }, sys);
            x += RecIconD + 6;
            if (micPresent) IconButton(x, row, RecIconD, "recPickMic", mic ? Ink.IcoMic : IcoMicOff, delegate { FlipRecPick("screenrec.mic", false); }, mic);
            else p.Icon(IcoMicOff, RecIconD * 0.38f, p.T.Faint, x, row);

            // The red button, like the camera's
            float cx = w - 18 - RecDotD / 2;
            var dot = new RectangleF(cx - RecDotD / 2, row - RecDotD / 2, RecDotD, RecDotD);
            AddHit(dot, "recPickGo", StartFromPick);
            float s = Squish("recPickGo", dot, 0.9f);
            p.G.DrawEllipse(p.P(Ink.A(p.T.Text, 0.85f), 2.2f), dot.X + 1.5f, dot.Y + 1.5f, dot.Width - 3, dot.Height - 3);
            float inner = RecDotD - 12 - 3 * HoverK("recPickGo");
            p.FillRound(new RectangleF(cx - inner / 2, row - inner / 2, inner, inner), inner / 2, p.T.Negative);
            Unsquish(dot, s);
        }

        string RecPickSay()
        {
            return Lang.T("Rekam layar") + ". " + (RecPickWindow ? Lang.T("Jendela") : Lang.T("Seluruh layar")) + ". " + RecPickHint();
        }

        void StartScreenRec(bool window)
        {
            if (ScreenRecShown) { if (screenRecSaving) ShowInfo(Ink.IcoCam, Lang.T("Video sebelumnya masih disimpan"), "", true); return; }
            Rectangle area = Rectangle.Empty;
            if (window)
            {
                area = ScreenRecorder.FrontWindow(Process.GetCurrentProcess().Id);
                if (area.IsEmpty) { ShowWarn(Ink.IcoCam, Lang.T("Tidak ada jendela untuk direkam"), Lang.T("Merekam seluruh layar"), true); window = false; }
            }
            if (area.IsEmpty) area = Screen.FromPoint(Cursor.Position).Bounds;
            try
            {
                Directory.CreateDirectory(ScreenRecDir);
                if (new DriveInfo(Path.GetPathRoot(ScreenRecDir)).AvailableFreeSpace < ScreenRecMinFree) { ShowFail(Ink.IcoCam, Lang.T("Ruang disk hampir habis"), Lang.T("Butuh minimal 1 GB untuk merekam"), true); return; }
            }
            catch (Exception ex) { Log.Write("rekam layar folder: " + ex.Message); ShowFail(Ink.IcoCam, Lang.T("Folder Video tidak bisa ditulis"), "", true); return; }

            bool sys = settings.GetBool("screenrec.sound", true);
            bool mic = settings.GetBool("screenrec.mic", false);
            if (mic && (!micPresent || Needs.MicDenied())) mic = false;
            int fps = settings.GetInt("screenrec.fps", 30) == 60 ? 60 : 30;
            string path = UniquePath(Path.Combine(ScreenRecDir, ScreenRecorder.FileName(DateTime.Now)));
            var rec = new ScreenRecorder(path, area, fps, sys, mic, settings.GetBool("screenrec.cursor", true));
            var go = new ManualResetEvent(false);
            screenRecPending = rec;
            screenRecGo = go;
            screenRecCancel = false;
            screenRecCountUtc = DateTime.UtcNow;
            if (expanded) expanded = false;
            new Thread(delegate ()
            {
                string error = null;
                try { rec.Prepare(); }
                catch (Exception ex) { error = ex.Message; }
                if (error == null) go.WaitOne();
                bool cancelled = screenRecCancel;
                if (error == null && !cancelled)
                {
                    try { rec.Begin(); }
                    catch (Exception ex) { error = ex.Message; }
                }
                if (error != null || cancelled)
                {
                    rec.Dispose();
                    try { File.Delete(rec.Path); } catch (Exception) { }
                }
                Post(delegate { ScreenRecBegan(rec, error, cancelled); });
            }) { IsBackground = true, Name = "rekam-layar-siap" }.Start();
            int count = ScreenRecCount;
            if (count == 0) go.Set();
            else
            {
                screenRecTimer = new System.Windows.Forms.Timer { Interval = count * 1000 };
                screenRecTimer.Tick += delegate { EndScreenRecTimer(); go.Set(); };
                screenRecTimer.Start();
            }
            Kick();
        }

        void EndScreenRecTimer()
        {
            if (screenRecTimer == null) return;
            screenRecTimer.Stop();
            screenRecTimer.Dispose();
            screenRecTimer = null;
        }

        void CancelScreenRec()
        {
            if (!ScreenRecCounting) return;
            EndScreenRecTimer();
            screenRecCancel = true;
            screenRecGo.Set();
            // The worker cleans up; the island lets go now
            screenRecPending = null;
            Kick();
        }

        void ScreenRecBegan(ScreenRecorder rec, string error, bool cancelled)
        {
            if (screenRecGo != null) { screenRecGo.Close(); screenRecGo = null; }
            if (screenRecPending == rec) screenRecPending = null;
            if (cancelled) { Kick(); return; }
            if (error != null)
            {
                Log.Write("rekam layar mulai: " + error);
                ShowFail(Ink.IcoCam, Lang.T("Layar tidak bisa direkam"), Lang.T("Encoder video Windows tidak tersedia"), true);
                Kick();
                return;
            }
            screenRec = rec;
            if (settings.GetBool("screenrec.sound", true) && !rec.HasSystem && !rec.HasMic && settings.GetBool("screenrec.mic", false) == false)
                ShowWarn(Ink.IcoCam, Lang.T("Merekam tanpa suara"), Lang.T("Suara sistem tidak bisa dibuka"), true);
            Kick();
        }

        void StopScreenRec()
        {
            if (!ScreenRecOn) return;
            var rec = screenRec;
            screenRec = null;
            screenRecSaving = true;
            Kick();
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = rec.Stop();
                rec.Dispose();
                if (!ok) try { File.Delete(rec.Path); } catch (Exception) { }
                Post(delegate { ScreenRecSaved(rec, ok); });
            });
        }

        void ScreenRecSaved(ScreenRecorder rec, bool ok)
        {
            screenRecSaving = false;
            Kick();
            if (!ok) { ShowFail(Ink.IcoCam, Lang.T("Video gagal disimpan"), rec.Error ?? "", true); return; }
            string path = rec.Path;
            if (settings.GetBool("shelf", true)) AddToShelf(new[] { path });
            var t = ShowToast(View.Info, 5, 3, true, true);
            if (t == null) return;
            t.Glyph = Ink.IcoCam;
            t.Kind = 1;
            t.Title = Lang.T("Rekaman layar disimpan");
            t.Detail = Lang.F("{0} · klik untuk memutar", Clock(rec.Elapsed.TotalSeconds));
            t.Data = new Action(delegate { try { Process.Start(path); } catch (Exception ex) { Log.Write("buka video: " + ex.Message); } });
        }

        // Shutting down: the file still gets its index so it plays
        void FinishScreenRecNow()
        {
            if (ScreenRecCounting) CancelScreenRec();
            var rec = screenRec;
            screenRec = null;
            if (rec == null) return;
            rec.Stop();
            rec.Dispose();
        }

        // Once a second: the disk must not fill, and a failed encoder ends it
        void TickScreenRec()
        {
            if (!ScreenRecOn) return;
            if (screenRec.Error != null) { StopScreenRec(); return; }
            try
            {
                if (new DriveInfo(Path.GetPathRoot(screenRec.Path)).AvailableFreeSpace < ScreenRecMinFree / 2)
                {
                    StopScreenRec();
                    ShowWarn(Ink.IcoCam, Lang.T("Rekaman dihentikan"), Lang.T("Ruang disk hampir habis"), true);
                }
            }
            catch (Exception) { }
        }

        void OpenScreenRecFolder()
        {
            try
            {
                Directory.CreateDirectory(ScreenRecDir);
                Process.Start("explorer.exe", "\"" + ScreenRecDir + "\"");
            }
            catch (Exception ex) { Log.Write("folder video: " + ex.Message); }
        }

        static string UniquePath(string path)
        {
            if (!File.Exists(path)) return path;
            string dir = Path.GetDirectoryName(path), name = Path.GetFileNameWithoutExtension(path), ext = Path.GetExtension(path);
            for (int i = 2; ; i++)
            {
                string p = Path.Combine(dir, name + " (" + i + ")" + ext);
                if (!File.Exists(p)) return p;
            }
        }

        // Island: counting down, recording, saving

        float ScreenRecWidth()
        {
            if (ScreenRecCounting) return p.G == null ? 230 : Clamp(p.Measure(Lang.T("Mulai merekam…"), Ink.Semi(12.5f)) + p.Measure(Lang.T("Batal"), Ink.Semi(12f)) + 38 + 18 + 18, 200, 340);
            if (screenRecSaving) return p.G == null ? 200 : Clamp(p.Measure(Lang.T("Menyimpan video…"), Ink.Semi(12.5f)) + 38 + 22, 180, 320);
            return p.G == null ? 186 : Clamp(p.Measure(Lang.T("Merekam layar"), Ink.Semi(12.5f)) + 120, 180, 300);
        }

        string ScreenRecTitle()
        {
            if (ScreenRecCounting) return Lang.T("Merekam layar sebentar lagi");
            if (screenRecSaving) return Lang.T("Menyimpan video…");
            return Lang.T("Merekam layar");
        }

        void DrawScreenRec(float w, float h)
        {
            float cy = h / 2;
            if (screenRecSaving)
            {
                LiveRect(new RectangleF(11, cy - 9, 18, 18), LiveFps, t => p.Orbit(20, cy, 7.5f, orbitPhase, p.T.Text));
                p.Text(Lang.T("Menyimpan video…"), Ink.Semi(12.5f), p.T.Text, 38, cy, w - 52, StringAlignment.Near);
                return;
            }
            if (ScreenRecCounting)
            {
                int total = ScreenRecCount;
                // A ring empties each second around the number
                LiveRect(new RectangleF(8, cy - 12, 24, 24), LiveFps, t =>
                {
                    double s = (t - screenRecCountUtc).TotalSeconds;
                    int left = Math.Max(1, total - (int)Math.Floor(s));
                    float frac = total == 0 ? 0 : (float)(s - Math.Floor(s));
                    p.G.DrawEllipse(p.P(Ink.A(p.T.Negative, 0.3f), 2f), 20 - 9, cy - 9, 18, 18);
                    if (!Anim.Reduced) p.G.DrawArc(p.P(p.T.Negative, 2f), 20 - 9, cy - 9, 18, 18, -90, 360 * (1 - frac));
                    p.TextCenter(left.ToString(), Ink.Semi(10.5f), p.T.Text, 20, cy);
                });
                float cancelW = p.Measure(Lang.T("Batal"), Ink.Semi(12f));
                p.Text(Lang.T("Mulai merekam…"), Ink.Semi(12.5f), p.T.Text, 38, cy, w - 38 - 18 - cancelW - 10, StringAlignment.Near);
                p.TextRight(Lang.T("Batal"), Ink.Semi(12f), p.T.Sub, w - 18, cy);
                AddHit(new RectangleF(0, 0, w, h), "screenRecCancel", CancelScreenRec);
                return;
            }
            var rec = screenRec;
            LiveRect(new RectangleF(12, cy - 8, 16, 16), LiveFps, t =>
            {
                float pulse = Anim.Reduced ? 1 : 0.6f + 0.4f * (float)Math.Abs(Math.Sin((t - screenRecCountUtc).TotalSeconds * Math.PI * 0.5));
                p.FillRound(new RectangleF(20 - 4.5f, cy - 4.5f, 9, 9), 4.5f, Ink.A(p.T.Negative, pulse));
            });
            p.Text(Lang.T("Merekam layar"), Ink.Semi(12.5f), p.T.Text, 38, cy, w - 38 - 74, StringAlignment.Near);
            var at = new RectangleF(w - 78, cy - 10, 60, 20);
            LiveRect(at, TickFps, t => p.TextRight(rec == null ? "0:00" : Clock(rec.Elapsed.TotalSeconds), Ink.Semi(12f), p.T.Negative, at.Right, cy));
            // Anywhere on it stops, like the iPhone's red pill
            AddHit(new RectangleF(0, 0, w, h), "screenRecStop", StopScreenRec);
        }

        // Island menu: start choices, or stop
        void FillScreenRecMenu(ToolStripMenuItem item)
        {
            item.DropDownItems.Clear();
            item.ShortcutKeyDisplayString = HotkeyText(ScreenRecHotkey);
            if (ScreenRecOn || ScreenRecCounting)
            {
                item.Text = ScreenRecCounting ? Lang.T("Batalkan rekam layar") : Lang.T("Hentikan rekaman layar");
                item.Enabled = true;
                return;
            }
            item.Text = Lang.T("Rekam layar…");
            item.Enabled = !screenRecSaving;
        }
    }
}
