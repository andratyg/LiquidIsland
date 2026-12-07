using System;
using System.Drawing;
using System.Windows.Forms;
using WinTimer = System.Windows.Forms.Timer;

namespace Tyg
{
    // Hang watch, and the ask after a start with reports waiting
    partial class Island
    {
        HangWatch hangWatch;
        ReportWindow reportWin;

        void StartReports()
        {
            hangWatch = new HangWatch(this);
            hangWatch.Start();
            Reports.Fault(this);
            var later = new WinTimer { Interval = Settings.TestMode ? 3000 : 15000 };
            later.Tick += delegate
            {
                // Never over a game or a presentation
                if (fullscreen) { later.Interval = 60000; return; }
                later.Stop();
                later.Dispose();
                OfferReports();
            };
            later.Start();
        }

        void OfferReports()
        {
            if (Reports.Pending().Length == 0) return;
            string mode = Reports.Mode(settings), url = Reports.Url(settings);
            if (mode == "mati" || url == null) return;
            if (mode == "otomatis") { Reports.SendAll(url, null); return; }
            if (reportWin != null && !reportWin.IsDisposed) return;
            reportWin = new ReportWindow(this);
            reportWin.FormClosed += delegate { reportWin = null; };
            reportWin.Show();
        }

        internal void SetReportMode(string mode)
        {
            settings.Set("report.mode", mode);
            settings.Save();
        }

        internal void SendReports()
        {
            Reports.SendAll(Reports.Url(settings), (sent, kept) => Post(delegate
            {
                if (sent > 0) ShowInfo('\uE73E', Lang.T("Laporan terkirim"), Lang.T("Terima kasih, Andra akan memeriksanya"), true);
                else if (kept > 0) ShowInfo('\uE7BA', Lang.T("Laporan belum terkirim"), Lang.T("Dicoba lagi saat Tyg dibuka berikutnya"), true);
            }));
        }
    }

    // Yes, no, or look first
    class ReportWindow : KitWindow
    {
        readonly Island island;
        readonly KitButton send = new KitButton(), skip = new KitButton(), view = new KitButton();
        readonly KitText box = new KitText();
        readonly int count;
        Rectangle note, fine;

        public ReportWindow(Island island)
        {
            this.island = island;
            count = Reports.Pending().Length;
            Text = Lang.T("Laporan masalah");
            StartPosition = FormStartPosition.CenterScreen;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            DoubleBuffered = true;
            send.Text = Lang.T("Kirim");
            send.Primary = true;
            send.Click += delegate { Log.Write("report: user said send"); island.SendReports(); Close(); };
            skip.Text = Lang.T("Jangan kirim");
            skip.Click += delegate { Reports.Discard(); Log.Write("report: user declined"); Close(); };
            view.Text = Lang.T("Lihat isi");
            view.Click += delegate { Toggle(); };
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Vertical;
            box.BorderStyle = BorderStyle.None;
            box.WordWrap = true;
            box.Visible = false;
            box.AccessibleName = Lang.T("Isi laporan");
            Controls.Add(send);
            Controls.Add(skip);
            Controls.Add(view);
            Controls.Add(box);
            AcceptButton = send;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Relayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            send.Focus();
        }

        // Esc: decide later, the reports stay
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Toggle()
        {
            if (!box.Visible) box.Text = Reports.Preview();
            box.Visible = !box.Visible;
            view.Text = box.Visible ? Lang.T("Sembunyikan isi") : Lang.T("Lihat isi");
            Relayout();
        }

        const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

        string NoteText { get { return Lang.F("Ada {0} catatan error atau macet dari pemakaian sebelumnya. Kirim ke Andra supaya bisa diperbaiki?", count); } }

        static string FineText { get { return Lang.T("Isinya versi Tyg dan Windows, jejak kode, dan catatan teknis singkat. Tanpa nama, berkas, notifikasi, atau isi layar. Bisa diubah di Pengaturan, Tentang."); } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(KitInk.Window);
            float s = Ui;
            using (var f = UiFont(22f)) TextRenderer.DrawText(g, Lang.T("Tyg sempat bermasalah"), f, new Point((int)(26 * s), (int)(22 * s)), KitInk.Text, TextFormatFlags.NoPrefix);
            using (var f = UiFont(13.5f)) TextRenderer.DrawText(g, NoteText, f, note, KitInk.Text, Wrap);
            using (var f = UiFont(12f)) TextRenderer.DrawText(g, FineText, f, fine, KitInk.Sub, Wrap);
            if (!box.Visible) return;
            using (var b = new SolidBrush(KitInk.Group)) g.FillRectangle(b, Rectangle.Inflate(box.Bounds, (int)(10 * s), (int)(8 * s)));
        }

        public override void Relayout()
        {
            float s = Ui;
            Func<float, int> u = v => (int)Math.Round(v * s);
            BackColor = KitInk.Window;
            Native.DarkFrame(Handle, !Ink.Light);
            int m = u(28), btnH = u(30), width = u(420);
            using (var f = UiFont(13.5f))
                note = new Rectangle(m, u(62), width, TextRenderer.MeasureText(NoteText, f, new Size(width, 0), Wrap).Height);
            using (var f = UiFont(12f))
                fine = new Rectangle(m, note.Bottom + u(10), width, TextRenderer.MeasureText(FineText, f, new Size(width, 0), Wrap).Height);
            int y = fine.Bottom + u(18);
            if (box.Visible)
            {
                box.Font = new Font("Consolas", 11.5f * s, GraphicsUnit.Pixel);
                box.BackColor = KitInk.Group;
                box.ForeColor = KitInk.Text;
                Native.ThemeScroll(box);
                box.SetBounds(m + u(10), y + u(8), width - u(20), u(240));
                y = box.Bottom + u(26);
            }
            foreach (var b in new[] { send, skip, view })
            {
                b.Font = UiFont(12.5f);
                b.Size = new Size(TextRenderer.MeasureText(b.Text, b.Font).Width + u(32), btnH);
            }
            send.Location = new Point(m + width - send.Width, y);
            skip.Location = new Point(send.Left - u(8) - skip.Width, y);
            view.Location = new Point(m, y);
            ClientSize = new Size(m + width + m, y + btnH + u(22));
            Invalidate(true);
        }
    }
}
