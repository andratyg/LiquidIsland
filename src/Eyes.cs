using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Tyg
{
    enum EyeMood { None, Happy, Surprised, Sleepy, Glance, Sad, Worried, Dizzy, Wink, Love, Star, Curious }

    // Idle eyes: blink, look, short moods
    partial class Island
    {
        // Eye size, spacing, gaze reach at 1x
        const float EyeW = EyeArt.W, EyeH = EyeArt.H, EyeGap = EyeArt.Gap, EyeReachX = EyeArt.ReachX, EyeReachY = EyeArt.ReachY;
        // Pointer sensor: 10 Hz while the pointer is near, 4 Hz while it is far away
        const float EyeSenseFps = 10, EyeSenseFarFps = 4, EyeNear = 700, MoodOut = 0.3f;
        // Music bounce redraw rate; z marks step this often
        const double EyeBeatFps = 24, EyeZStep = 0.7;
        readonly Spring lookX = new Spring(0, 120, 20, 0.04f), lookY = new Spring(0, 120, 20, 0.04f), eyeLid = new Spring(0, 60, 15, 0.01f);
        readonly Spring eyeSleep = new Spring(0, 60, 15, 0.01f), eyeBeat = new Spring(0, 260, 22, 0.01f);
        readonly Random eyeRandom = new Random();
        readonly PointF[] eyeAt = new PointF[1];
        readonly EyeArt eyeArt = new EyeArt();
        readonly EyePose eyePose = new EyePose();
        readonly float[] eyeBands = new float[3];
        DateTime blinkUtc = DateTime.MinValue, eyeStepUtc, saccadeUtc = DateTime.MinValue, saccadeBackUtc, moodUtc, moodQueuedUtc, drowsyAtUtc;
        bool blinkTwice, saccading, drowsy, asleep, eyesNear, packEyes = true;
        float saccadeX, saccadeY, eyeCx, eyeCy, eyeK = 1;
        int moodSide, gazeMode, miniEyeSig;
        EyeMood mood, moodQueued;
        Toast moodToast;
        PointF eyeScreen;
        Func<int> eyeSense;
        Func<float> eyeSensePace;
        // Last poll found the pointer past EyeNear
        bool senseFar;
        Action<DateTime> eyeQuiet;
        Func<DateTime, double> eyePaint;
        EyeLook eyeLook;
        int eyeLookRev = -1;

        // Play: attention, shake, pokes, petting
        const float EyeAttendNear = 240, EyeShakeStep = 28, EyePetSeconds = 1f;
        const int EyeShakeTurns = 5, EyeRapidPokes = 5;
        static readonly EyeMood[] PokeMoods = { EyeMood.Happy, EyeMood.Wink, EyeMood.Surprised, EyeMood.Star, EyeMood.Happy, EyeMood.Glance, EyeMood.Love, EyeMood.Curious };
        // Petted this long: hearts. Own expressions come this often while nothing happens.
        const float EyeLoveSeconds = 3.5f;
        const double EyeIdleMin = 50, EyeIdleMax = 120;
        DateTime idleMoodUtc = DateTime.MinValue;
        readonly Spring eyeAttend = new Spring(0, 1, 1, 0.01f), eyeBoop = new Spring(0, 1, 1, 0.01f);
        float eyeDist = float.MaxValue, eyeSquash;
        int shakeTurns, shakeDir, shakeLastX = int.MinValue, pokes, pokeTurn, winkSide = 1;
        DateTime shakeStartUtc, pokeUtc, petSinceUtc = DateTime.MinValue;
        bool senseDown, petted, wasAway;

        // Setting on, theme pack allows
        bool EyesOn { get { return packEyes && settings.GetBool("island.eyes", true); } }

        bool EyesPlay { get { return !Anim.Reduced && settings.GetBool("island.eyes.play", true); } }

        bool EyesFollow { get { return !Anim.Reduced && settings.GetBool("island.follow", true); } }

        // Drowsy at night or away, asleep after a while
        bool EyesSleepOn { get { return settings.GetBool("island.eyes.sleep", true); } }

        int EyesSleepMinutes { get { return Math.Max(1, settings.GetInt("island.eyes.sleep.after", 10)); } }

        // Now and then curious, a glance, or a smile of its own; off in Hemat daya
        bool EyesIdleLife { get { return EyesPlay && settings.GetBool("island.eyes.idle", true) && !BatterySaver(); } }

        // Moods from agents, messages, battery; squint while focusing
        bool EyesReactOn { get { return settings.GetBool("island.eyes.react", true); } }

        // Bounce to the bass wherever the eyes are visible over playing music
        bool EyesDancing
        {
            get
            {
                bool visible = current == View.Mini || (current == View.Idle && IdleEyes) || (current == View.Panel && page == PageHome && HomeQuiet);
                return EyesOn && !Anim.Reduced && settings.GetBool("island.eyes.music", false) && mediaInfo.Playing && visible
                    && !fullscreen && !hiddenByUser && !spectrum.Failed;
            }
        }

        // Re-read only after a setting changed
        internal EyeLook Look
        {
            get
            {
                int rev = settings.Revision;
                if (eyeLook == null || rev != eyeLookRev) { eyeLook = EyeLook.Read(settings); eyeLookRev = rev; }
                return eyeLook;
            }
        }

        float MoodSeconds { get { return Look.Hold; } }

        internal string EyeStyle { get { return Look.Style; } }

        internal Color EyeInk(Tone t) { return Look.InkOn(t); }

        // Centred at k size; redraws alone. fit: widest the pair may be, 0 for any
        void DrawEyes(float cx, float cy, float k, float fit = 0)
        {
            if (eyePaint == null)
            {
                eyeSense = EyesSense;
                eyeSensePace = delegate { return senseFar ? EyeSenseFarFps : EyeSenseFps; };
                eyeQuiet = delegate { };
                eyePaint = PaintEyes;
                Springs.Pop(eyeAttend);
                // A poke wobbles back on purpose
                Springs.Tune(eyeBoop, 0.34f, 0.5f);
            }
            var look = Look;
            k *= look.Size;
            if (fit > 0) k = Math.Min(k, fit / EyeArt.Span(look));
            eyeCx = cx;
            eyeCy = cy;
            eyeK = k;
            eyeAt[0] = new PointF(cx, cy);
            g.TransformPoints(CoordinateSpace.Device, CoordinateSpace.World, eyeAt);
            eyeScreen = new PointF(frameLeft + eyeAt[0].X, frameTop + eyeAt[0].Y);
            var box = EyeArt.Box(look.Style);
            // Extra margin fits angled brows, cheek blush, and dizzy spirals cleanly inside the live slot
            float rx = (EyeArt.Half(look) + box.Width * 1.05f + EyeReachX) * k + 2f, ry = (box.Height * 0.95f + EyeReachY + 2.4f) * k + 2f;
            var r = new RectangleF(cx - rx, cy - ry, rx * 2, ry * 2);
            // Room for floating z marks up and to the right
            if (asleep) r = RectangleF.Union(r, new RectangleF(cx, cy - ry - 13 * k, rx + 16 * k, ry + 13 * k));
            // Pointer sensor; Mini polls in MiniTick
            if (EyesFollow && current != View.Mini) LiveRect(r, eyeSensePace, eyeSense, eyeQuiet);
            LiveRect(r, eyePaint);
        }

        // Quantized gaze; changes wake the eyes
        int EyesSense()
        {
            Native.POINT c;
            bool down;
            ReadPointer(out c, out down);
            PlaySense(c, down);
            int sensed = SenseAt(c);
            senseFar = sensed == int.MinValue;
            return sensed;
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
            if (m == EyeMood.Wink || m == EyeMood.Curious) winkSide = eyeRandom.Next(2) == 0 ? -1 : 1;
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

        // A focus block is running
        bool EyesFocusing { get { return timerKind == TimerKind.Focus && !timerPaused; } }

        bool EyesLowBattery { get { return hasBattery && !onAc && battery <= 20; } }

        // Live callback: seconds to next redraw
        double PaintEyes(DateTime now)
        {
            float dt = (float)Math.Min(0.25, Math.Max(0, (now - eyeStepUtc).TotalSeconds));
            eyeStepUtc = now;
            var look = Look;
            float push = look.Strength;
            bool reduced = Anim.Reduced;
            if (current != View.Mini) IdleLife(now);
            float k = MoodMix(now);
            bool sleeping = !reduced && Drowsy(now) && asleep;
            bool sleepy = !reduced && (drowsy || sleeping || (mood == EyeMood.Sleepy && k > 0));
            float tx = 0, ty = 0;
            eyeDist = float.MaxValue;
            eyesNear = !reduced && EyesFollow && EyesAim(out tx, out ty);
            bool play = EyesPlay;
            // Pointer resting on the face: petted, and happy for as long as it stays
            bool onFace = play && eyesNear && eyeDist < 16 * eyeK;
            if (!onFace) { petSinceUtc = DateTime.MinValue; petted = false; }
            else if (petSinceUtc == DateTime.MinValue) petSinceUtc = now;
            else if (!petted && (now - petSinceUtc).TotalSeconds >= EyePetSeconds) { petted = true; StartMood(EyeMood.Happy, 0); k = MoodMix(now); }
            else if (petted && mood == EyeMood.Happy && (now - petSinceUtc).TotalSeconds >= EyeLoveSeconds) { StartMood(EyeMood.Love, 0); k = MoodMix(now); }
            else if (petted && (mood == EyeMood.Happy || mood == EyeMood.Love) && (now - moodUtc).TotalSeconds > MoodSeconds * 0.8) moodUtc = now.AddSeconds(-0.6);
            if (eyesNear) { saccading = false; Gaze(0); }
            // Mini: no idle glances, fewer frames
            else if (!reduced && !sleepy && current != View.Mini && look.Glance) Saccade(now, out tx, out ty);
            else { tx = ty = 0; saccading = false; Gaze(2); }
            // Moods and the bubble steer gaze
            if (k > 0 && moodSide != 0) { tx = moodSide * EyeReachX * Math.Min(1.15f, push); ty = 0.3f; Gaze(0); }
            if (k > 0 && (mood == EyeMood.Sad || mood == EyeMood.Worried)) { tx = 0; ty = (mood == EyeMood.Sad ? 0.9f : -0.5f) * push; Gaze(0); }
            // Curious looks up toward the raised eye; hearts and sparkles lift a little
            if (k > 0 && mood == EyeMood.Curious) { tx = winkSide * EyeReachX * 0.55f * Math.Min(1.15f, push); ty = -0.7f * push; Gaze(0); }
            if (k > 0 && (mood == EyeMood.Love || mood == EyeMood.Star) && !eyesNear) { tx = 0; ty = -0.3f * push; Gaze(0); }
            // Dizzy: the gaze circles, fading as the mood lets go
            float wobble = 0;
            if (k > 0 && mood == EyeMood.Dizzy)
            {
                float t = (float)(now - moodUtc).TotalSeconds, swing = k * Math.Min(1.2f, push);
                tx = (float)Math.Cos(t * 13) * EyeReachX * 0.9f * swing;
                ty = (float)Math.Sin(t * 13) * EyeReachY * 1.3f * swing;
                wobble = (float)Math.Sin(t * 9) * 0.12f * swing;
                Gaze(1);
            }
            if (!reduced && !bubbleRect.IsEmpty) tx = RightHanded ? -EyeReachX : EyeReachX;
            // Pointer close: eyes open up and lift a little, in tenths so drift stays still
            float attend = play && eyesNear ? (float)Math.Round(Ease.Clamp01(1 - (eyeDist - 40 * eyeK) / EyeAttendNear) * 10) / 10 : 0;
            eyeAttend.Target = attend;
            eyeAttend.Step(dt);
            eyeBoop.Step(dt);
            // Bass from the loopback meter
            bool dancing = EyesDancing;
            float beat = 0;
            double wallSec = (now - DateTime.MinValue).TotalSeconds;
            if (dancing)
            {
                spectrum.CopyBands(eyeBands);
                beat = Ease.Clamp01((eyeBands[0] + eyeBands[1] + eyeBands[2]) / 3 * 1.5f - 0.25f);
            }
            eyeBeat.Target = beat;
            eyeBeat.Step(dt);
            float grooveX = dancing ? (float)Math.Sin(wallSec * 4.2) * 0.85f * eyeBeat.Value : 0f;
            lookX.Target = tx + grooveX;
            lookY.Target = ty - 0.35f * eyeAttend.Value;
            lookX.Step(dt);
            lookY.Step(dt);
            // Held squint while focusing, a droop on low battery
            float rest = 0;
            if (!reduced && EyesReactOn && EyesOn) rest = EyesFocusing ? 0.5f : EyesLowBattery ? 0.3f : 0;
            // A pointer nearby half-wakes sleepy eyes
            eyeLid.Target = sleepy ? 1 - 0.7f * attend : rest * (1 - attend);
            eyeLid.Step(dt);
            eyeSleep.Target = sleeping ? 1 - attend : 0;
            eyeSleep.Step(dt);
            float close = BlinkClose(now, sleepy);
            bool settled = lookX.Settled && lookY.Settled && eyeLid.Settled && eyeSleep.Settled && eyeAttend.Settled && eyeBoop.Settled && eyeBeat.Settled;
            bool still = settled && close <= 0 && !MoodMoving(now) && !dancing;
            // Outer corners sag; worried wider and lighter
            float slant = (mood == EyeMood.Sad ? k : mood == EyeMood.Worried ? 0.6f * k : 0) * Math.Min(1.2f, push);
            if (rest > 0 && EyesLowBattery && !EyesFocusing) slant = Math.Max(slant, 0.45f);
            float wide = (mood == EyeMood.Surprised ? k : mood == EyeMood.Worried ? 0.5f * k : 0) * push + 0.2f * eyeAttend.Value;
            eyeSquash = Math.Max(-0.8f, Math.Min(1f, eyeBoop.Value * 1.4f));
            bool saver = BatterySaver();
            // Only wake for breathing while asleep or showing the large Home hero (not while browsing top browser tabs)
            bool breatheOn = !reduced && !saver && (sleeping || (current == View.Panel && page == PageHome && HomeQuiet));
            float breathPeriod = sleeping ? 4.2f : 3.6f;
            var pose = eyePose;
            pose.LookX = lookX.Value;
            pose.LookY = lookY.Value;
            pose.Close = close;
            pose.Happy = mood == EyeMood.Happy ? k : 0;
            pose.Wow = wide;
            pose.Lid = Ease.Clamp01(eyeLid.Value);
            pose.Slant = slant;
            pose.Wink = mood == EyeMood.Wink ? k : 0;
            pose.WinkSide = winkSide;
            pose.Squash = eyeSquash + 0.18f * eyeBeat.Value;
            pose.Wobble = wobble;
            pose.Bounce = eyeBeat.Value;
            pose.Sleep = Ease.Clamp01(eyeSleep.Value);
            pose.Dizzy = mood == EyeMood.Dizzy ? k : 0;
            pose.Love = mood == EyeMood.Love ? k : 0;
            pose.Star = mood == EyeMood.Star ? k : 0;
            pose.Curious = mood == EyeMood.Curious ? k * Math.Min(1.2f, push) : 0;
            pose.FxPhase = mood == EyeMood.Love || mood == EyeMood.Star ? (float)(now - moodUtc).TotalSeconds : 0;
            pose.DizzyPhase = mood == EyeMood.Dizzy ? (float)(now - moodUtc).TotalSeconds : 0;
            pose.Breath = breatheOn ? (float)Math.Sin(wallSec * Math.PI * 2 / breathPeriod) : 0;
            pose.Zs = sleeping && eyeSleep.Value > 0.9f ? 1 + (int)(now.Ticks / (long)(EyeZStep * TimeSpan.TicksPerSecond) % 3) : 0;
            pose.ZPhase = pose.Zs > 0 && !reduced && !saver ? (float)(wallSec % 240.0) + 0.001f : 0;
            pose.Snap = still && !breatheOn && pose.ZPhase <= 0;
            eyeArt.Pair(p, scale, look, pose, eyeCx, eyeCy, eyeK, look.InkOn(p.T));
            if (dancing) return Math.Max(1 / LiveFps, 1 / EyeBeatFps);
            if (!still) return EyesPace(now, close);
            // At rest: wake for next event
            double wait = (blinkUtc - now).TotalSeconds;
            if (!eyesNear && !reduced && !sleepy && current != View.Mini && look.Glance) wait = Math.Min(wait, ((saccading ? saccadeBackUtc : saccadeUtc) - now).TotalSeconds);
            if (mood != EyeMood.None) wait = Math.Min(wait, (moodUtc - now).TotalSeconds + (wait < 0 ? 0 : MoodSeconds));
            if (petSinceUtc != DateTime.MinValue && !petted) wait = Math.Min(wait, EyePetSeconds - (now - petSinceUtc).TotalSeconds);
            if (petted && mood == EyeMood.Happy) wait = Math.Min(wait, EyeLoveSeconds - (now - petSinceUtc).TotalSeconds);
            if (EyesIdleLife && !sleepy && current != View.Mini && idleMoodUtc != DateTime.MinValue) wait = Math.Min(wait, (idleMoodUtc - now).TotalSeconds);
            // Floating z marks drift gently at 8 fps; near/hero breathing ticks lightly at 6 fps
            if (pose.ZPhase > 0) wait = Math.Min(wait, 1.0 / 8.0);
            else if (pose.Zs > 0) wait = Math.Min(wait, EyeZStep - (now.Ticks % (long)(EyeZStep * TimeSpan.TicksPerSecond)) / (double)TimeSpan.TicksPerSecond);
            else if (breatheOn) wait = Math.Min(wait, 1.0 / 6.0);
            return Math.Max(1 / LiveFps, wait);
        }

        // Blinks at 30 fps; drifts by half-pixels
        double EyesPace(DateTime now, float close)
        {
            if (close > 0 || !eyeLid.Settled || !eyeSleep.Settled || !eyeBoop.Settled || !eyeAttend.Settled || MoodMoving(now)) return 1 / LiveFps;
            float v = Math.Max(Math.Abs(lookX.Velocity), Math.Abs(lookY.Velocity)) * scale * eyeK;
            return Math.Min(0.2, Math.Max(1 / LiveFps, 0.5 / Math.Max(0.01f, v)));
        }

        // A small expression of its own every minute or two while nobody is near
        void IdleLife(DateTime now)
        {
            if (!EyesIdleLife) return;
            if (idleMoodUtc == DateTime.MinValue) { idleMoodUtc = now.AddSeconds(Between(EyeIdleMin, EyeIdleMax)); return; }
            if (now < idleMoodUtc) return;
            idleMoodUtc = now.AddSeconds(Between(EyeIdleMin, EyeIdleMax));
            if (mood != EyeMood.None || drowsy || asleep || eyesNear || !bubbleRect.IsEmpty) return;
            var m = PickIdleMood(eyeRandom.NextDouble());
            StartMood(m, m == EyeMood.Glance ? (eyeRandom.Next(2) == 0 ? -1 : 1) : 0);
        }

        // Mostly curious or a glance, sometimes a smile or a wink
        internal static EyeMood PickIdleMood(double roll)
        {
            return roll < 0.4 ? EyeMood.Curious : roll < 0.65 ? EyeMood.Glance : roll < 0.85 ? EyeMood.Happy : EyeMood.Wink;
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
            float c = BlinkCurve((now - blinkUtc).TotalSeconds, slow, Anim.Reduced, blinkTwice);
            if (c >= 0) return c;
            NextBlink(now, slow);
            return 0;
        }

        // One blink, or two close together, t seconds in; -1 once it is over
        internal static float BlinkCurve(double t, bool slow, bool reduced, bool twice)
        {
            float shut = slow ? 0.16f : reduced ? 0.11f : 0.07f, hold = slow ? 0.12f : reduced ? 0.06f : 0.04f, open = slow ? 0.26f : reduced ? 0.18f : 0.12f;
            float one = shut + hold + open, gap = 0.09f;
            if (t < 0) return 0;
            if (t >= (twice ? one * 2 + gap : one)) return -1;
            if (twice && t >= one)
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
            blinkUtc = now.AddSeconds((slow ? Between(3, 6) : reduced ? Between(4, 8) : Between(2.5, 6)) * Look.BlinkGap);
            blinkTwice = !slow && !reduced && eyeRandom.NextDouble() < 0.18;
        }

        // Long without input, or late at night; asleep after the chosen minutes
        bool Drowsy(DateTime now)
        {
            if ((now - drowsyAtUtc).TotalSeconds < 1) return drowsy;
            drowsyAtUtc = now;
            bool on = EyesSleepOn;
            int hour = DateTime.Now.Hour;
            double idle = IdleSeconds();
            // Back after a long while: a startled double blink
            if (wasAway && idle < 3 && on && !Anim.Reduced)
            {
                StartMood(EyeMood.Surprised, 0);
                blinkUtc = now.AddSeconds(0.45);
                blinkTwice = true;
            }
            wasAway = idle > 300;
            bool wasAsleep = asleep;
            asleep = on && idle >= EyesSleepMinutes * 60;
            // The redraw rect grows for the z marks on the next frame
            if (asleep != wasAsleep) BeginInvoke(new Action(Kick));
            drowsy = on && (hour >= 23 || hour < 5 || wasAway || asleep);
            return drowsy;
        }

        // Mood strength: springs in, holds, fades out
        float MoodMix(DateTime now)
        {
            if (mood == EyeMood.None) return 0;
            float k = MoodCurve((float)(now - moodUtc).TotalSeconds, MoodSeconds, mood == EyeMood.Surprised, Anim.Reduced);
            if (k >= 0) return k;
            mood = EyeMood.None;
            moodSide = 0;
            return 0;
        }

        // A mood's strength t seconds in, held for hold; -1 once it has faded
        internal static float MoodCurve(float t, float hold, bool surprised, bool reduced)
        {
            if (t < 0) return 0;
            if (t >= hold + MoodOut) return -1;
            float k = reduced ? Ease.Clamp01(t / 0.15f) : Springs.Progress(t, 0.32f, surprised ? 0.55f : 0.9f);
            if (t > hold) k *= 1 - Ease.OutCubic((t - hold) / MoodOut);
            return k;
        }

        bool MoodMoving(DateTime now)
        {
            if (mood == EyeMood.None) return false;
            float t = (float)(now - moodUtc).TotalSeconds;
            // Spiral, heartbeat and twinkle move the whole time
            if (mood == EyeMood.Dizzy || mood == EyeMood.Love || mood == EyeMood.Star) return t >= 0;
            return t >= 0 && (t < 0.6f || t > MoodSeconds);
        }

        // Queue a mood for the eyes
        void EyesReact(EyeMood m, int side)
        {
            if (!EyesOn || Anim.Reduced || !EyesReactOn) return;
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

        // Charger in or full: happy; battery crosses a low mark: tired
        void EyesPower(bool acChanged, bool ac, bool full, bool low)
        {
            if (full) EyesReact(EyeMood.Star, 0);
            else if (acChanged && ac) EyesReact(EyeMood.Happy, 0);
            else if (low) EyesReact(EyeMood.Sleepy, 0);
        }
    }
}
