using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Bonfire
{
    /// <summary>
    /// “AI 干完了什么”：读 Claude Code 和 Codex 自己写在本机的会话记录，
    /// 看每个会话在你离开期间走到了哪一步。只读，只看文件末尾，不联网。
    /// </summary>
    static class Agents
    {
        const double Fresh = 180;              // 记录文件 3 分钟内还在长，算还在干
        static readonly Regex Kind = new Regex("\"type\":\\s?\"(assistant|user|custom-title|ai-title)\"", RegexOptions.Compiled);

        public static List<Agent> Run(string home, DateTime from, DateTime to, DateTime now)
        {
            var all = new List<Agent>();
            foreach (var f in Recent(ClaudeFiles(home), from)) try { var a = Claude(f, now); if (a != null) all.Add(a); } catch { }
            try
            {
                var names = CodexNames(home);
                foreach (var f in Recent(CodexFiles(home), from)) try { var a = Codex(f, names, now); if (a != null) all.Add(a); } catch { }
            }
            catch { }
            long lo = Tm.Ms(from), hi = Tm.Ms(to);
            return all.Where(a => a.at > lo && a.at <= hi).OrderBy(a => Array.IndexOf(Order, a.state)).ThenByDescending(a => a.at).Take(8).ToList();
        }
        static readonly string[] Order = { "ask", "error", "stuck", "done", "busy" };

        static IEnumerable<FileInfo> Recent(IEnumerable<FileInfo> fs, DateTime from) { return fs.Where(f => f.LastWriteTime > from).OrderByDescending(f => f.LastWriteTime).Take(20); }

        static List<FileInfo> ClaudeFiles(string home)
        {
            var l = new List<FileInfo>(); var root = new DirectoryInfo(Native.Long(Path.Combine(home, ".claude", "projects")));
            if (!root.Exists) return l;
            foreach (var d in root.EnumerateDirectories()) try { l.AddRange(d.EnumerateFiles("*.jsonl")); } catch { }
            return l;
        }
        static List<FileInfo> CodexFiles(string home)
        {
            var root = new DirectoryInfo(Native.Long(Path.Combine(home, ".codex", "sessions")));
            return root.Exists ? root.EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories).Where(f => f.Name.EndsWith(".jsonl")).ToList() : new List<FileInfo>();
        }

        /// <summary>工作区文件夹（形如 scratch-2026-01-02-ab12cd）对应的会话标题。</summary>
        public static string TitleOf(string home, string cwd)
        {
            try
            {
                var d = new DirectoryInfo(Native.Long(Path.Combine(home, ".claude", "projects", Regex.Replace(cwd, "[^A-Za-z0-9]", "-"))));
                if (!d.Exists) return null;
                var f = d.EnumerateFiles("*.jsonl").OrderByDescending(x => x.LastWriteTime).FirstOrDefault(); if (f == null) return null;
                var a = Claude(f, DateTime.Now); return a == null ? null : a.title;
            }
            catch { return null; }
        }

        // —— 读文件末尾 ——
        static List<string> Tail(FileInfo f, long bytes, out bool whole)
        {
            using (var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                whole = s.Length <= bytes; if (!whole) s.Seek(-bytes, SeekOrigin.End);
                using (var r = new StreamReader(s, Encoding.UTF8))
                {
                    var l = r.ReadToEnd().Split('\n').ToList();
                    if (!whole && l.Count > 0) l.RemoveAt(0);          // 第一行多半只剩半截
                    return l;
                }
            }
        }
        static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object> ?? new Dictionary<string, object>(); }
        static object Get(Dictionary<string, object> d, string k) { object v; return d.TryGetValue(k, out v) ? v : null; }
        static string Str(Dictionary<string, object> d, string k) { return Get(d, k) as string; }
        static bool Yes(Dictionary<string, object> d, string k) { return Get(d, k) is bool && (bool)Get(d, k); }
        static IEnumerable<Dictionary<string, object>> List(object o) { var e = o as System.Collections.IEnumerable; return e == null || o is string ? new Dictionary<string, object>[0] : e.Cast<object>().Select(Obj); }
        static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = 100000000, RecursionLimit = 200 }; }
        static DateTime Time(string s) { DateTime t; return DateTime.TryParse(s, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out t) ? t : DateTime.MinValue; }

        static Agent Claude(FileInfo f, DateTime now)
        {
            for (long size = 256 * 1024; ; size *= 4)
            {
                bool whole; var a = Claude(Tail(f, size, out whole), f.LastWriteTime, now);
                if (a != null && (a.title != null || whole || size > 6000000)) { a.id = Path.GetFileNameWithoutExtension(f.Name); a.title = a.title ?? Folder(a.cwd) ?? "未命名会话"; return a; }
                if (whole || size > 6000000) return null;
            }
        }

        /// <summary>从后往前看：最后一条主线消息决定状态，再往前找一句能说明进展的话。</summary>
        static Agent Claude(List<string> lines, DateTime written, DateTime now)
        {
            var js = Js(); Agent a = null; string title = null; int looked = 0; bool needText = false;
            for (int i = lines.Count - 1; i >= 0 && (a == null || title == null || needText); i--)
            {
                var line = lines[i]; if (line.Length < 10) continue;
                var k = Kind.Match(line); if (!k.Success) continue;
                if (a != null && !needText && line.IndexOf("-title\"", StringComparison.Ordinal) < 0) continue;
                Dictionary<string, object> d; try { d = js.Deserialize<Dictionary<string, object>>(line); } catch { continue; }
                var type = Str(d, "type");
                if (type == "custom-title" || type == "ai-title") { title = title ?? Str(d, "customTitle") ?? Str(d, "aiTitle"); continue; }
                if ((type != "assistant" && type != "user") || Yes(d, "isSidechain") || Yes(d, "isMeta")) continue;
                var m = Obj(Get(d, "message")); var content = Get(m, "content"); var blocks = List(content).ToList();
                if (a != null)
                {
                    if (type == "assistant") foreach (var b in blocks) if (Str(b, "type") == "text") { a.text = Snip(Str(b, "text")); needText = false; }
                    if (++looked > 40 || (type == "user" && content is string)) needText = false;
                    continue;
                }
                a = new Agent { app = Str(d, "entrypoint") == "cli" ? "Claude Code" : "Claude", cwd = Str(d, "cwd") }; bool busy = (now - written).TotalSeconds < Fresh;
                var at = Time(Str(d, "timestamp")); a.at = Tm.Ms(at == DateTime.MinValue ? written : at.ToLocalTime());
                var text = string.Join("\n", blocks.Where(b => Str(b, "type") == "text").Select(b => Str(b, "text")));
                if (type == "assistant")
                {
                    var tool = blocks.LastOrDefault(b => Str(b, "type") == "tool_use");
                    if (Yes(d, "isApiErrorMessage")) { a.state = "error"; a.text = Snip(text); }
                    else if (tool == null)
                    {
                        var stop = Str(m, "stop_reason"); bool ended = stop == null ? !busy && text.Length > 0 : stop != "tool_use";
                        a.state = ended ? "done" : busy ? "busy" : "stuck"; a.text = Snip(text); needText = !ended && a.text == null;
                    }
                    else if (Str(tool, "name") == "AskUserQuestion" || Str(tool, "name") == "ExitPlanMode")
                    {
                        a.state = "ask"; var q = List(Get(Obj(Get(tool, "input")), "questions")).FirstOrDefault(); a.text = q != null ? Snip(Str(q, "question")) : "计划写好了，等你过目";
                    }
                    else { a.state = busy ? "busy" : "stuck"; needText = true; }
                }
                else
                {
                    if ((content as string ?? text).Contains("[Request interrupted")) return null;      // 你自己按停的，不用提醒
                    a.state = busy ? "busy" : "stuck"; needText = !(content is string);
                }
            }
            if (a != null) a.title = title;
            return a;
        }

        static Dictionary<string, string> CodexNames(string home)
        {
            var map = new Dictionary<string, string>(); var p = Path.Combine(home, ".codex", "session_index.jsonl"); if (!File.Exists(p)) return map;
            string all; using (var r = new StreamReader(new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) all = r.ReadToEnd();
            var js = Js(); foreach (var l in all.Split('\n')) try { var d = js.Deserialize<Dictionary<string, object>>(l); if (d != null && Str(d, "id") != null) map[Str(d, "id")] = Str(d, "thread_name"); } catch { }
            return map;
        }

        static Agent Codex(FileInfo f, Dictionary<string, string> names, DateTime now)
        {
            var js = Js(); Dictionary<string, object> head;
            using (var r = new StreamReader(new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) head = Obj(Get(Obj(js.DeserializeObject(r.ReadLine() ?? "{}")), "payload"));
            if (Get(head, "source") != null && !(Get(head, "source") is string)) return null;       // 子代理，不单独汇报
            string id = Str(head, "id"), name; names.TryGetValue(id ?? "", out name);
            var a = new Agent { id = id, app = "Codex", cwd = Str(head, "cwd") }; a.title = !string.IsNullOrWhiteSpace(name) ? name : Folder(a.cwd) ?? "未命名会话";
            for (long size = 256 * 1024; ; size *= 4)
            {
                bool whole; var lines = Tail(f, size, out whole); string said = null;
                for (int i = lines.Count - 1; i >= 0; i--)
                {
                    if (lines[i].IndexOf("\"event_msg\"", StringComparison.Ordinal) < 0) continue;
                    Dictionary<string, object> d; try { d = Obj(js.DeserializeObject(lines[i])); } catch { continue; }
                    var p = Obj(Get(d, "payload")); var t = Str(p, "type");
                    if (t == "agent_message") { said = said ?? Str(p, "message"); if (a.state == "done") { a.text = Snip(said); return a; } }
                    if (a.state == "done" && t == "task_started") return a;      // 这一轮从头到尾没说话
                    if (a.state == null && t == "turn_aborted") return null;
                    if (a.state != null || (t != "task_complete" && t != "task_started")) continue;
                    bool busy = (now - f.LastWriteTime).TotalSeconds < Fresh;
                    a.state = t == "task_complete" ? "done" : busy ? "busy" : "stuck"; a.text = Snip(Str(p, "last_agent_message") ?? said);
                    var at = Time(Str(d, "timestamp")); a.at = Tm.Ms(t == "task_started" || at == DateTime.MinValue ? f.LastWriteTime : at.ToLocalTime());
                    if (a.state != "done" || a.text != null) return a;           // 做完了却没附最后一句，往前再找一条
                }
                if (a.state != null) return a;
                if (whole || size > 6000000) return null;
            }
        }

        static string Folder(string cwd) { return string.IsNullOrEmpty(cwd) ? null : Path.GetFileName(cwd.TrimEnd('\\', '/')); }

        /// <summary>从一大段 Markdown 里取出第一句人话。</summary>
        public static string Snip(string md)
        {
            if (string.IsNullOrWhiteSpace(md)) return null;
            md = Regex.Replace(md, "```.*?(```|$)", "", RegexOptions.Singleline);
            var b = new StringBuilder();
            foreach (var raw in md.Split('\n'))
            {
                var l = raw.Trim(); if (l.Length == 0 || l.StartsWith("|") || Regex.IsMatch(l, "^[-*_=]{3,}$")) continue;
                l = Regex.Replace(l, @"!?\[([^\]]*)\]\([^)]*\)", "$1"); l = Regex.Replace(l, @"^(#+|>|[-*+]|\d+[.)])\s+", ""); l = l.Replace("**", "").Replace("`", "").Trim();
                if (l.Length == 0) continue;
                if (b.Length > 0) b.Append("　"); b.Append(l); if (b.Length >= 16) break;
            }
            return b.Length == 0 ? null : b.Length > 90 ? b.ToString(0, 90) + "…" : b.ToString();
        }
    }

    /// <summary>你不在的时候发生的事：AI 的进展，加上被改动的项目。</summary>
    class News
    {
        public List<Agent> Agents = new List<Agent>(); public List<Change> Changes = new List<Change>();
        /// <summary>值不值得为它再弹一次卡片。</summary>
        public bool Worth { get { return Agents.Any(a => a.state != "busy") || (Agents.Count == 0 && Changes.Count > 0); } }

        public static News Scan(Config cfg, DateTime from, DateTime to)
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); var n = new News();
            var ai = cfg.aiSessions ? System.Threading.Tasks.Task.Run(() => Bonfire.Agents.Run(home, from, to, DateTime.Now)) : null;
            var roots = cfg.watchFolders.Count > 0 ? cfg.watchFolders.Where(Directory.Exists).ToList() : AwayScan.DefaultRoots();
            n.Changes = AwayScan.Run(roots, from, to, 8000);
            if (ai != null) { n.Agents = ai.Result; n.Join(home); }
            return n;
        }

        /// <summary>把改动记到对应的会话头上；没有对上的工作区，换成会话标题。</summary>
        public void Join(string home)
        {
            foreach (var c in Changes.ToList())
            {
                var a = Agents.Where(x => Under(c.dir, x.cwd, home)).OrderByDescending(x => x.cwd.Length).ThenByDescending(x => x.at).FirstOrDefault();
                if (a != null) { a.files += c.files; Changes.Remove(c); continue; }
                var m = Regex.Match(c.dir, @"^(.*\\scratch-\d{4}-\d\d-\d\d-\w+)(\\|$)"); if (!m.Success) continue;
                var t = Bonfire.Agents.TitleOf(home, m.Groups[1].Value); if (t != null) c.name = t;
            }
        }
        static bool Under(string dir, string cwd, string home)
        {
            if (string.IsNullOrEmpty(cwd)) return false; cwd = cwd.TrimEnd('\\', '/').Replace('/', '\\');
            if (cwd.Length <= 3 || (home + "\\").StartsWith(cwd + "\\", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetDirectoryName(cwd), home, StringComparison.OrdinalIgnoreCase)) return false;   // 整个用户目录、桌面，不算某个会话的地盘
            return (dir + "\\").StartsWith(cwd + "\\", StringComparison.OrdinalIgnoreCase);
        }
    }
}
