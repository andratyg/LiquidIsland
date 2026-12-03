using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

// Records what the C# Tyg.exe answers for fixed inputs, so the Rust port is tested against it.
// Usage: Export.exe <Tyg.exe> <out dir>
static class Export
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly DateTime T0 = new DateTime(2026, 12, 3, 4, 0, 0, DateTimeKind.Utc);

    static string Q(string s)
    {
        if (s == null) return "null";
        var sb = new StringBuilder("\"");
        foreach (char c in s)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20 || c > 0x7e) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.Append('"').ToString();
    }

    static string B(bool b) { return b ? "true" : "false"; }

    static object Call(Type t, object o, string name, params object[] args)
    {
        foreach (var m in t.GetMethods(All))
            if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(o, args);
        throw new MissingMethodException(t.Name, name);
    }

    static void Write(string dir, string name, StringBuilder body)
    {
        File.WriteAllText(Path.Combine(dir, name), body.ToString(), new UTF8Encoding(false));
        Console.WriteLine("golden: " + name);
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length < 2) { Console.Error.WriteLine("usage: Export <Tyg.exe> <out dir>"); return 2; }
        string outDir = Path.GetFullPath(args[1]);
        Directory.CreateDirectory(outDir);
        string tygDir = Path.Combine(Path.GetTempPath(), "tyg_golden_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tygDir);
        Environment.SetEnvironmentVariable("TYG_DIR", tygDir);
        try
        {
            var asm = Assembly.LoadFrom(args[0]);
            Write(outDir, "settings.json", SettingsGolden(asm, tygDir));
            Write(outDir, "lang.json", LangGolden(asm));
            Write(outDir, "appmatch.json", AppMatchGolden(asm));
            Write(outDir, "touchpad.json", TouchpadGolden(asm));
            Write(outDir, "alttab.json", AltTabGolden(asm));
            return 0;
        }
        finally
        {
            try { Directory.Delete(tygDir, true); } catch (Exception) { }
        }
    }

    // ---- Settings: line parsing, typed reads, and the exact bytes Save() writes ----
    static StringBuilder SettingsGolden(Assembly asm, string tygDir)
    {
        var st = asm.GetType("Tyg.Settings", true);
        var sb = new StringBuilder("{\n\"parse\": [\n");
        string[] lines =
        {
            "accent=#4C8DFF", "  dock = 1  ", "﻿place=top", "﻿  theme=gelap", "# comment=1", "   ",
            "", "=novalue", "novalue", "a=b=c", "key=", "key =  spaced value  ", "\tTab\t=\t1\t",
            "k=﻿", "Key.With.Dots=x", " nbsp=1 ", "k　=full width space", "#=x", " #k=v",
            "lyrics.win.at=10,20,300,400", "notif.vip=Ibu, Bos", "UPPER=Case", "k==", "﻿﻿double=bom"
        };
        for (int i = 0; i < lines.Length; i++)
        {
            var a = new object[] { lines[i], null, null };
            var m = st.GetMethod("ParseLine", All);
            bool ok = (bool)m.Invoke(null, a);
            sb.Append("  {\"raw\": ").Append(Q(lines[i])).Append(", \"ok\": ").Append(B(ok))
              .Append(", \"key\": ").Append(Q(a[1] as string)).Append(", \"value\": ").Append(Q(a[2] as string)).Append('}')
              .Append(i < lines.Length - 1 ? ",\n" : "\n");
        }
        sb.Append("],\n\"typed\": [\n");
        string[] values = { "1", "0", "true", "TRUE", "False", "yes", "", " 1", "2", "-7", "+5", " 42 ", "0x10", "1.5", "2147483647", "2147483648", "-0", "07" };
        var s = Activator.CreateInstance(st);
        for (int i = 0; i < values.Length; i++)
        {
            Call(st, s, "Set", "probe", (object)values[i]);
            bool bt = (bool)Call(st, s, "GetBool", "probe", true);
            bool bf = (bool)Call(st, s, "GetBool", "probe", false);
            int n = (int)Call(st, s, "GetInt", "probe", -99);
            bool has = (bool)Call(st, s, "Has", "probe");
            sb.Append("  {\"value\": ").Append(Q(values[i])).Append(", \"bool_fallback_true\": ").Append(B(bt))
              .Append(", \"bool_fallback_false\": ").Append(B(bf)).Append(", \"int_fallback_m99\": ").Append(n)
              .Append(", \"has\": ").Append(B(has)).Append('}').Append(i < values.Length - 1 ? ",\n" : "\n");
        }
        sb.Append("],\n");

        // Insertion order is scrambled on purpose: the file must come out sorted the C# way
        string[][] entries =
        {
            new[] { "dockbar.w.clock", "1" }, new[] { "Accent", "#4C8DFF" }, new[] { "dock_x", "a" }, new[] { "dockb", "b" },
            new[] { "dock[1]", "c" }, new[] { "Dock.A", "d" }, new[] { "dock.a", "replaced" }, new[] { "zeta", "z" },
            new[] { "_lead", "u" }, new[] { "~tilde", "t" }, new[] { "Ünicode", "x" }, new[] { "unicode", "y" },
            new[] { "a-b", "1" }, new[] { "a.b", "2" }, new[] { "a_b", "3" }, new[] { "ab", "4" }, new[] { "A1", "5" }
        };
        var w = Activator.CreateInstance(st);
        foreach (var e in entries) Call(st, w, "Set", e[0], (object)e[1]);
        Call(st, w, "Save");
        string text = File.ReadAllText(Path.Combine(tygDir, "settings.ini"), new UTF8Encoding(false));
        sb.Append("\"save\": {\"set\": [");
        for (int i = 0; i < entries.Length; i++)
            sb.Append('[').Append(Q(entries[i][0])).Append(", ").Append(Q(entries[i][1])).Append(']').Append(i < entries.Length - 1 ? ", " : "");
        sb.Append("], \"text\": ").Append(Q(text)).Append("}\n}\n");
        return sb;
    }

    // ---- Lang: the whole Indonesian -> English table ----
    static StringBuilder LangGolden(Assembly asm)
    {
        var lt = asm.GetType("Tyg.Lang", true);
        var dict = (IDictionary)lt.GetField("en", All).GetValue(null);
        var keys = new List<string>();
        foreach (DictionaryEntry e in dict) keys.Add((string)e.Key);
        keys.Sort(StringComparer.Ordinal);
        var sb = new StringBuilder("{\"count\": ").Append(keys.Count).Append(", \"entries\": [\n");
        for (int i = 0; i < keys.Count; i++)
            sb.Append("  [").Append(Q(keys[i])).Append(", ").Append(Q((string)dict[keys[i]])).Append(']').Append(i < keys.Count - 1 ? ",\n" : "\n");
        return sb.Append("]}\n");
    }

    // ---- AppMatch: Start search score for every (app, query) pair ----
    static StringBuilder AppMatchGolden(Assembly asm)
    {
        var am = asm.GetType("Tyg.AppMatch", true);
        var mq = asm.GetType("Tyg.MatchQuery", true);
        string[][] apps =
        {
            new[] { "Visual Studio Code", "" }, new[] { "CodeBlocks", "" }, new[] { "WhatsApp", "" }, new[] { "Telegram Desktop", "" },
            new[] { "Spotify", "" }, new[] { "Google Chrome", "" }, new[] { "Mozilla Firefox", "" }, new[] { "File Explorer", "" },
            new[] { "Windows Terminal", "" }, new[] { "Command Prompt", "" }, new[] { "Snipping Tool", "" }, new[] { "Calculator", "" },
            new[] { "Microsoft PowerPoint", "" }, new[] { "Microsoft Excel", "" }, new[] { "Adobe Photoshop 2025", "" },
            new[] { "Task Manager", "" }, new[] { "Pengaturan", "settings setelan" }, new[] { "Bluetooth & devices", "bluetooth perangkat bt" },
            new[] { "Notepad", "" }, new[] { "Paint 3D", "" }, new[] { "OBS Studio", "" }, new[] { "Discord", "" }, new[] { "Steam", "" },
            new[] { "Windows PowerShell", "" }, new[] { "Microsoft Edge", "" }, new[] { "Instagram", "" }, new[] { "YouTube Music", "" }
        };
        string[] queries =
        {
            "", "c", "co", "code", "vsc", "vs code", "visual", "studio code", "wa", "whats", "whatsap", "tele", "tg", "spot", "spotfy",
            "chrome", "gc", "ff", "fire", "fe", "explorer", "term", "wt", "cmd", "prompt", "ss", "snip", "calc", "kalku", "ppt",
            "xl", "excel", "ps", "photo", "shop", "tm", "task", "set", "pengaturan", "setelan", "bt", "blue", "note", "ntpd",
            "paint", "3d", "obs", "dis", "steam", "power", "shell", "edge", "ig", "insta", "yt", "music", "zzz", "Code", "  CODE  "
        };
        var prepare = am.GetMethod("Prepare", All);
        var score = am.GetMethod("Score", All);
        var keys = new object[apps.Length];
        for (int i = 0; i < apps.Length; i++) keys[i] = prepare.Invoke(null, new object[] { apps[i][0], apps[i][1], true });
        var sb = new StringBuilder("{\"apps\": [");
        for (int i = 0; i < apps.Length; i++)
            sb.Append('[').Append(Q(apps[i][0])).Append(", ").Append(Q(apps[i][1])).Append(']').Append(i < apps.Length - 1 ? ", " : "");
        sb.Append("],\n\"queries\": [");
        for (int i = 0; i < queries.Length; i++) sb.Append(Q(queries[i])).Append(i < queries.Length - 1 ? ", " : "");
        sb.Append("],\n\"scores\": [\n");
        for (int qi = 0; qi < queries.Length; qi++)
        {
            var q = Activator.CreateInstance(mq, new object[] { queries[qi] });
            sb.Append("  [");
            for (int ai = 0; ai < apps.Length; ai++)
                sb.Append((int)score.Invoke(null, new[] { q, keys[ai] })).Append(ai < apps.Length - 1 ? ", " : "");
            sb.Append(']').Append(qi < queries.Length - 1 ? ",\n" : "\n");
        }
        return sb.Append("]}\n");
    }

    // Deterministic pseudo random, same numbers every run
    sealed class Lcg
    {
        uint s;
        public Lcg(uint seed) { s = seed; }
        public int Next(int max) { s = s * 1664525u + 1013904223u; return (int)((s >> 8) % (uint)max); }
    }

    // ---- Touchpad: 3-finger state machine, scripted and fuzzed ----
    static StringBuilder TouchpadGolden(Assembly asm)
    {
        var tt = asm.GetType("Tyg.TouchpadTracker", true);
        var scripts = new List<List<int[]>>();
        // op: 0 feed (n, x/1000, y/1000, ms), 1 poll (ms)
        scripts.Add(new List<int[]> {
            new[] { 0, 3, 500, 500, 0 }, new[] { 0, 3, 560, 500, 10 }, new[] { 0, 3, 630, 500, 20 }, new[] { 0, 0, 0, 0, 25 },
            new[] { 0, 3, 550, 500, 35 }, new[] { 0, 0, 0, 0, 55 }, new[] { 0, 0, 0, 0, 105 } });
        scripts.Add(new List<int[]> { new[] { 0, 3, 600, 500, 0 }, new[] { 0, 3, 540, 500, 10 }, new[] { 1, 0, 0, 0, 120 } });
        scripts.Add(new List<int[]> { new[] { 0, 3, 500, 500, 0 }, new[] { 0, 3, 560, 500, 10 }, new[] { 0, 4, 560, 500, 25 } });
        scripts.Add(new List<int[]> {
            new[] { 0, 3, 500, 600, 0 }, new[] { 0, 3, 500, 510, 15 }, new[] { 0, 3, 500, 420, 30 }, new[] { 0, 0, 0, 0, 100 }, new[] { 1, 0, 0, 0, 220 } });
        scripts.Add(new List<int[]> { new[] { 0, 3, 500, 400, 0 }, new[] { 0, 3, 500, 490, 15 }, new[] { 0, 0, 0, 0, 90 } });
        scripts.Add(new List<int[]> { new[] { 0, 2, 500, 500, 0 }, new[] { 0, 2, 600, 500, 10 }, new[] { 0, 1, 700, 500, 20 }, new[] { 1, 0, 0, 0, 300 } });
        var rnd = new Lcg(20261203);
        for (int f = 0; f < 40; f++)
        {
            var list = new List<int[]>();
            int ms = 0, x = 300 + rnd.Next(400), y = 300 + rnd.Next(400);
            int steps = 10 + rnd.Next(40);
            for (int i = 0; i < steps; i++)
            {
                ms += 1 + rnd.Next(rnd.Next(10) == 0 ? 200 : 30);
                if (rnd.Next(12) == 0) { list.Add(new[] { 1, 0, 0, 0, ms }); continue; }
                int r = rnd.Next(20);
                int n = r < 13 ? 3 : r < 16 ? 0 : r < 18 ? 4 : r < 19 ? 2 : 5;
                x = Math.Max(0, Math.Min(1000, x + rnd.Next(81) - 40));
                y = Math.Max(0, Math.Min(1000, y + rnd.Next(81) - 40));
                list.Add(n == 0 ? new[] { 0, 0, 0, 0, ms } : new[] { 0, n, x, y, ms });
            }
            scripts.Add(list);
        }

        var sb = new StringBuilder("{\"note\": \"op 0 feed [op,n,x_milli,y_milli,ms]; op 1 poll [op,0,0,0,ms]; floats are milli/1000 parsed from 3-decimal text\",\n\"scripts\": [\n");
        for (int si = 0; si < scripts.Count; si++)
        {
            var tr = Activator.CreateInstance(tt);
            sb.Append("  [");
            var sc = scripts[si];
            for (int i = 0; i < sc.Count; i++)
            {
                var e = sc[i];
                DateTime now = T0.AddMilliseconds(e[4]);
                object act = e[0] == 0
                    ? Call(tt, tr, "Feed", e[1], Milli(e[2]), Milli(e[3]), now)
                    : Call(tt, tr, "PollTimeout", now);
                bool active = (bool)tt.GetProperty("Active", All).GetValue(tr, null);
                bool horiz = (bool)tt.GetProperty("HorizontalActive", All).GetValue(tr, null);
                sb.Append("{\"in\": [").Append(e[0]).Append(',').Append(e[1]).Append(',').Append(e[2]).Append(',').Append(e[3]).Append(',').Append(e[4])
                  .Append("], \"action\": ").Append(Q(act.ToString())).Append(", \"active\": ").Append(B(active))
                  .Append(", \"horizontal\": ").Append(B(horiz)).Append('}').Append(i < sc.Count - 1 ? ", " : "");
            }
            sb.Append(']').Append(si < scripts.Count - 1 ? ",\n" : "\n");
        }
        return sb.Append("]}\n");
    }

    static float Milli(int v)
    {
        return float.Parse((v / 1000.0).ToString("0.000", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    // ---- Alt+Tab: low-level key decisions and index stepping ----
    static StringBuilder AltTabGolden(Assembly asm)
    {
        var kt = asm.GetType("Tyg.AltTabKey", true);
        var host = asm.GetType("Tyg.Island+AltTabHost", true);
        const int KD = 0x100, KU = 0x101, SD = 0x104, SU = 0x105;
        const int Tab = 0x09, LAlt = 0xA4, RAlt = 0xA5, Shift = 0x10, Esc = 0x1B, Ret = 0x0D, Space = 0x20;
        const int Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28, Home = 0x24, End = 0x23, D = 0x44, F4 = 0x73;
        // [msg, vk, flags, ctrl, shift, win, altPhys, ms]
        var scripts = new List<List<int[]>>();
        scripts.Add(new List<int[]> {
            new[] { SD, LAlt, 0x20, 0, 0, 0, 0, 0 }, new[] { SD, D, 0x20, 0, 0, 0, 1, 5 }, new[] { SD, Tab, 0x20, 1, 0, 0, 1, 10 },
            new[] { SD, Tab, 0x20, 0, 0, 0, 1, 20 }, new[] { SU, Tab, 0xA0, 0, 0, 0, 1, 30 }, new[] { SD, Tab, 0x20, 0, 0, 0, 1, 40 },
            new[] { SD, Tab, 0x20, 0, 1, 0, 1, 50 }, new[] { KU, LAlt, 0x80, 0, 0, 0, 0, 60 } });
        scripts.Add(new List<int[]> {
            new[] { SD, LAlt, 0x20, 0, 0, 0, 0, 0 }, new[] { SD, Tab, 0x20, 0, 1, 0, 1, 10 }, new[] { SD, Right, 0x20, 0, 0, 0, 1, 20 },
            new[] { SD, Down, 0x20, 0, 0, 0, 1, 30 }, new[] { SD, Left, 0x20, 0, 0, 0, 1, 40 }, new[] { SD, Up, 0x20, 0, 0, 0, 1, 50 },
            new[] { SD, Home, 0x20, 0, 0, 0, 1, 60 }, new[] { SD, End, 0x20, 0, 0, 0, 1, 70 }, new[] { SD, Esc, 0x20, 0, 0, 0, 1, 80 },
            new[] { KU, LAlt, 0x80, 0, 0, 0, 0, 90 } });
        scripts.Add(new List<int[]> {
            new[] { SD, RAlt, 0x20, 0, 0, 0, 0, 0 }, new[] { SD, Tab, 0x20, 0, 0, 1, 1, 10 }, new[] { SD, Tab, 0x20, 0, 0, 0, 1, 20 },
            new[] { SD, Ret, 0x20, 0, 0, 0, 1, 30 }, new[] { SD, Tab, 0x20, 0, 0, 0, 1, 40 }, new[] { SD, Space, 0x20, 0, 0, 0, 1, 50 },
            new[] { SU, Tab, 0xA0, 0, 0, 0, 1, 55 }, new[] { SU, Tab, 0xA0, 0, 0, 0, 1, 56 } });
        // Stale Alt: down seen, up missed behind UAC, Tab later without Alt held
        scripts.Add(new List<int[]> {
            new[] { SD, LAlt, 0x20, 0, 0, 0, 0, 0 }, new[] { KD, Tab, 0x00, 0, 0, 0, 0, 30 }, new[] { KD, Tab, 0x00, 0, 0, 0, 0, 100 },
            new[] { SD, LAlt, 0x20, 0, 0, 0, 0, 200 }, new[] { SD, F4, 0x20, 0, 0, 0, 1, 210 }, new[] { SU, LAlt, 0x80, 0, 0, 0, 1, 220 },
            new[] { KD, Tab, 0x00, 0, 0, 0, 0, 230 } });
        // Both Alts: releasing one while the other is held keeps the switcher open
        scripts.Add(new List<int[]> {
            new[] { SD, LAlt, 0x20, 0, 0, 0, 0, 0 }, new[] { SD, RAlt, 0x20, 0, 0, 0, 1, 5 }, new[] { SD, Tab, 0x20, 0, 0, 0, 1, 10 },
            new[] { KU, LAlt, 0x80, 0, 0, 0, 1, 20 }, new[] { SD, Tab, 0x20, 0, 0, 0, 1, 30 }, new[] { KU, RAlt, 0x80, 0, 0, 0, 0, 40 } });
        var rnd = new Lcg(31122026);
        int[] vks = { Tab, Tab, Tab, LAlt, RAlt, Shift, Esc, Ret, Space, Left, Up, Right, Down, Home, End, D, F4 };
        int[] msgs = { KD, KU, SD, SU };
        for (int f = 0; f < 40; f++)
        {
            var list = new List<int[]>();
            int ms = 0;
            int steps = 8 + rnd.Next(30);
            for (int i = 0; i < steps; i++)
            {
                ms += rnd.Next(rnd.Next(8) == 0 ? 300 : 40);
                int vk = vks[rnd.Next(vks.Length)];
                int msg = msgs[rnd.Next(msgs.Length)];
                int flags = (rnd.Next(2) == 0 ? 0x20 : 0) | (msg == KU || msg == SU ? 0x80 : 0);
                list.Add(new[] { msg, vk, flags, rnd.Next(6) == 0 ? 1 : 0, rnd.Next(4) == 0 ? 1 : 0, rnd.Next(10) == 0 ? 1 : 0, rnd.Next(2), ms });
            }
            scripts.Add(list);
        }

        var dt = asm.GetType("Tyg.AltTabDecision", true);
        var sb = new StringBuilder("{\"note\": \"in = [msg, vk, flags, ctrl, shift, win, alt_phys, ms]\",\n\"scripts\": [\n");
        for (int si = 0; si < scripts.Count; si++)
        {
            var k = Activator.CreateInstance(kt, true);
            sb.Append("  [");
            var sc = scripts[si];
            for (int i = 0; i < sc.Count; i++)
            {
                var e = sc[i];
                object d = Call(kt, k, "OnKey", e[0], e[1], e[2], e[3] != 0, e[4] != 0, e[5] != 0, e[6] != 0, T0.AddMilliseconds(e[7]));
                bool swallow = (bool)dt.GetField("Swallow", All).GetValue(d);
                string cmd = dt.GetField("Cmd", All).GetValue(d).ToString();
                bool open = (bool)kt.GetProperty("MenuOpen", All).GetValue(k, null);
                sb.Append("{\"in\": [").Append(string.Join(",", Array.ConvertAll(e, v => v.ToString(CultureInfo.InvariantCulture))))
                  .Append("], \"swallow\": ").Append(B(swallow)).Append(", \"cmd\": ").Append(Q(cmd))
                  .Append(", \"menu_open\": ").Append(B(open)).Append('}').Append(i < sc.Count - 1 ? ", " : "");
            }
            sb.Append(']').Append(si < scripts.Count - 1 ? ",\n" : "\n");
        }
        sb.Append("],\n\"step_index\": [");
        bool first = true;
        for (int count = 0; count <= 4; count++)
            for (int cur = -1; cur <= 4; cur++)
                for (int delta = -6; delta <= 6; delta++)
                {
                    int r = (int)Call(host, null, "StepIndex", count, cur, delta);
                    sb.Append(first ? "" : ", ").Append('[').Append(count).Append(',').Append(cur).Append(',').Append(delta).Append(',').Append(r).Append(']');
                    first = false;
                }
        sb.Append("],\n\"initial_index\": [");
        first = true;
        for (int count = 0; count <= 4; count++)
            foreach (bool prev in new[] { false, true })
            {
                int r = (int)Call(host, null, "InitialIndex", count, prev);
                sb.Append(first ? "" : ", ").Append('[').Append(count).Append(',').Append(B(prev)).Append(',').Append(r).Append(']');
                first = false;
            }
        return sb.Append("]}\n");
    }
}
