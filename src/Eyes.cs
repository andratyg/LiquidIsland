using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    enum EyeMood { None, Happy, Surprised, Sleepy, Glance, Sad, Worried, Dizzy, Wink }

    // Idle eyes: blink, look, short moods
    partial class Island
    {
        // Eye size, spacing, gaze reach at 1x
        const float EyeW = 6f, EyeH = 9f, EyeGap = 9.5f, EyeReachX = 3f, EyeReachY = 1.5f;
        const float EyeSenseFps = 10, EyeNear = 700, MoodSeconds = 1.5f, MoodOut = 0.3f;
        readonly Spring lookX = new Spring(0, 120, 20, 0.04f), lookY = new Spring(0, 120, 20, 0.04f), eyeLid = new Spring(0, 60, 15, 0.01f);
        readonly Random eyeRandom = new Random();
        readonly GraphicsPath eyeShape = new GraphicsPath();
        readonly PointF[] eyeAt = new PointF[1];
        DateTime blinkUtc = DateTime.MinValue, eyeStepUtc, saccadeUtc = DateTime.MinValue, saccadeBackUtc, moodUtc, moodQueuedUtc, drowsyAtUtc;
        bool blinkTwice, saccading, drowsy, eyesNear, packEyes = true;
        float saccadeX, saccadeY, eyeCx, eyeCy, eyeK = 1;
        int moodSide, gazeMode, miniEyeSig;
        EyeMood mood, moodQueued;
        Toast moodToast;
        PointF eyeScreen;
        Func<int> eyeSense;
        Action<DateTime> eyeQuiet;
        Func<DateTime, double> eyePaint;

        // Play: attention, shake, pokes, petting
        const float EyeAttendNear = 240, EyeShakeStep = 28, EyePetSeconds = 1f;
        const int EyeShakeTurns = 5, EyeRapidPokes = 5;
        static readonly EyeMood[] PokeMoods = { EyeMood.Happy, EyeMood.Wink, EyeMood.Surprised, EyeMood.Happy, EyeMood.Glance };
        readonly Spring eyeAttend = new Spring(0, 1, 1, 0.01f), eyeBoop = new Spring(0, 1, 1, 0.01f);
        float eyeDist = float.MaxValue, eyeSquash;
        int shakeTurns, shakeDir, shakeLastX = int.MinValue, pokes, pokeTurn, winkSide = 1;
        DateTime shakeStartUtc, pokeUtc, petSinceUtc = DateTime.MinValue;
        bool senseDown, petted, wasAway;

        // Setting on, theme pack allows
        bool EyesOn { get { return packEyes && settings.GetBool("island.eyes", true); } }

        bool EyesPlay { get { return !Anim.Reduced && settings.GetBool("island.eyes.play", true); } }

        bool EyesFollow { get { return !Anim.Reduced && settings.GetBool("island.follow", true); } }

        string EyeStyle { get { string s = settings.Get("island.eyes.style", "classic"); return s == "lens" || s == "accent" ? s : "classic"; } }

        internal Color EyeInk(Tone t) { return EyeStyle == "accent" ? Ink.Mix(t.Text, t.Accent, 0.65f) : t.Text; }

        // Centred at k size; redraws alone
        void DrawEyes(float cx, float cy, float k)
        {
            if (eyePaint == null)
            {
                eyeSense = EyesSense;
                eyeQuiet = delegate { };
                eyePaint = PaintEyes;
                Springs.Pop(eyeAttend);
                // A poke wobbles back on purpose
                Springs.Tune(eyeBoop, 0.34f, 0.5f);
            }
            eyeCx = cx;
            eyeCy = cy;
            eyeK = k;
            eyeAt[0] = new PointF(cx, cy);
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, eyeAt);
            eyeScreen = new PointF(frameLeft + eyeAt[0].X, frameTop + eyeAt[0].Y);
            float rx = (EyeGap / 2 + EyeW * 1.3f + EyeReachX) * k + 1.5f, ry = (EyeH * 0.6f + EyeReachY) * k + 1.5f;
            var r = new RectangleF(cx - rx, cy - ry, rx * 2, ry * 2);
            // Pointer sensor; Mini polls in MiniTick
            if (EyesFollow && current != View.Mini) LiveRect(r, EyeSenseFps, eyeSense, eyeQuiet);
            LiveRect(r, eyePaint);
        }

        // Quantized gaze; changes wake the eyes
        int EyesSense()
        {
            Native.POINT c;
            bool down;
            ReadPointer(out c, out down);
            PlaySense(c, down);
            return SenseAt(c);
        }

        // Shake near the eyes: dizzy. A click nearby: a flinch.
        // Fed by the 10 Hz sensor, so a shake is a few long strokes, not jitter.
        void PlaySense(Native.POINT c, bool down)
        {
            if (!EyesPlay || eyePaint == null) return;
            var now = DateTime.UtcNow;
            float dx = (c.X - eyeScreen.X) / scale, dy = (c.Y - eyeScreen.Y) / scale;
            bool near = dx * dx + dy * dy < EyeAttendNear * EyeAttendNear;
            bool woke = false;
            if (down && !senseDown && near && !ShellOnScreen(0).Contains(c.X, c.Y) && Flinch(now)) woke = true;
            senseDown = down;
            if (!near) { shakeLastX = int.MinValue; shakeTurns = 0; }
            else
            {
                if (shakeLastX != int.MinValue && ShakeStep(c.X - shakeLastX, scale, now)) { StartMood(EyeMood.Dizzy, 0); woke = true; }
                shakeLastX = c.X;
            }
            if (woke) LiveWake(eyePaint);
        }

        // One sensor step of a shake; true once enough strokes turned around
        bool ShakeStep(int stepPx, float dpi, DateTime now)
        {
            if (Math.Abs(stepPx) < EyeShakeStep * dpi) return false;
            int dir = Math.Sign(stepPx);
            if (dir == shakeDir) return false;
            if ((now - shakeStartUtc).TotalSeconds > 1.4) { shakeTurns = 0; shakeStartUtc = now; }
            shakeDir = dir;
            if (++shakeTurns < EyeShakeTurns || mood == EyeMood.Dizzy) return false;
            shakeTurns = 0;
            return true;
        }

        // Blink right now, unless one is under way
        bool Flinch(DateTime now)
        {
            double since = (now - blinkUtc).TotalSeconds;
            if (since >= 0 && since < 0.3) return false;
            blinkUtc = now;
            blinkTwice = false;
            return true;
        }

        void StartMood(EyeMood m, int side)
        {
            mood = m;
            moodSide = side;
            moodUtc = DateTime.UtcNow;
            if (m == EyeMood.Wink) winkSide = eyeRandom.Next(2) == 0 ? -1 : 1;
        }

        // Clicked the face: a squash, then the next reaction; a quick flurry makes it dizzy
        void PokeEyes()
        {
            if (!EyesPlay) return;
            var now = DateTime.UtcNow;
            pokes = (now - pokeUtc).TotalSeconds < 0.9 ? pokes + 1 : 1;
            pokeUtc = now;
            eyeBoop.Velocity += 9;
            if (pokes >= EyeRapidPokes) { pokes = 0; StartMood(EyeMood.Dizzy, 0); }
            else if (pokes == 1)
            {
                var m = PokeMoods[pokeTurn++ % PokeMoods.Length];
                StartMood(m, m == EyeMood.Glance ? (eyeRandom.Next(2) == 0 ? -1 : 1) : 0);
            }
            if (eyePaint != null) LiveWake(eyePaint);
            Kick();
        }

        int SenseAt(Native.POINT c)
        {
            float tx, ty;
            if (!AimAt(c, out tx, out ty)) return int.MinValue;
            return (int)Math.Round(tx * 3) * 1000 + (int)Math.Round(ty * 3);
        }

        // Mini: dwell poll feeds the gaze
        void MiniEyesSense(Native.POINT c)
        {
            if (eyePaint == null || !EyesOn || !EyesFollow) return;
            PlaySense(c, false);
            int s = SenseAt(c);
            if (s == miniEyeSig) return;
            miniEyeSig = s;
            LiveWake(eyePaint);
        }

        // Pointer within reach: gaze offset in px
        bool EyesAim(out float tx, out float ty)
        {
            Native.POINT c;
            bool down;
            ReadPointer(out c, out down);
            return AimAt(c, out tx, out ty);
        }

        bool AimAt(Native.POINT c, out float tx, out float ty)
        {
            tx = ty = 0;
            float dx = (c.X - eyeScreen.X) / scale, dy = (c.Y - eyeScreen.Y) / scale;
            eyeDist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dx * dx + dy * dy > EyeNear * EyeNear) return false;
            tx = EyeReachX * dx / (Math.Abs(dx) + 80);
            ty = EyeReachY * dy / (Math.Abs(dy) + 50);
            return true;
        }

        double Between(double a, double b) { return a + (b - a) * eyeRandom.NextDouble(); }

        // Gaze springs: snappy saccade, slow drift, tracking
        void Gaze(int mode)
        {
            if (mode == gazeMode) return;
            gazeMode = mode;
            float response = mode == 1 ? 0.12f : mode == 2 ? 0.45f : 0.24f, damping = mode == 2 ? 1f : 0.88f;
            Springs.Tune(lookX, response, damping);
            Springs.Tune(lookY, response, damping);
        }

        // Live callback: seconds to next redraw
        double PaintEyes(DateTime now)
        {
            float dt = (float)Math.Min(0.25, Math.Max(0, (now - eyeStepUtc).TotalSeconds));
            eyeStepUtc = now;
            bool reduced = Anim.Reduced;
            float k = MoodMix(now);
            bool sleepy = !reduced && (Drowsy(now) || (mood == EyeMood.Sleepy && k > 0));
            float tx = 0, ty = 0;
            eyeDist = float.MaxValue;
            eyesNear = !reduced && EyesFollow && EyesAim(out tx, out ty);
            bool play = EyesPlay;
            // Pointer resting on the face: petted
            bool onFace = play && eyesNear && eyeDist < 16 * eyeK;
            if (!onFace) { petSinceUtc = DateTime.MinValue; petted = false; }
            else if (petSinceUtc == DateTime.MinValue) petSinceUtc = now;
            else if (!petted && (now - petSinceUtc).TotalSeconds >= EyePetSeconds) { petted = true; StartMood(EyeMood.Happy, 0); k = MoodMix(now); }
            if (eyesNear) { saccading = false; Gaze(0); }
            // Mini: no idle glances, fewer frames
            else if (!reduced && !sleepy && current != View.Mini) Saccade(now, out tx, out ty);
            else { tx = ty = 0; Gaze(2); }
            // Moods and the bubble steer gaze
            if (k > 0 && moodSide != 0) { tx = moodSide * EyeReachX; ty = 0.3f; Gaze(0); }
            if (k > 0 && (mood == EyeMood.Sad || mood == EyeMood.Worried)) { tx = 0; ty = mood == EyeMood.Sad ? 0.9f : -0.5f; Gaze(0); }
            // Dizzy: the gaze circles, fading as the mood lets go
            dizzyWobble = 0;
            if (k > 0 && mood == EyeMood.Dizzy)
            {
                float t = (float)(now - moodUtc).TotalSeconds;
                tx = (float)Math.Cos(t * 13) * EyeReachX * 0.9f * k;
                ty = (float)Math.Sin(t * 13) * EyeReachY * 1.3f * k;
                dizzyWobble = (float)Math.Sin(t * 9) * 0.12f * k;
                Gaze(1);
            }
            if (!reduced && !bubbleRect.IsEmpty) tx = RightHanded ? -EyeReachX : EyeReachX;
            // Pointer close: eyes open up and lift a little, in tenths so drift stays still
            float attend = play && eyesNear ? (float)Math.Round(Ease.Clamp01(1 - (eyeDist - 40 * eyeK) / EyeAttendNear) * 10) / 10 : 0;
            eyeAttend.Target = attend;
            eyeAttend.Step(dt);
            eyeBoop.Step(dt);
            lookX.Target = tx;
            lookY.Target = ty - 0.35f * eyeAttend.Value;
            lookX.Step(dt);
            lookY.Step(dt);
            // A pointer nearby half-wakes sleepy eyes
            eyeLid.Target = sleepy ? 1 - 0.7f * attend : 0;
            eyeLid.Step(dt);
            float close = BlinkClose(now, sleepy);
            bool still = lookX.Settled && lookY.Settled && eyeLid.Settled && eyeAttend.Settled && eyeBoop.Settled && close <= 0 && !MoodMoving(now);
            // Outer corners sag; worried wider and lighter
            slant = mood == EyeMood.Sad ? k : mood == EyeMood.Worried ? 0.6f * k : 0;
            float wide = (mood == EyeMood.Surprised ? k : mood == EyeMood.Worried ? 0.5f * k : 0) + 0.2f * eyeAttend.Value;
            winkK = mood == EyeMood.Wink ? k : 0;
            eyeSquash = Math.Max(-0.8f, Math.Min(1f, eyeBoop.Value * 1.4f));
            PaintEyePair(eyeCx + lookX.Value * eyeK, eyeCy + lookY.Value * eyeK, close, mood == EyeMood.Happy ? k : 0, wide,
                         Ease.Clamp01(eyeLid.Value), Math.Abs(lookX.Value) / EyeReachX, still, EyeInk(p.T));
            if (!still) return EyesPace(now, close);
            // At rest: wake for next event
            double wait = (blinkUtc - now).TotalSeconds;
            if (!eyesNear && !reduced && !sleepy && current != View.Mini) wait = Math.Min(wait, ((saccading ? saccadeBackUtc : saccadeUtc) - now).TotalSeconds);
            if (mood != EyeMood.None) wait = Math.Min(wait, (moodUtc - now).TotalSeconds + (wait < 0 ? 0 : MoodSeconds));
            if (petSinceUtc != DateTime.MinValue && !petted) wait = Math.Min(wait, EyePetSeconds - (now - petSinceUtc).TotalSeconds);
            return Math.Max(1 / LiveFps, wait);
        }

        // Blinks at 30 fps; drifts by half-pixels
        double EyesPace(DateTime now, float close)
        {
            if (close > 0 || !eyeLid.Settled || !eyeBoop.Settled || !eyeAttend.Settled || MoodMoving(now)) return 1 / LiveFps;
            float v = Math.Max(Math.Abs(lookX.Velocity), Math.Abs(lookY.Velocity)) * scale * eyeK;
            return Math.Min(0.2, Math.Max(1 / LiveFps, 0.5 / Math.Max(0.01f, v)));
        }

        // Idle glances that drift back
        void Saccade(DateTime now, out float tx, out float ty)
        {
            if (saccadeUtc == DateTime.MinValue) saccadeUtc = now.AddSeconds(Between(5, 10));
            if (!saccading && now >= saccadeUtc)
            {
                saccading = true;
                saccadeBackUtc = now.AddSeconds(Between(0.6, 1.4));
                saccadeX = (float)Between(-2.4, 2.4);
                saccadeY = (float)Between(-0.9, 0.9);
                Gaze(1);
                // Real eyes often blink as they jump
                if (eyeRandom.NextDouble() < 0.3) Flinch(now);
            }
            else if (saccading && now >= saccadeBackUtc)
            {
                saccading = false;
                saccadeUtc = now.AddSeconds(Between(6, 12));
                Gaze(2);
            }
            tx = saccading ? saccadeX : 0;
            ty = saccading ? saccadeY : 0;
        }

        // 0 open, 1 shut; eased both ways
        float BlinkClose(DateTime now, bool slow)
        {
            if (blinkUtc == DateTime.MinValue) NextBlink(now, slow);
            bool reduced = Anim.Reduced;
            float shut = slow ? 0.16f : reduced ? 0.11f : 0.07f, hold = slow ? 0.12f : reduced ? 0.06f : 0.04f, open = slow ? 0.26f : reduced ? 0.18f : 0.12f;
            float one = shut + hold + open, gap = 0.09f;
            double t = (now - blinkUtc).TotalSeconds;
            if (t < 0) return 0;
            if (t >= (blinkTwice ? one * 2 + gap : one)) { NextBlink(now, slow); return 0; }
            if (blinkTwice && t >= one)
            {
                t -= one + gap;
                if (t < 0) return 0;
            }
            if (t < shut) { float u = (float)(t / shut); return u * u * u; }
            if (t < shut + hold) return 1;
            float v = 1 - (float)((t - shut - hold) / open);
            return v * v * v;
        }

        void NextBlink(DateTime now, bool slow)
        {
            bool reduced = Anim.Reduced;
            blinkUtc = now.AddSeconds(slow ? Between(3, 6) : reduced ? Between(4, 8) : Between(2.5, 6));
            blinkTwice = !slow && !reduced && eyeRandom.NextDouble() < 0.18;
        }

        // Long without input, or late at night
        bool Drowsy(DateTime now)
        {
            if ((now - drowsyAtUtc).TotalSeconds < 1) return drowsy;
            drowsyAtUtc = now;
            int hour = DateTime.Now.Hour;
            double idle = IdleSeconds();
            // Back after a long while: a startled double blink
            if (wasAway && idle < 3 && EyesPlay)
            {
                StartMood(EyeMood.Surprised, 0);
                blinkUtc = now.AddSeconds(0.45);
                blinkTwice = true;
            }
            wasAway = idle > 300;
            drowsy = hour >= 23 || hour < 5 || wasAway;
            return drowsy;
        }

        // Mood strength: springs in, holds, fades out
        float MoodMix(DateTime now)
        {
            if (mood == EyeMood.None) return 0;
            float t = (float)(now - moodUtc).TotalSeconds;
            if (t < 0) return 0;
            if (t >= MoodSeconds + MoodOut) { mood = EyeMood.None; moodSide = 0; return 0; }
            float k = Anim.Reduced ? Ease.Clamp01(t / 0.15f) : Springs.Progress(t, 0.32f, mood == EyeMood.Surprised ? 0.55f : 0.9f);
            if (t > MoodSeconds) k *= 1 - Ease.OutCubic((t - MoodSeconds) / MoodOut);
            return k;
        }

        bool MoodMoving(DateTime now)
        {
            if (mood == EyeMood.None) return false;
            float t = (float)(now - moodUtc).TotalSeconds;
            if (mood == EyeMood.Dizzy) return t >= 0;
            return t >= 0 && (t < 0.6f || t > MoodSeconds);
        }

        // Queue a mood for the eyes
        void EyesReact(EyeMood m, int side)
        {
            if (!EyesOn || Anim.Reduced) return;
            moodQueued = m;
            moodSide = side;
            moodQueuedUtc = DateTime.UtcNow;
            if (current != View.Mini) return;
            EyesShown();
            Kick();
        }

        // Idle view just appeared
        void EyesShown()
        {
            if (moodQueued == EyeMood.None) return;
            var m = moodQueued;
            moodQueued = EyeMood.None;
            if ((DateTime.UtcNow - moodQueuedUtc).TotalSeconds > 20) return;
            // A failed run gets a sad face
            var s = moodToast != null ? moodToast.Data as AgentSession : null;
            moodToast = null;
            if (m == EyeMood.Happy && s != null && s.Failed) m = EyeMood.Sad;
            mood = m;
            moodUtc = DateTime.UtcNow.AddSeconds(0.25);
        }

        // Toasts that the face reacts to afterwards
        void EyesToast(View v, Toast t)
        {
            if (v == View.Done) { EyesReact(EyeMood.Happy, 0); moodToast = t; }
            else if (v == View.Notif) EyesReact(EyeMood.Surprised, 1);
            else if (v == View.Privacy) EyesReact(EyeMood.Glance, -1);
        }

        // Pair with parallax, one shape language
        void PaintEyePair(float cx, float cy, float close, float happy, float wow, float lid, float side, bool snap, Color c)
        {
            float half = (EyeGap + EyeW) / 2 * eyeK * (1 - 0.06f * Ease.Clamp01(side));
            float lean = Math.Max(-1, Math.Min(1, lookX.Value / EyeReachX)), keepK = eyeK;
            try
            {
                for (int outer = -1; outer <= 1; outer += 2)
                {
                    // Turning: the eye on that side comes nearer, a touch larger
                    eyeK = keepK * (1 + 0.07f * lean * outer + dizzyWobble * outer);
                    bool winked = winkK > 0 && outer == winkSide;
                    PaintEye(cx + outer * half, cy, close, winked ? Math.Max(happy, winkK) : happy, wow, lid, snap, c, outer);
                }
            }
            finally { eyeK = keepK; }
        }

        float dizzyWobble, winkK;

        // Outer corner sag, 0 to 1
        float slant;

        void PaintEye(float x, float cy, float close, float happy, float wow, float lid, bool snap, Color c, int outer)
        {
            if (slant > 0.01f)
            {
                PaintSlanted(x, cy, close, happy, wow, lid, snap, c, outer);
                return;
            }
            PaintEyeShape(x, cy, close, happy, wow, lid, snap, c);
        }

        // Clip the eye under a tilted lid line
        void PaintSlanted(float x, float cy, float close, float happy, float wow, float lid, bool snap, Color c, int outer)
        {
            float w = EyeW * eyeK, h = EyeH * eyeK, drop = h * 0.9f * slant;
            float lowX = x + outer * w, highX = x - outer * w, top = cy - h;
            var st = g.Save();
            eyeShape.Reset();
            eyeShape.AddPolygon(new[] { new PointF(highX, top + h * 0.5f - drop * 0.15f), new PointF(lowX, top + h * 0.5f + drop), new PointF(lowX, cy + h), new PointF(highX, cy + h) });
            g.SetClip(eyeShape, System.Drawing.Drawing2D.CombineMode.Intersect);
            PaintEyeShape(x, cy, close, happy, wow, lid, snap, c);
            g.Restore(st);
        }

        void PaintEyeShape(float x, float cy, float close, float happy, float wow, float lid, bool snap, Color c)
        {
            // Wider as it shuts, squashed by a poke
            float w = EyeW * eyeK * (1 + 0.27f * wow) * (1 + 0.1f * close + 0.12f * eyeSquash), h = EyeH * eyeK * (1 + 0.16f * wow) * (1 - 0.22f * eyeSquash);
            // Blink folds toward a point below centre
            float hv = Math.Max(0.7f * eyeK, h * (1 - 0.92f * close) * (1 - 0.72f * happy));
            float top = cy - h / 2 + (h - hv) * 0.62f, left = x - w / 2;
            if (snap)
            {
                // Resting: edges on device pixels
                left = (float)Math.Round(left * scale) / scale;
                w = (float)Math.Round(w * scale) / scale;
                top = (float)Math.Round(top * scale) / scale;
            }
            float alpha = p.Alpha;
            if (happy < 0.99f)
            {
                p.Alpha = alpha * (1 - happy);
                float lidY = cy - h / 2 + lid * h * 0.5f;
                if (lid > 0.02f && lidY > top) Lidded(new RectangleF(left, lidY, w, top + hv - lidY), lid, c);
                else p.FillRound(new RectangleF(left, top, w, hv), Math.Min(w, hv) / 2, c);
                if (EyeStyle == "lens" && hv > 3.2f * eyeK && close < 0.35f && lid < 0.5f)
                {
                    float irisAlpha = (1 - close / 0.35f) * (1 - lid * 1.8f);
                    if (irisAlpha > 0.02f)
                    {
                        float iw = w * 0.44f, ih = Math.Min(hv * 0.44f, w * 0.54f);
                        float gx = Math.Max(-0.6f, Math.Min(0.6f, lookX.Value / EyeReachX)) * w * 0.14f;
                        float gy = Math.Max(-0.6f, Math.Min(0.6f, lookY.Value / EyeReachY)) * w * 0.12f;
                        float ix = left + (w - iw) / 2 + gx, iy = top + (hv - ih) / 2 + gy;
                        p.Alpha = alpha * (1 - happy) * irisAlpha;
                        p.FillRound(new RectangleF(ix, iy, iw, ih), Math.Min(iw, ih) / 2, Ink.Mix(Ink.Base.Bg, p.T.Accent, 0.28f));
                        float gw = Math.Max(0.9f, w * 0.19f);
                        p.FillRound(new RectangleF(left + w * 0.22f + gx * 0.5f, top + Math.Min(hv * 0.20f, w * 0.24f) + gy * 0.5f, gw, gw), gw / 2, c);
                    }
                }
            }
            if (happy > 0.01f)
            {
                // Smiling eye: an arch, round caps
                p.Alpha = alpha * happy;
                float rw = w * 0.62f;
                g.DrawArc(p.P(c, Math.Max(1.3f, 2f * eyeK)), x - rw, cy - rw * 0.55f + 1.4f * eyeK * (1 - happy), rw * 2, rw * 1.7f, 200, 140);
            }
            p.Alpha = alpha;
        }

        // Flat top under a lowered lid
        void Lidded(RectangleF r, float lid, Color c)
        {
            if (r.Height < 0.5f) return;
            float bottom = Math.Min(r.Width, r.Height * 2) / 2, top = Math.Min(r.Height / 2, r.Width / 2 * (1 - lid));
            eyeShape.Reset();
            float lower = bottom * 2, upper = top * 2;
            // Round underside, then the lid edge
            eyeShape.AddArc(r.Right - lower, r.Bottom - lower, lower, lower, 0, 90);
            eyeShape.AddArc(r.X, r.Bottom - lower, lower, lower, 90, 90);
            if (top <= 0.25f) eyeShape.AddLine(r.X, r.Y, r.Right, r.Y);
            else
            {
                eyeShape.AddArc(r.X, r.Y, upper, upper, 180, 90);
                eyeShape.AddArc(r.Right - upper, r.Y, upper, upper, 270, 90);
            }
            eyeShape.CloseFigure();
            g.FillPath(p.B(c), eyeShape);
        }
    }
}
