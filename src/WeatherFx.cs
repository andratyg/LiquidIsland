using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    enum WeatherKind { None, Clear, Cloudy, Fog, Drizzle, Rain, Snow, Storm }

    // island.weatherfx: the city's weather moving softly behind the idle island
    partial class Island
    {
        // Falling weather moves at 12 fps; calm skies are one still frame, since each
        // frame repaints the whole pill and keeps the laptop from idling
        const float WeatherFastFps = 12;
        // Reusable UI-thread GDI+ tools (0 per-frame Brush/Pen allocations)
        static readonly SolidBrush wxBrush = new SolidBrush(Color.White);
        static readonly Pen wxPen = new Pen(Color.White, 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        static readonly PointF[] wxBolt = new PointF[4];
        WeatherKind weatherFxLogged;

        // Open-Meteo WMO code to the effect drawn
        internal static WeatherKind WeatherKindOf(int code)
        {
            if (code < 0) return WeatherKind.None;
            if (code == 0) return WeatherKind.Clear;
            if (code <= 3) return WeatherKind.Cloudy;
            if (code == 45 || code == 48) return WeatherKind.Fog;
            if (code >= 51 && code <= 57) return WeatherKind.Drizzle;
            if ((code >= 61 && code <= 67) || (code >= 80 && code <= 82)) return WeatherKind.Rain;
            if ((code >= 71 && code <= 77) || code == 85 || code == 86) return WeatherKind.Snow;
            if (code >= 95) return WeatherKind.Storm;
            return WeatherKind.Cloudy;
        }

        // 0 = drawn once and held still: calm weather, reduced motion, on battery, pointer on
        // the island, or the island not on screen
        internal static float WeatherFxFps(WeatherKind kind, bool reduced, bool battery, bool pointer, bool hidden)
        {
            if (kind == WeatherKind.None || reduced || battery || pointer || hidden) return 0;
            return kind == WeatherKind.Rain || kind == WeatherKind.Drizzle || kind == WeatherKind.Snow || kind == WeatherKind.Storm ? WeatherFastFps : 0;
        }

        // Fixed pseudo-random 0..1 per particle and salt, so frames need no stored state
        internal static float Hash01(int i, int salt)
        {
            unchecked
            {
                uint x = (uint)(i * 374761393 + salt * 668265263);
                x = (x ^ (x >> 13)) * 1274126177;
                x ^= x >> 16;
                return (x & 0xFFFFFF) / (float)0x1000000;
            }
        }

        // Particle i at time t: falls from above the pill to below it and wraps around
        internal static PointF Fall(int i, double t, float w, float h, float speed, float drift)
        {
            float span = h + 12;
            float y = (float)((Hash01(i, 1) * span + t * speed * (0.75 + 0.5 * Hash01(i, 2))) % span) - 6;
            float x = (float)(Hash01(i, 3) * w + drift * (y + 6)) % w;
            if (x < 0) x += w;
            return new PointF(x, y);
        }

        WeatherKind WeatherShown()
        {
            if (!settings.GetBool("island.weatherfx", true) || !WeatherOn) return WeatherKind.None;
            var wn = weather;
            if (wn == null || (DateTime.UtcNow - wn.Utc).TotalHours > 3) return WeatherKind.None;
            return WeatherKindOf(wn.Code);
        }

        static bool BatterySaver()
        {
            Native.SYSTEM_POWER_STATUS ps;
            return Native.GetSystemPowerStatus(out ps) && ps.SystemStatusFlag == 1;
        }

        // Unplugged (ACLineStatus 0), or battery saver on
        static bool OnBattery()
        {
            Native.SYSTEM_POWER_STATUS ps;
            return Native.GetSystemPowerStatus(out ps) && (ps.ACLineStatus == 0 || ps.SystemStatusFlag == 1);
        }

        // First thing on the idle pill, so the eyes and their live areas draw over it
        void DrawWeatherFx(float w, float h)
        {
            var kind = WeatherShown();
            if (kind != weatherFxLogged)
            {
                weatherFxLogged = kind;
                Log.Write("weatherfx: " + kind);
            }
            if (kind == WeatherKind.None) return;
            float fps = WeatherFxFps(kind, Anim.Reduced, OnBattery(), pointerOver, fullscreen || hiddenByUser || dormant);
            int hour = DateTime.Now.Hour;
            bool night = hour < 6 || hour >= 18;
            LiveRect(new RectangleF(0, 0, w, h), fps, now => PaintWeather(kind, night, w, h, (now - DateTime.MinValue).TotalSeconds % 3600));
        }

        void PaintWeather(WeatherKind kind, bool night, float w, float h, double t)
        {
            var g = p.G;
            var ink = p.T.Text;
            // Night is quieter
            float dim = night ? 0.65f : 1f;
            // Glows and clouds reach past the pill. A live area is already clipped to the
            // island's outline; the still frame drawn in place is not.
            if (inSlot) { PaintWeatherIn(g, kind, ink, dim, night, w, h, t); return; }
            var state = g.Save();
            using (var pill = new GraphicsPath())
            {
                pill.AddArc(0, 0, h, h, 90, 180);
                pill.AddArc(w - h, 0, h, h, 270, 180);
                pill.CloseFigure();
                g.SetClip(pill, CombineMode.Intersect);
            }
            try { PaintWeatherIn(g, kind, ink, dim, night, w, h, t); }
            finally { g.Restore(state); }
        }

        // Soft round blobs at the exact device size, laid on unscaled: a gradient brush,
        // or a small blob stretched over the pill, costs 1 to 3 ms a frame; this ~0.03 ms
        static readonly System.Collections.Generic.Dictionary<long, Bitmap> blobs = new System.Collections.Generic.Dictionary<long, Bitmap>();
        static readonly PointF[] blobPts = new PointF[2];

        static Bitmap Blob(Color c, int pw, int ph)
        {
            Bitmap b;
            long key = ((long)c.ToArgb() << 32) ^ ((long)pw << 16) ^ ph;
            if (blobs.TryGetValue(key, out b)) return b;
            // Keep original cap (48) so cached blobs stay light in RAM
            if (blobs.Count >= 48)
            {
                foreach (var old in blobs.Values) old.Dispose();
                blobs.Clear();
            }
            b = new Bitmap(pw, ph, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var bg = Graphics.FromImage(b))
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(0, 0, pw, ph);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = c;
                    brush.SurroundColors = new[] { Color.FromArgb(0, c) };
                    bg.FillPath(brush, path);
                }
            }
            blobs[key] = b;
            return b;
        }

        static void DrawBlob(Graphics g, Color c, RectangleF r)
        {
            blobPts[0] = new PointF(r.Left, r.Top);
            blobPts[1] = new PointF(r.Right, r.Bottom);
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, blobPts);
            int x = (int)Math.Round(blobPts[0].X), y = (int)Math.Round(blobPts[0].Y);
            int pw = Math.Max(2, (int)Math.Round(blobPts[1].X - blobPts[0].X)), ph = Math.Max(2, (int)Math.Round(blobPts[1].Y - blobPts[0].Y));
            var state = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(Blob(c, pw, ph), x, y);
            g.Restore(state);
        }

        static void PaintWeatherIn(Graphics g, WeatherKind kind, Color ink, float dim, bool night, float w, float h, double t)
        {
            if (kind == WeatherKind.Clear || kind == WeatherKind.Cloudy || kind == WeatherKind.Fog) PaintSoft(g, kind, ink, dim, night, w, h, t);
            else PaintSharp(g, kind, ink, dim, w, h, t);
        }

        static void PaintSoft(Graphics g, WeatherKind kind, Color ink, float dim, bool night, float w, float h, double t)
        {
            switch (kind)
            {
                case WeatherKind.Clear:
                    {
                        // Slow warm light in the corner, cool moonlight and twinkling stars at night
                        // 16 brightness steps: 2x smoother than 8 while fitting comfortably inside the 48-blob cache
                        float breathe = (float)Math.Round((0.5f + 0.5f * (float)Math.Sin(t * 2 * Math.PI / 6)) * 15) / 15f;
                        var c = night ? Color.FromArgb(255, 170, 195, 255) : Color.FromArgb(255, 255, 190, 90);
                        float r = h * (1.5f + 0.16f * breathe);
                        Glow(g, new PointF(h * 0.6f, h * 0.1f), r, Color.FromArgb((int)((38 + 26 * breathe) * dim), c));
                        if (night)
                        {
                            for (int i = 0; i < 5; i++)
                            {
                                float sx = w * (0.14f + 0.72f * Hash01(i, 31));
                                float sy = h * (0.20f + 0.60f * Hash01(i, 37));
                                float tw = 0.5f + 0.5f * (float)Math.Sin(t * (1.4 + Hash01(i, 41) * 1.4) + i * 2.1);
                                float sr = 0.55f + 0.50f * Hash01(i, 43) * (0.7f + 0.3f * tw);
                                int sa = (int)((28 + 74 * tw) * dim);
                                wxBrush.Color = Color.FromArgb(sa, 210, 226, 255);
                                g.FillEllipse(wxBrush, sx - sr, sy - sr, sr * 2, sr * 2);
                            }
                        }
                        break;
                    }
                case WeatherKind.Cloudy:
                case WeatherKind.Fog:
                    {
                        bool fog = kind == WeatherKind.Fog;
                        for (int i = 0; i < 3; i++)
                        {
                            float speed = 4 + 3 * Hash01(i, 7);
                            float cw = fog ? w * 0.7f : h * (1.8f + Hash01(i, 8));
                            float x = (float)((Hash01(i, 9) * (w + cw) + t * speed) % (w + cw)) - cw;
                            float cy = fog ? h * (0.3f + 0.35f * i) : h * (0.25f + 0.5f * Hash01(i, 10));
                            float ch = fog ? h * 0.45f : cw * 0.45f;
                            DrawBlob(g, Color.FromArgb((int)((fog ? 40 : 38) * dim), ink), new RectangleF(x, cy - ch / 2, cw, ch));
                        }
                        break;
                    }
            }
        }

        // Thin lines and dots: cheap at full size, and blurred they would vanish
        static void PaintSharp(Graphics g, WeatherKind kind, Color ink, float dim, float w, float h, double t)
        {
            switch (kind)
            {
                case WeatherKind.Drizzle:
                case WeatherKind.Rain:
                case WeatherKind.Storm:
                    {
                        bool drizzle = kind == WeatherKind.Drizzle;
                        int farN = drizzle ? 5 : 10, nearN = drizzle ? 5 : 10;
                        float farLen = drizzle ? 3f : 4.8f, nearLen = drizzle ? 4.8f : 7.8f;
                        float drift = kind == WeatherKind.Storm ? -0.34f : -0.25f;
                        // Background parallax layer: slower and softer
                        wxPen.Color = Color.FromArgb((int)(30 * dim), ink);
                        wxPen.Width = 0.85f;
                        for (int i = 0; i < farN; i++)
                        {
                            var d = Fall(i + 40, t, w, h, drizzle ? 42 : 52, drift);
                            g.DrawLine(wxPen, d.X, d.Y, d.X - farLen * drift, d.Y - farLen);
                        }
                        // Foreground layer: faster and crisper
                        wxPen.Color = Color.FromArgb((int)(68 * dim), ink);
                        wxPen.Width = 1.05f;
                        for (int i = 0; i < nearN; i++)
                        {
                            var d = Fall(i, t, w, h, drizzle ? 62 : 82, drift);
                            g.DrawLine(wxPen, d.X, d.Y, d.X - nearLen * drift, d.Y - nearLen);
                        }
                        if (kind == WeatherKind.Storm)
                        {
                            // Localized double-flicker cloud flash and faint jagged bolt every ~7.3 s
                            int cycle = (int)(t / 7.3);
                            double phase = t % 7.3;
                            float pulse = phase < 0.09 ? 1f - (float)(phase / 0.09)
                                        : phase >= 0.15 && phase < 0.29 ? (1f - (float)((phase - 0.15) / 0.14)) * 0.72f
                                        : 0f;
                            if (pulse > 0.02f)
                            {
                                float bx = w * (0.20f + 0.60f * Hash01(cycle, 53));
                                float qPulse = (float)Math.Round(pulse * 7f) / 7f;
                                if (qPulse > 0)
                                    Glow(g, new PointF(bx, h * 0.15f), h * 1.45f, Color.FromArgb((int)(64 * dim * qPulse), 220, 232, 255));
                                if (phase < 0.10 || (phase >= 0.15 && phase < 0.22))
                                {
                                    float dir = Hash01(cycle, 59) > 0.5f ? 1f : -1f;
                                    wxBolt[0] = new PointF(bx, 1f);
                                    wxBolt[1] = new PointF(bx + dir * 3.5f, h * 0.34f);
                                    wxBolt[2] = new PointF(bx - dir * 1.2f, h * 0.42f);
                                    wxBolt[3] = new PointF(bx + dir * 4.2f, h * 0.84f);
                                    wxPen.Color = Color.FromArgb((int)(120 * dim * pulse), 240, 246, 255);
                                    wxPen.Width = 1.15f;
                                    g.DrawLines(wxPen, wxBolt);
                                }
                            }
                        }
                        break;
                    }
                case WeatherKind.Snow:
                    wxBrush.Color = Color.FromArgb((int)(55 * dim), ink);
                    for (int i = 0; i < 7; i++)
                    {
                        var d = Fall(i + 24, t, w, h, 6, 0);
                        float sway = (float)Math.Sin(t * 0.95 + i * 1.7) * 2.2f;
                        float r = 0.55f + 0.4f * Hash01(i, 19);
                        g.FillEllipse(wxBrush, d.X + sway - r, d.Y - r, r * 2, r * 2);
                    }
                    wxBrush.Color = Color.FromArgb((int)(120 * dim), ink);
                    for (int i = 0; i < 10; i++)
                    {
                        var d = Fall(i, t, w, h, 10.5f, 0);
                        float sway = (float)Math.Sin(t * 1.35 + i) * 3.2f;
                        float r = 0.85f + 0.85f * Hash01(i, 4);
                        g.FillEllipse(wxBrush, d.X + sway - r, d.Y - r, r * 2, r * 2);
                    }
                    break;
            }
        }

        static void Glow(Graphics g, PointF c, float r, Color color)
        {
            DrawBlob(g, color, new RectangleF(c.X - r, c.Y - r, r * 2, r * 2));
        }
    }
}
