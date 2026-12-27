using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace Bonfire
{
    /// <summary>桌面上的一个窗口：是什么、在哪、什么状态。</summary>
    public class DeskWin : SaveItem
    {
        public int x { get; set; }
        public int y { get; set; }
        public int w { get; set; }
        public int h { get; set; }
        /// <summary>0 普通 / 1 最大化 / 2 最小化</summary>
        public int state { get; set; }
    }

    /// <summary>desk.json：此刻的整个桌面，持续更新。关机或断电后，下次登录靠它恢复。</summary>
    public class Desktop
    {
        public long at { get; set; }
        public long logon { get; set; }       // 属于哪一次登录。变了就说明重启或注销过
        public bool ended { get; set; }       // 正常关机
        public List<DeskWin> wins { get; set; }
        public Desktop() { wins = new List<DeskWin>(); }
    }

    /// <summary>全局存档：把整个桌面记下来，再照原样摆回去。</summary>
    static class Desk
    {
        static readonly Dictionary<string, DeskWin> cache = new Dictionary<string, DeskWin>();
        // 这些窗口的内容全在运行状态里，重新打开程序也只是个空壳
        static readonly HashSet<string> Hollow = new HashSet<string> { "python", "pythonw", "py", "node", "java", "javaw", "cmd", "conhost", "wscript", "cscript", "msiexec", "mmc", "regedit" };
        static readonly Regex Once = new Regex(@"\\(Temp|Downloads|下载)\\|setup|install|unins|update", RegexOptions.IgnoreCase);
        static readonly Regex Platform = new Regex(@"\\(WeGame|Steam|Riot Games|Epic Games|Battle\.net)\\", RegexOptions.IgnoreCase);      // 游戏平台的附属窗口
        static readonly Regex Secret = new Regex("InPrivate|Incognito|无痕|隐私浏览", RegexOptions.IgnoreCase);

        /// <summary>按从前到后的顺序列出所有正经窗口。不碰游戏进程，不记聊天标题和无痕窗口。</summary>
        public static List<DeskWin> Capture(Classifier cls)
        {
            var l = new List<DeskWin>(); var procs = Native.Processes(); Dictionary<long, string> folders = null; var live = new HashSet<string>();
            lock (cache)
            {
                foreach (var t in Native.TopWindows())
                {
                    string proc; if (!procs.TryGetValue(t.Pid, out proc) || t.Pid == Me) continue;
                    var cat = cls.Classify(proc, t.Title, t.Class); string title = t.Title;
                    if (cat == Cat.Private && Classifier.IsBrowser(proc) && !Secret.IsMatch(title)) { cat = Cat.Work; title = ""; }      // 正停在密码页的普通窗口：记有这个窗口，不记标题
                    if (cat != Cat.Work && cat != Cat.Video && cat != Cat.Chat) continue;
                    if (cat == Cat.Chat) title = "";
                    if (proc != "explorer" && Native.CoversScreen(t.H) && cls.MightBeGame(proc)) continue;
                    string path = null;
                    if (proc == "explorer") { folders = folders ?? Resolver.ExplorerPaths(); if (!folders.TryGetValue(t.H.ToInt64(), out path) || path == null) continue; }

                    var key = t.H + "|" + t.Pid + "|" + title + "|" + path; live.Add(key); DeskWin known;
                    if (!cache.TryGetValue(key, out known)) cache[key] = known = Identify(proc, title, path, t);
                    if (known.kind == "skip") continue;
                    var d = (DeskWin)known.Copy(); d.x = t.R.L; d.y = t.R.T; d.w = t.R.R - t.R.L; d.h = t.R.B - t.R.T; d.state = t.State; l.Add(d);
                }
                foreach (var k in cache.Keys.Where(k => !live.Contains(k)).ToList()) cache.Remove(k);
            }
            return l;
        }
        static readonly int Me = System.Diagnostics.Process.GetCurrentProcess().Id;

        static DeskWin Identify(string proc, string title, string path, Native.Top t)
        {
            string main = "", ctx = ""; if (title.Length > 0) Classifier.Clean(proc, title, out main, out ctx);
            var d = new DeskWin { proc = proc, title = main, context = ctx, path = path, hwnd = t.H.ToInt64(), pid = t.Pid };
            Resolver.Fill(d);
            if (d.exe != null && Platform.IsMatch(d.exe)) d.kind = "skip";
            else if (Classifier.IsBrowser(proc)) d.kind = d.exe != null ? "browser" : "none";
            else if (Hollow.Contains(proc)) d.kind = "none";
            else if (d.kind == "app" && d.aumid == null && Once.IsMatch(d.exe)) d.kind = "none";      // 安装包之类，不替你再开一次
            else if (d.kind == "none" && proc != "explorer" && d.exe != null) { d.kind = "app"; d.aumid = Native.Aumid(d.pid); }
            return d;
        }

        public static string Name(SaveItem i) { return string.IsNullOrEmpty(i.title) ? i.app : i.title; }

        /// <summary>“Edge、文件夹 ×2、VS Code”</summary>
        public static string Summary(List<DeskWin> l) { return string.Join("、", l.GroupBy(x => x.app).Select(g => g.Key + (g.Count() > 1 ? " ×" + g.Count() : ""))); }

        // —— 恢复 ——
        public class Result
        {
            public int Back; public List<DeskWin> Missing = new List<DeskWin>();
            public string Text
            {
                get
                {
                    var s = Back > 0 ? "桌面恢复好了，" + Back + " 个窗口" : "没有能恢复的窗口";
                    return Missing.Count == 0 ? s : s + "。没恢复的：" + string.Join("、", Missing.Select(m => m.app).Distinct().Take(4));
                }
            }
        }

        /// <summary>同一个目标只启动一次。返回 null 表示没法替你打开。</summary>
        static string Target(DeskWin d)
        {
            switch (d.kind) { case "folder": case "file": case "vscode": case "unity": return d.kind + "|" + d.path; case "app": case "browser": return d.proc; default: return null; }
        }
        static bool Single(DeskWin d) { return d.kind == "app" || d.kind == "browser"; }

        /// <summary>已经开着、不用再启动的有哪些。</summary>
        public static List<DeskWin> Absent(List<DeskWin> want) { var now = Live(); var used = new HashSet<IntPtr>(); return want.Where(d => Target(d) != null && Match(d, now, used, true) == null).ToList(); }

        class Seen { public Native.Top T; public string Proc, Path; }
        static List<Seen> Live()
        {
            var procs = Native.Processes(); Dictionary<long, string> f = null; var l = new List<Seen>();
            foreach (var t in Native.TopWindows())
            {
                string p; if (!procs.TryGetValue(t.Pid, out p) || t.Pid == Me) continue; var s = new Seen { T = t, Proc = p };
                if (p == "explorer") { f = f ?? Resolver.ExplorerPaths(); f.TryGetValue(t.H.ToInt64(), out s.Path); }
                l.Add(s);
            }
            return l;
        }

        /// <param name="loose">标题对不上时，同一个程序的任意窗口也算（聊天软件、浏览器的标题总在变）</param>
        static Seen Match(DeskWin d, List<Seen> now, HashSet<IntPtr> used, bool loose)
        {
            Func<Seen, bool> free = s => s.Proc == d.proc && !used.Contains(s.T.H); Seen r;
            if (d.kind == "folder") r = now.FirstOrDefault(s => free(s) && string.Equals(s.Path, d.path, StringComparison.OrdinalIgnoreCase));
            else
            {
                var want = d.kind == "vscode" || d.kind == "unity" ? (string.IsNullOrEmpty(d.context) ? d.title : d.context) : d.title;
                r = string.IsNullOrEmpty(want) ? null : now.FirstOrDefault(s => free(s) && s.T.Title.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
                if (r == null && loose && Single(d)) r = now.FirstOrDefault(s => free(s) && (s.T.State == 2 || (s.T.R.R - s.T.R.L >= 300 && s.T.R.B - s.T.R.T >= 200)));
            }
            if (r != null) used.Add(r.T.H);
            return r;
        }

        /// <summary>缺的打开，然后把每个窗口放回原来的位置、大小和前后顺序。在 STA 线程上调用。</summary>
        public static Result Restore(List<DeskWin> want, Action<SaveItem> launch = null)
        {
            var res = new Result(); var t0 = DateTime.Now; launch = launch ?? (i => Resolver.Launch(i));
            var used = new HashSet<IntPtr>(); var now = Live(); var started = new HashSet<string>(); var wait = new List<DeskWin>();
            foreach (var d in Enumerable.Reverse(want))
            {
                var key = Target(d); if (key == null) { res.Missing.Add(d); continue; }
                wait.Insert(0, d);
                if (Match(d, now, used, true) != null || !started.Add(key)) continue;
                if (Single(d) && now.Any(s => s.Proc == d.proc)) continue;       // 程序开着，只是窗口数对不上，不重复启动
                try { launch(d); } catch { res.Missing.Add(d); wait.Remove(d); }
                Thread.Sleep(200);
            }

            var placed = new Dictionary<DeskWin, IntPtr>(); var first = new Dictionary<IntPtr, DateTime>(); used.Clear();
            double limit = want.Any(d => d.kind == "unity") ? 180 : 30;
            while (wait.Count > 0 && (DateTime.Now - t0).TotalSeconds < limit)
            {
                now = Live(); foreach (var s in now) if (!first.ContainsKey(s.T.H)) first[s.T.H] = DateTime.Now;
                // 启动画面一闪就没：窗口待满 1.2 秒才认；认过的又消失了，就重新等
                foreach (var p in placed.Where(p => !Native.IsWindow(p.Value)).ToList()) { placed.Remove(p.Key); used.Remove(p.Value); wait.Add(p.Key); }
                var steady = now.Where(s => (DateTime.Now - first[s.T.H]).TotalSeconds > 1.2).ToList();
                foreach (var loose in new[] { false, true })      // 先按标题对号入座，剩下的再按程序认领
                    foreach (var d in wait.ToList()) { var m = Match(d, steady, used, loose); if (m == null) continue; placed[d] = m.T.H; wait.Remove(d); Native.Place(m.T.H, d.x, d.y, d.w, d.h, d.state); }
                if (wait.Count > 0 && wait.All(d => Single(d) && now.Any(s => s.Proc == d.proc)) && (DateTime.Now - t0).TotalSeconds > 12) break;      // 程序都在了，只是窗口比当时少
                Thread.Sleep(wait.Count > 0 ? 400 : 1500);
            }
            // 有些程序启动后会自己再挪一次，等它们安顿好再摆一遍；这时你已经在用电脑了就不动
            if (Native.IdleSeconds() > (DateTime.Now - t0).TotalSeconds - 1.5)
            {
                foreach (var d in Enumerable.Reverse(want)) { IntPtr h; if (placed.TryGetValue(d, out h) && Native.IsWindow(h)) { Native.Place(h, d.x, d.y, d.w, d.h, d.state); if (d.state != 2) Native.ToFront(h); } }
                var top = want.FirstOrDefault(d => d.state != 2 && placed.ContainsKey(d)); if (top != null) Native.Focus(placed[top]);
            }
            res.Back = placed.Count; res.Missing.AddRange(wait.Where(d => !now.Any(s => s.Proc == d.proc)));
            return res;
        }
    }
}
