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

        // Hotkey and island: stop when running, cancel the countdown, else start
        void ToggleScreenRec()
        {
            if (ScreenRecCounting) CancelScreenRec();
            else if (ScreenRecOn) StopScreenRec();
            else StartScreenRec(settings.Get("screenrec.area", "screen") == "window");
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
                item.DropDownItems.Add(new ToolStripMenuItem(item.Text, null, delegate { ToggleScreenRec(); }));
                return;
            }
            item.Text = Lang.T("Rekam layar");
            item.Enabled = !screenRecSaving;
            item.DropDownItems.AddRange(new ToolStripItem[]
            {
                new ToolStripMenuItem(Lang.T("Seluruh layar"), null, delegate { StartScreenRec(false); }),
                new ToolStripMenuItem(Lang.T("Jendela paling depan"), null, delegate { StartScreenRec(true); }),
                new ToolStripSeparator(),
                new ToolStripMenuItem(Lang.T("Suara sistem"), null, delegate { SetFlag("screenrec.sound", !settings.GetBool("screenrec.sound", true)); }) { Checked = settings.GetBool("screenrec.sound", true) },
                new ToolStripMenuItem(Lang.T("Mikrofon"), null, delegate { SetFlag("screenrec.mic", !settings.GetBool("screenrec.mic", false)); }) { Checked = settings.GetBool("screenrec.mic", false), Enabled = micPresent },
                new ToolStripSeparator(),
                new ToolStripMenuItem(Lang.T("Buka folder video"), null, delegate { OpenScreenRecFolder(); }),
            });
        }
    }
}
