using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    partial class Island
    {
        // How the eyes look, from settings; the island and the Settings preview share it
        internal sealed class EyeLook
        {
            public static readonly string[] Styles = { "classic", "lens", "dot", "pixel" };
            public string Style = "classic";
            // theme, accent, or own
            public string Tint = "theme";
            public Color Own = Color.White;
            public float Size = 1, Gap = 1, Strength = 1, Hold = 1.5f, BlinkGap = 1;
            public bool Glance = true;

            public static EyeLook Read(Settings s)
            {
                var l = new EyeLook();
                string style = s.Get("island.eyes.style", "classic");
                // The old Aksen style: classic shape in accent ink
                bool oldAccent = style == "accent";
                l.Style = Array.IndexOf(Styles, style) >= 0 ? style : "classic";
                string tint = s.Get("island.eyes.color", oldAccent ? "accent" : "theme");
                Color own;
                if (tint.StartsWith("#", StringComparison.Ordinal) && ParseHex(tint, out own)) { l.Tint = "own"; l.Own = own; }
                else l.Tint = tint == "accent" ? "accent" : "theme";
                l.Size = Math.Max(70, Math.Min(140, s.GetInt("island.eyes.size", 100))) / 100f;
                l.Gap = Math.Max(70, Math.Min(150, s.GetInt("island.eyes.gap", 100))) / 100f;
                string strength = s.Get("island.eyes.mood.size", "normal");
                l.Strength = strength == "soft" ? 0.6f : strength == "strong" ? 1.35f : 1f;
                string hold = s.Get("island.eyes.mood.hold", "normal");
                l.Hold = hold == "short" ? 0.9f : hold == "long" ? 3f : 1.5f;
                string blink = s.Get("island.eyes.blink", "normal");
                l.BlinkGap = blink == "rare" ? 1.8f : blink == "often" ? 0.55f : 1f;
                l.Glance = s.GetBool("island.eyes.glance", true);
                return l;
            }

            public Color InkOn(Tone t) { return Tint == "own" ? Own : Tint == "accent" ? Ink.Mix(t.Text, t.Accent, 0.65f) : t.Text; }

            // Same look in another style, for the style cards
            public EyeLook With(string style)
            {
                var l = (EyeLook)MemberwiseClone();
                l.Style = style;
                return l;
            }
        }

        // One frame of the eyes; filled by whoever animates them
        internal sealed class EyePose
        {
            // Gaze in px at 1x
            public float LookX, LookY;
            // 0 to 1 each; Squash and Wobble may go negative
            public float Close, Happy, Wow, Lid, Slant, Wink, Squash, Wobble, Bounce, Sleep;
            public int WinkSide = 1;
            // Sleeping marks shown, 0 to 3
            public int Zs;
            // Resting: edges on device pixels
            public bool Snap;

            public void Clear()
            {
                LookX = LookY = Close = Happy = Wow = Lid = Slant = Wink = Squash = Wobble = Bounce = Sleep = 0;
                WinkSide = 1;
                Zs = 0;
                Snap = false;
            }
        }

        // Paints a pair of eyes; one shape language for every style
        internal sealed class EyeArt : IDisposable
        {
            // Classic eye, spacing, gaze reach at 1x
            public const float W = 6f, H = 9f, Gap = 9.5f, ReachX = 3f, ReachY = 1.5f;
            readonly GraphicsPath shape = new GraphicsPath();
            Painter p;
            EyeLook look;
            EyePose pose;
            float scale = 1, k = 1;

            public void Dispose() { shape.Dispose(); }

            // One eye's box at 1x
            public static SizeF Box(string style)
            {
                if (style == "dot") return new SizeF(6.8f, 6.8f);
                if (style == "pixel") return new SizeF(6f, 8f);
                return new SizeF(W, H);
            }

            // Centre to each eye's centre, 1x
            public static float Half(EyeLook l) { return (Gap * l.Gap + Box(l.Style).Width) / 2; }

            // Whole pair with gaze room, 1x
            public static float Span(EyeLook l) { return 2 * Half(l) + Box(l.Style).Width + 2 * ReachX; }

            public void Pair(Painter painter, float dpi, EyeLook l, EyePose ps, float cx, float cy, float size, Color c)
            {
                p = painter;
                scale = dpi;
                look = l;
                pose = ps;
                float side = Ease.Clamp01(Math.Abs(ps.LookX) / ReachX), lean = Math.Max(-1, Math.Min(1, ps.LookX / ReachX));
                float half = Half(l) * size * (1 - 0.06f * side);
                cx += ps.LookX * size;
                cy += (ps.LookY - 1.6f * ps.Bounce) * size;
                for (int outer = -1; outer <= 1; outer += 2)
                {
                    // Turning: the eye on that side comes nearer, a touch larger
                    k = size * (1 + 0.07f * lean * outer + ps.Wobble * outer);
                    bool winked = ps.Wink > 0 && outer == ps.WinkSide;
                    Eye(cx + outer * half, cy, winked ? Math.Max(ps.Happy, ps.Wink) : ps.Happy, c, outer);
                }
                k = size;
                if (ps.Zs > 0) Zzz(cx + half + Box(l.Style).Width * size * 0.7f, cy - Box(l.Style).Height * size * 0.15f, size, ps.Zs, c);
            }

            void Eye(float x, float cy, float happy, Color c, int outer)
            {
                if (pose.Slant <= 0.01f) { Shape(x, cy, happy, c); return; }
                // Outer corner sags: clip under a tilted lid line
                var box = Box(look.Style);
                float w = box.Width * k, h = box.Height * k, drop = h * 0.9f * pose.Slant;
                float lowX = x + outer * w, highX = x - outer * w, top = cy - h;
                var st = p.G.Save();
                shape.Reset();
                shape.AddPolygon(new[] { new PointF(highX, top + h * 0.5f - drop * 0.15f), new PointF(lowX, top + h * 0.5f + drop), new PointF(lowX, cy + h), new PointF(highX, cy + h) });
                p.G.SetClip(shape, CombineMode.Intersect);
                Shape(x, cy, happy, c);
                p.G.Restore(st);
            }

            void Shape(float x, float cy, float happy, Color c)
            {
                var box = Box(look.Style);
                bool pixel = look.Style == "pixel";
                float close = pose.Close, wow = pose.Wow, lid = pose.Lid, squash = pose.Squash;
                // Pixel eyes blink in steps
                if (pixel) close = close < 0.3f ? 0 : close < 0.75f ? 0.55f : 1;
                float sleep = Ease.Clamp01(pose.Sleep), shut = Math.Max(happy, sleep);
                // Wider as it shuts, squashed by a poke
                float w = box.Width * k * (1 + 0.27f * wow) * (1 + 0.1f * close + 0.12f * squash), h = box.Height * k * (1 + 0.16f * wow) * (1 - 0.22f * squash);
                // Blink folds toward a point below centre
                float hv = Math.Max(0.7f * k, h * (1 - 0.92f * close) * (1 - 0.72f * shut));
                float top = cy - h / 2 + (h - hv) * 0.62f, left = x - w / 2;
                if (pose.Snap || pixel)
                {
                    left = (float)Math.Round(left * scale) / scale;
                    w = (float)Math.Round(w * scale) / scale;
                    top = (float)Math.Round(top * scale) / scale;
                }
                float radius = pixel ? Math.Min(Math.Min(w, hv) / 2, 0.8f * k) : Math.Min(w, hv) / 2;
                float alpha = p.Alpha;
                if (shut < 0.99f)
                {
                    p.Alpha = alpha * (1 - shut);
                    float lidY = cy - h / 2 + lid * h * 0.5f;
                    if (lid > 0.02f && lidY > top)
                    {
                        var r = new RectangleF(left, lidY, w, top + hv - lidY);
                        if (pixel) { if (r.Height >= 0.5f) p.FillRound(r, Math.Min(radius, r.Height / 2), c); }
                        else Lidded(r, lid, c);
                    }
                    else p.FillRound(new RectangleF(left, top, w, hv), radius, c);
                    if (look.Style == "lens") Iris(left, top, w, hv, close, lid, alpha * (1 - shut), c);
                }
                float pen = Math.Max(1.3f, 2f * k);
                if (happy > 0.01f)
                {
                    // Smiling eye: an arch
                    p.Alpha = alpha * happy;
                    float rw = w * 0.62f;
                    if (pixel)
                    {
                        float y = cy + 1.4f * k * (1 - happy);
                        p.G.DrawLines(p.P(c, pen), new[] { new PointF(x - rw, y + rw * 0.3f), new PointF(x, y - rw * 0.4f), new PointF(x + rw, y + rw * 0.3f) });
                    }
                    else p.G.DrawArc(p.P(c, pen), x - rw, cy - rw * 0.55f + 1.4f * k * (1 - happy), rw * 2, rw * 1.7f, 200, 140);
                }
                if (sleep > 0.01f && happy < 0.99f)
                {
                    // Asleep: a soft curve facing down
                    p.Alpha = alpha * sleep * (1 - happy);
                    float rw = w * 0.6f;
                    if (pixel) p.G.DrawLine(p.P(c, pen), x - rw, cy + rw * 0.3f, x + rw, cy + rw * 0.3f);
                    else p.G.DrawArc(p.P(c, pen), x - rw, cy - rw * 1.1f, rw * 2, rw * 1.4f, 25, 130);
                }
                p.Alpha = alpha;
            }

            // Lens: iris and a glint that follow the gaze
            void Iris(float left, float top, float w, float hv, float close, float lid, float alpha, Color c)
            {
                if (hv <= 3.2f * k || close >= 0.35f || lid >= 0.5f) return;
                float irisAlpha = (1 - close / 0.35f) * (1 - lid * 1.8f);
                if (irisAlpha <= 0.02f) return;
                float iw = w * 0.44f, ih = Math.Min(hv * 0.44f, w * 0.54f);
                float gx = Math.Max(-0.6f, Math.Min(0.6f, pose.LookX / ReachX)) * w * 0.14f;
                float gy = Math.Max(-0.6f, Math.Min(0.6f, pose.LookY / ReachY)) * w * 0.12f;
                float ix = left + (w - iw) / 2 + gx, iy = top + (hv - ih) / 2 + gy;
                p.Alpha = alpha * irisAlpha;
                p.FillRound(new RectangleF(ix, iy, iw, ih), Math.Min(iw, ih) / 2, Ink.Mix(Ink.Base.Bg, p.T.Accent, 0.28f));
                float gw = Math.Max(0.9f, w * 0.19f);
                p.FillRound(new RectangleF(left + w * 0.22f + gx * 0.5f, top + Math.Min(hv * 0.20f, w * 0.24f) + gy * 0.5f, gw, gw), gw / 2, c);
            }

            // Flat top under a lowered lid
            void Lidded(RectangleF r, float lid, Color c)
            {
                if (r.Height < 0.5f) return;
                float bottom = Math.Min(r.Width, r.Height * 2) / 2, top = Math.Min(r.Height / 2, r.Width / 2 * (1 - lid));
                shape.Reset();
                float lower = bottom * 2, upper = top * 2;
                // Round underside, then the lid edge
                shape.AddArc(r.Right - lower, r.Bottom - lower, lower, lower, 0, 90);
                shape.AddArc(r.X, r.Bottom - lower, lower, lower, 90, 90);
                if (top <= 0.25f) shape.AddLine(r.X, r.Y, r.Right, r.Y);
                else
                {
                    shape.AddArc(r.X, r.Y, upper, upper, 180, 90);
                    shape.AddArc(r.Right - upper, r.Y, upper, upper, 270, 90);
                }
                shape.CloseFigure();
                p.G.FillPath(p.B(c), shape);
            }

            // Small z marks rising up and to the right, newest largest
            void Zzz(float x, float y, float size, int count, Color c)
            {
                float alpha = p.Alpha;
                for (int i = 0; i < Math.Min(3, count); i++)
                {
                    float s = (2.2f + 0.8f * i) * size, zx = x + i * 3.4f * size, zy = y - i * 3.6f * size - s;
                    p.Alpha = alpha * (0.55f + 0.15f * i);
                    p.G.DrawLines(p.P(c, Math.Max(1f, 1.1f * size)),new[] { new PointF(zx, zy), new PointF(zx + s, zy), new PointF(zx, zy + s), new PointF(zx + s, zy + s) });
                }
                p.Alpha = alpha;
            }
        }
    }
}
