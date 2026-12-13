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
            // 0 to 1 each; Squash, Wobble and Breath may go negative
            public float Close, Happy, Wow, Lid, Slant, Wink, Squash, Wobble, Bounce, Sleep, Dizzy, DizzyPhase, Breath, ZPhase;
            // Heart eyes, sparkle eyes, one eye raised; FxPhase is seconds into the mood
            public float Love, Star, Curious, FxPhase;
            public int WinkSide = 1;
            // Sleeping marks shown, 0 to 3
            public int Zs;
            // Resting: edges on device pixels
            public bool Snap;

            public void Clear()
            {
                LookX = LookY = Close = Happy = Wow = Lid = Slant = Wink = Squash = Wobble = Bounce = Sleep = Dizzy = DizzyPhase = Breath = ZPhase = 0;
                Love = Star = Curious = FxPhase = 0;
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
            readonly GraphicsPath clipPath = new GraphicsPath();
            readonly Pen artPen = new Pen(Color.White, 1f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            readonly PointF[] spiralPts = new PointF[37];
            readonly PointF[] heartPts = new PointF[28], sparklePts = new PointF[8];
            readonly PointF[] pts3 = new PointF[3];
            readonly PointF[] pts4 = new PointF[4];
            readonly Color[] shadePair = new Color[2];
            LinearGradientBrush shadeBrush;
            Painter p;
            EyeLook look;
            EyePose pose;
            float scale = 1, k = 1;

            public void Dispose() { shape.Dispose(); clipPath.Dispose(); artPen.Dispose(); if (shadeBrush != null) { shadeBrush.Dispose(); shadeBrush = null; } }

            Pen RoundPen(Color c, float width)
            {
                artPen.Color = Ink.A(c, p.Alpha);
                artPen.Width = width;
                return artPen;
            }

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
                    // Curious: one eye opens wider and sits higher, the other narrows a little
                    bool raised = outer == ps.WinkSide;
                    float cur = Ease.Clamp01(ps.Curious);
                    k = size * (1 + 0.07f * lean * outer + ps.Wobble * outer) * (1 + cur * (raised ? 0.18f : -0.1f));
                    float tilt = cur * (raised ? -0.9f : 0.45f) * size;
                    bool winked = ps.Wink > 0 && outer == ps.WinkSide;
                    Eye(cx + outer * half, cy + tilt, winked ? Math.Max(ps.Happy, ps.Wink) : ps.Happy, c, outer);
                }
                k = size;
                if (ps.Zs > 0 || ps.ZPhase > 0) Zzz(cx + half + Box(l.Style).Width * size * 0.65f, cy - Box(l.Style).Height * size * 0.15f, size, ps.Zs, ps.ZPhase, c);
            }

            void Eye(float x, float cy, float happy, Color c, int outer)
            {
                float slant = pose.Slant;
                if (slant > 0.01f)
                {
                    // Outer corner sags softly under a curved lid line
                    var box = Box(look.Style);
                    float w = box.Width * k, h = box.Height * k, drop = h * 0.88f * slant;
                    float lowX = x + outer * w, highX = x - outer * w, topY = cy - h * 0.5f;
                    float yHi = topY - drop * 0.16f, yLo = topY + drop;
                    float midX = x, midY = (yHi + yLo) * 0.5f - drop * 0.16f;
                    var st = p.G.Save();
                    clipPath.Reset();
                    clipPath.AddBezier(highX, yHi, (highX + midX) * 0.5f, midY, (midX + lowX) * 0.5f, yLo - drop * 0.12f, lowX, yLo);
                    clipPath.AddLine(lowX, cy + h, highX, cy + h);
                    clipPath.CloseFigure();
                    p.G.SetClip(clipPath, CombineMode.Intersect);
                    Shape(x, cy, happy, c, outer);
                    p.G.Restore(st);
                    if (slant > 0.15f && pose.Sleep < 0.35f && happy < 0.4f && pose.Dizzy < 0.35f && k >= 0.85f)
                        Brow(x, cy, w, h, slant, c, outer);
                    return;
                }
                Shape(x, cy, happy, c, outer);
            }

            // Delicate tilted brow strengthens sad/worried expressions without cluttering tiny pills
            void Brow(float x, float cy, float w, float h, float slant, Color c, int outer)
            {
                float alpha = p.Alpha;
                float vis = Ease.Clamp01((slant - 0.15f) / 0.45f) * (1 - Ease.Clamp01(pose.Sleep / 0.35f)) * (1 - Ease.Clamp01(pose.Dizzy / 0.35f));
                if (vis <= 0.02f) return;
                float lift = h * (0.68f + 0.16f * Ease.Clamp01(pose.Wow));
                float tilt = h * 0.24f * slant;
                float xIn = x - outer * w * 0.46f, xOut = x + outer * w * 0.52f;
                float yIn = cy - lift - tilt * 0.45f, yOut = cy - lift + tilt;
                float pw = Math.Max(1.0f, 1.25f * k);
                p.Alpha = alpha * vis * 0.52f;
                if (look.Style == "pixel")
                {
                    float mx = (xIn + xOut) * 0.5f, my = (yIn + yOut) * 0.5f;
                    pts4[0] = new PointF(xIn, yIn); pts4[1] = new PointF(mx, yIn); pts4[2] = new PointF(mx, my); pts4[3] = new PointF(xOut, yOut);
                    p.G.DrawLines(RoundPen(c, pw), pts4);
                }
                else
                {
                    float cx2 = (xIn + xOut) * 0.5f, cy2 = (yIn + yOut) * 0.5f - h * 0.08f * slant;
                    p.G.DrawBezier(RoundPen(c, pw), xIn, yIn, cx2, cy2, cx2, cy2, xOut, yOut);
                }
                p.Alpha = alpha;
            }

            void Shape(float x, float cy, float happy, Color c, int outer)
            {
                var box = Box(look.Style);
                bool pixel = look.Style == "pixel";
                float close = pose.Close, wow = pose.Wow, lid = pose.Lid, squash = pose.Squash;
                float breath = pose.Breath;
                float dizzy = Ease.Clamp01(pose.Dizzy);
                // Pixel eyes blink in steps
                if (pixel) close = close < 0.3f ? 0 : close < 0.75f ? 0.55f : 1;
                float sleep = Ease.Clamp01(pose.Sleep);
                float alpha = p.Alpha;

                // Subtle idle breathing: slight height swell and micro vertical drift
                float bw = 1 - 0.014f * breath, bh = 1 + 0.028f * breath;
                cy += 0.22f * k * breath;

                // Cheek blush under happy/winked eyes at readable sizes
                if (happy > 0.08f && k >= 0.85f && sleep < 0.3f && dizzy < 0.2f)
                {
                    float rW = box.Width * k * 0.74f, rH = box.Width * k * 0.34f;
                    float bx = x + outer * box.Width * k * 0.44f, by = cy + box.Height * k * 0.46f;
                    Color rose = Ink.Mix(p.T.Accent, Color.FromArgb(255, 255, 130, 165), 0.72f);
                    float blushA = happy * (pose.Happy < happy ? 0.6f : 1f) * (Ink.Light ? 0.24f : 0.28f);
                    p.Alpha = alpha * blushA;
                    p.G.FillEllipse(p.B(rose), bx - rW / 2, by - rH / 2, rW, rH);
                    p.Alpha = alpha;
                }

                // Wider as it shuts, squashed by a poke, gently swollen while breathing
                float happyLift = happy > 0.01f ? Ease.OutCubic(Ease.Clamp01(happy / 0.52f)) : 0;
                float w = box.Width * k * bw * (1 + 0.27f * wow) * (1 + 0.1f * close + 0.12f * squash + 0.14f * happyLift);
                float h = box.Height * k * bh * (1 + 0.16f * wow) * (1 - 0.22f * squash);
                // Sleep pulls the lid shut before transitioning cleanly to the curved rest line
                float effLid = Math.Max(lid, Ease.Clamp01(sleep * 1.25f));
                float sleepFold = Ease.Clamp01(sleep / 0.62f);
                float hv = Math.Max(0.7f * k, h * (1 - 0.92f * close) * (1 - 0.68f * sleepFold));
                float pen = Math.Max(1.3f, 2f * k);
                // Align the upper rim of the rising crescent to the smiling arch apex so handoff never doubles
                float rwFinal = w * 0.58f;
                float arcApexY = cy - rwFinal * 0.55f - pen * 0.45f;
                float baseTop = cy - h / 2 + (h - hv) * 0.62f;
                float top = happy > 0.01f && !pixel ? Ease.Lerp(baseTop, arcApexY, happyLift) : baseTop;
                float left = x - w / 2;
                if (pose.Snap || pixel)
                {
                    left = (float)Math.Round(left * scale) / scale;
                    w = (float)Math.Round(w * scale) / scale;
                    top = (float)Math.Round(top * scale) / scale;
                }
                float radius = pixel ? Math.Min(Math.Min(w, hv) / 2, 0.8f * k) : Math.Min(w, hv) / 2;

                // Crisp aligned handoff avoids double-exposure ghosting during Happy, Sleep, and Dizzy
                float happyBodyA = pixel ? (happy < 0.50f ? 1f : 0f) : (happy <= 0.46f ? 1f : 1f - Ease.Clamp01((happy - 0.46f) / 0.12f));
                float happyArcA = pixel ? (happy >= 0.50f ? 1f : 0f) : Ease.Clamp01((happy - 0.45f) / 0.13f);
                float sleepBodyA = pixel ? (sleep < 0.50f ? 1f : 0f) : (sleep <= 0.38f ? 1f : 1f - Ease.Clamp01((sleep - 0.38f) / 0.16f));
                float sleepArcA = pixel ? (sleep >= 0.50f ? 1f : 0f) : Ease.Clamp01((sleep - 0.36f) / 0.18f);
                float dizzyBodyA = dizzy <= 0.22f ? 1f : 1f - Ease.Clamp01((dizzy - 0.22f) / 0.16f);
                float dizzySwirlA = Ease.Clamp01((dizzy - 0.20f) / 0.18f);
                // Hearts and sparkles take the eye's place, crossfaded like the spiral
                float loveA = Ease.Clamp01((Ease.Clamp01(pose.Love) - 0.2f) / 0.2f) * (1 - sleepArcA);
                float starA = Ease.Clamp01((Ease.Clamp01(pose.Star) - 0.2f) / 0.2f) * (1 - sleepArcA);
                float bodyA = happyBodyA * sleepBodyA * dizzyBodyA * (1 - loveA) * (1 - starA);

                if (bodyA > 0.01f)
                {
                    p.Alpha = alpha * bodyA;
                    float lidY = cy - h / 2 + effLid * h * 0.52f;
                    bool lidded = effLid > 0.02f && lidY > top;
                    RectangleF bodyRect = lidded ? new RectangleF(left, lidY, w, Math.Max(0.6f, top + hv - lidY)) : new RectangleF(left, top, w, hv);
                    BuildEyeBody(bodyRect, radius, lidded ? effLid : 0f, pixel);

                    bool needCarve = happy > 0.01f && !pixel && bodyRect.Height > 1.2f;
                    bool isLens = look.Style == "lens";
                    bool needInnerClip = needCarve || (isLens && (lidded || close > 0.20f)) || (!isLens && !pixel && (c.R * 0.299f + c.G * 0.587f + c.B * 0.114f) / 255f > 0.68f && bodyRect.Height >= 4.2f);
                    var st = needInnerClip ? p.G.Save() : null;
                    // Morph into a rising crescent by carving the cheek curve from underneath
                    if (needCarve)
                    {
                        float carve = happyLift;
                        float cw = w * 1.48f, ch = Math.Max(h * 1.25f, rwFinal * 1.55f);
                        float cutY = Ease.Lerp(bodyRect.Bottom + 0.5f, bodyRect.Y + pen * 0.92f, carve);
                        clipPath.Reset();
                        clipPath.AddEllipse(x - cw / 2, cutY, cw, ch);
                        p.G.SetClip(clipPath, CombineMode.Exclude);
                    }
                    else if (happy > 0.01f && pixel)
                    {
                        float sqH = Math.Max(pen, bodyRect.Height * (1 - 0.65f * happyLift));
                        bodyRect = new RectangleF(bodyRect.X, cy - sqH / 2, bodyRect.Width, sqH);
                        BuildEyeBody(bodyRect, Math.Min(radius, sqH / 2), 0f, true);
                    }

                    p.G.FillPath(p.B(c), shape);
                    // Clip internal depth/iris only when needed (skip GDI+ path clip on unlidded idle frames)
                    if (needInnerClip) p.G.SetClip(shape, CombineMode.Intersect);
                    if (isLens) Iris(left, top, w, hv, close, effLid, alpha * bodyA, c);
                    else Catchlight(bodyRect, left, top, w, hv, close, effLid, alpha * bodyA, c, pixel);
                    if (st != null) p.G.Restore(st);
                }

                if (dizzySwirlA > 0.01f && happyArcA < 0.99f && sleepArcA < 0.99f)
                {
                    p.Alpha = alpha * dizzySwirlA * (1 - happyArcA) * (1 - sleepArcA);
                    float spiralR = Math.Max(box.Width, box.Height * 0.88f) * k * 0.56f;
                    DrawDizzy(x, cy, spiralR, pose.DizzyPhase, outer, c, pixel);
                }

                if (loveA > 0.01f)
                {
                    // A heartbeat: a quick thump, then rest
                    float thump = (float)Math.Pow(Math.Max(0, Math.Sin(pose.FxPhase * Math.PI * 2 * 1.25)), 6);
                    float r = Math.Max(box.Width, box.Height * 0.7f) * k * 0.78f * (1 + 0.12f * thump);
                    p.Alpha = alpha * loveA;
                    DrawHeart(x, cy, r, c, pixel);
                }

                if (starA > 0.01f)
                {
                    float r = Math.Max(box.Width, box.Height * 0.75f) * k * 0.74f;
                    p.Alpha = alpha * starA;
                    DrawSparkle(x, cy, r, pose.FxPhase, outer, c, pixel);
                }

                if (happyArcA > 0.01f)
                {
                    // Smiling eye: rounded arch seated exactly where the crescent ends
                    p.Alpha = alpha * happyArcA;
                    float rw = rwFinal;
                    if (pixel)
                    {
                        float y = cy;
                        pts3[0] = new PointF(x - rw, y + rw * 0.32f); pts3[1] = new PointF(x, y - rw * 0.38f); pts3[2] = new PointF(x + rw, y + rw * 0.32f);
                        p.G.DrawLines(RoundPen(c, pen), pts3);
                    }
                    else
                    {
                        float openT = Ease.Clamp01((happy - 0.45f) / 0.55f);
                        float arcH = rw * (1.42f + 0.28f * openT);
                        p.G.DrawArc(RoundPen(c, pen), x - rw, cy - rw * 0.55f, rw * 2, arcH, 200, 140);
                    }
                }

                if (sleepArcA > 0.01f && happyArcA < 0.99f)
                {
                    // Asleep: gentle downward arc expanding slightly with each breath
                    p.Alpha = alpha * sleepArcA * (1 - happyArcA);
                    float rw = w * 0.58f * (1 + 0.04f * breath);
                    float yOff = 0.28f * k * breath;
                    if (pixel) p.G.DrawLine(RoundPen(c, pen), x - rw, cy + rw * 0.25f + yOff, x + rw, cy + rw * 0.25f + yOff);
                    else p.G.DrawArc(RoundPen(c, pen), x - rw, cy - rw * 1.02f + yOff, rw * 2, rw * 1.38f, 24, 132);
                }
                p.Alpha = alpha;
            }

            void BuildEyeBody(RectangleF r, float radius, float lid, bool pixel)
            {
                shape.Reset();
                if (r.Width <= 0.2f || r.Height <= 0.2f) return;
                if (lid > 0.02f && !pixel)
                {
                    float bottom = Math.Min(r.Width, r.Height * 2) / 2;
                    float top = Math.Min(r.Height / 2, r.Width / 2 * (1 - Math.Min(1f, lid)));
                    float lower = bottom * 2, upper = top * 2;
                    shape.AddArc(r.Right - lower, r.Bottom - lower, lower, lower, 0, 90);
                    shape.AddArc(r.X, r.Bottom - lower, lower, lower, 90, 90);
                    if (top <= 0.25f) shape.AddLine(r.X, r.Y, r.Right, r.Y);
                    else
                    {
                        shape.AddArc(r.X, r.Y, upper, upper, 180, 90);
                        shape.AddArc(r.Right - upper, r.Y, upper, upper, 270, 90);
                    }
                    shape.CloseFigure();
                    return;
                }
                float cr = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
                if (cr <= 0.2f) shape.AddRectangle(r);
                else Ink.AddRound(shape, r, cr);
            }

            // Subtle specular glint and vertical volume keep non-lens eyes from looking flat
            void Catchlight(RectangleF vis, float left, float top, float w, float hv, float close, float lid, float alpha, Color c, bool pixel)
            {
                if (vis.Height < 2.6f * k || close >= 0.65f || lid >= 0.8f) return;
                float fade = (1 - Ease.Clamp01((close - 0.25f) / 0.4f)) * (1 - Ease.Clamp01((lid - 0.35f) / 0.45f));
                if (fade <= 0.03f) return;
                float luma = (c.R * 0.299f + c.G * 0.587f + c.B * 0.114f) / 255f;
                float gx = Math.Max(-0.6f, Math.Min(0.6f, pose.LookX / ReachX)) * w * 0.08f;
                float gy = Math.Max(-0.6f, Math.Min(0.6f, pose.LookY / ReachY)) * w * 0.06f;
                if (pixel)
                {
                    if (w < 5.2f || hv < 4.4f * k) return;
                    float px = Math.Max(1.1f, w * 0.22f);
                    if (luma > 0.78f)
                    {
                        p.Alpha = alpha * fade * 0.18f;
                        p.G.FillRectangle(p.B(p.T.Bg), vis.X, vis.Bottom - px, vis.Width, px);
                    }
                    else
                    {
                        p.Alpha = alpha * fade * 0.5f;
                        p.G.FillRectangle(p.B(Color.White), left + w * 0.18f, top + Math.Min(hv * 0.18f, w * 0.22f), px, px);
                    }
                    return;
                }
                // Soft lower-half shade gives pearl-like volume to bright white eyes on dark glass (cached brush)
                if (luma > 0.68f && vis.Height >= 4.2f)
                {
                    if (shadeBrush == null)
                        shadeBrush = new LinearGradientBrush(new RectangleF(0, 0, Ink.GradientSpan, Ink.GradientSpan), Color.Transparent, Color.Transparent, LinearGradientMode.Horizontal) { WrapMode = WrapMode.TileFlipXY };
                    shadePair[0] = Color.FromArgb(0, p.T.Bg);
                    shadePair[1] = Ink.A(p.T.Bg, 0.16f * alpha * fade);
                    shadeBrush.LinearColors = shadePair;
                    shadeBrush.ResetTransform();
                    shadeBrush.TranslateTransform(0, vis.Y - 0.5f);
                    shadeBrush.ScaleTransform(1f, (vis.Height + 1f) / Ink.GradientSpan);
                    shadeBrush.RotateTransform(90f);
                    p.G.FillRectangle(shadeBrush, vis);
                }
                if (w < 4.2f) return;
                float gw = Math.Max(0.95f, w * (luma < 0.28f ? 0.24f : 0.20f)) * (1 + 0.08f * Ease.Clamp01(pose.Wow));
                float glintA = luma < 0.28f ? 0.62f : luma > 0.78f ? 0.55f : 0.52f;
                p.Alpha = alpha * fade * glintA;
                p.G.FillEllipse(p.B(Color.White), left + w * 0.21f + gx, top + Math.Min(hv * 0.19f, w * 0.24f) + gy, gw, gw);
                // Secondary micro-glint on larger views (Home hero / Settings preview)
                if (w >= 7.5f && vis.Height >= 6.5f)
                {
                    float sg = Math.Max(0.8f, gw * 0.46f);
                    p.Alpha = alpha * fade * (luma < 0.28f ? 0.30f : 0.26f);
                    p.G.FillEllipse(p.B(Color.White), left + w * 0.62f - gx * 0.4f, top + hv * 0.66f - gy * 0.4f, sg, sg);
                }
            }

            // Spinning spiral (or retro +/x for pixel) makes dizzy legible at every size
            void DrawDizzy(float cx, float cy, float maxR, float phase, int outer, Color c, bool pixel)
            {
                maxR = Math.Max(2.2f, maxR);
                if (pixel)
                {
                    float r = maxR * 0.78f, pw = Math.Max(1.1f, 1.5f * k);
                    var pen = RoundPen(c, pw);
                    if (Math.Sin(phase * 9f + outer) >= 0)
                    {
                        p.G.DrawLine(pen, cx - r, cy - r, cx + r, cy + r);
                        p.G.DrawLine(pen, cx - r, cy + r, cx + r, cy - r);
                    }
                    else
                    {
                        p.G.DrawLine(pen, cx - r, cy, cx + r, cy);
                        p.G.DrawLine(pen, cx, cy - r, cx, cy + r);
                    }
                    return;
                }
                float turns = k < 0.75f ? 1.45f : 1.90f;
                float spin = phase * 7.5f * outer;
                int count = spiralPts.Length;
                for (int i = 0; i < count; i++)
                {
                    float u = i / (float)(count - 1);
                    float ang = spin + u * turns * (float)(Math.PI * 2);
                    float rad = maxR * (0.10f + 0.90f * u);
                    spiralPts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
                }
                // Keep stroke width under half the radial gap so spiral rings stay open on all styles
                float gap = maxR / turns;
                float sw = Math.Max(0.85f, Math.Min(1.1f * k, gap * 0.44f));
                p.G.DrawLines(RoundPen(c, sw), spiralPts);
            }

            // Heart: the classic curve, r is half its width; pixel eyes get chunky corners
            void DrawHeart(float cx, float cy, float r, Color c, bool pixel)
            {
                int n = heartPts.Length;
                float u = r / 16f;
                for (int i = 0; i < n; i++)
                {
                    double t = Math.PI * 2 * i / n;
                    double sx = 16 * Math.Pow(Math.Sin(t), 3);
                    double sy = 13 * Math.Cos(t) - 5 * Math.Cos(2 * t) - 2 * Math.Cos(3 * t) - Math.Cos(4 * t);
                    float px = cx + (float)sx * u, py = cy - (float)(sy + 2.5) * u;
                    if (pixel)
                    {
                        float step = Math.Max(1f, u * 3.2f);
                        px = cx + (float)Math.Round((px - cx) / step) * step;
                        py = cy + (float)Math.Round((py - cy) / step) * step;
                    }
                    heartPts[i] = new PointF(px, py);
                }
                p.G.FillPolygon(p.B(c), heartPts);
                // A small glint keeps it glossy on larger views
                if (!pixel && r >= 4.5f)
                {
                    float a = p.Alpha, gw = Math.Max(0.9f, r * 0.26f);
                    p.Alpha = a * 0.5f;
                    p.G.FillEllipse(p.B(Color.White), cx - r * 0.62f, cy - r * 0.62f, gw, gw);
                    p.Alpha = a;
                }
            }

            // Four-point sparkle that turns and twinkles, with a tiny one beside it
            void DrawSparkle(float cx, float cy, float r, float phase, int outer, Color c, bool pixel)
            {
                float twinkle = 1 + 0.1f * (float)Math.Sin(phase * 6 + outer);
                if (pixel)
                {
                    float pr = r * 0.85f * twinkle, pw = Math.Max(1.2f, 1.6f * k);
                    var pen = RoundPen(c, pw);
                    p.G.DrawLine(pen, cx - pr, cy, cx + pr, cy);
                    p.G.DrawLine(pen, cx, cy - pr, cx, cy + pr);
                    return;
                }
                Sparkle(cx, cy, r * twinkle, 0.18f * (float)Math.Sin(phase * 3) * outer, c);
                float a = p.Alpha;
                float small = 0.5f + 0.5f * (float)Math.Sin(phase * 7 + outer * 1.7f);
                if (small > 0.05f && r >= 3.5f)
                {
                    p.Alpha = a * small;
                    Sparkle(cx + outer * r * 0.95f, cy - r * 0.95f, r * 0.34f, 0, c);
                    p.Alpha = a;
                }
            }

            void Sparkle(float cx, float cy, float r, float turn, Color c)
            {
                for (int i = 0; i < 8; i++)
                {
                    double ang = turn + Math.PI / 4 * i - Math.PI / 2;
                    float rad = i % 2 == 0 ? r : r * 0.3f;
                    sparklePts[i] = new PointF(cx + (float)Math.Cos(ang) * rad, cy + (float)Math.Sin(ang) * rad);
                }
                p.G.FillPolygon(p.B(c), sparklePts);
            }

            // Lens: iris and dual glints stay clipped beneath lowered lids
            void Iris(float left, float top, float w, float hv, float close, float lid, float alpha, Color c)
            {
                if (hv <= 2.0f * k || close >= 0.78f || lid >= 0.88f) return;
                float irisAlpha = (1 - Ease.Clamp01((close - 0.42f) / 0.36f)) * (1 - Ease.Clamp01((lid - 0.58f) / 0.30f));
                if (irisAlpha <= 0.02f) return;
                float dilate = 1 + 0.12f * Ease.Clamp01(pose.Wow);
                float iw = w * 0.44f * dilate, ih = Math.Min(hv * 0.48f, w * 0.54f) * dilate;
                float gx = Math.Max(-0.6f, Math.Min(0.6f, pose.LookX / ReachX)) * w * 0.14f;
                float gy = Math.Max(-0.6f, Math.Min(0.6f, pose.LookY / ReachY)) * w * 0.12f;
                float ix = left + (w - iw) / 2 + gx, iy = top + (hv - ih) / 2 + gy;
                p.Alpha = alpha * irisAlpha;
                p.FillRound(new RectangleF(ix, iy, iw, ih), Math.Min(iw, ih) / 2, Ink.Mix(Ink.Base.Bg, p.T.Accent, 0.30f));
                float gw = Math.Max(0.9f, w * 0.20f);
                p.FillRound(new RectangleF(left + w * 0.22f + gx * 0.5f, top + Math.Min(hv * 0.20f, w * 0.24f) + gy * 0.5f, gw, gw), gw / 2, c);
                if (w >= 7f && hv >= 5.5f)
                {
                    float sg = Math.Max(0.75f, gw * 0.48f);
                    p.Alpha = alpha * irisAlpha * 0.40f;
                    p.FillRound(new RectangleF(ix + iw * 0.62f, iy + ih * 0.62f, sg, sg), sg / 2, c);
                }
            }

            // Floating z marks drifting up-right with gentle sway; falls back to stepped count when ZPhase == 0
            void Zzz(float x, float y, float size, int count, float phase, Color c)
            {
                float alpha = p.Alpha;
                float pw = Math.Max(1f, 1.1f * size);
                if (phase > 0f)
                {
                    for (int i = 0; i < 3; i++)
                    {
                        float u = (phase / 2.4f + i / 3f) % 1f;
                        float fade = Ease.Clamp01(u / 0.18f) * Ease.Clamp01((1f - u) / 0.34f);
                        if (fade <= 0.02f) continue;
                        float s = (1.7f + 1.8f * Ease.OutCubic(u)) * size;
                        float sway = (float)Math.Sin(u * Math.PI * 2 + i * 1.4) * 1.1f * size;
                        float zx = x + u * 8.4f * size + sway;
                        float zy = y - u * 8.6f * size - s;
                        p.Alpha = alpha * fade * 0.82f;
                        pts4[0] = new PointF(zx, zy); pts4[1] = new PointF(zx + s, zy); pts4[2] = new PointF(zx, zy + s); pts4[3] = new PointF(zx + s, zy + s);
                        p.G.DrawLines(RoundPen(c, pw), pts4);
                    }
                    p.Alpha = alpha;
                    return;
                }
                for (int i = 0; i < Math.Min(3, count); i++)
                {
                    float s = (2.2f + 0.8f * i) * size, zx = x + i * 3.4f * size, zy = y - i * 3.6f * size - s;
                    p.Alpha = alpha * (0.55f + 0.15f * i);
                    pts4[0] = new PointF(zx, zy); pts4[1] = new PointF(zx + s, zy); pts4[2] = new PointF(zx, zy + s); pts4[3] = new PointF(zx + s, zy + s);
                    p.G.DrawLines(RoundPen(c, pw), pts4);
                }
                p.Alpha = alpha;
            }
        }
    }
}
