using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Tyg
{
    // Coret layar: draw over any screen, then shelve it
    partial class Island
    {
        const int SketchHotkey = 25;
        SketchOverlay sketch;

        // Same key opens and closes
        void ToggleSketch()
        {
            if (sketch != null && !sketch.IsDisposed) { sketch.Close(); return; }
            sketch = new SketchOverlay(scale);
            sketch.Snapped += ShelveSketch;
            sketch.FormClosed += delegate { sketch = null; };
            sketch.Show();
            sketch.Activate();
        }

        // Kept for good, unlike temp screenshot copies
        static string SketchFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Tyg");
        }

        // Encode off the UI thread, then shelve
        void ShelveSketch(Bitmap picture)
        {
            string dir = SketchFolder();
            string name = SketchMath.FileName(DateTime.Now);
            ThreadPool.QueueUserWorkItem(delegate
            {
                string path = null;
                try
                {
                    Directory.CreateDirectory(dir);
                    path = Path.Combine(dir, name);
                    picture.Save(path, ImageFormat.Png);
                }
                catch (Exception ex) { Log.Write("sketch save: " + ex.Message); path = null; }
                finally { picture.Dispose(); }
                Post(() =>
                {
                    if (path == null) { ShowWarn(IcoShelf, Lang.T("Gagal menyimpan"), Lang.T("Coret layar"), true); return; }
                    AddToShelf(new[] { path });
                    ShowOk(IcoShelf, Lang.T("Ditaruh di rak"), name, true);
                });
            });
        }
    }

    // Pure geometry, kept apart so tests can reach it
    static class SketchMath
    {
        public const int Pen = 0, Marker = 1, Arrow = 2, Box = 3, Eraser = 4;

        // Wings behind the tip, about 28 degrees out
        public static PointF[] ArrowHead(PointF from, PointF to, float size)
        {
            float dx = to.X - from.X, dy = to.Y - from.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f) return new[] { to, to, to };
            float ux = dx / len, uy = dy / len;
            float s = Math.Min(size, len * 0.6f);
            const float Spread = 0.5f;
            var left = new PointF(to.X - s * (ux - uy * Spread), to.Y - s * (uy + ux * Spread));
            var right = new PointF(to.X - s * (ux + uy * Spread), to.Y - s * (uy - ux * Spread));
            return new[] { left, to, right };
        }

        public static RectangleF Box2(PointF a, PointF b)
        {
            return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }

        public static float SegmentDistance(PointF p, PointF a, PointF b)
        {
            float vx = b.X - a.X, vy = b.Y - a.Y;
            float len2 = vx * vx + vy * vy;
            float t = len2 <= 0 ? 0 : ((p.X - a.X) * vx + (p.Y - a.Y) * vy) / len2;
            t = Math.Max(0, Math.Min(1, t));
            float cx = a.X + vx * t - p.X, cy = a.Y + vy * t - p.Y;
            return (float)Math.Sqrt(cx * cx + cy * cy);
        }

        // Does the eraser at p touch this line?
        public static bool Touches(PointF[] pts, bool closed, PointF p, float reach)
        {
            if (pts == null || pts.Length == 0) return false;
            if (pts.Length == 1) return SegmentDistance(p, pts[0], pts[0]) <= reach;
            for (int i = 1; i < pts.Length; i++)
                if (SegmentDistance(p, pts[i - 1], pts[i]) <= reach) return true;
            return closed && SegmentDistance(p, pts[pts.Length - 1], pts[0]) <= reach;
        }

        // The outline the eraser and the drawing share
        public static PointF[] Outline(int tool, List<PointF> pts, float headSize)
        {
            if (pts.Count == 0) return new PointF[0];
            PointF a = pts[0], b = pts[pts.Count - 1];
            if (tool == Box)
            {
                var r = Box2(a, b);
                return new[] { new PointF(r.Left, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, r.Bottom), new PointF(r.Left, r.Bottom) };
            }
            if (tool == Arrow)
            {
                var head = ArrowHead(a, b, headSize);
                return new[] { a, b, head[0], b, head[2] };
            }
            return pts.ToArray();
        }

        public static string FileName(DateTime at)
        {
            return "Coretan " + at.ToString("yyyy-MM-dd HH.mm.ss") + ".png";
        }
    }

    // Clear layer over every screen; strokes live in it
    class SketchOverlay : Form
    {
        class Mark
        {
            public int Tool;
            public Color Color;
            public float Width;
            public readonly List<PointF> Pts = new List<PointF>();
        }

        class BarItem
        {
            public RectangleF R;
            public int Kind, Arg;
            public char Glyph;
            public string Name, Key;
        }

        const int KindTool = 0, KindColor = 1, KindUndo = 2, KindClear = 3, KindSave = 4, KindClose = 5;
        const char IcoShelf = '';
        static readonly Color[] Palette =
        {
            Color.FromArgb(255, 59, 48), Color.FromArgb(255, 204, 0), Color.FromArgb(52, 199, 89),
            Color.FromArgb(10, 132, 255), Color.White, Color.FromArgb(28, 28, 30),
        };
        // Nearly clear: still takes the click
        static readonly Color Veil = Color.FromArgb(1, 0, 0, 0);

        public event Action<Bitmap> Snapped;

        readonly float scale;
        readonly List<Mark> marks = new List<Mark>();
        readonly List<BarItem> bar = new List<BarItem>();
        readonly System.Windows.Forms.Timer frames = new System.Windows.Forms.Timer { Interval = 15 };
        readonly System.Windows.Forms.Timer snapWait = new System.Windows.Forms.Timer { Interval = 150 };
        DibCanvas surface;
        Bitmap canvas, kept;
        RectangleF barBox;
        Mark live;
        int tool = SketchMath.Pen, color;
        int hover = -1;
        bool dirty, erasing;
        PointF cursor;

        public SketchOverlay(float dpiScale)
        {
            scale = Math.Max(1f, dpiScale);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Bounds = SystemInformation.VirtualScreen;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            frames.Tick += delegate { if (dirty) Render(); };
            snapWait.Tick += delegate { snapWait.Stop(); FinishSnap(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            surface = new DibCanvas(Width, Height);
            canvas = surface.Wrap();
            kept = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            Rebuild();
            LayOutBar();
            Render();
            frames.Start();
        }

        // Toolbar sits top centre of the screen in use
        void LayOutBar()
        {
            bar.Clear();
            var mon = Screen.FromPoint(Cursor.Position).Bounds;
            float btn = 36 * scale, gap = 4 * scale, split = 14 * scale, pad = 8 * scale;
            Add(KindTool, SketchMath.Pen, '', "Pena", "P");
            Add(KindTool, SketchMath.Marker, '', "Stabilo", "S");
            Add(KindTool, SketchMath.Arrow, '', "Panah", "A");
            Add(KindTool, SketchMath.Box, '', "Kotak", "K");
            Add(KindTool, SketchMath.Eraser, '', "Penghapus", "E");
            for (int i = 0; i < Palette.Length; i++) Add(KindColor, i, '\0', null, (i + 1).ToString());
            Add(KindUndo, 0, '', "Urungkan", "Ctrl+Z");
            Add(KindClear, 0, '', "Hapus semua", "Del");
            Add(KindSave, 0, IcoShelf, "Taruh di rak", "Ctrl+S");
            Add(KindClose, 0, '', "Tutup", "Esc");
            float width = pad * 2, last = -1;
            foreach (var it in bar) { if (last >= 0 && it.Kind != last && (it.Kind == KindColor || last == KindColor || it.Kind == KindUndo)) width += split; width += btn + gap; last = it.Kind; }
            width -= gap;
            float x = mon.Left - Left + (mon.Width - width) / 2f, y = mon.Top - Top + 16 * scale;
            barBox = new RectangleF(x, y, width, btn + pad * 2);
            x += pad;
            last = -1;
            foreach (var it in bar)
            {
                if (last >= 0 && it.Kind != last && (it.Kind == KindColor || last == KindColor || it.Kind == KindUndo)) x += split;
                it.R = new RectangleF(x, y + pad, btn, btn);
                x += btn + gap;
                last = it.Kind;
            }
        }

        void Add(int kind, int arg, char glyph, string name, string key)
        {
            bar.Add(new BarItem { Kind = kind, Arg = arg, Glyph = glyph, Name = name, Key = key });
        }

        float WidthFor(int t)
        {
            if (t == SketchMath.Marker) return 18 * scale;
            if (t == SketchMath.Box) return 3 * scale;
            return 4 * scale;
        }

        Color InkFor(int t)
        {
            var c = Palette[color];
            return t == SketchMath.Marker ? Color.FromArgb(110, c) : c;
        }

        void DrawMark(Graphics g, Mark m)
        {
            if (m.Pts.Count == 0) return;
            if (m.Tool == SketchMath.Pen || m.Tool == SketchMath.Marker)
            {
                RedactWindow.DrawStroke(g, m.Pts.ToArray(), m.Color, m.Width, 1f, PointF.Empty);
                return;
            }
            var line = SketchMath.Outline(m.Tool, m.Pts, HeadSize(m));
            if (line.Length < 2) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(m.Color, m.Width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (m.Tool == SketchMath.Box) g.DrawPolygon(pen, line);
                else
                {
                    g.DrawLine(pen, line[0], line[1]);
                    g.DrawLines(pen, new[] { line[2], line[3], line[4] });
                }
            }
        }

        float HeadSize(Mark m) { return Math.Max(14 * scale, m.Width * 4); }

        // Kept layer: veil plus every finished mark
        void Rebuild()
        {
            using (var g = Graphics.FromImage(kept))
            {
                g.Clear(Veil);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                foreach (var m in marks) DrawMark(g, m);
            }
            dirty = true;
        }

        void Render()
        {
            dirty = false;
            if (surface == null) return;
            using (var g = Graphics.FromImage(canvas))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(kept, 0, 0);
                g.CompositingMode = CompositingMode.SourceOver;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                if (live != null) DrawMark(g, live);
                if (tool == SketchMath.Eraser && !barBox.Contains(cursor))
                {
                    float r = EraserReach();
                    using (var pen = new Pen(Color.FromArgb(220, 255, 255, 255), 1.5f * scale)) g.DrawEllipse(pen, cursor.X - r, cursor.Y - r, r * 2, r * 2);
                    using (var pen = new Pen(Color.FromArgb(160, 0, 0, 0), 1f * scale)) g.DrawEllipse(pen, cursor.X - r - scale, cursor.Y - r - scale, (r + scale) * 2, (r + scale) * 2);
                }
                DrawBar(g);
                g.Flush(FlushIntention.Sync);
            }
            var dst = new Native.POINT(Left, Top);
            var size = new Native.SIZE(Width, Height);
            var src = new Native.POINT(0, 0);
            var blend = new Native.BLENDFUNCTION { SourceConstantAlpha = 255, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, surface.Dc, ref src, 0, ref blend, Native.ULW_ALPHA);
        }

        float EraserReach() { return 12 * scale; }

        void DrawBar(Graphics g)
        {
            using (var path = Ink.Round(barBox, barBox.Height / 2f))
            {
                using (var fill = new SolidBrush(Color.FromArgb(236, 28, 28, 30))) g.FillPath(fill, path);
                using (var edge = new Pen(Color.FromArgb(46, 255, 255, 255), 1f * scale)) g.DrawPath(edge, path);
            }
            for (int i = 0; i < bar.Count; i++)
            {
                var it = bar[i];
                bool on = (it.Kind == KindTool && it.Arg == tool) || (it.Kind == KindColor && it.Arg == color);
                if (it.Kind == KindColor)
                {
                    float d = 18 * scale;
                    var c = new RectangleF(it.R.X + (it.R.Width - d) / 2, it.R.Y + (it.R.Height - d) / 2, d, d);
                    using (var b = new SolidBrush(Palette[it.Arg])) g.FillEllipse(b, c);
                    using (var edge = new Pen(Color.FromArgb(90, 255, 255, 255), 1f * scale)) g.DrawEllipse(edge, c);
                    if (on || i == hover)
                    {
                        c.Inflate(4 * scale, 4 * scale);
                        using (var ring = new Pen(Color.FromArgb(on ? 255 : 120, 255, 255, 255), 2f * scale)) g.DrawEllipse(ring, c);
                    }
                    continue;
                }
                if (on || i == hover)
                    using (var p = Ink.Round(it.R, it.R.Height / 2f))
                    using (var b = new SolidBrush(Color.FromArgb(on ? 70 : 34, 255, 255, 255))) g.FillPath(b, p);
                var font = Ink.Icons(16 * scale);
                var tint = on ? Color.White : Color.FromArgb(215, 255, 255, 255);
                if (it.Kind == KindClose) tint = Color.FromArgb(255, 120, 110);
                using (var b = new SolidBrush(tint))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(Ink.Str(it.Glyph), font, b, it.R, sf);
            }
            // One line under the bar: what the hovered button does
            string tip;
            if (hover >= 0 && bar[hover].Name != null) tip = Lang.T(bar[hover].Name) + "  " + bar[hover].Key;
            else if (hover >= 0) tip = Lang.T("Warna") + "  " + bar[hover].Key;
            else tip = Lang.T("Coret layar") + "  ·  " + Lang.T("Esc untuk keluar");
            var tf = Ink.Text(12.5f * scale);
            var sz = g.MeasureString(tip, tf);
            var tr = new RectangleF(barBox.X + (barBox.Width - sz.Width - 20 * scale) / 2, barBox.Bottom + 6 * scale, sz.Width + 20 * scale, sz.Height + 6 * scale);
            using (var p = Ink.Round(tr, tr.Height / 2f))
            using (var b = new SolidBrush(Color.FromArgb(200, 28, 28, 30))) g.FillPath(b, p);
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var b = new SolidBrush(Color.FromArgb(230, 255, 255, 255)))
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(tip, tf, b, tr, sf);
        }

        int ItemAt(PointF p)
        {
            if (!barBox.Contains(p)) return -1;
            for (int i = 0; i < bar.Count; i++) if (bar[i].R.Contains(p)) return i;
            return -1;
        }

        void Press(BarItem it)
        {
            switch (it.Kind)
            {
                case KindTool: tool = it.Arg; break;
                case KindColor:
                    color = it.Arg;
                    if (tool == SketchMath.Eraser) tool = SketchMath.Pen;
                    break;
                case KindUndo: Undo(); break;
                case KindClear: ClearAll(); break;
                case KindSave: Snap(); break;
                case KindClose: Close(); return;
            }
            dirty = true;
        }

        void Undo()
        {
            if (marks.Count == 0) return;
            marks.RemoveAt(marks.Count - 1);
            Rebuild();
        }

        void ClearAll()
        {
            if (marks.Count == 0) return;
            marks.Clear();
            Rebuild();
        }

        void EraseAt(PointF p)
        {
            int before = marks.Count;
            float reach = EraserReach();
            marks.RemoveAll(m => SketchMath.Touches(SketchMath.Outline(m.Tool, m.Pts, HeadSize(m)), m.Tool == SketchMath.Box, p, reach + m.Width / 2f));
            if (marks.Count != before) Rebuild();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var p = new PointF(e.X, e.Y);
            cursor = p;
            if (e.Button == MouseButtons.Right) { Undo(); return; }
            if (e.Button != MouseButtons.Left) return;
            int at = ItemAt(p);
            if (at >= 0) { Press(bar[at]); return; }
            if (barBox.Contains(p)) return;
            if (tool == SketchMath.Eraser) { erasing = true; EraseAt(p); dirty = true; return; }
            live = new Mark { Tool = tool, Color = InkFor(tool), Width = WidthFor(tool) };
            live.Pts.Add(p);
            dirty = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            var p = new PointF(e.X, e.Y);
            cursor = p;
            int was = hover;
            hover = live == null && !erasing ? ItemAt(p) : -1;
            if (hover != was) dirty = true;
            Cursor = hover >= 0 ? Cursors.Hand : Cursors.Cross;
            if (erasing) EraseAt(p);
            else if (live != null)
            {
                if (live.Tool == SketchMath.Arrow || live.Tool == SketchMath.Box)
                {
                    if (live.Pts.Count > 1) live.Pts[1] = p; else live.Pts.Add(p);
                }
                else
                {
                    var last = live.Pts[live.Pts.Count - 1];
                    float dx = p.X - last.X, dy = p.Y - last.Y;
                    if (dx * dx + dy * dy >= 1.5f * scale) live.Pts.Add(p);
                }
            }
            if (tool == SketchMath.Eraser || live != null) dirty = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            erasing = false;
            if (live == null) return;
            var m = live;
            live = null;
            bool tiny = m.Pts.Count < 2 && (m.Tool == SketchMath.Arrow || m.Tool == SketchMath.Box);
            if (!tiny)
            {
                marks.Add(m);
                using (var g = Graphics.FromImage(kept)) { g.SmoothingMode = SmoothingMode.AntiAlias; DrawMark(g, m); }
            }
            dirty = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Close(); return; }
            if (e.Control && e.KeyCode == Keys.Z) { Undo(); return; }
            if (e.Control && e.KeyCode == Keys.S) { Snap(); return; }
            if (e.Control || e.Alt) return;
            if (e.KeyCode == Keys.Delete) { ClearAll(); return; }
            if (e.KeyCode >= Keys.D1 && e.KeyCode < Keys.D1 + Palette.Length) { color = e.KeyCode - Keys.D1; if (tool == SketchMath.Eraser) tool = SketchMath.Pen; dirty = true; return; }
            switch (e.KeyCode)
            {
                case Keys.P: tool = SketchMath.Pen; break;
                case Keys.S: tool = SketchMath.Marker; break;
                case Keys.A: tool = SketchMath.Arrow; break;
                case Keys.K: tool = SketchMath.Box; break;
                case Keys.E: tool = SketchMath.Eraser; break;
                default: return;
            }
            dirty = true;
        }

        // Hide, let the screen settle, grab it, draw the marks on top
        void Snap()
        {
            if (snapWait.Enabled || live != null) return;
            Native.ShowWindow(Handle, Native.SW_HIDE);
            snapWait.Start();
        }

        void FinishSnap()
        {
            Bitmap picture = null;
            try
            {
                picture = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(picture))
                {
                    g.CopyFromScreen(Left, Top, 0, 0, Size, CopyPixelOperation.SourceCopy);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    foreach (var m in marks) DrawMark(g, m);
                }
            }
            catch (Exception ex)
            {
                Log.Write("sketch grab: " + ex.Message);
                if (picture != null) picture.Dispose();
                picture = null;
            }
            Native.ShowWindow(Handle, 5);
            Activate();
            if (picture == null) return;
            var h = Snapped;
            if (h != null) h(picture); else picture.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                frames.Dispose();
                snapWait.Dispose();
                if (canvas != null) canvas.Dispose();
                if (kept != null) kept.Dispose();
                if (surface != null) surface.Dispose();
                canvas = null;
                kept = null;
                surface = null;
            }
            base.Dispose(disposing);
        }
    }
}
