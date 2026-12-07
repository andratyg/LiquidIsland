using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Tyg
{
    // Errors and hangs kept on disk; sent only with the user's yes
    static class Reports
    {
        // Filled once the Worker is live; report.url overrides it
        public const string ReportUrl = "https://tyg-report.andrastoree6.workers.dev";
        public const int MaxReports = 5, MaxBytes = 64 * 1024, MaxTries = 5;

        public static string Folder { get { return Path.Combine(Settings.Dir, "reports"); } }

        public static string Mode(Settings s)
        {
            string m = s.Get("report.mode", "tanya");
            return m == "otomatis" || m == "mati" ? m : "tanya";
        }

        // Null: nowhere to send. Test copies only reach this machine
        public static string Url(Settings s)
        {
            string u = s.Get("report.url", "");
            if (u.Length == 0) u = ReportUrl;
            Uri parsed;
            if (u.Length == 0 || !Uri.TryCreate(u, UriKind.Absolute, out parsed)) return null;
            if (parsed.IsLoopback) return u;
            if (Settings.TestMode || parsed.Scheme != Uri.UriSchemeHttps) return null;
            return u;
        }

        public static string[] Pending()
        {
            try { return Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.json") : new string[0]; }
            catch (Exception) { return new string[0]; }
        }

        public static void Error(Exception ex, bool fatal)
        {
            if (ex == null) return;
            try
            {
                var root = Root(ex);
                var frames = Frames(new StackTrace(root, false));
                Save(fatal ? "crash" : "error", root.GetType().FullName, root.Message, frames, ex.ToString(), 0);
            }
            catch (Exception) { }
        }

        public static void Hang(StackTrace stack, double seconds)
        {
            try
            {
                var frames = stack == null ? new List<string>() : Frames(stack);
                Save("hang", "Hang", "UI thread quiet for " + seconds.ToString("0") + " s", frames, string.Join("\n", frames.ToArray()), seconds);
            }
            catch (Exception) { }
        }

        // Wrappers say little; the inner one is the bug
        internal static Exception Root(Exception ex)
        {
            while ((ex is TargetInvocationException || ex is AggregateException || ex is TypeInitializationException) && ex.InnerException != null)
                ex = ex.InnerException;
            return ex;
        }

        internal static List<string> Frames(StackTrace stack)
        {
            var list = new List<string>();
            var frames = stack.GetFrames();
            if (frames == null) return list;
            foreach (var f in frames)
            {
                var m = f.GetMethod();
                if (m == null) continue;
                list.Add(Frame(m.DeclaringType != null ? m.DeclaringType.FullName : "?", m.Name));
                if (list.Count >= 40) break;
            }
            return list;
        }

        // Compiler names carry build-local numbers: <OnLoad>b__12_0
        internal static string Frame(string type, string method)
        {
            string s = type + "." + method;
            return s.IndexOf('<') >= 0 ? Regex.Replace(s, @"\d+", "") : s;
        }

        // Same bug, same fingerprint: kind, type, first frames of ours
        internal static string Sidik(string kind, string type, List<string> frames)
        {
            var top = new List<string>();
            foreach (var f in frames) if (f.StartsWith("Tyg.", StringComparison.Ordinal) && top.Count < 5) top.Add(f);
            if (top.Count == 0) for (int i = 0; i < frames.Count && i < 5; i++) top.Add(frames[i]);
            string key = kind + "|" + type + "|" + string.Join("|", top.ToArray());
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                return BitConverter.ToString(hash).Replace("-", "").ToLowerInvariant().Substring(0, 12);
            }
        }

        // Names, paths, tokens, addresses, and queries out
        public static string Scrub(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            text = Cut(text, 32 * 1024);
            string home = "";
            try { home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); } catch (Exception) { }
            if (home.Length > 3) text = Regex.Replace(text, Regex.Escape(home), @"C:\Users\<user>", RegexOptions.IgnoreCase);
            text = Regex.Replace(text, @"(?i)\b([a-z]:\\users\\)(?!<user>)[^\\/:*?""<>|\r\n]+", "$1<user>");
            text = Regex.Replace(text, @"(?i)\b(https?://[^\s?#""'<>]{1,2000})[?#][^\s""'<>]*", "$1?<query>");
            // Bounded runs: long text never backtracks for long
            text = Regex.Replace(text, @"[\w.+-]{1,64}@[\w-]{1,63}(\.[\w-]{1,63}){1,6}", "<email>");
            text = Regex.Replace(text, @"[A-Za-z0-9_\-+/=]{32,}", "<token>");
            foreach (var pair in new[] { new[] { Environment.UserName, "<user>" }, new[] { Environment.MachineName, "<pc>" } })
            {
                string who = pair[0] ?? "";
                if (who.Length >= 3) text = Regex.Replace(text, @"(?i)(?<![\w])" + Regex.Escape(who) + @"(?![\w])", pair[1]);
            }
            return text;
        }

        // Log lines known to hold no content: timings, states, errors
        static readonly string[] SafeLog = {
            "ui: ", "fatal: ", "hang", "slow ", "fps ", "motion ", "late", "warm jit", "memory ", "trim ", "companion",
            "taskbar", "update", "touchpad", "start key", "hotkey ", "live", "second launch", "autostart", "alttab",
            "tray: ", "display affinity", "close ", "frost capture", "menu guard", "corner: ", "test mode"
        };

        internal static bool SafeLine(string message)
        {
            foreach (var p in SafeLog) if (message.StartsWith(p, StringComparison.Ordinal)) return true;
            return false;
        }

        // Last safe lines of tyg.log, time only, first line of each entry
        internal static List<string> LogTail(string path, int keep)
        {
            var kept = new List<string>();
            string text;
            try
            {
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long from = Math.Max(0, f.Length - 96 * 1024);
                    f.Seek(from, SeekOrigin.Begin);
                    using (var r = new StreamReader(f, Encoding.UTF8)) text = r.ReadToEnd();
                }
            }
            catch (Exception) { return kept; }
            foreach (var line in text.Split('\n'))
            {
                var m = Regex.Match(line.TrimEnd('\r'), @"^\d{4}-\d\d-\d\d (\d\d:\d\d:\d\d) (.*)$");
                if (!m.Success || !SafeLine(m.Groups[2].Value)) continue;
                string msg = Scrub(m.Groups[2].Value);
                if (msg.Length > 240) msg = msg.Substring(0, 240);
                kept.Add(m.Groups[1].Value + " " + msg);
            }
            if (kept.Count > keep) kept.RemoveRange(0, kept.Count - keep);
            return kept;
        }

        static readonly object gate = new object();
        // A storm of one error writes once a minute
        static readonly Dictionary<string, DateTime> lastWrite = new Dictionary<string, DateTime>();
        static readonly Dictionary<string, int> unwritten = new Dictionary<string, int>();
        static readonly DateTime started = DateTime.UtcNow;

        static void Save(string kind, string type, string message, List<string> frames, string detail, double seconds)
        {
            string sidik = Sidik(kind, type, frames);
            lock (gate)
            {
                DateTime last;
                bool fatal = kind == "crash";
                if (!fatal && lastWrite.TryGetValue(sidik, out last) && (DateTime.UtcNow - last).TotalSeconds < 60)
                {
                    int n;
                    unwritten.TryGetValue(sidik, out n);
                    unwritten[sidik] = n + 1;
                    return;
                }
                lastWrite[sidik] = DateTime.UtcNow;
                int extra;
                if (unwritten.TryGetValue(sidik, out extra)) unwritten.Remove(sidik);
                Directory.CreateDirectory(Folder);
                string path = Path.Combine(Folder, sidik + ".json");
                var old = Read(path);
                if (old != null)
                {
                    old["count"] = Int(old, "count") + 1 + extra;
                    old["last"] = Day();
                    old["version"] = Island.AppVersion;
                    Write(path, old);
                    return;
                }
                if (Pending().Length >= MaxReports) return;
                Write(path, Build(kind, type, message, frames, detail, seconds, sidik, 1 + extra));
            }
        }

        internal static Dictionary<string, object> Build(string kind, string type, string message, List<string> frames, string detail, double seconds, string sidik, int count)
        {
            var scrubbed = new List<string>();
            foreach (var f in frames) scrubbed.Add(Scrub(f));
            var r = new Dictionary<string, object>();
            r["sidik"] = sidik;
            r["kind"] = kind;
            r["type"] = type;
            r["message"] = Cut(Scrub(message), 500);
            r["frames"] = scrubbed;
            r["detail"] = Cut(Scrub(detail), 16 * 1024);
            if (seconds > 0) r["seconds"] = Math.Round(seconds);
            r["version"] = Island.AppVersion;
            r["official"] = BuildMark.Official;
            r["commit"] = BuildMark.Official ? BuildMark.Commit : "";
            r["os"] = Environment.OSVersion.Version.ToString();
            r["bits"] = Environment.Is64BitProcess ? 64 : 32;
            r["uptime"] = Math.Round((DateTime.UtcNow - started).TotalMinutes);
            r["lang"] = Lang.English ? "en" : "id";
            r["log"] = LogTail(Log.FilePath, 25);
            r["count"] = count;
            r["first"] = Day();
            r["last"] = Day();
            r["tries"] = 0;
            return r;
        }

        static string Day() { return DateTime.UtcNow.ToString("yyyy-MM-dd"); }

        static string Cut(string s, int max) { return s.Length > max ? s.Substring(0, max) : s; }

        internal static int Int(Dictionary<string, object> d, string key)
        {
            object v;
            if (!d.TryGetValue(key, out v) || v == null) return 0;
            try { return Convert.ToInt32(v); } catch (Exception) { return 0; }
        }

        internal static Dictionary<string, object> Read(string path)
        {
            try { return File.Exists(path) ? Json.Parse(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object> : null; }
            catch (Exception) { return null; }
        }

        // Kept under MaxBytes: log goes first, then detail shrinks
        internal static string Encode(Dictionary<string, object> r)
        {
            string text = Json.Encode(r);
            if (Encoding.UTF8.GetByteCount(text) <= MaxBytes) return text;
            r["log"] = new List<string>();
            text = Json.Encode(r);
            if (Encoding.UTF8.GetByteCount(text) <= MaxBytes) return text;
            r["detail"] = Cut(Convert.ToString(r["detail"]), 4096);
            var frames = r["frames"] as IList;
            if (frames != null && frames.Count > 10)
            {
                var few = new List<object>();
                for (int i = 0; i < 10; i++) few.Add(frames[i]);
                r["frames"] = few;
            }
            r["message"] = Cut(Convert.ToString(r["message"]), 200);
            return Json.Encode(r);
        }

        static void Write(string path, Dictionary<string, object> r)
        {
            string temp = path + ".tmp";
            File.WriteAllText(temp, Encode(r), new UTF8Encoding(false));
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        // Readable view of exactly what is sent
        internal static string Pretty(object v, string indent)
        {
            var d = v as Dictionary<string, object>;
            if (d != null)
            {
                var sb = new StringBuilder();
                foreach (var kv in d)
                {
                    var list = kv.Value as IList;
                    if (list != null && !(kv.Value is string))
                    {
                        sb.Append(indent).Append(kv.Key).Append(":").Append(list.Count == 0 ? " -" : "").Append("\r\n");
                        foreach (var item in list) sb.Append(indent).Append("  ").Append(Convert.ToString(item)).Append("\r\n");
                    }
                    else sb.Append(indent).Append(kv.Key).Append(": ").Append(Convert.ToString(kv.Value).Replace("\r", "").Replace("\n", "\r\n" + indent + "  ")).Append("\r\n");
                }
                return sb.ToString();
            }
            return Convert.ToString(v);
        }

        public static string Preview()
        {
            var sb = new StringBuilder();
            foreach (var path in Pending())
            {
                var r = Read(path);
                if (r == null) continue;
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(Pretty(r, ""));
            }
            return sb.ToString();
        }

        public static void Discard()
        {
            foreach (var path in Pending()) try { File.Delete(path); } catch (Exception) { }
        }

        static int sending;

        // Some ISPs point workers.dev elsewhere: ask Cloudflare's DNS, then
        // talk TLS to that address under the real host name (the certificate
        // is still checked against it)
        static WebResult Post(string url, string body, ref bool viaDoh)
        {
            var uri = new Uri(url);
            if (!viaDoh)
            {
                WebResult res;
                try { res = Web.Send("POST", url, null, body, 15000); }
                catch (Exception) { res = new WebResult(); }
                if (res.Status != 0 || uri.IsLoopback || uri.Scheme != Uri.UriSchemeHttps) return res;
            }
            foreach (var ip in Resolve(uri.Host))
            {
                var res = PostTo(ip, uri, body);
                if (res.Status != 0) { viaDoh = true; return res; }
            }
            return new WebResult();
        }

        internal static List<string> Resolve(string host)
        {
            var found = new List<string>();
            foreach (var server in new[] { "https://1.1.1.1/dns-query", "https://1.0.0.1/dns-query" })
            {
                try
                {
                    var r = Web.Send("GET", server + "?type=A&name=" + Uri.EscapeDataString(host), new Dictionary<string, string> { { "Accept", "application/dns-json" } }, null, 8000);
                    if (!r.Ok) continue;
                    var answers = Json.Arr(Json.Parse(r.Body), "Answer");
                    if (answers == null) continue;
                    foreach (var a in answers)
                    {
                        System.Net.IPAddress ip;
                        string data = Json.Str(a, "data");
                        if (System.Net.IPAddress.TryParse(data, out ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !found.Contains(data)) found.Add(data);
                    }
                    if (found.Count > 0) break;
                }
                catch (Exception) { }
            }
            return found;
        }

        static readonly string Crlf = new string(new[] { (char)13, (char)10 });

        // TLS 1.3 where Windows has it, else 1.2
        static WebResult PostTo(string ip, Uri uri, string body)
        {
            foreach (var p in new[] { (System.Security.Authentication.SslProtocols)(3072 | 12288), (System.Security.Authentication.SslProtocols)3072 })
            {
                var res = PostTo(ip, uri, body, p);
                if (res.Status != 0) return res;
            }
            return new WebResult();
        }

        static WebResult PostTo(string ip, Uri uri, string body, System.Security.Authentication.SslProtocols protocols)
        {
            var result = new WebResult();
            try
            {
                using (var tcp = new System.Net.Sockets.TcpClient())
                {
                    var connect = tcp.BeginConnect(ip, uri.Port, null, null);
                    if (!connect.AsyncWaitHandle.WaitOne(10000)) return result;
                    tcp.EndConnect(connect);
                    tcp.ReceiveTimeout = tcp.SendTimeout = 15000;
                    using (var tls = new System.Net.Security.SslStream(tcp.GetStream(), false))
                    {
                        tls.AuthenticateAsClient(uri.Host, null, protocols, true);
                        var bytes = Encoding.UTF8.GetBytes(body);
                        string head = string.Join(Crlf, new[] {
                            "POST " + uri.PathAndQuery + " HTTP/1.1", "Host: " + uri.Host, "User-Agent: Tyg/" + Island.AppVersion,
                            "Content-Type: application/json", "Content-Length: " + bytes.Length, "Connection: close", "", "" });
                        var h = Encoding.ASCII.GetBytes(head);
                        tls.Write(h, 0, h.Length);
                        tls.Write(bytes, 0, bytes.Length);
                        tls.Flush();
                        string reply;
                        using (var sr = new StreamReader(tls, Encoding.UTF8)) reply = sr.ReadToEnd();
                        var m = Regex.Match(reply, @"^HTTP/1\.[01] (\d{3})");
                        if (m.Success) result.Status = int.Parse(m.Groups[1].Value);
                        int split = reply.IndexOf(Crlf + Crlf, StringComparison.Ordinal);
                        if (split >= 0) result.Body = reply.Substring(split + 4);
                    }
                }
            }
            catch (Exception) { }
            return result;
        }

        // Off the UI thread; failures wait for the next start
        public static void SendAll(string url, Action<int, int> done)
        {
            if (url == null || Interlocked.Exchange(ref sending, 1) == 1) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int sent = 0, kept = 0;
                bool viaDoh = false;
                try
                {
                    foreach (var path in Pending())
                    {
                        var r = Read(path);
                        if (r == null) { try { File.Delete(path); } catch (Exception) { } continue; }
                        WebResult res;
                        res = Post(url, Encode(r), ref viaDoh);
                        if (res.Ok) { try { File.Delete(path); } catch (Exception) { } sent++; continue; }
                        int tries = Int(r, "tries") + 1;
                        lock (gate)
                        {
                            if (tries >= MaxTries) { try { File.Delete(path); } catch (Exception) { } }
                            else { r["tries"] = tries; try { Write(path, r); } catch (Exception) { } kept++; }
                        }
                        Log.Write("report: send http " + res.Status);
                    }
                }
                finally { Interlocked.Exchange(ref sending, 0); }
                if (sent + kept > 0) Log.Write("report: sent " + sent + ", kept " + kept);
                if (done != null) done(sent, kept);
            });
        }

        // TYG_FAULT=error|hang|crash, test copies only
        internal static void Fault(System.Windows.Forms.Control owner)
        {
            if (!Settings.TestMode) return;
            string f = Environment.GetEnvironmentVariable("TYG_FAULT");
            if (f == "error")
                owner.BeginInvoke(new Action(delegate { throw new InvalidOperationException(@"TYG_FAULT test error in C:\Users\" + Environment.UserName + @"\Documents\secret.txt"); }));
            else if (f == "hang")
                owner.BeginInvoke(new Action(delegate { Thread.Sleep(HangWatch.ThresholdMs + 4000); }));
            else if (f == "crash")
                new Thread(delegate () { throw new ApplicationException("TYG_FAULT test crash"); }) { IsBackground = true }.Start();
        }
    }

    // Pings the UI thread; quiet past the threshold is a hang
    sealed class HangWatch
    {
        public const int ThresholdMs = 8000;
        readonly System.Windows.Forms.Control owner;
        readonly Thread ui;
        readonly Stopwatch clock = Stopwatch.StartNew();
        long answered;
        int waiting;
        volatile bool stop;

        // Built on the UI thread
        public HangWatch(System.Windows.Forms.Control owner)
        {
            this.owner = owner;
            ui = Thread.CurrentThread;
        }

        public void Start()
        {
            Interlocked.Exchange(ref answered, clock.ElapsedMilliseconds);
            new Thread(Run) { IsBackground = true, Name = "Tyg hang watch", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void Stop() { stop = true; }

        void Pong()
        {
            Interlocked.Exchange(ref answered, clock.ElapsedMilliseconds);
            Interlocked.Exchange(ref waiting, 0);
        }

        void Run()
        {
            long lastLoop = clock.ElapsedMilliseconds, began = 0;
            bool reported = false;
            while (!stop)
            {
                Thread.Sleep(1000);
                long now = clock.ElapsedMilliseconds;
                // Sleep, hibernate, or a starved machine: not the island's fault
                if (now - lastLoop > 3000) Interlocked.Exchange(ref answered, now);
                lastLoop = now;
                if (Interlocked.CompareExchange(ref waiting, 1, 0) == 0)
                {
                    try { owner.BeginInvoke(new Action(Pong)); }
                    catch (Exception) { return; }
                }
                long quiet = now - Interlocked.Read(ref answered);
                if (Quiet(quiet, reported, Debugger.IsAttached))
                {
                    reported = true;
                    began = now - quiet;
                    var stack = Capture(ui);
                    Log.Write("hang: island quiet " + (quiet / 1000) + " s");
                    Reports.Hang(stack, quiet / 1000.0);
                }
                else if (reported && quiet < ThresholdMs)
                {
                    reported = false;
                    Log.Write("hang ended after " + ((now - began) / 1000) + " s");
                }
            }
        }

        internal static bool Quiet(long quietMs, bool reported, bool debugger)
        {
            return quietMs >= ThresholdMs && !reported && !debugger;
        }

        // Suspend just long enough to read the stack; a rescuer resumes no matter what
#pragma warning disable 618
        internal static StackTrace Capture(Thread t)
        {
            StackTrace result = null;
            var done = new ManualResetEvent(false);
            var rescue = new Thread(delegate ()
            {
                if (!done.WaitOne(1500)) try { t.Resume(); } catch (Exception) { }
            }) { IsBackground = true };
            rescue.Start();
            bool held = false;
            try
            {
                t.Suspend();
                held = true;
                result = new StackTrace(t, false);
            }
            catch (Exception) { }
            finally
            {
                if (held) try { t.Resume(); } catch (Exception) { }
                done.Set();
            }
            return result;
        }
#pragma warning restore 618
    }
}
