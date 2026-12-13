using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    // Light that moves along the rim, the way glass catches it on a Mac:
    // a glint glides over the top edge when the island opens, and a tap on the
    // pill sends two small lights running out from the finger along the edge.
    // Strokes only, no bitmaps; frames run just while a glint is on its way.
    partial class Island
    {
        internal const double GlintSweepDelay = 0.06, GlintSweepSeconds = 0.6, GlintTapSeconds = 0.42;

        DateTime glintSweepUtc = DateTime.MinValue, glintTapUtc = DateTime.MinValue;
        float glintTapX;

        // Where the opening glint sits on the top edge, 0 at the left to 1 at the right; -1 when idle
        internal static float GlintSweepPos(double secs)
        {
            if (secs < GlintSweepDelay || secs >= GlintSweepDelay + GlintSweepSeconds) return -1f;
            return Ease.InOutCubic((float)((secs - GlintSweepDelay) / GlintSweepSeconds));
        }

        // Brightness of the opening glint: quick to light, slow to fade
        internal static float GlintSweepFade(double secs)
        {
            if (GlintSweepPos(secs) < 0) return 0f;
            float u = (float)((secs - GlintSweepDelay) / GlintSweepSeconds);
            return Ease.Clamp01(u / 0.18f) * Ease.Clamp01((1 - u) / 0.45f);
        }

        // How far the tap lights have run, 0 to 1; -1 when idle
        internal static float GlintTapSpread(double secs)
        {
            if (secs < 0 || secs >= GlintTapSeconds) return -1f;
            return Ease.OutCubic((float)(secs / GlintTapSeconds));
        }

        internal static float GlintTapFade(double secs)
        {
            if (secs < 0 || secs >= GlintTapSeconds) return 0f;
            float u = (float)(secs / GlintTapSeconds);
            return (1 - u) * (1 - u);
        }

        // Reduced motion and the power saver keep the rim still
        bool GlintsOn { get { return !Anim.Reduced && !Saver.Saving; } }

        bool Opening(View from, View to)
        {
            return to == View.Panel || (from != View.Panel && ViewSize(to).Height > ViewSize(from).Height + 16);
        }

        void StartGlintSweep(View from, View to)
        {
            // A new message already gets the edge light's comet
            if (!GlintsOn || (to == View.Notif && EdgeOn) || !Opening(from, to)) return;
            glintSweepUtc = DateTime.UtcNow;
        }

        void StartGlintTap(float x)
        {
            if (!GlintsOn) return;
            glintTapX = x;
            glintTapUtc = DateTime.UtcNow;
        }

        bool GlintsMoving(DateTime now)
        {
            double s = (now - glintSweepUtc).TotalSeconds, r = (now - glintTapUtc).TotalSeconds;
            return (s >= 0 && s < GlintSweepDelay + GlintSweepSeconds) || (r >= 0 && r < GlintTapSeconds);
        }

        void DrawGlints(DateTime now, GraphicsPath path, RectangleF b)
        {
            if (Anim.Reduced || b.Width < 40 || b.Height < 18) return;
            bool light = !Ink.Base.IsDark, solid = !GlassOn;
            // White light can't show on the plain light pill
            if (solid && light) return;
            float strength = solid ? 0.6f : 1f;

            double ss = (now - glintSweepUtc).TotalSeconds;
            float pos = GlintSweepPos(ss);
            if (pos >= 0)
            {
                float span = Math.Max(28f, Math.Min(110f, b.Width * 0.26f));
                float mx = b.X - span + pos * (b.Width + 2 * span);
                int peak = (int)(GlintSweepFade(ss) * strength * p.Alpha * (light ? 210 : 175));
                if (peak > 4)
                {
                    float band = Math.Min(b.Height * 0.5f, 22f);
                    var st = g.Save();
                    g.SetClip(new RectangleF(mx - span, b.Y - 3, span * 2, band + 3), CombineMode.Intersect);
                    StrokeRimSpot(path, mx, span, peak);
                    g.Restore(st);
                }
            }

            double rs = (now - glintTapUtc).TotalSeconds;
            float spread = GlintTapSpread(rs);
            if (spread >= 0)
            {
                int peak = (int)(GlintTapFade(rs) * strength * p.Alpha * (light ? 190 : 150));
                if (peak > 4)
                {
                    float span = Math.Max(18f, Math.Min(46f, b.Width * 0.14f));
                    float d = spread * Math.Max(glintTapX - b.X, b.Right - glintTapX);
                    GlintTapSpot(path, b, glintTapX - d, span, peak);
                    if (d > 1) GlintTapSpot(path, b, glintTapX + d, span, peak);
                }
            }
        }

        // One light, clipped to its own width: the spot brush repeats outside it
        void GlintTapSpot(GraphicsPath path, RectangleF b, float mx, float span, int peak)
        {
            if (mx < b.X - span || mx > b.Right + span) return;
            var st = g.Save();
            g.SetClip(new RectangleF(mx - span, b.Y - 3, span * 2, b.Height + 6), CombineMode.Intersect);
            StrokeRimSpot(path, mx, span, peak);
            g.Restore(st);
        }
    }
}
