using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Tyg
{
    partial class Island
    {
        // An eye setting: saved, the bar and the island redraw
        void SetEyes(string key, object value)
        {
            settings.Set(key, value);
            settings.Save();
            if (topBar != null) topBar.Changed();
            Kick();
        }

        partial class PrefsWindow
        {
            EyePreview eyePreview;
            EyeStylePicker eyeStyles;

            static readonly string[][] EyeColors =
            {
                new[] { "Putih", "#FFFFFF" }, new[] { "Krem", "#F5EFE6" }, new[] { "Kuning", "#FFD60A" }, new[] { "Oranye", "#FF9F0A" },
                new[] { "Merah muda", "#FF6FAE" }, new[] { "Merah", "#FF453A" }, new[] { "Hijau", "#30D158" }, new[] { "Mint", "#66D4CF" },
                new[] { "Biru", "#0A84FF" }, new[] { "Ungu", "#BF5AF2" },
            };

            static readonly int[] SleepMinutes = { 5, 10, 15, 30 };

            // Preview and cards repaint with the new look
            void EyesChanged()
            {
                if (eyePreview != null && !eyePreview.IsDisposed) eyePreview.Invalidate();
                if (eyeStyles != null && !eyeStyles.IsDisposed) eyeStyles.Invalidate();
            }

            void SetEyes(string key, object value)
            {
                island.SetEyes(key, value);
                EyesChanged();
            }

            // Eyes page: live preview, look, expressions, behaviour
            void EyeRows(Action<string> cap, Action<KitRow> add)
            {
                bool on = settings.GetBool("island.eyes", true);
                var onRow = Row(Lang.T("Mata"), on ? Lang.T("Di island saat diam dan di sliver Mini") : Lang.T("Nyalakan untuk mengatur tampilan dan perilakunya"),
                    Switch("island.eyes", true, v => { island.SetFlag("island.eyes", v); RefillTabs("eyes.on", false, true); }));
                tabFocus["eyes.on"] = onRow.Field;
                add(onRow);
                if (!on) return;
                var look = island.Look;

                eyePreview = new EyePreview(island);
                int pw = rowW - (int)(32 * Ui);
                eyePreview.Size = new Size(pw, EyePreview.HeightFor(pw, Ui));
                eyePreview.AccessibleName = Lang.T("Pratinjau mata");
                var previewRow = new KitRow { Field = eyePreview, Height = eyePreview.Height + (int)(16 * Ui) };
                add(previewRow);

                cap(Lang.T("Tampilan"));
                eyeStyles = new EyeStylePicker(island) { Size = new Size((int)(296 * Ui), (int)(84 * Ui)) };
                eyeStyles.Selected = Math.Max(0, Array.IndexOf(EyeLook.Styles, look.Style));
                var styleRow = Row(Lang.T("Gaya mata"), Lang.T(EyeStylePicker.Names[eyeStyles.Selected]), eyeStyles);
                styleRow.Height = (int)(104 * Ui);
                eyeStyles.Changed += i =>
                {
                    if (building) return;
                    SetEyes("island.eyes.style", EyeLook.Styles[i]);
                    styleRow.Detail = Lang.T(EyeStylePicker.Names[i]);
                    styleRow.Invalidate();
                };
                tabFocus["eyes.style"] = eyeStyles;
                add(styleRow);

                int tintAt = look.Tint == "accent" ? 1 : look.Tint == "own" ? 2 : 0;
                var tint = Seg(new[] { Lang.T("Tema"), Lang.T("Aksen"), Lang.T("Sendiri") }, tintAt, i =>
                {
                    // The old Aksen style becomes a colour
                    if (settings.Get("island.eyes.style", "") == "accent") settings.Set("island.eyes.style", "classic");
                    SetEyes("island.eyes.color", i == 1 ? "accent" : i == 2 ? HexOf(island.Look.InkOn(Ink.Base)) : "theme");
                    RefillTabs("eyes.tint", false, true);
                });
                tabFocus["eyes.tint"] = tint;
                add(Row(Lang.T("Warna mata"), Lang.T("Ikut teks tema, ikut aksen, atau warna pilihanmu"), tint));
                if (tintAt == 2)
                {
                    var sw = new KitSwatch { Font = UiFont(12.5f), Value = look.Own, Presets = EyeColors };
                    sw.Size = new Size(TextRenderer.MeasureText("      #DDDDDD", sw.Font).Width + (int)(32 * Ui), (int)(30 * Ui));
                    sw.Picked += c => SetEyes("island.eyes.color", HexOf(c));
                    add(Row(Lang.T("Warna sendiri"), null, sw));
                }
                add(Row(Lang.T("Ukuran mata"), null, Slider(70, 140, 5, (int)Math.Round(look.Size * 100), v => v + "%", v => SetEyes("island.eyes.size", v))));
                add(Row(Lang.T("Jarak mata"), null, Slider(70, 150, 5, (int)Math.Round(look.Gap * 100), v => v + "%", v => SetEyes("island.eyes.gap", v))));

                cap(Lang.T("Ekspresi"));
                string strength = settings.Get("island.eyes.mood.size", "normal");
                add(Row(Lang.T("Kekuatan ekspresi"), Lang.T("Seberapa lebar kaget, sedih, dan pusingnya"),
                    Seg(new[] { Lang.T("Halus"), Lang.T("Normal"), Lang.T("Kuat") }, strength == "soft" ? 0 : strength == "strong" ? 2 : 1,
                        i => SetEyes("island.eyes.mood.size", i == 0 ? "soft" : i == 2 ? "strong" : "normal"))));
                string hold = settings.Get("island.eyes.mood.hold", "normal");
                add(Row(Lang.T("Lama ekspresi"), Lang.T("Berapa lama satu ekspresi ditahan sebelum kembali biasa"),
                    Seg(new[] { Lang.T("Singkat"), Lang.T("Normal"), Lang.T("Lama") }, hold == "short" ? 0 : hold == "long" ? 2 : 1,
                        i => SetEyes("island.eyes.mood.hold", i == 0 ? "short" : i == 2 ? "long" : "normal"))));

                cap(Lang.T("Perilaku"));
                string blink = settings.Get("island.eyes.blink", "normal");
                add(Row(Lang.T("Kedipan"), null, Seg(new[] { Lang.T("Jarang"), Lang.T("Normal"), Lang.T("Sering") }, blink == "rare" ? 0 : blink == "often" ? 2 : 1,
                    i => SetEyes("island.eyes.blink", i == 0 ? "rare" : i == 2 ? "often" : "normal"))));
                add(Row(Lang.T("Lirikan acak"), Lang.T("Sesekali melirik ke samping saat island diam"), Switch("island.eyes.glance", true, v => SetEyes("island.eyes.glance", v))));
                add(Row(Lang.T("Ekspresi sendiri"), Lang.T("Sesekali penasaran, melirik, atau tersenyum sendiri saat island diam; berhenti saat Hemat daya"), Switch("island.eyes.idle", true, v => SetEyes("island.eyes.idle", v))));
                add(Row(Lang.T("Ikuti kursor"), Lang.T("Mata melirik ke arah kursor"), Switch("island.follow", true, v => SetEyes("island.follow", v))));
                add(Row(Lang.T("Main dengan mata"), Lang.T("Goyangkan kursor di dekatnya sampai pusing, klik wajah di Ringkasan, atau elus dengan kursor"), Switch("island.eyes.play", true, v => SetEyes("island.eyes.play", v))));
                bool sleep = settings.GetBool("island.eyes.sleep", true);
                add(Row(Lang.T("Ngantuk dan tidur"), Lang.T("Mengantuk larut malam atau saat ditinggal, tidur dengan zzz, kaget saat kamu kembali"),
                    Switch("island.eyes.sleep", true, v => { SetEyes("island.eyes.sleep", v); RefillTabs("eyes.sleep", false, true); })));
                var after = Popup(Array.ConvertAll(SleepMinutes, m => Lang.F("{0} menit", m)), Math.Max(0, Array.IndexOf(SleepMinutes, settings.GetInt("island.eyes.sleep.after", 10))),
                    i => SetEyes("island.eyes.sleep.after", SleepMinutes[i]));
                after.Enabled = sleep;
                add(Row(Lang.T("Tidur setelah"), sleep ? Lang.T("Lama tanpa mouse dan keyboard") : Lang.T("Nyalakan Ngantuk dan tidur dulu"), after));
                add(Row(Lang.T("Ikut irama musik"), Lang.T("Memantul mengikuti bass saat lagu diputar di island Mini; menambah sedikit kerja CPU"), Switch("island.eyes.music", false, v => { SetEyes("island.eyes.music", v); island.Kick(); })));
                add(Row(Lang.T("Reaksi ke kejadian"), Lang.T("Senang saat agen, timer, atau cas selesai; kaget saat pesan masuk; menyipit saat fokus; lesu saat baterai lemah"),
                    Switch("island.eyes.react", true, v => SetEyes("island.eyes.react", v))));
            }

            // Live eyes on a small island: follows the pointer, plays any mood on demand
            class EyePreview : KitControl
            {
                // Id, label
                public static readonly string[][] Demos =
                {
                    new[] { "happy", "Senang" }, new[] { "surprised", "Kaget" }, new[] { "wink", "Kedip sebelah" }, new[] { "glance", "Lirik" },
                    new[] { "sad", "Sedih" }, new[] { "worried", "Cemas" }, new[] { "dizzy", "Pusing" }, new[] { "sleepy", "Ngantuk" },
                    new[] { "sleep", "Tidur" }, new[] { "focus", "Fokus" }, new[] { "tired", "Lesu" }, new[] { "music", "Irama" },
                    new[] { "love", "Sayang" }, new[] { "star", "Berbinar" }, new[] { "curious", "Penasaran" },
                };
                // Same order as a poke on the island: happy, wink, surprised, sparkle, happy, glance, love, curious
                static readonly int[] PokeDemos = { 0, 2, 1, 13, 0, 3, 12, 14 };
                const float PillH = 64, ChipH = 28, ChipGap = 6, HintH = 22;

                readonly Island isle;
                readonly EyeArt art = new EyeArt();
                readonly EyePose pose = new EyePose();
                readonly Painter paint = new Painter();
                readonly System.Windows.Forms.Timer tick = new System.Windows.Forms.Timer { Interval = 33 };
                readonly Random rnd = new Random();
                readonly Spring lx = new Spring(0, 120, 20, 0.04f), ly = new Spring(0, 120, 20, 0.04f), lid = new Spring(0, 60, 15, 0.01f);
                readonly Spring nap = new Spring(0, 60, 15, 0.01f), boop = new Spring(0, 1, 1, 0.01f), beat = new Spring(0, 260, 22, 0.01f);
                DateTime last = DateTime.UtcNow, blinkAt = DateTime.MinValue, glanceAt = DateTime.MinValue, glanceBack, demoAt;
                bool glancing, twice;
                float gx, gy;
                int demo = -1, hot = -1, chip, pokeTurn, side = 1;

                public EyePreview(Island isle)
                {
                    this.isle = isle;
                    tick.Tick += delegate { Step(); };
                    Springs.Tune(boop, 0.34f, 0.5f);
                    Gaze(false);
                }

                protected override void Dispose(bool disposing)
                {
                    if (disposing)
                    {
                        tick.Dispose();
                        art.Dispose();
                        paint.Dispose();
                    }
                    base.Dispose(disposing);
                }

                protected override void OnVisibleChanged(EventArgs e)
                {
                    base.OnVisibleChanged(e);
                    if (Visible && !Anim.Reduced) tick.Start();
                    else tick.Stop();
                }

                protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); if (Visible && !Anim.Reduced) tick.Start(); }

                // Chips wrap to the width; the control is as tall as they need
                static List<RectangleF> ChipRects(float width, float s, float top)
                {
                    var list = new List<RectangleF>();
                    float x = 0, y = top;
                    using (var f = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                        foreach (var d in Demos)
                        {
                            float w = TextRenderer.MeasureText(Lang.T(d[1]), f).Width + 18 * s;
                            if (x > 0 && x + w > width) { x = 0; y += (ChipH + ChipGap) * s; }
                            list.Add(new RectangleF(x, y, w, ChipH * s));
                            x += w + ChipGap * s;
                        }
                    // Each line centred
                    var lines = new List<RectangleF>(list);
                    for (int i = 0; i < list.Count;)
                    {
                        int j = i;
                        while (j < list.Count && list[j].Y == list[i].Y) j++;
                        float used = list[j - 1].Right - list[i].X, shift = (width - used) / 2;
                        for (int n = i; n < j; n++) lines[n] = new RectangleF(list[n].X + shift, list[n].Y, list[n].Width, list[n].Height);
                        i = j;
                    }
                    return lines;
                }

                public static int HeightFor(int width, float s)
                {
                    var chips = ChipRects(width, s, (PillH + HintH + 14) * s);
                    return (int)Math.Ceiling(chips[chips.Count - 1].Bottom + 2 * s);
                }

                RectangleF Pill { get { float s = Ui, w = Math.Min(Width, 220 * s); return new RectangleF((Width - w) / 2, 4 * s, w, PillH * s); } }

                List<RectangleF> Chips { get { return ChipRects(Width, Ui, (PillH + HintH + 14) * Ui); } }

                string Playing { get { return demo >= 0 ? Demos[demo][0] : null; } }

                public void Play(int i)
                {
                    if (i < 0 || i >= Demos.Length) return;
                    demo = i;
                    demoAt = DateTime.UtcNow;
                    side = -side;
                    if (Demos[i][0] == "dizzy") Gaze(true);
                    if (!tick.Enabled && !Anim.Reduced) tick.Start();
                    Step();
                    Invalidate();
                    AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
                }

                void Gaze(bool snappy)
                {
                    Springs.Tune(lx, snappy ? 0.12f : 0.24f, 0.88f);
                    Springs.Tune(ly, snappy ? 0.12f : 0.24f, 0.88f);
                }

                // Moods fade on their own; held states show for a few seconds
                float Length(string d, EyeLook look)
                {
                    if (d == "sleepy" || d == "sleep" || d == "focus" || d == "tired" || d == "music") return 4f;
                    return look.Hold + MoodOut + 0.1f;
                }

                void Step()
                {
                    if (IsDisposed || !IsHandleCreated) { tick.Stop(); return; }
                    var now = DateTime.UtcNow;
                    float dt = (float)Math.Min(0.1, Math.Max(0, (now - last).TotalSeconds));
                    last = now;
                    var look = isle.Look;
                    float push = look.Strength, t = (float)(now - demoAt).TotalSeconds;
                    string d = Playing;
                    if (d != null && t >= Length(d, look))
                    {
                        demo = -1;
                        d = null;
                        Gaze(false);
                        Invalidate();
                    }
                    float k = d != null ? Math.Max(0, MoodCurve(t, look.Hold, d == "surprised", false)) : 0;
                    bool held = d == "sleepy" || d == "sleep" || d == "focus" || d == "tired" || d == "music";
                    if (held) k = 1;
                    bool sleepy = d == "sleepy" || d == "sleep";

                    // Gaze: the pointer, idle glances, or the mood
                    float s = Ui, tx = 0, ty = 0;
                    var pill = Pill;
                    var c = PointToClient(Cursor.Position);
                    float dx = (c.X - (pill.X + pill.Width / 2)) / s, dy = (c.Y - (pill.Y + pill.Height / 2)) / s;
                    bool near = d == null && isle.settings.GetBool("island.follow", true) && dx * dx + dy * dy < 500 * 500;
                    if (near)
                    {
                        tx = EyeArt.ReachX * dx / (Math.Abs(dx) + 80);
                        ty = EyeArt.ReachY * dy / (Math.Abs(dy) + 50);
                        glancing = false;
                    }
                    else if (d == null && look.Glance)
                    {
                        if (glanceAt == DateTime.MinValue) glanceAt = now.AddSeconds(2 + rnd.NextDouble() * 2);
                        if (!glancing && now >= glanceAt)
                        {
                            glancing = true;
                            glanceBack = now.AddSeconds(0.6 + rnd.NextDouble() * 0.8);
                            gx = (float)(rnd.NextDouble() * 4.8 - 2.4);
                            gy = (float)(rnd.NextDouble() * 1.8 - 0.9);
                        }
                        else if (glancing && now >= glanceBack)
                        {
                            glancing = false;
                            glanceAt = now.AddSeconds(3 + rnd.NextDouble() * 3);
                        }
                        if (glancing) { tx = gx; ty = gy; }
                    }
                    float wobble = 0;
                    if (d == "glance" || d == "surprised") { tx = (d == "glance" ? side : 1) * EyeArt.ReachX * Math.Min(1.15f, push) * (d == "surprised" ? 0.4f : 1); ty = 0.3f; }
                    if (d == "sad" || d == "worried") { tx = 0; ty = (d == "sad" ? 0.9f : -0.5f) * push * k; }
                    if (d == "curious") { tx = side * EyeArt.ReachX * 0.55f * Math.Min(1.15f, push); ty = -0.7f * push * k; }
                    if (d == "love" || d == "star") { tx = 0; ty = -0.3f * push * k; }
                    if (d == "dizzy" && k > 0)
                    {
                        float swing = k * Math.Min(1.2f, push);
                        tx = (float)Math.Cos(t * 13) * EyeArt.ReachX * 0.9f * swing;
                        ty = (float)Math.Sin(t * 13) * EyeArt.ReachY * 1.3f * swing;
                        wobble = (float)Math.Sin(t * 9) * 0.12f * swing;
                    }
                    lx.Target = tx;
                    ly.Target = ty;
                    lx.Step(dt);
                    ly.Step(dt);
                    lid.Target = sleepy ? 1 : d == "focus" ? 0.5f : d == "tired" ? 0.3f : 0;
                    lid.Step(dt);
                    nap.Target = d == "sleep" ? 1 : 0;
                    nap.Step(dt);
                    // A beat at 120 per minute
                    beat.Target = d == "music" ? (float)Math.Pow(Math.Max(0, Math.Sin(t * Math.PI * 4)), 3) * 0.9f : 0;
                    beat.Step(dt);
                    boop.Step(dt);

                    // Blinks at the chosen pace
                    if (blinkAt == DateTime.MinValue) NextBlink(now, sleepy, look);
                    float close = BlinkCurve((now - blinkAt).TotalSeconds, sleepy, false, twice);
                    if (close < 0) { NextBlink(now, sleepy, look); close = 0; }

                    double wallSec = (now - DateTime.MinValue).TotalSeconds;
                    pose.LookX = lx.Value + (d == "music" ? (float)Math.Sin(t * 4.2) * 0.85f * beat.Value : 0f);
                    pose.LookY = ly.Value;
                    pose.Close = close;
                    pose.Happy = d == "happy" ? k : 0;
                    pose.Wow = (d == "surprised" ? k : d == "worried" ? 0.5f * k : 0) * push;
                    pose.Lid = Ease.Clamp01(lid.Value);
                    pose.Slant = (d == "sad" ? k : d == "worried" ? 0.6f * k : 0) * Math.Min(1.2f, push);
                    if (d == "tired") pose.Slant = 0.45f * Ease.Clamp01(lid.Value / 0.3f);
                    pose.Wink = d == "wink" ? k : 0;
                    pose.WinkSide = side;
                    pose.Squash = Math.Max(-0.8f, Math.Min(1f, boop.Value * 1.4f)) + 0.18f * beat.Value;
                    pose.Wobble = wobble;
                    pose.Bounce = beat.Value;
                    pose.Sleep = Ease.Clamp01(nap.Value);
                    pose.Dizzy = d == "dizzy" ? k : 0;
                    pose.Love = d == "love" ? k : 0;
                    pose.Star = d == "star" ? k : 0;
                    pose.Curious = d == "curious" ? k * Math.Min(1.2f, push) : 0;
                    pose.FxPhase = d == "love" || d == "star" ? t : 0;
                    pose.DizzyPhase = d == "dizzy" ? t : 0;
                    pose.Breath = (float)Math.Sin(wallSec * Math.PI * 2 / (d == "sleep" ? 4.2 : 3.6));
                    pose.Zs = d == "sleep" && nap.Value > 0.9f ? 1 + (int)(t / 0.7f) % 3 : 0;
                    pose.ZPhase = pose.Zs > 0 ? t : 0;
                    pose.Snap = false;
                    var r = Pill;
                    r.Inflate(4 * s, 4 * s);
                    Invalidate(Rectangle.Ceiling(r));
                }

                void NextBlink(DateTime now, bool slow, EyeLook look)
                {
                    blinkAt = now.AddSeconds((slow ? 3 + rnd.NextDouble() * 3 : 2.5 + rnd.NextDouble() * 3.5) * look.BlinkGap);
                    twice = !slow && rnd.NextDouble() < 0.18;
                }

                int ChipAt(Point pt)
                {
                    var chips = Chips;
                    for (int i = 0; i < chips.Count; i++) if (chips[i].Contains(pt)) return i;
                    return -1;
                }

                protected override void OnMouseMove(MouseEventArgs e)
                {
                    base.OnMouseMove(e);
                    int h = ChipAt(e.Location);
                    bool onPill = Pill.Contains(e.Location);
                    Cursor = h >= 0 || onPill ? Cursors.Hand : Cursors.Default;
                    if (h == hot) return;
                    hot = h;
                    Invalidate();
                }

                protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }

                protected override void OnMouseUp(MouseEventArgs e)
                {
                    base.OnMouseUp(e);
                    Focus();
                    int i = ChipAt(e.Location);
                    if (i >= 0) { chip = i; Play(i); return; }
                    if (!Pill.Contains(e.Location) || !isle.settings.GetBool("island.eyes.play", true)) return;
                    // A poke, like clicking the face on the island
                    boop.Velocity += 9;
                    Play(PokeDemos[pokeTurn++ % PokeDemos.Length]);
                }

                protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

                protected override void OnKeyDown(KeyEventArgs e)
                {
                    base.OnKeyDown(e);
                    int step = e.KeyCode == Keys.Left || e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Right || e.KeyCode == Keys.Down ? 1 : 0;
                    if (step != 0)
                    {
                        chip = (chip + step + Demos.Length) % Demos.Length;
                        Invalidate();
                        AccessibilityNotifyClients(AccessibleEvents.Focus, chip);
                        e.Handled = true;
                    }
                    else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Play(chip); e.Handled = true; }
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    KitInk.Smooth(g);
                    g.Clear(KitInk.Under(this));
                    float s = Ui;
                    var look = isle.Look;
                    var tone = Ink.Base;
                    var pill = Pill;
                    using (var path = Ink.Round(pill, pill.Height / 2))
                    {
                        using (var b = new SolidBrush(tone.Bg)) g.FillPath(b, path);
                        // Keeps a black island apart from a dark window
                        using (var pen = new Pen(KitInk.Line, Math.Max(1f, s))) g.DrawPath(pen, path);
                    }
                    paint.G = g;
                    paint.T = tone;
                    paint.Alpha = 1;
                    float k = 2.6f * s * look.Size;
                    k = Math.Min(k, (pill.Width - 24 * s) / EyeArt.Span(look));
                    art.Pair(paint, 1, look, pose, pill.X + pill.Width / 2, pill.Y + pill.Height / 2, k, look.InkOn(tone));
                    string d = Playing;
                    string hint = d != null ? Lang.T(Demos[demo][1]) : Lang.T("Klik matanya, atau coba ekspresi di bawah");
                    using (var f = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                    {
                        KitInk.Draw(g, hint, f, KitInk.Sub, new RectangleF(0, pill.Bottom + 6 * s, Width, HintH * s), ContentAlignment.MiddleCenter);
                        var chips = Chips;
                        for (int i = 0; i < chips.Count; i++)
                        {
                            var r = chips[i];
                            bool on = i == demo;
                            Color fill = on ? KitInk.Text : i == hot ? KitInk.Hover : KitInk.Line;
                            using (var path = Ink.Round(r, r.Height / 2))
                            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                            KitInk.Draw(g, Lang.T(Demos[i][1]), f, on ? KitInk.Window : KitInk.Text, r, ContentAlignment.MiddleCenter);
                            if (i == chip) Ring(g, r, r.Height / 2);
                        }
                    }
                }

                protected override AccessibleObject CreateAccessibilityInstance() { return new Access(this); }

                class Access : ControlAccessibleObject
                {
                    readonly EyePreview owner;
                    public Access(EyePreview owner) : base(owner) { this.owner = owner; }
                    public override AccessibleRole Role { get { return AccessibleRole.Grouping; } }
                    public override string Value { get { return owner.demo >= 0 ? Lang.T(Demos[owner.demo][1]) : ""; } }
                    public override int GetChildCount() { return Demos.Length; }
                    public override AccessibleObject GetChild(int i) { return new Item(owner, i); }
                    public override AccessibleObject GetFocused() { return owner.Focused ? new Item(owner, owner.chip) : null; }
                }

                class Item : AccessibleObject
                {
                    readonly EyePreview owner;
                    readonly int at;
                    public Item(EyePreview owner, int at) { this.owner = owner; this.at = at; }
                    public override string Name { get { return Lang.F("Coba {0}", Lang.T(Demos[at][1])); } }
                    public override AccessibleRole Role { get { return AccessibleRole.PushButton; } }
                    public override AccessibleObject Parent { get { return owner.AccessibilityObject; } }
                    public override AccessibleStates State { get { return AccessibleStates.Focusable | (owner.Focused && owner.chip == at ? AccessibleStates.Focused : 0); } }
                    public override Rectangle Bounds { get { return owner.RectangleToScreen(Rectangle.Round(owner.Chips[at])); } }
                    public override string DefaultAction { get { return Lang.T("Coba"); } }
                    public override void DoDefaultAction() { owner.chip = at; owner.Play(at); }
                }
            }

            // Four cards, each a small island showing that style with the current colour and size
            class EyeStylePicker : KitControl
            {
                public static readonly string[] Names = { "Klasik", "Lensa", "Titik", "Piksel" };
                public event Action<int> Changed;
                readonly Island isle;
                readonly EyeArt art = new EyeArt();
                readonly EyePose pose = new EyePose();
                readonly Painter paint = new Painter();
                int selected, hover = -1;

                public EyeStylePicker(Island isle) { this.isle = isle; pose.Snap = true; }

                protected override void Dispose(bool disposing)
                {
                    if (disposing) { art.Dispose(); paint.Dispose(); }
                    base.Dispose(disposing);
                }

                public int Selected
                {
                    get { return selected; }
                    set { if (value == selected) return; selected = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.Selection, value); }
                }

                RectangleF Cell(int i)
                {
                    float s = Ui, gap = 8 * s, w = (Width - gap * (Names.Length - 1) - 4 * s) / Names.Length;
                    return new RectangleF(2 * s + i * (w + gap), 2 * s, w, Height - 4 * s);
                }

                int At(Point pt)
                {
                    for (int i = 0; i < Names.Length; i++) if (Cell(i).Contains(pt)) return i;
                    return -1;
                }

                void Pick(int i)
                {
                    if (i < 0 || i == selected) return;
                    Selected = i;
                    var h = Changed;
                    if (h != null) h(i);
                }

                protected override void OnMouseMove(MouseEventArgs e)
                {
                    base.OnMouseMove(e);
                    int h = At(e.Location);
                    if (h == hover) return;
                    hover = h;
                    Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                    Invalidate();
                }

                protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = -1; Invalidate(); }

                protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); Focus(); Pick(At(e.Location)); }

                protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }

                protected override void OnKeyDown(KeyEventArgs e)
                {
                    base.OnKeyDown(e);
                    int step = e.KeyCode == Keys.Left || e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Right || e.KeyCode == Keys.Down ? 1 : 0;
                    if (step == 0) return;
                    Pick((selected + step + Names.Length) % Names.Length);
                    e.Handled = true;
                }

                protected override void OnPaint(PaintEventArgs e)
                {
                    var g = e.Graphics;
                    KitInk.Smooth(g);
                    g.Clear(KitInk.Under(this));
                    float s = Ui;
                    var look = isle.Look;
                    var tone = Ink.Base;
                    paint.G = g;
                    paint.T = tone;
                    using (var f = new Font(Ink.MenuFamily, 12f * s, GraphicsUnit.Pixel))
                        for (int i = 0; i < Names.Length; i++)
                        {
                            var cell = Cell(i);
                            bool on = i == selected;
                            using (var path = Ink.Round(cell, 10 * s))
                            {
                                using (var b = new SolidBrush(i == hover && !on ? KitInk.Hover : KitInk.Line)) g.FillPath(b, path);
                                if (on) using (var pen = new Pen(KitInk.Text, 2 * s)) g.DrawPath(pen, path);
                            }
                            var pill = new RectangleF(cell.X + 8 * s, cell.Y + 9 * s, cell.Width - 16 * s, 34 * s);
                            using (var path = Ink.Round(pill, pill.Height / 2))
                            using (var b = new SolidBrush(tone.Bg)) g.FillPath(b, path);
                            var l = look.With(EyeLook.Styles[i]);
                            float k = Math.Min(1.5f * s * l.Size, (pill.Width - 8 * s) / EyeArt.Span(l));
                            paint.Alpha = 1;
                            art.Pair(paint, 1, l, pose, pill.X + pill.Width / 2, pill.Y + pill.Height / 2, k, l.InkOn(tone));
                            KitInk.Draw(g, Lang.T(Names[i]), f, on ? KitInk.Text : KitInk.Sub, new RectangleF(cell.X, pill.Bottom + 4 * s, cell.Width, cell.Bottom - pill.Bottom - 6 * s), ContentAlignment.MiddleCenter);
                        }
                    Ring(g, Cell(selected), 10 * s);
                }

                protected override AccessibleObject CreateAccessibilityInstance() { return new Access(this); }

                class Access : ControlAccessibleObject
                {
                    readonly EyeStylePicker owner;
                    public Access(EyeStylePicker owner) : base(owner) { this.owner = owner; }
                    public override AccessibleRole Role { get { return AccessibleRole.PageTabList; } }
                    public override int GetChildCount() { return Names.Length; }
                    public override AccessibleObject GetChild(int i) { return new Item(owner, i); }
                    public override AccessibleObject GetSelected() { return new Item(owner, owner.selected); }
                    public override AccessibleObject GetFocused() { return owner.Focused ? GetSelected() : null; }
                }

                class Item : AccessibleObject
                {
                    readonly EyeStylePicker owner;
                    readonly int at;
                    public Item(EyeStylePicker owner, int at) { this.owner = owner; this.at = at; }
                    public override string Name { get { return Lang.T(Names[at]); } }
                    public override AccessibleRole Role { get { return AccessibleRole.RadioButton; } }
                    public override AccessibleObject Parent { get { return owner.AccessibilityObject; } }
                    public override AccessibleStates State
                    {
                        get { return AccessibleStates.Selectable | AccessibleStates.Focusable | (at == owner.selected ? AccessibleStates.Selected | AccessibleStates.Checked : 0); }
                    }
                    public override Rectangle Bounds { get { return owner.RectangleToScreen(Rectangle.Round(owner.Cell(at))); } }
                    public override string DefaultAction { get { return Lang.T("Pilih"); } }
                    public override void DoDefaultAction() { owner.Pick(at); }
                }
            }
        }
    }
}
