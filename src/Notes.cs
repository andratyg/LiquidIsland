using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Tyg
{
    // Quick note & saved list: Ctrl+Alt+N, Overview card, or Dock widget
    partial class Island
    {
        const int NoteHotkey = 13;
        NoteBox noteBox;

        static string NotesPath { get { return Path.Combine(Settings.Dir, "catatan.md"); } }

        internal sealed class NoteEntry
        {
            public int LineIndex;
            public string Stamp = "", Text = "";
        }

        DateTime notesStamp = DateTime.MinValue;
        int notesCount;
        string notesLatest = "";

        static List<NoteEntry> ReadNoteEntries()
        {
            var list = new List<NoteEntry>();
            try
            {
                if (!File.Exists(NotesPath)) return list;
                string[] lines = File.ReadAllLines(NotesPath);
                for (int i = 0; i < lines.Length; i++)
                {
                    string s = lines[i].Trim();
                    if (s.Length == 0) continue;
                    if (s.StartsWith("- ", StringComparison.Ordinal)) s = s.Substring(2).Trim();
                    string stamp = "";
                    if (s.Length > 18 && (s[4] == '-' || s[4] == '/') && (s[7] == '-' || s[7] == '/') && s[10] == ' ' && s[13] == '.')
                    {
                        stamp = s.Substring(0, 16).Replace('/', '-');
                        s = s.Substring(16).Trim();
                    }
                    if (s.Length > 0) list.Add(new NoteEntry { LineIndex = i, Stamp = stamp, Text = s });
                }
            }
            catch (Exception ex) { Log.Write("notes read: " + ex.Message); }
            return list;
        }

        void SyncNotes()
        {
            try
            {
                if (!File.Exists(NotesPath))
                {
                    notesStamp = DateTime.MinValue;
                    notesCount = 0;
                    notesLatest = "";
                    return;
                }
                var w = File.GetLastWriteTimeUtc(NotesPath);
                if (w == notesStamp) return;
                notesStamp = w;
                var list = ReadNoteEntries();
                notesCount = list.Count;
                notesLatest = list.Count > 0 ? list[list.Count - 1].Text : "";
            }
            catch (Exception ex) { Log.Write("notes sync: " + ex.Message); }
        }

        void RefreshNotesUi()
        {
            notesStamp = DateTime.MinValue;
            SyncNotes();
            if (dockWin != null) dockWin.RedrawWidgets();
            Kick();
        }

        internal int NotesCount() { SyncNotes(); return notesCount; }
        internal string NotesLatest() { SyncNotes(); return notesLatest; }
        internal string NotesSig() { SyncNotes(); return notesCount + "|" + notesLatest; }

        void OpenNote()
        {
            // Collapse expanded Island so the notes window sits cleanly with foreground focus
            if (expanded) { expanded = false; Kick(); }
            if (noteBox != null && !noteBox.IsDisposed)
            {
                if (noteBox.WindowState == FormWindowState.Minimized) noteBox.WindowState = FormWindowState.Normal;
                noteBox.RefreshNotes(true);
                noteBox.TopMost = true;
                noteBox.TopMost = false;
                noteBox.Activate();
                Native.SetForegroundWindow(noteBox.Handle);
                noteBox.FocusInput();
                return;
            }
            var targets = new List<string> { "rak" };
            if (sources != null && sources.Find("todoist") != null) targets.Add("todoist");
            if (sources != null && sources.Find("notion") != null) targets.Add("notion");
            noteBox = new NoteBox(this, targets, settings.Get("note.to", "rak"));
            noteBox.FormClosed += delegate { noteBox = null; };
            var area = Screen.FromHandle(Handle).WorkingArea;
            noteBox.StartPosition = FormStartPosition.Manual;
            noteBox.Location = new Point(area.X + Math.Max(8, (area.Width - (int)(480 * scale)) / 2), area.Y + (int)(66 * scale));
            noteBox.Show();
            noteBox.PlaceAt(area, scale);
            noteBox.TopMost = true;
            noteBox.TopMost = false;
            noteBox.Activate();
            Native.SetForegroundWindow(noteBox.Handle);
            noteBox.FocusInput();
        }

        bool SaveNote(string text, string to, bool notify = true)
        {
            settings.Set("note.to", to);
            settings.Save();
            text = (text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (text.Length == 0) return false;
            if (to == "rak")
            {
                try
                {
                    Directory.CreateDirectory(Settings.Dir);
                    File.AppendAllText(NotesPath, "- " + DateTime.Now.ToString("yyyy-MM-dd HH.mm", System.Globalization.CultureInfo.InvariantCulture) + "  " + text + Environment.NewLine);
                }
                catch (Exception ex)
                {
                    Log.Write("note: " + ex.Message);
                    if (notify) try { ShowFail(IcoShelf, Lang.T("Catatan gagal disimpan"), "", true); } catch (Exception) { }
                    return false;
                }
                RefreshNotesUi();
                try { if (settings.GetBool("shelf", true)) AddToShelf(new[] { NotesPath }); }
                catch (Exception ex) { Log.Write("note shelf: " + ex.Message); }
                if (notify) try { ShowOk(IcoShelf, Lang.T("Disimpan ke catatan"), Preview(text, 40), true); } catch (Exception) { }
                return true;
            }
            string name = to == "notion" ? "Notion" : "Todoist";
            sources.Create(to, text, err =>
            {
                if (err == null) ShowOk(Ink.IcoCalendar, Lang.F("Tugas baru di {0}", name), Preview(text, 40), true);
                else ShowFail(Ink.IcoCalendar, err, "", true);
            });
            return true;
        }

        bool DeleteNoteAt(int lineIndex)
        {
            try
            {
                if (!File.Exists(NotesPath)) return false;
                var lines = new List<string>(File.ReadAllLines(NotesPath));
                if (lineIndex < 0 || lineIndex >= lines.Count) return false;
                lines.RemoveAt(lineIndex);
                File.WriteAllLines(NotesPath, lines.ToArray());
                RefreshNotesUi();
                return true;
            }
            catch (Exception ex) { Log.Write("note delete: " + ex.Message); return false; }
        }

        internal sealed class NoteBox : KitWindow
        {
            [DllImport("user32.dll")] static extern bool ReleaseCapture();
            [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

            readonly Island isle;
            readonly KitText box = new KitText();
            readonly KitSegmented seg = new KitSegmented();
            readonly KitButton save = new KitButton { Primary = true };
            readonly KitButton openFile = new KitButton();
            readonly KitButton closeBtn = new KitButton();
            readonly NoteListPanel list = new NoteListPanel();
            readonly List<string> targets;
            readonly Timer statusTimer = new Timer { Interval = 2200 };
            readonly List<Font> ownedFonts = new List<Font>();
            string statusText = "";
            List<NoteEntry> entries = new List<NoteEntry>();

            public NoteBox(Island isle, List<string> targets, string last)
            {
                this.isle = isle;
                this.targets = targets;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                Text = Lang.T("Catatan");
                box.BorderStyle = BorderStyle.None;
                box.Multiline = false;
                var names = new List<string>();
                foreach (var t in targets) names.Add(t == "rak" ? Lang.T("Rak") : t == "notion" ? "Notion" : "Todoist");
                seg.Items = names.ToArray();
                seg.Selected = Math.Max(0, targets.IndexOf(last));
                seg.AccessibleName = Lang.T("Simpan ke");
                save.Text = Lang.T("Simpan");
                save.Click += delegate { Commit(); };
                openFile.Text = Lang.T("Buka berkas");
                openFile.Click += delegate { OpenFile(); };
                closeBtn.Text = "\uE8BB";
                closeBtn.AccessibleName = Lang.T("Tutup");
                closeBtn.Click += delegate { Close(); };
                box.KeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Commit(); }
                };
                list.OnCopy = CopyEntry;
                list.OnDelete = DeleteEntry;
                statusTimer.Tick += delegate { statusTimer.Stop(); statusText = ""; Invalidate(); };
                Controls.Add(openFile);
                Controls.Add(closeBtn);
                Controls.Add(box);
                Controls.Add(seg);
                Controls.Add(save);
                Controls.Add(list);
                ReloadEntries(false);
            }

            // Drop shadow for a frameless popup
            protected override CreateParams CreateParams
            {
                get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Relayout();
            }

            protected override void OnFormClosed(FormClosedEventArgs e)
            {
                statusTimer.Stop();
                statusTimer.Dispose();
                foreach (var f in ownedFonts) f.Dispose();
                ownedFonts.Clear();
                base.OnFormClosed(e);
            }

            void SetFont(Control c, string family, float px)
            {
                var prev = c.Font;
                if (prev != null && prev.Name == family && Math.Abs(prev.Size - px) < 0.01f && prev.Unit == GraphicsUnit.Pixel)
                    return;
                var f = new Font(family, px, GraphicsUnit.Pixel);
                c.Font = f;
                if (ReferenceEquals(c.Font, f))
                {
                    ownedFonts.Add(f);
                    for (int i = 0; i < ownedFonts.Count; i++)
                        if (ReferenceEquals(ownedFonts[i], prev))
                        {
                            ownedFonts.RemoveAt(i);
                            prev.Dispose();
                            break;
                        }
                }
                else f.Dispose();
            }

            public void PlaceAt(Rectangle area, float scale)
            {
                int x = area.X + (area.Width - Width) / 2;
                int y = area.Y + (int)(66 * scale);
                x = Math.Max(area.X + 8, Math.Min(area.Right - Width - 8, x));
                y = Math.Max(area.Y + 8, Math.Min(area.Bottom - Height - 8, y));
                Location = new Point(x, y);
            }

            public void FocusInput()
            {
                if (IsDisposed) return;
                box.Focus();
                box.Select(box.TextLength, 0);
            }

            internal int RowCount { get { return entries.Count; } }
            internal string CurrentStatus { get { return statusText; } }

            public void RefreshNotes(bool keepScroll)
            {
                ReloadEntries(keepScroll);
                Relayout();
            }

            void ReloadEntries(bool keepScroll)
            {
                var raw = ReadNoteEntries();
                raw.Reverse();
                entries = raw;
                list.SetItems(entries, keepScroll);
                openFile.Enabled = File.Exists(NotesPath) && entries.Count > 0;
            }

            int DesiredHeight(float s)
            {
                int topH = (int)Math.Ceiling(144 * s);
                int listH = entries.Count == 0
                    ? (int)Math.Ceiling(100 * s)
                    : Math.Min((int)Math.Ceiling(280 * s), Math.Max((int)Math.Ceiling(100 * s), list.TotalHeight + (int)Math.Ceiling(12 * s)));
                return topH + listH;
            }

            public override void Relayout()
            {
                float s = Ui;
                int w = (int)Math.Ceiling(480 * s);
                BackColor = KitInk.Window;
                // Set width before measuring wrapped note heights
                if (ClientSize.Width != w) ClientSize = new Size(w, Math.Max(ClientSize.Height, (int)Math.Ceiling(244 * s)));
                list.UiScale = s;
                list.SetBounds((int)(16 * s), (int)(144 * s), w - (int)(32 * s), Math.Max(40, ClientSize.Height - (int)(156 * s)));

                int wantH = DesiredHeight(s);
                if (IsHandleCreated)
                {
                    var area = Screen.FromHandle(Handle).WorkingArea;
                    wantH = Math.Min(wantH, Math.Max((int)(220 * s), area.Bottom - Top - 12));
                }
                ClientSize = new Size(w, wantH);

                SetFont(closeBtn, Ink.IconFamily, 11.5f * s);
                closeBtn.Size = new Size((int)(28 * s), (int)(28 * s));
                closeBtn.Location = new Point(w - (int)(14 * s) - closeBtn.Width, (int)(10 * s));

                SetFont(openFile, Ink.MenuFamily, 11.5f * s);
                openFile.Size = new Size(TextRenderer.MeasureText(openFile.Text, openFile.Font).Width + (int)(20 * s), (int)(26 * s));
                openFile.Location = new Point(closeBtn.Left - (int)(8 * s) - openFile.Width, (int)(11 * s));

                SetFont(box, Ink.MenuFamily, 14f * s);
                box.BackColor = KitInk.Group;
                box.ForeColor = KitInk.Text;
                box.SetBounds((int)(28 * s), (int)(60 * s), w - (int)(56 * s), (int)(22 * s));
                Native.SetCue(box.Handle, Lang.T("Tulis catatan"));

                SetFont(seg, Ink.MenuFamily, 12f * s);
                float segW = 0;
                foreach (var it in seg.Items) segW = Math.Max(segW, TextRenderer.MeasureText(it, seg.Font).Width);
                seg.SetBounds((int)(16 * s), (int)(99 * s), (int)((segW + 26 * s) * seg.Items.Length), (int)(28 * s));
                seg.Visible = seg.Items.Length > 1;

                SetFont(save, Ink.MenuFamily, 12f * s);
                save.Size = new Size(TextRenderer.MeasureText(save.Text, save.Font).Width + (int)(28 * s), (int)(28 * s));
                save.Location = new Point(w - save.Width - (int)(16 * s), (int)(99 * s));

                list.SetBounds((int)(16 * s), (int)(144 * s), w - (int)(32 * s), Math.Max((int)(84 * s), wantH - (int)(156 * s)));
                Invalidate();
            }

            protected override void OnShown(EventArgs e)
            {
                base.OnShown(e);
                FocusInput();
            }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button == MouseButtons.Left && e.Y < (int)(44 * Ui))
                {
                    ReleaseCapture();
                    SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
                }
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                list.ScrollBy(e.Delta);
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(KitInk.Window);
                KitInk.Smooth(g);
                float s = Ui;
                int w = ClientSize.Width;

                // Header bar: icon + title + note count
                using (var ic = new Font(Ink.IconFamily, 15f * s, GraphicsUnit.Pixel))
                    KitInk.Draw(g, "\uE70B", ic, KitInk.Sub, new RectangleF(16 * s, 12 * s, 22 * s, 22 * s), ContentAlignment.MiddleCenter);
                using (var tf = UiFont(14.5f))
                {
                    string title = Lang.T("Catatan");
                    float tw = TextRenderer.MeasureText(title, tf).Width;
                    KitInk.Draw(g, title, tf, KitInk.Text, new RectangleF(42 * s, 10 * s, tw + 8 * s, 26 * s), ContentAlignment.MiddleLeft);
                    string count = entries.Count == 0 ? Lang.T("Catatan kosong") : Lang.F("{0} catatan", entries.Count);
                    using (var sf = UiFont(11.5f))
                        KitInk.Draw(g, count, sf, KitInk.Sub, new RectangleF(48 * s + tw, 11 * s, Math.Max(20, openFile.Left - (56 * s + tw)), 24 * s), ContentAlignment.MiddleLeft);
                }

                // Composer text well
                var well = new RectangleF(16 * s, 49 * s, w - 32 * s, 42 * s);
                using (var path = Ink.Round(well, 10 * s))
                {
                    using (var b = new SolidBrush(KitInk.Group)) g.FillPath(b, path);
                    using (var pen = new Pen(KitInk.Faint, 1.2f)) g.DrawPath(pen, path);
                }

                // Inline status / keyboard hint beside Save button
                float hintX = seg.Visible ? seg.Right + 10 * s : 18 * s;
                float hintW = Math.Max(20, save.Left - hintX - 10 * s);
                string hint = statusText.Length > 0 ? statusText : Lang.T("Enter simpan · Esc tutup");
                Color hintC = statusText.Length > 0 ? KitInk.Text : KitInk.Sub;
                using (var f = UiFont(11.5f))
                    KitInk.Draw(g, hint, f, hintC, new RectangleF(hintX, 99 * s, hintW, 28 * s), ContentAlignment.MiddleLeft);

                // Divider above saved notes list
                using (var pen = new Pen(KitInk.Line, 1f))
                    g.DrawLine(pen, 16 * s, 136 * s, w - 16 * s, 136 * s);

                // Subtle outer hairline border on frameless surface
                using (var path = Ink.Round(new RectangleF(0.5f, 0.5f, w - 1f, ClientSize.Height - 1f), 10 * s))
                using (var pen = new Pen(KitInk.Line, 1f))
                    g.DrawPath(pen, path);
            }

            void SetStatus(string text)
            {
                statusText = text;
                statusTimer.Stop();
                statusTimer.Start();
                Invalidate();
            }

            void OpenFile()
            {
                try
                {
                    if (File.Exists(NotesPath))
                        Process.Start(new ProcessStartInfo(NotesPath) { UseShellExecute = true });
                }
                catch (Exception ex) { Log.Write("notes open: " + ex.Message); }
            }

            void CopyEntry(NoteEntry entry)
            {
                if (entry == null || string.IsNullOrEmpty(entry.Text)) return;
                try { Clipboard.SetText(entry.Text); SetStatus(Lang.T("Disalin")); }
                catch (Exception ex) { Log.Write("notes copy: " + ex.Message); }
            }

            void DeleteEntry(NoteEntry entry)
            {
                if (entry == null) return;
                if (!isle.DeleteNoteAt(entry.LineIndex)) return;
                ReloadEntries(true);
                Relayout();
                SetStatus(Lang.T("Catatan dihapus"));
            }

            internal void Commit()
            {
                string text = box.Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
                if (text.Length == 0)
                {
                    SetStatus(Lang.T("Ketik catatan terlebih dahulu"));
                    FocusInput();
                    return;
                }
                string to = targets[Math.Max(0, Math.Min(targets.Count - 1, seg.Selected))];
                if (isle.SaveNote(text, to, to != "rak"))
                {
                    box.Text = "";
                    if (to == "rak")
                    {
                        ReloadEntries(false);
                        Relayout();
                    }
                    SetStatus(Lang.T("Tersimpan"));
                    FocusInput();
                }
            }

            // Custom double-buffered list for notes with copy and delete buttons
            sealed class NoteListPanel : Control
            {
                struct RowRect
                {
                    public NoteEntry Entry;
                    public RectangleF Card, CopyBtn, DelBtn;
                }

                readonly List<NoteEntry> items = new List<NoteEntry>();
                readonly List<RowRect> layout = new List<RowRect>();
                public Action<NoteEntry> OnCopy, OnDelete;
                public float UiScale = 1f;
                public int TotalHeight { get; private set; }
                int scrollY;
                int hotRow = -1, hotBtn; // 1 = copy, 2 = delete

                public NoteListPanel()
                {
                    SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                }

                public void SetItems(List<NoteEntry> src, bool keepScroll)
                {
                    items.Clear();
                    if (src != null) items.AddRange(src);
                    if (!keepScroll) scrollY = 0;
                    hotRow = -1;
                    hotBtn = 0;
                    MeasureLayout();
                    Invalidate();
                }

                public void ScrollBy(int delta)
                {
                    int max = Math.Max(0, TotalHeight - Height);
                    if (max == 0) return;
                    int next = Math.Max(0, Math.Min(max, scrollY - delta / 3));
                    if (next == scrollY) return;
                    scrollY = next;
                    UpdateHot(PointToClient(Cursor.Position));
                    Invalidate();
                }

                protected override void OnSizeChanged(EventArgs e)
                {
                    base.OnSizeChanged(e);
                    MeasureLayout();
                }

                protected override void OnMouseWheel(MouseEventArgs e)
                {
                    base.OnMouseWheel(e);
                    ScrollBy(e.Delta);
                }

                protected override void OnMouseMove(MouseEventArgs e)
                {
                    base.OnMouseMove(e);
                    UpdateHot(e.Location);
                }

                protected override void OnMouseLeave(EventArgs e)
                {
                    base.OnMouseLeave(e);
                    if (hotRow != -1 || hotBtn != 0) { hotRow = -1; hotBtn = 0; Cursor = Cursors.Default; Invalidate(); }
                }

                protected override void OnMouseUp(MouseEventArgs e)
                {
                    base.OnMouseUp(e);
                    if (e.Button != MouseButtons.Left) return;
                    UpdateHot(e.Location);
                    if (hotRow < 0 || hotRow >= layout.Count) return;
                    var entry = layout[hotRow].Entry;
                    if (hotBtn == 1 && OnCopy != null) OnCopy(entry);
                    else if (hotBtn == 2 && OnDelete != null) OnDelete(entry);
                }

                void UpdateHot(Point pt)
                {
                    int rIdx = -1, btn = 0;
                    var p = new PointF(pt.X, pt.Y + scrollY);
                    for (int i = 0; i < layout.Count; i++)
                    {
                        if (!layout[i].Card.Contains(p)) continue;
                        rIdx = i;
                        if (layout[i].CopyBtn.Contains(p)) btn = 1;
                        else if (layout[i].DelBtn.Contains(p)) btn = 2;
                        break;
                    }
                    if (rIdx == hotRow && btn == hotBtn) return;
                    hotRow = rIdx;
                    hotBtn = btn;
                    Cursor = btn != 0 ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }

                void MeasureLayout()
                {
                    layout.Clear();
                    float s = UiScale;
                    int cardW = Math.Max(120, Width - (int)(10 * s));
                    int textW = Math.Max(80, cardW - (int)(86 * s));
                    float y = 0;
                    using (var tf = new Font(Ink.MenuFamily, 13f * s, GraphicsUnit.Pixel))
                    {
                        for (int i = 0; i < items.Count; i++)
                        {
                            var it = items[i];
                            Size measured = TextRenderer.MeasureText(it.Text, tf, new Size(textW, 2000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix);
                            int bodyH = Math.Min((int)(88 * s), Math.Max((int)(20 * s), measured.Height));
                            int stampH = it.Stamp.Length > 0 ? (int)(18 * s) : 0;
                            float h = bodyH + stampH + 20 * s;
                            var card = new RectangleF(0, y, cardW, h);
                            float btnSz = 26 * s;
                            float by = y + (h - btnSz) / 2f;
                            var del = new RectangleF(card.Right - 8 * s - btnSz, by, btnSz, btnSz);
                            var copy = new RectangleF(del.X - 4 * s - btnSz, by, btnSz, btnSz);
                            layout.Add(new RowRect { Entry = it, Card = card, CopyBtn = copy, DelBtn = del });
                            y += h + 6 * s;
                        }
                    }
                    TotalHeight = layout.Count > 0 ? (int)Math.Ceiling(y - 6 * s) : 0;
                    int maxScroll = Math.Max(0, TotalHeight - Height);
                    if (scrollY > maxScroll) scrollY = maxScroll;
                }

                protected override void OnPaintBackground(PaintEventArgs e)
                {
                    e.Graphics.Clear(KitInk.Window);
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    KitInk.Smooth(g);
                    float s = UiScale;

                    if (layout.Count == 0)
                    {
                        using (var tf = new Font(Ink.MenuFamily, 13f * s, GraphicsUnit.Pixel))
                        using (var sf = new Font(Ink.MenuFamily, 11.5f * s, GraphicsUnit.Pixel))
                        {
                            KitInk.Draw(g, Lang.T("Catatan kosong"), tf, KitInk.Sub, new RectangleF(0, Height * 0.24f, Width, 24 * s), ContentAlignment.MiddleCenter);
                            KitInk.Draw(g, Lang.T("Tulis di atas lalu tekan Enter untuk menyimpan"), sf, KitInk.Faint, new RectangleF(8 * s, Height * 0.24f + 26 * s, Width - 16 * s, 22 * s), ContentAlignment.MiddleCenter);
                        }
                        return;
                    }

                    using (var tf = new Font(Ink.MenuFamily, 13f * s, GraphicsUnit.Pixel))
                    using (var sf = new Font(Ink.MenuFamily, 11f * s, GraphicsUnit.Pixel))
                    using (var ic = new Font(Ink.IconFamily, 12.5f * s, GraphicsUnit.Pixel))
                    {
                        for (int i = 0; i < layout.Count; i++)
                        {
                            var row = layout[i];
                            var c = row.Card;
                            c.Offset(0, -scrollY);
                            if (c.Bottom < 0 || c.Top > Height) continue;
                            bool hov = i == hotRow;

                            using (var path = Ink.Round(c, 10 * s))
                            using (var bg = new SolidBrush(hov ? Ink.Mix(KitInk.Group, KitInk.Hover, 0.55f) : KitInk.Group))
                                g.FillPath(bg, path);

                            var tr = new Rectangle((int)(c.X + 12 * s), (int)(c.Y + 9 * s), (int)Math.Max(40, row.CopyBtn.X - (c.X + 20 * s)), (int)Math.Max(20, c.Height - (row.Entry.Stamp.Length > 0 ? 30 * s : 18 * s)));
                            TextRenderer.DrawText(g, row.Entry.Text, tf, tr, KitInk.Text, TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                            if (row.Entry.Stamp.Length > 0)
                                KitInk.Draw(g, row.Entry.Stamp, sf, KitInk.Sub, new RectangleF(c.X + 12 * s, c.Bottom - 22 * s, Math.Max(40, row.CopyBtn.X - (c.X + 20 * s)), 16 * s), ContentAlignment.MiddleLeft);

                            DrawActionBtn(g, row.CopyBtn, 0, scrollY, "\uE8C8", ic, hov && hotBtn == 1, s, false);
                            DrawActionBtn(g, row.DelBtn, 0, scrollY, "\uE74D", ic, hov && hotBtn == 2, s, true);
                        }
                    }

                    // Slim scrollbar when overflowing
                    if (TotalHeight > Height && Height > 20)
                    {
                        float frac = (float)Height / TotalHeight;
                        float thumbH = Math.Max(24 * s, Height * frac);
                        float thumbY = (Height - thumbH) * scrollY / Math.Max(1, TotalHeight - Height);
                        var track = new RectangleF(Width - 5 * s, thumbY, 3 * s, thumbH);
                        using (var pth = Ink.Round(track, 1.5f * s))
                        using (var b = new SolidBrush(KitInk.Faint))
                            g.FillPath(b, pth);
                    }
                }

                static void DrawActionBtn(Graphics g, RectangleF r0, float dx, float dy, string glyph, Font ic, bool active, float s, bool danger)
                {
                    var r = r0;
                    r.Offset(dx, -dy);
                    if (active)
                    {
                        using (var path = Ink.Round(r, 7 * s))
                        using (var bg = new SolidBrush(danger ? Color.FromArgb(60, 220, 76, 76) : KitInk.Hover))
                            g.FillPath(bg, path);
                    }
                    Color c = active ? (danger ? Color.FromArgb(255, 240, 110, 110) : KitInk.Text) : KitInk.Sub;
                    KitInk.Draw(g, glyph, ic, c, r, ContentAlignment.MiddleCenter);
                }
            }
        }
    }
}
