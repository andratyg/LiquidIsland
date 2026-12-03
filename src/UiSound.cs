using System;
using System.IO;
using System.Text;

namespace Tyg
{
    enum UiCue { Open, Message, TimerDone, Plug, Unplug, Full, Switch }

    // sound.ui: short soft sounds made here, not shipped as files. Each is written once
    // per volume to the data folder and played through its own MCI alias, so it never
    // cuts a theme voice or a reminder that is playing.
    partial class Island
    {
        const int UiRate = 44100;
        // Same cue again this soon is dropped (a burst of messages, a held Alt-Tab)
        const int UiRepeatMs = 250;
        readonly int[] uiLastMs = new int[Enum.GetValues(typeof(UiCue)).Length];
        string uiOpenFor;

        internal static bool UiSoundAllowed(UiCue cue, bool on, bool quiet, bool focus, bool meeting, bool sharing, bool fullscreen, bool dnd)
        {
            if (!on || quiet || meeting || sharing || fullscreen || dnd) return false;
            // The end of a timer is what a focus session waits for
            return !focus || cue == UiCue.TimerDone;
        }

        static int UiVolume(Settings s) { return Math.Max(5, Math.Min(100, s.GetInt("sound.ui.volume", 40))); }

        // Plays the cue when allowed; false when silent, so a caller can fall back
        internal bool UiSound(UiCue cue)
        {
            if (!UiSoundAllowed(cue, settings.GetBool("sound.ui", false), Quiet, FocusHold, MeetingOn, Sharing, fullscreen, Native.DoNotDisturb())) return false;
            int i = (int)cue, now = Environment.TickCount;
            if (uiLastMs[i] != 0 && now - uiLastMs[i] < UiRepeatMs) return true;
            uiLastMs[i] = now;
            return PlayUi(cue, UiVolume(settings));
        }

        int uiPreviewMs;

        // Prefs preview: plays even in Senyap; a dragged slider plays a few, not every step
        internal void PreviewUiSound()
        {
            int now = Environment.TickCount;
            if (uiPreviewMs != 0 && now - uiPreviewMs < 150) return;
            uiPreviewMs = now;
            PlayUi(UiCue.Message, UiVolume(settings));
        }

        bool PlayUi(UiCue cue, int volume)
        {
            try
            {
                string dir = Path.Combine(Settings.Dir, "ui-sounds");
                string key = "v" + volume;
                // A new volume: old files and aliases go
                if (uiOpenFor != key)
                {
                    CloseUiSounds();
                    if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.wav")) File.Delete(f);
                    uiOpenFor = key;
                }
                string alias = "tygui" + (int)cue;
                string path = Path.Combine(dir, cue.ToString().ToLowerInvariant() + "-" + key + ".wav");
                if (!File.Exists(path))
                {
                    Directory.CreateDirectory(dir);
                    File.WriteAllBytes(path, WavBytes(Synth(cue, volume / 100f), UiRate));
                    if (mciSendString("open \"" + path + "\" type waveaudio alias " + alias, null, 0, IntPtr.Zero) != 0) { Log.Write("ui sound: cannot open " + cue); return false; }
                }
                return mciSendString("play " + alias + " from 0", null, 0, IntPtr.Zero) == 0;
            }
            catch (Exception ex) { Log.Write("ui sound: " + ex.Message); return false; }
        }

        void CloseUiSounds()
        {
            if (uiOpenFor == null) return;
            foreach (UiCue c in Enum.GetValues(typeof(UiCue))) mciSendString("close tygui" + (int)c, null, 0, IntPtr.Zero);
            uiOpenFor = null;
        }

        // Tones as (start s, length s, from Hz, to Hz, level); all soft sine with a quick
        // attack and an exponential fade, so nothing clicks
        static double[][] UiNotes(UiCue cue)
        {
            switch (cue)
            {
                case UiCue.Open: return new[] { new[] { 0, 0.09, 620, 880, 0.55 } };
                case UiCue.Message: return new[] { new[] { 0, 0.11, 880, 880, 0.5 }, new[] { 0.075, 0.16, 1175, 1175, 0.45 } };
                case UiCue.TimerDone: return new[] { new[] { 0, 0.35, 784, 784, 0.5 }, new[] { 0.13, 0.35, 988, 988, 0.45 }, new[] { 0.26, 0.5, 1175, 1175, 0.45 } };
                case UiCue.Plug: return new[] { new[] { 0, 0.16, 440, 700, 0.55 } };
                case UiCue.Unplug: return new[] { new[] { 0, 0.16, 700, 440, 0.5 } };
                case UiCue.Full: return new[] { new[] { 0, 0.4, 523, 523, 0.35 }, new[] { 0.02, 0.4, 659, 659, 0.3 }, new[] { 0.04, 0.45, 784, 784, 0.3 } };
                default: return new[] { new[] { 0, 0.03, 1500, 1500, 0.35 } };
            }
        }

        internal static short[] Synth(UiCue cue, float volume)
        {
            var notes = UiNotes(cue);
            double end = 0;
            foreach (var n in notes) end = Math.Max(end, n[0] + n[1]);
            var mix = new double[(int)Math.Ceiling(end * UiRate) + 1];
            foreach (var n in notes)
            {
                int start = (int)(n[0] * UiRate), len = (int)(n[1] * UiRate);
                double phase = 0;
                for (int i = 0; i < len && start + i < mix.Length; i++)
                {
                    double k = i / (double)len;
                    double hz = n[2] + (n[3] - n[2]) * k;
                    phase += 2 * Math.PI * hz / UiRate;
                    // 4 ms attack, then a fade that reaches silence at the end of the note
                    double attack = Math.Min(1, i / (0.004 * UiRate));
                    double fade = Math.Exp(-5 * k) * (1 - k);
                    mix[start + i] += Math.Sin(phase) * attack * fade * n[4];
                }
            }
            double peak = 0;
            foreach (var v in mix) peak = Math.Max(peak, Math.Abs(v));
            // Chords never clip; volume is the loudest sample's share of full scale
            double gain = peak > 0.9 ? 0.9 / peak : 1;
            var outS = new short[mix.Length];
            for (int i = 0; i < mix.Length; i++) outS[i] = (short)Math.Round(mix[i] * gain * volume * 32767);
            return outS;
        }

        // 16-bit mono PCM in a RIFF/WAVE file
        internal static byte[] WavBytes(short[] samples, int rate)
        {
            using (var ms = new MemoryStream(44 + samples.Length * 2))
            using (var w = new BinaryWriter(ms))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + samples.Length * 2);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(rate);
                w.Write(rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(samples.Length * 2);
                foreach (var s in samples) w.Write(s);
                w.Flush();
                return ms.ToArray();
            }
        }
    }
}
