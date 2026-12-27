using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Bonfire
{
    /// <summary>全部数据都是本机上的普通文件。没有数据库，没有网络。</summary>
    public class Store
    {
        public readonly string Dir;
        readonly string saves, history;
        readonly object gate = new object();
        static JavaScriptSerializer Js() { return new JavaScriptSerializer { MaxJsonLength = 50000000 }; }

        public Store(string dir)
        {
            Dir = dir; saves = Path.Combine(dir, "saves"); history = Path.Combine(dir, "history");
            Directory.CreateDirectory(saves); Directory.CreateDirectory(history);
        }

        string P(string name) { return Path.Combine(Dir, name); }
        public string ShotPath(SavePoint s) { return Path.Combine(saves, s.id + ".jpg"); }

        /// <summary>先写临时文件再替换，断电也不会留下半个存档。</summary>
        static void WriteSafe(string path, byte[] data)
        {
            var tmp = path + ".tmp";
            using (var f = new FileStream(tmp, FileMode.Create)) { f.Write(data, 0, data.Length); f.Flush(true); }
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
        static T Read<T>(string path) where T : class
        {
            try { return File.Exists(path) ? Js().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8)) : null; } catch { return null; }
        }

        public Config LoadConfig() { return Read<Config>(P("config.json")) ?? new Config(); }
        public void SaveConfig(Config c) { lock (gate) WriteSafe(P("config.json"), Encoding.UTF8.GetBytes(Pretty(Js().Serialize(c)))); }

        public static string NewId(long at) { return Tm.At(at).ToString("yyyyMMdd-HHmmss"); }

        public void Write(SavePoint s, byte[] shot)
        {
            lock (gate)
            {
                if (string.IsNullOrEmpty(s.id)) { var b = NewId(s.at); s.id = b; for (int i = 2; File.Exists(Path.Combine(saves, s.id + ".json")); i++) s.id = b + "-" + i; }
                if (shot != null) { WriteSafe(ShotPath(s), shot); s.shot = true; }
                WriteSafe(Path.Combine(saves, s.id + ".json"), Encoding.UTF8.GetBytes(Js().Serialize(s)));
            }
        }

        /// <summary>1.0 的存档标题没洗干净，读出来时补洗一遍。</summary>
        static SavePoint ReadSave(string f)
        {
            var s = Read<SavePoint>(f); if (s == null) return null;
            s.items = s.items ?? new List<SaveItem>(); s.changes = s.changes ?? new List<Change>(); s.agents = s.agents ?? new List<Agent>(); s.desk = s.desk ?? new List<DeskWin>();
            foreach (var i in s.items) i.title = Tidy(i.proc, i.title);
            if (s.items.Any(i => !Classifier.IsDull(i.title))) s.items.RemoveAll(i => Classifier.IsDull(i.title));
            return s;
        }
        static string Tidy(string proc, string title) { if (proc != "claude") return title; string m, c; Classifier.Clean(proc, title, out m, out c); return m; }

        public List<SavePoint> List()
        {
            lock (gate)
                return Directory.GetFiles(saves, "*.json").Select(ReadSave).Where(s => s != null && s.id != null).OrderByDescending(s => s.at).ToList();
        }
        public SavePoint Latest()
        {
            lock (gate)
                foreach (var f in Directory.GetFiles(saves, "*.json").OrderByDescending(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal)) { var s = ReadSave(f); if (s != null && s.id != null) return s; }
            return null;
        }
        public void Delete(SavePoint s)
        {
            lock (gate) { File.Delete(Path.Combine(saves, s.id + ".json")); File.Delete(ShotPath(s)); }
        }

        // —— 滚动档：每 3 分钟覆盖一次，蓝屏断电时靠它找回 ——
        public void WriteRolling(SavePoint s, byte[] shot)
        {
            lock (gate)
            {
                s.shot = shot != null;
                if (shot != null) WriteSafe(P("rolling.jpg"), shot); else File.Delete(P("rolling.jpg"));
                WriteSafe(P("rolling.json"), Encoding.UTF8.GetBytes(Js().Serialize(s)));
            }
        }
        public void ClearRolling() { lock (gate) { File.Delete(P("rolling.json")); File.Delete(P("rolling.jpg")); } }
        public SavePoint PromoteRolling()
        {
            var s = Read<SavePoint>(P("rolling.json"));
            if (s == null) return null;
            var latest = Latest();
            byte[] shot = s.shot && File.Exists(P("rolling.jpg")) ? File.ReadAllBytes(P("rolling.jpg")) : null;
            bool newer = latest == null || s.at > latest.at + 1000;
            if (newer) { s.reason = "crash"; s.id = null; s.shot = false; Write(s, shot); }
            ClearRolling();
            return newer ? s : null;
        }

        // —— 整个桌面：内容变了才写 ——
        string deskWas;
        public void WriteDesk(List<DeskWin> wins, long logon, bool ended)
        {
            var body = Js().Serialize(wins) + ended;
            lock (gate) { if (body == deskWas) return; deskWas = body; WriteSafe(P("desk.json"), Encoding.UTF8.GetBytes(Js().Serialize(new Desktop { at = Tm.Ms(DateTime.Now), logon = logon, ended = ended, wins = wins }))); }
        }
        public void ClearDesk() { lock (gate) { deskWas = null; File.Delete(P("desk.json")); } }

        /// <summary>上次登录留下的桌面，并进最近那份还没看过的存档；没有合适的就单独成一份。还是同一次登录则返回 null。</summary>
        public SavePoint AdoptDesk(long logon)
        {
            var d = Read<Desktop>(P("desk.json")); if (d == null || d.wins == null || d.wins.Count == 0 || d.logon == 0 || logon == 0 || Math.Abs(d.logon - logon) < 5000) return null;
            ClearDesk(); var last = Latest();
            if (last == null || last.returned > 0) last = new SavePoint { at = d.at, reason = d.ended ? "shutdown" : "crash" };
            last.desk = d.wins; Write(last, null); return last;
        }

        // —— 历史流水 ——
        public void Append(Segment g)
        {
            if (g.Seconds < 5 || (g.Cat != Cat.Work && g.Cat != Cat.Video) || Classifier.IsDull(g.Title)) return;
            var row = new HistoryRow { s = Tm.Ms(g.Start), e = Tm.Ms(g.End), p = g.Proc, t = g.Title, c = g.Context, f = g.Path };
            lock (gate) File.AppendAllText(Path.Combine(history, g.Start.ToString("yyyy-MM-dd") + ".jsonl"), Js().Serialize(row) + "\n", new UTF8Encoding(false));
        }

        public class Hit { public HistoryRow Row; public double Seconds; public int Times; }
        /// <summary>空格分隔的词全部命中才算；同一标题合并，按最近出现排序。</summary>
        public List<Hit> Search(string query, int max)
        {
            var words = query.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var hits = new Dictionary<string, Hit>();
            if (words.Length == 0) return new List<Hit>();
            string[] files; lock (gate) files = Directory.GetFiles(history, "*.jsonl").OrderByDescending(f => f).ToArray();
            var js = Js();
            foreach (var f in files)
            {
                string[] lines; try { lock (gate) lines = File.ReadAllLines(f, Encoding.UTF8); } catch { continue; }
                foreach (var line in lines)
                {
                    HistoryRow r; try { r = js.Deserialize<HistoryRow>(line); } catch { continue; }
                    if (r == null || r.t == null) continue; r.t = Tidy(r.p, r.t);
                    if (!Match(words, r.t, r.c, r.f, Classifier.AppName(r.p ?? "", null))) continue;
                    var key = r.p + "|" + r.t + "|" + r.c; Hit h;
                    if (!hits.TryGetValue(key, out h)) hits[key] = h = new Hit { Row = r };
                    h.Seconds += (r.e - r.s) / 1000.0; h.Times++; if (r.e > h.Row.e) h.Row = r;
                }
            }
            return hits.Values.OrderByDescending(h => h.Row.e).Take(max).ToList();
        }
        public static bool Match(string[] words, params string[] fields)
        {
            return words.All(w => fields.Any(x => x != null && x.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0));
        }
        public static bool Match(string[] words, SavePoint s)
        {
            var all = new List<string> { s.note, s.game };
            foreach (var i in s.items) { all.Add(i.title); all.Add(i.context); all.Add(i.app); }
            foreach (var c in s.changes) all.Add(c.name);
            foreach (var w in s.desk) { all.Add(w.title); all.Add(w.app); }
            foreach (var a in s.agents) { all.Add(a.title); all.Add(a.text); }
            return Match(words, all.ToArray());
        }

        public void Purge(int days)
        {
            var limit = DateTime.Now.AddDays(-days);
            foreach (var f in Directory.GetFiles(history, "*.jsonl")) { DateTime d; if (DateTime.TryParse(Path.GetFileNameWithoutExtension(f), out d) && d < limit) File.Delete(f); }
            foreach (var s in List().Where(s => Tm.At(s.at) < limit && string.IsNullOrEmpty(s.note))) Delete(s);
        }
        public void Wipe()
        {
            lock (gate) { foreach (var f in Directory.GetFiles(saves).Concat(Directory.GetFiles(history))) File.Delete(f); File.Delete(P("rolling.json")); File.Delete(P("rolling.jpg")); File.Delete(P("desk.json")); deskWas = null; }
        }
        public void Log(Exception e) { try { var p = P("error.log"); if (File.Exists(p) && new FileInfo(p).Length > 500000) File.Delete(p); File.AppendAllText(p, DateTime.Now + " " + e + "\r\n\r\n"); } catch { } }

        public static string Pretty(string json)
        {
            var b = new StringBuilder(); int ind = 0; bool str = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (str) { b.Append(c); if (c == '\\') b.Append(json[++i]); else if (c == '"') str = false; continue; }
                switch (c)
                {
                    case '"': str = true; b.Append(c); break;
                    case '{': case '[': if (json[i + 1] == '}' || json[i + 1] == ']') { b.Append(c).Append(json[++i]); break; } b.Append(c).Append("\r\n").Append(' ', ++ind * 2); break;
                    case '}': case ']': b.Append("\r\n").Append(' ', --ind * 2).Append(c); break;
                    case ',': b.Append(",\r\n").Append(' ', ind * 2); break;
                    case ':': b.Append(": "); break;
                    default: b.Append(c); break;
                }
            }
            return b.ToString();
        }
    }
}
