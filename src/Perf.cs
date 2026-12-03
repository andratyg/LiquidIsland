using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Tyg
{
    // TYG_PERF=1: input latency samples to perf.txt beside settings.ini (hybrid roadmap H0).
    // TYG_PERF=stress also forces a full GC every 50 ms, the pause the Rust companion avoids.
    // Off by default: one bool check per hook call.
    static class Perf
    {
        public static readonly bool On = Environment.GetEnvironmentVariable("TYG_PERF") != null;
        static readonly bool stress = Environment.GetEnvironmentVariable("TYG_PERF") == "stress";
        static readonly object gate = new object();
        static readonly List<string> pending = new List<string>();
        static Timer flusher;
        static Thread pressure;

        public static string FilePath { get { return Path.Combine(Settings.Dir, "perf.txt"); } }

        public static void Start()
        {
            if (!On || flusher != null) return;
            flusher = new Timer(delegate { Flush(); }, null, 1000, 1000);
            if (!stress) return;
            pressure = new Thread(Pressure) { IsBackground = true, Name = "TygPerfStress" };
            pressure.Start();
        }

        static void Pressure()
        {
            var keep = new List<byte[]>();
            while (true)
            {
                for (int i = 0; i < 200; i++) keep.Add(new byte[16 * 1024]);
                if (keep.Count > 2000) keep.Clear();
                GC.Collect(2, GCCollectionMode.Forced, true);
                Thread.Sleep(50);
            }
        }

        // "name stamp" with a raw QueryPerformanceCounter stamp. QPC is one clock for every
        // process, so tests/perf-alttab.ps1 pairs these with its own SendInput stamps.
        public static void Mark(string name)
        {
            if (!On) return;
            long now = Stopwatch.GetTimestamp();
            lock (gate) pending.Add(name + " " + now.ToString(CultureInfo.InvariantCulture));
        }

        public static void Flush()
        {
            string text;
            lock (gate)
            {
                if (pending.Count == 0) return;
                var sb = new StringBuilder();
                foreach (var line in pending) sb.Append(line).Append('\n');
                pending.Clear();
                text = sb.ToString();
            }
            try
            {
                Directory.CreateDirectory(Settings.Dir);
                File.AppendAllText(FilePath, text);
            }
            catch (Exception) { }
        }
    }
}
