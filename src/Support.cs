using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Tyg
{
    // Andra's QRIS, built into Tyg.exe; opened from Settings › About
    static class Support
    {
        public const string QrisResource = "qris.png";

        public static Stream QrisStream() { return typeof(Support).Assembly.GetManifestResourceStream(QrisResource); }

        // Own copy: the stream closes, the bitmap stays
        public static Bitmap LoadQris()
        {
            using (var s = QrisStream())
            {
                if (s == null) return null;
                using (var img = Image.FromStream(s)) return new Bitmap(img);
            }
        }
    }

    class QrisWindow : KitWindow
    {
        readonly Bitmap qris = Support.LoadQris();
        readonly KitButton done = new KitButton(), save = new KitButton();
        Rectangle picture, note;

        public QrisWindow()
        {
            Text = Lang.T("Dukung Tyg");
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            DoubleBuffered = true;
            done.Text = Lang.T("Oke");
            done.Primary = true;
            done.Click += delegate { Close(); };
            save.Text = Lang.T("Simpan gambar");
            save.Click += delegate { SaveImage(); };
            Controls.Add(done);
            Controls.Add(save);
            AcceptButton = done;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Relayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            done.Focus();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && qris != null) qris.Dispose();
            base.Dispose(disposing);
        }

        const TextFormatFlags Wrap = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(KitInk.Window);
            float s = Ui;
            using (var f = UiFont(24f)) TextRenderer.DrawText(g, Lang.T("Dukung Tyg"), f, new Point((int)(26 * s), (int)(22 * s)), KitInk.Text, TextFormatFlags.NoPrefix);
            using (var f = UiFont(13f)) TextRenderer.DrawText(g, NoteText, f, note, KitInk.Sub, Wrap);
            if (qris == null) return;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(qris, picture);
        }

        static string NoteText { get { return Lang.T("Pindai dengan aplikasi e-wallet atau m-banking apa saja. Terima kasih sudah mendukung Tyg!"); } }

        public override void Relayout()
        {
            float s = Ui;
            Func<float, int> u = v => (int)Math.Round(v * s);
            BackColor = KitInk.Window;
            Native.DarkFrame(Handle, !Ink.Light);
            int m = u(28), btnH = u(30), width = u(340);
            using (var f = UiFont(13f))
                note = new Rectangle(m, u(66), width, TextRenderer.MeasureText(NoteText, f, new Size(width, 0), Wrap).Height);
            // Whole card on screen, QR as large as it fits
            var area = Screen.FromHandle(Handle).WorkingArea;
            int top = note.Bottom + u(16), below = u(18) + btnH + u(22);
            int room = Math.Max(u(220), area.Height - top - below - u(60));
            int w = width, h = qris == null ? 0 : (int)Math.Round((double)w * qris.Height / qris.Width);
            if (h > room) { h = room; w = (int)Math.Round((double)h * qris.Width / qris.Height); }
            picture = new Rectangle(m + (width - w) / 2, top, w, h);
            foreach (var b in new[] { done, save })
            {
                b.Font = UiFont(12.5f);
                b.Size = new Size(TextRenderer.MeasureText(b.Text, b.Font).Width + u(32), btnH);
            }
            save.Enabled = qris != null;
            int by = picture.Bottom + u(18);
            done.Location = new Point(m + width - done.Width, by);
            save.Location = new Point(done.Left - u(8) - save.Width, by);
            ClientSize = new Size(m + width + m, by + btnH + u(22));
            Invalidate(true);
        }

        // The original bytes, ready to send or print
        void SaveImage()
        {
            using (var dlg = new SaveFileDialog { FileName = "QRIS Tyg.png", Filter = "PNG (*.png)|*.png", DefaultExt = "png" })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    using (var from = Support.QrisStream())
                    using (var to = File.Create(dlg.FileName))
                        from.CopyTo(to);
                }
                catch (Exception ex) { Log.Write("qris save: " + ex.Message); MessageBox.Show(this, ex.Message, Lang.T("Dukung Tyg"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }
    }
}
