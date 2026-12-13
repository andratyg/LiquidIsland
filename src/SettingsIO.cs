using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Tyg
{
    // Export, import, reset; secrets never travel
    partial class Island
    {
        // Preferences only; tokens, ports, pairing and state stay out
        static readonly HashSet<string> Portable = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "material", "theme", "lyrics", "lyrics.online", "visualizer", "music.view", "notif", "notif.content", "notif.apps", "notif.vip",
            "agent.wait", "agent.quota", "update.check", "accent", "monitor", "focus.break", "focus.hold", "focus.cycle", "focus.long", "focus.guard", "focus.apps", "dock", "island.gap", "position", "panel.width", "panel.tabs",
            "place", "place.inset", "place.y", "home.cards", "home.sort", "tabs.trigger",
            "desk", "bar.hide", "bar.winbtns", "bar.menus", "bar.disk", "bar.net", "bar.system", "bar.gpu", "bar.temp", "bar.fps",
            "dockbar.on", "dockbar.replace", "dockbar.reserve", "dockbar.magnify", "dockbar.pins", "dockbar.topwidgets", "dockbar.desktop", "dockbar.shelf", "dockbar.downloads", "dockbar.trash", "dockbar.winkey", "dockbar.alttab", "dockbar.alttab.group", "dockbar.alttab.layout", "dockbar.alttab.size", "dockbar.alttab.radius", "dockbar.alttab.anim", "dockbar.alttab.pos", "dockbar.alttab.monitor", "dockbar.alttab.perrow", "dockbar.touchpad",
            "dockbar.w.clock", "dockbar.w.media", "dockbar.w.ai", "dockbar.w.timer", "dockbar.w.weather", "dockbar.w.battery", "dockbar.w.system", "dockbar.w.gpu", "dockbar.w.temp", "dockbar.w.fps", "dockbar.w.disk", "dockbar.w.net", "dockbar.w.pray", "dockbar.w.notes", "dockbar.style", "dockbar.size", "dockbar.mag", "dockbar.hide", "dockbar.previews", "dockbar.clickmin", "dockbar.fly", "dockbar.badges", "dockbar.search", "dockbar.taskview", "dockbar.capture",
            "panel.first", "panel.open", "panel.delay", "tabs.style", "mini", "mini.notif", "island.eyes", "island.eyes.style", "island.eyes.play", "island.eyes.color", "island.eyes.size", "island.eyes.gap", "island.eyes.mood.size", "island.eyes.mood.hold", "island.eyes.blink", "island.eyes.glance", "island.eyes.idle", "island.eyes.sleep", "island.eyes.sleep.after", "island.eyes.music", "island.eyes.react", "island.greet", "island.chargefx", "island.weatherfx", "sound.ui", "sound.ui.volume", "corners.tl", "corners.tr", "corners.bl", "corners.br", "screentime.on", "zones.on", "zones.layout", "island.follow", "idle.face", "island.except",
            "prompter.wpm", "prompter.size", "prompter.mirror", "prompter.width", "prompter.height", "prompter.bg", "lang", "report.mode", "capture.show",
            "a11y.announce", "clipboard", "downloads", "class.island", "shelf", "shelf.keep", "shelf.expire", "convert", "shots", "drives",
            "meeting", "keys.caps", "keys.num", "keys.lang", "keys.volume", "osd.hide", "battery.unplug", "battery.percent", "temp.warn", "temp.unit", "temp.limit", "temp.cooldown", "temp.sound", "note.to", "dnd", "dnd.follow", "motion.reduce", "motion.feel", "power.saver", "look.round", "look.clear", "dockbar.tiles",
            "pray", "pray.city", "pray.before", "drink", "drink.every", "drink.goal", "eyes", "stretch", "stretch.every", "theme.pack",
            "theme.voice", "weather", "clock.24", "look.custom", "look.bg", "look.text", "look.accent", "sound.agent", "phone.notifs", "phone.otp",
            "sound.drink", "sound.eyes", "sound.stretch", "sound.pray", "sound.pray.before", "ibadah.count",
            "notif.banner", "share.mode", "idle.left", "idle.right", "tidy", "tidy.layout", "tidy.nudge", "ai.text", "ai.stt",
            "dictate", "dictate.key", "dictate.lang", "dictate.model", "dictate.engine", "dictate.fillers", "dictate.commands", "dictate.style", "dictate.duck",
            "fav.music", "rapat.summary",
            "screenrec.area", "screenrec.sound", "screenrec.mic", "screenrec.fps", "screenrec.cursor", "screenrec.countdown",
        };

        // Kept on reset: identity, links, internal state
        static readonly string[] KeepOnReset = { "agent.token", "agent.port", "phone", "phone.port", "kulia.url", "kulia.key", "settings.v", "tabs.convert", "whatsnew.seen", "tour.done" };

        static bool IsPortable(string key) { return Portable.Contains(key) || key.StartsWith("key.", StringComparison.OrdinalIgnoreCase) || key.StartsWith("ibadah.", StringComparison.OrdinalIgnoreCase); }

        public int ExportSettings(string path)
        {
            var keys = settings.Keys();
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            var sb = new StringBuilder("# Tyg " + AppVersion + "\r\n");
            int n = 0;
            foreach (var k in keys)
            {
                if (!IsPortable(k)) continue;
                sb.Append(k).Append('=').Append(settings.Get(k, "")).Append("\r\n");
                n++;
            }
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return n;
        }

        // Known keys only, values trimmed and capped
        public int ImportSettings(string path)
        {
            var info = new FileInfo(path);
            if (info.Length > 64 * 1024) throw new InvalidDataException("too large");
            int n = 0;
            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string key, value;
                if (!Settings.ParseLine(raw, out key, out value)) continue;
                if (!IsPortable(key) || value.Length > 2000) continue;
                var clean = new StringBuilder();
                foreach (char c in value) if (!char.IsControl(c)) clean.Append(c);
                // Reaches whisper's command line: a shared file must not add arguments
                if (key.Equals("dictate.lang", StringComparison.OrdinalIgnoreCase) && clean.ToString() != "auto" && Speech.SafeLang(clean.ToString()) == null) continue;
                settings.Set(key, clean.ToString());
                n++;
            }
            if (n > 0) settings.Save();
            return n;
        }

        public void ResetSettings()
        {
            foreach (var k in settings.Keys())
                if (Array.IndexOf(KeepOnReset, k) < 0) settings.Remove(k);
            settings.Save();
        }

        // New process waits for this one, like an update
        public void RestartTyg()
        {
            try { Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--after " + Process.GetCurrentProcess().Id) { UseShellExecute = false }); }
            catch (Exception ex) { Log.Write("restart: " + ex.Message); return; }
            CloseDialogsForRestart();
            Close();
        }
    }
}
