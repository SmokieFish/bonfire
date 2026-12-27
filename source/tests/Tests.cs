using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bonfire
{
    static class Tests
    {
        static int pass, fail;
        static void Is(bool ok, string what) { if (ok) pass++; else { fail++; Console.WriteLine("  失败  " + what); } }
        static void Eq(object a, object b, string what) { Is(Equals(a, b), what + "  得到 [" + a + "] 期望 [" + b + "]"); }

        class Sim
        {
            public Engine E; public DateTime T = new DateTime(2026, 12, 27, 14, 0, 0); public List<Ev> Evs = new List<Ev>(); public List<Segment> Hist = new List<Segment>();
            public Sim() { E = new Engine(new Config()); E.Closed = Hist.Add; }
            public Sim Run(double minutes, Cat c, string proc = "code", string title = "A.cs - proj - Visual Studio Code", double idle0 = 0, bool idling = false, bool locked = false, bool running = false, string game = null, bool lobby = false)
            {
                for (double t = 0; t < minutes * 60; t += 2)
                {
                    T = T.AddSeconds(2);
                    Evs.AddRange(E.Tick(new Sample { T = T, Cat = c, Proc = proc, Title = title, Idle = idling ? idle0 + t : 0, Locked = locked, GameRunning = running, LobbyOpen = lobby, Game = game, Hwnd = 1, Pid = 2 }));
                }
                return this;
            }
            public Sim Skip(double m) { T = T.AddMinutes(m); return this; }
            public string Log { get { return string.Join(",", Evs.Select(e => (e.IsSave ? "存:" : e.Again ? "又:" : "回:") + e.Reason)); } }
        }

        static void EngineTests()
        {
            var s = new Sim().Run(20, Cat.Work).Run(40, Cat.Game, "darksoulsiii", "黑暗之魂 III", running: true, game: "黑暗之魂 III").Run(1, Cat.Neutral, "explorer", "");
            Eq(s.Log, "存:game,回:game", "干活→游戏→退出"); Eq(s.Evs[0].Game, "黑暗之魂 III", "记住是哪个游戏");
            Is(Math.Abs(s.Evs[0].Work - 1200) < 5, "有效时长约 20 分钟"); Is(Math.Abs(s.Evs[1].Away.TotalMinutes - 40) < 1, "离开约 40 分钟");
            Eq(new Sim().Run(20, Cat.Work).Run(30, Cat.Game, running: true).Run(0.5, Cat.Work, running: true).Run(20, Cat.Game, running: true).Log, "存:game", "游戏中切出来 30 秒不打扰");
            Eq(new Sim().Run(20, Cat.Work).Run(30, Cat.Game, running: true).Run(2, Cat.Work, running: true).Log, "存:game,回:game", "游戏挂着、人已在干活");
            Eq(new Sim().Run(20, Cat.Work).Run(30, Cat.Game, running: true).Run(5, Cat.Launcher, "leagueclientux").Run(30, Cat.Game, running: true).Log, "存:game", "两局之间在大厅，不算回来");
            Eq(new Sim().Run(20, Cat.Work).Run(4, Cat.Game, running: true).Run(1, Cat.Work).Log, "存:game", "只玩了 4 分钟，存但不弹");
            Eq(new Sim().Run(1, Cat.Work).Run(30, Cat.Game, running: true).Run(1, Cat.Work).Log, "回:game", "只干了 1 分钟，不占档位");
            Eq(new Sim().Run(20, Cat.Work).Run(0.1, Cat.Game).Run(5, Cat.Work).Log, "", "误点游戏 6 秒不算");
            var i = new Sim().Run(20, Cat.Work).Run(35, Cat.Work, idling: true).Run(0.1, Cat.Work);
            Eq(i.Log, "存:idle,回:idle", "离开座位 35 分钟"); Is(Math.Abs((i.Evs[0].LeftAt - new DateTime(2026, 12, 27, 14, 20, 0)).TotalSeconds) < 6, "离开时刻回溯到最后一次输入");
            Is(i.Hist.All(h => h.End <= i.Evs[0].LeftAt || h.Start >= i.Evs[1].LeftAt.AddMinutes(34)), "发呆的时间不计入历史");
            Eq(new Sim().Run(20, Cat.Work).Run(12, Cat.Work, idling: true).Run(1, Cat.Work).Log, "存:idle", "离开 12 分钟，存但不弹");
            Eq(new Sim().Run(20, Cat.Work).Run(60, Cat.Video, "potplayermini64", "片", idling: true).Run(1, Cat.Work).Log, "", "看一小时电影不算离开");
            Eq(new Sim().Run(20, Cat.Work).Run(30, Cat.Game, running: true, idling: true).Run(0.2, Cat.Work).Log, "存:game,回:game", "手柄玩游戏没有键鼠输入");
            Eq(new Sim().Run(20, Cat.Work).Run(30, Cat.Neutral, "lockapp", "", locked: true).Run(1, Cat.Work).Log, "存:lock,回:lock", "锁屏再回来");
            Eq(new Sim().Run(20, Cat.Work).Skip(480).Run(1, Cat.Work).Log, "存:sleep,回:sleep", "电脑睡了一夜");
            Eq(new Sim().Run(20, Cat.Work).Run(15, Cat.Work, idling: true).Run(40, Cat.Game, running: true).Run(1, Cat.Work).Log, "存:idle,回:game", "离开后直接去玩，只提醒一次");
            var p = new Sim().Run(20, Cat.Work); p.E.Suspend(); p.Skip(60).Run(1, Cat.Work); Eq(p.Log, "", "暂停记录期间不产生存档");
            var pv = new Sim().Run(5, Cat.Private, "msedge", "x - InPrivate").Run(1, Cat.Work); Is(pv.Hist.Concat(pv.E.Segs).All(x => x.Title == "A.cs"), "无痕窗口不留痕迹");
            var ch = new Sim().Run(5, Cat.Chat, "wechat", "张三"); Is(ch.E.Segs.All(x => x.Title == ""), "聊天对象不留痕迹");
            var f = new Sim().Run(20, Cat.Work); var ev = f.E.Force(f.T, "manual"); Is(ev != null && ev.Segments.Count == 1, "手动存档"); f.Run(1, Cat.Work).Run(30, Cat.Game, running: true).Run(1, Cat.Work); Eq(f.Log, "回:game", "刚手动存过就不重复占档");
        }

        /// <summary>照着一次真实的晚上编排：干活、三局英雄联盟、两局之间切出来瞄几眼。</summary>
        static void EveningTests()
        {
            const string lol = "league of legends"; Func<Sim, double, Sim> match = (x, m) => x.Run(m, Cat.Game, lol, "", running: true, lobby: true, game: "英雄联盟"), lobby = (x, m) => x.Run(m, Cat.Launcher, "leagueclientux", "", lobby: true);
            var s = new Sim().Run(28, Cat.Work); lobby(s, 5); match(s, 12); s.Run(0.5, Cat.Work, "msedge", "资讯 - Microsoft Edge", lobby: true); lobby(s, 1); match(s, 18); s.Run(0.4, Cat.Work, "claude", "资料 — Claude", lobby: true); lobby(s, 0.3); s.Run(0.45, Cat.Work, "claude", "资料 — Claude", lobby: true); match(s, 24);
            Eq(s.Log, "存:game", "两局之间瞄几眼，一次都不打扰"); Is(s.Hist.Any(h => h.Title == "资讯") && s.Hist.Any(h => h.Title == "资料"), "但看过什么仍写进历史");
            s.Run(1.5, Cat.Work, "claude", "资料 — Claude", lobby: true); Eq(s.Log, "存:game,回:game", "客户端没关、人已经回来干活");
            var q = new Sim().Run(28, Cat.Work); match(q, 30); q.Run(0.1, Cat.Work); Eq(q.Log, "存:game,回:game", "客户端也关了，马上提醒");
            var a = new Sim().Run(20, Cat.Work).Run(25, Cat.Work, idling: true).Run(1, Cat.Work).Run(25, Cat.Work, idling: true).Run(1, Cat.Work); Eq(a.Log, "存:idle,回:idle,又:idle", "同一份存档半小时内不重复弹");
            a.Run(40, Cat.Work, idling: true).Run(1, Cat.Work); Eq(a.Evs.Last().Again, false, "隔了很久再回来，可以再提醒");
            var n = new Sim().Run(20, Cat.Work).Run(25, Cat.Work, idling: true).Run(10, Cat.Work).Run(25, Cat.Work, idling: true).Run(1, Cat.Work); Eq(n.Log, "存:idle,回:idle,存:idle,回:idle", "干了新的活，就是新的提要");
        }

        static void AgentTests(string dir)
        {
            var home = Path.Combine(dir, "home"); if (Directory.Exists(home)) Directory.Delete(Native.Long(Path.GetFullPath(home)), true);
            var now = DateTime.Now; var from = now.AddMinutes(-60); Func<double, string> ts = m => now.AddMinutes(-m).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
            Action<string, double, string[]> put = (f, age, lines) => { var x = Native.Long(Path.GetFullPath(Path.Combine(home, f))); Directory.CreateDirectory(Path.GetDirectoryName(x)); File.WriteAllText(x, string.Join("\n", lines) + "\n"); File.SetLastWriteTime(x, now.AddMinutes(-age)); };
            Func<double, string, string, string, string> msg = (m, type, stop, blocks) => "{\"type\":\"" + type + "\",\"isSidechain\":false,\"entrypoint\":\"claude-desktop\",\"cwd\":\"C:\\\\proj\\\\lab\",\"timestamp\":\"" + ts(m) + "\",\"message\":{\"stop_reason\":" + (stop == null ? "null" : "\"" + stop + "\"") + ",\"content\":[" + blocks + "]}}";
            Func<string, string> text = x => "{\"type\":\"text\",\"text\":\"" + x + "\"}", title = x => "{\"type\":\"custom-title\",\"customTitle\":\"" + x + "\"}"; var tool = "{\"type\":\"tool_use\",\"name\":\"Bash\",\"input\":{}}"; var res = "{\"type\":\"tool_result\",\"content\":\"ok\"}";
            var ask = "{\"type\":\"tool_use\",\"name\":\"AskUserQuestion\",\"input\":{\"questions\":[{\"question\":\"用哪个数据库？\"}]}}"; const string P = @".claude\projects\C--proj\";
            var pad = Enumerable.Repeat("{\"type\":\"api-request-blob\",\"x\":\"" + new string('a', 400000) + "\"}", 2).ToArray();
            put(P + "done.jsonl", 20, new[] { title("旧名字"), msg(25, "user", null, res), msg(20, "assistant", "end_turn", text("# 完成\\n\\n**超时时间**已改到 `0.7`，[报告](a.md)在这")), title("修登录") }.Concat(pad).ToArray());
            put(P + "ask.jsonl", 30, new[] { msg(30, "assistant", "tool_use", ask), title("选型") }); put(P + "stuck.jsonl", 40, new[] { title("跑测试"), msg(41, "assistant", null, text("我先跑一遍全部测试")), msg(40, "assistant", "tool_use", tool) });
            put(P + "busy.jsonl", 0.2, new[] { title("写文档"), msg(1, "assistant", "tool_use", tool), msg(0.2, "user", null, res) }); put(P + "old.jsonl", 90, new[] { title("早做完了"), msg(90, "assistant", "end_turn", text("x")) }); put(P + "seen.jsonl", 10, new[] { title("离开前就做完"), msg(70, "assistant", "end_turn", text("x")) });
            put(P + "stopped.jsonl", 15, new[] { title("自己按停的"), msg(15, "user", null, text("[Request interrupted by user]")) }); put(P + "bad.jsonl", 5, new[] { "{坏", "" }); put(P + new string('长', 120) + @"\skip.jsonl", 5, new[] { title("更深的不看"), msg(5, "assistant", "end_turn", text("x")) });
            put(@".claude\projects\" + new string('p', 200) + @"\" + new string('q', 60) + ".jsonl", 12, new[] { title("超长路径"), msg(12, "assistant", "end_turn", text("好了")) });
            Func<string, string, string> head = (id, src) => "{\"type\":\"session_meta\",\"payload\":{\"id\":\"" + id + "\",\"cwd\":\"C:\\\\proj\\\\web\",\"source\":" + src + "}}"; Func<double, string, string> ev = (m, body) => "{\"timestamp\":\"" + ts(m) + "\",\"type\":\"event_msg\",\"payload\":{" + body + "}}";
            put(@".codex\sessions\2026\12\27\rollout-1.jsonl", 8, new[] { head("c1", "\"vscode\""), ev(20, "\"type\":\"task_started\""), ev(8, "\"type\":\"task_complete\",\"last_agent_message\":\"页面改好了，刷新就能看到\"") }); put(@".codex\sessions\2026\12\27\rollout-2.jsonl", 7, new[] { head("c2", "{\"subagent\":\"x\"}"), ev(7, "\"type\":\"task_complete\",\"last_agent_message\":\"子代理\"") });
            put(@".codex\sessions\2026\12\27\rollout-3.jsonl", 45, new[] { head("c3", "\"vscode\""), ev(50, "\"type\":\"task_started\""), ev(46, "\"type\":\"agent_message\",\"message\":\"依赖已经升级完\""), ev(45, "\"type\":\"task_complete\",\"last_agent_message\":null") });
            put(@".codex\session_index.jsonl", 8, new[] { "{\"id\":\"c1\",\"thread_name\":\"改首页\"}", "{\"id\":\"c3\",\"thread_name\":\"升依赖\"}" });
            var l = Agents.Run(home, from, now, now); Eq(string.Join(",", l.Select(a => a.title + ":" + a.state)), "选型:ask,跑测试:stuck,改首页:done,超长路径:done,修登录:done,升依赖:done,写文档:busy", "认出每个会话走到哪一步，忽略看过的、按停的、子代理和坏文件");
            Func<string, Agent> g = t => l.FirstOrDefault(a => a.title == t) ?? new Agent(); Eq(g("修登录").text, "完成　超时时间已改到 0.7，报告在这", "摘出第一句人话"); Eq(g("选型").text, "用哪个数据库？", "带上它问的问题"); Eq(g("跑测试").text, "我先跑一遍全部测试", "停下前说的话"); Eq(g("改首页").text, "页面改好了，刷新就能看到", "Codex 最后一句"); Eq(g("升依赖").text, "依赖已经升级完", "没附最后一句就往前找"); Eq(g("改首页").app, "Codex", "来自 Codex");
            Eq(Agents.Run(Path.Combine(dir, "没有这个目录"), from, now, now).Count, 0, "没装这些工具也没事");

            var w = @"C:\U\ws\scratch-2026-12-27-ab12cd"; put(@".claude\projects\" + System.Text.RegularExpressions.Regex.Replace(w, "[^A-Za-z0-9]", "-") + @"\s.jsonl", 200, new[] { title("整理资料"), msg(200, "assistant", "end_turn", text("x")) });
            var n = new News { Agents = l, Changes = { new Change { dir = @"C:\proj\lab\src", files = 3 }, new Change { dir = w + @"\报告", name = "报告", files = 1 }, new Change { dir = @"D:\别处", name = "别处", files = 2 } } }; n.Join(home);
            Eq(l.Sum(a => a.files), 3, "改动记到对应会话头上"); Eq(string.Join(",", n.Changes.Select(c => c.name)), "整理资料,别处", "工作区显示会话标题，而不是一串编号"); Is(n.Worth && !new News { Agents = { new Agent { state = "busy" } } }.Worth && !new News().Worth, "没有新消息就不值得再弹");
            Eq(Agents.Snip("```\ncode\n```\n| a | b |\n---\n1. 先做这一步，再说别的事情也不迟"), "先做这一步，再说别的事情也不迟", "跳过代码和表格"); Eq(Agents.Snip("  "), null, "空的就是空的");
        }

        [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_open(byte[] f, out IntPtr db);
        [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr a, IntPtr b, IntPtr c);
        [System.Runtime.InteropServices.DllImport("winsqlite3")] static extern int sqlite3_close(IntPtr db);
        static void PageTests(string dir)
        {
            var root = Path.Combine(dir, "浏览器 数据"); if (Directory.Exists(root)) Directory.Delete(root, true); Directory.CreateDirectory(Path.Combine(root, "Default")); Directory.CreateDirectory(Path.Combine(root, "Profile 2")); Directory.CreateDirectory(Path.Combine(root, "Guest Profile"));
            var at = DateTime.Now.AddHours(-2); Func<double, long> tm = h => at.AddHours(h).ToFileTimeUtc() / 10; Func<string, byte[]> z = x => System.Text.Encoding.UTF8.GetBytes(x + "\0"); IntPtr db;
            Is(sqlite3_open(z(Path.Combine(root, "Default", "History")), out db) == 0, "建测试库"); Action<string, string, double> add = (u, t, h) => sqlite3_exec(db, z("INSERT INTO urls(url,title,last_visit_time) VALUES('" + u + "','" + t + "'," + tm(h) + ")"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            sqlite3_exec(db, z("CREATE TABLE urls(id INTEGER PRIMARY KEY,url TEXT,title TEXT,visit_count INTEGER,typed_count INTEGER,last_visit_time INTEGER,hidden INTEGER)"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            add("https://a.example/old", "报名表单", -30); add("https://a.example/form?id=1&x=中文", "报名表单", -0.1); add("https://b.example/", "(3) 网页排版 - 知乎", -1); add("file:///C:/Windows/notepad.exe", "本地文件", -0.1); add("https://c.example/", "太久以前", -24 * 9);
            sqlite3_exec(db, z("BEGIN EXCLUSIVE"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);      // 模拟浏览器开着、独占数据库
            Func<string, string, SaveItem> I = (p, t) => new SaveItem { proc = p, title = t, kind = "none" }; var l = new List<SaveItem> { I("msedge", "报名表单"), I("msedge", "网页排版 - 知乎"), I("msedge", "本地文件"), I("msedge", "太久以前"), I("msedge", "没有的"), I("claude", "报名表单") };
            var keep = Pages.Root; Pages.Root = p => root; Pages.On = false; Eq(Pages.Fill(l, at), 0, "没打开开关就不碰历史"); Pages.On = true; Eq(Pages.Fill(l, at), 2, "由标题找回网址，数据库被占用也行");
            Eq(l[0].url, "https://a.example/form?id=1&x=%E4%B8%AD%E6%96%87", "同名网页取离存档最近的那次"); Eq(l[1].url, "https://b.example/", "标题前的未读数不影响"); Is(l.Skip(2).All(x => x.url == null), "本地文件、太久的、别的程序都不认"); Eq(l[0].kind, "web", "变成可打开");
            Is(!new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(l[0]).Contains("a.example"), "网址不写进存档"); Is(Pages.Safe("javascript:alert(1)") == null && Pages.Safe("https://x.example/a\" --bad") == "https://x.example/a%22%20--bad", "危险网址进不来");
            Eq(Resolver.Check(l)[0], Resolver.State.CanReopen, "能重新打开"); sqlite3_exec(db, z("ROLLBACK"), IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); sqlite3_close(db); Pages.On = false; Pages.Root = keep; Is(!Directory.GetFiles(Path.Combine(root, "Default")).Any(f => !f.EndsWith("History") && !f.EndsWith("-journal")), "不留下副本");
        }

        static DeskWin W(string proc, string app, string title, string kind, string path = null, int x = 100, int y = 100, int w = 900, int h = 600, int state = 0) { return new DeskWin { proc = proc, app = app, title = title, kind = kind, path = path, x = x, y = y, w = w, h = h, state = state }; }
        static void DeskTests(string dir)
        {
            var d = Path.Combine(dir, "desk"); if (Directory.Exists(d)) Directory.Delete(d, true); var st = new Store(d); long now = Tm.Ms(DateTime.Now), on1 = now - 9000000, on2 = now - 60000; var l = new List<DeskWin> { W("code", "VS Code", "a.cs", "vscode", @"C:\p", -1200, 30, 800, 700, 1), W("wechat", "微信", "", "app") };
            Is(st.AdoptDesk(on1) == null, "从没记过就没有可恢复的"); st.WriteDesk(l, on1, false); Is(st.AdoptDesk(on1) == null && File.Exists(Path.Combine(d, "desk.json")), "同一次登录里重启篝火，不当成关机"); Is(st.AdoptDesk(0) == null, "取不到登录时刻就不乱猜");
            var a = st.AdoptDesk(on2); Is(a != null && a.reason == "crash" && a.desk.Count == 2 && a.desk[0].x == -1200 && a.desk[0].state == 1 && a.desk[0].path == @"C:\p" && a.desk[1].title == "", "断电后按最后一次记录恢复，位置和状态齐全"); Is(st.AdoptDesk(on2) == null, "只用一次");
            a.returned = now; st.Write(a, null); st.WriteDesk(l, on1, true); a = st.AdoptDesk(on2); Is(a.reason == "shutdown" && st.List().Count == 2, "上一份看过了，就单独成一份关机存档"); a.returned = 0; a.items.Add(new SaveItem { proc = "x", title = "主线", app = "x" }); st.Write(a, null);
            st.WriteDesk(new List<DeskWin> { l[1] }, on1, true); a = st.AdoptDesk(on2); Is(a.items.Count == 1 && a.desk.Count == 1 && st.List().Count == 2, "上一份还没看过，就把桌面并进去"); Eq(Desk.Summary(new List<DeskWin> { l[0], l[1], l[0] }), "VS Code ×2、微信", "一句话概括桌面"); Eq(Ui.Headline(new SavePoint { desk = l }), "整个桌面，2 个窗口", "没有主线时的标题");
            File.WriteAllText(Path.Combine(d, "config.json"), "{\"agreed\":true}"); Is(st.LoadConfig().wholeDesk && !st.LoadConfig().autoRestore, "升级后默认记桌面，但不自动恢复");
            var lo = Tm.At(Native.LogonMs()); Is(lo < DateTime.Now && lo > DateTime.Now.AddDays(-60), "登录时刻可信 " + lo); Is(Native.Args(System.Diagnostics.Process.GetCurrentProcess().Id).Contains(dir), "读得到启动参数");
        }

        static void RankTests()
        {
            var t = new DateTime(2026, 12, 27, 16, 0, 0);
            Func<double, double, string, string, string, Cat, Segment> S = (from, to, p, title, ctx, c) => new Segment { Start = t.AddMinutes(-from), End = t.AddMinutes(-to), Proc = p, Title = title, Context = ctx, Cat = c };
            var r = Ranker.Rank(new[] { S(120, 90, "wps", "旧文档.docx", "", Cat.Work), S(40, 20, "code", "Login.cs", "lab", Cat.Work), S(20, 12, "code", "Session.cs", "lab", Cat.Work), S(12, 4, "msedge", "教程_哔哩哔哩", "", Cat.Video), S(4, 1, "msedge", "网页排版", "", Cat.Work), S(1, 0.98, "explorer", "x", "", Cat.Work) }, t, 6);
            Eq(r[0].title, "Session.cs", "主线是最近的项目，并显示最后那个文件"); Eq(r[0].seconds, 1680.0, "同项目的文件合并计时"); Is(r.Single(x => x.last).title == "网页排版", "标出最后停在哪"); Is(r.All(x => x.title != "x"), "一闪而过的不算");
            Is(r.Any(x => x.title.Contains("教程")), "教程视频可上榜");
        }

        static void CleanTests()
        {
            Action<string, string, string, string> C = (p, raw, m, c) => { string a, b; Classifier.Clean(p, raw, out a, out b); Eq(a + "|" + b, m + "|" + c, raw); };
            C("code", "● Login.cs - demo-lab代码 - Visual Studio Code", "Login.cs", "demo-lab代码");
            C("code", "a - b.md - proj (工作区) - Visual Studio Code [管理员]", "a - b.md", "proj");
            C("code", "欢迎 - Visual Studio Code", "欢迎", "");
            C("msedge", "(3) 网页排版入门 - 知乎 和另外 12 个页面 - 个人 - Microsoft\u200b Edge", "网页排版入门 - 知乎", "");
            C("chrome", "GitHub - Google Chrome", "GitHub", "");
            C("devenv", "Game (正在运行) - Player.cpp* - Microsoft Visual Studio(管理员)", "Player.cpp", "Game");
            C("devenv", "Game - Microsoft Visual Studio", "Game", "");
            C("unity", "demo-lab - Main* - Windows, Mac, Linux - Unity 6.3 (6000.6.9f1) <DX12>", "Main", "demo-lab");
            C("wps", "说明书.docx - WPS Office", "说明书.docx", "");
            C("windowsterminal", "⠂ 修复登录", "修复登录", ""); C("windowsterminal", "✳ 修复登录", "修复登录", ""); C("notepad", "*笔记.txt - 记事本", "笔记.txt", "");

            C("claude", "资料 — Claude", "资料", ""); C("claude", "Claude", "Claude", ""); Is(Classifier.IsDull("Claude") && Classifier.IsDull("Microsoft Edge 加载项 - claude") && !Classifier.IsDull("Claude 使用笔记"), "光秃秃的程序名不算内容");
            var cl = new Classifier(new Config());
            Eq(cl.Classify("league of legends", "x", ""), Cat.Game, "英雄联盟"); Eq(cl.Classify("leagueclientux", "x", ""), Cat.Launcher, "客户端"); Eq(cl.Classify("wallpaper64", "x", ""), Cat.Neutral, "壁纸引擎不是游戏");
            Eq(cl.Classify("explorer", "Program Manager", "Progman"), Cat.Neutral, "桌面"); Eq(cl.Classify("explorer", "下载", "CabinetWClass"), Cat.Work, "文件夹"); Eq(cl.Classify("unity", "a - b - c - Unity 6", ""), Cat.Work, "Unity 编辑器是工作");
            Eq(cl.Classify("msedge", "[InPrivate] x", ""), Cat.Private, "无痕"); Eq(cl.Classify("msedge", "修改密码 - 某站", ""), Cat.Private, "密码页"); Eq(cl.Classify("msedge", "x_哔哩哔哩_bilibili", ""), Cat.Video, "B 站");
            var c2 = new Config(); c2.alsoGames.Add("foo"); c2.notGames.Add("cs2"); cl = new Classifier(c2); Eq(cl.Classify("foo", "x", ""), Cat.Game, "手动标记"); Eq(cl.Classify("cs2", "x", ""), Cat.Work, "手动取消");
        }

        static void StoreTests(string dir)
        {
            var d = Path.Combine(dir, "store"); if (Directory.Exists(d)) Directory.Delete(d, true); var st = new Store(d); var now = DateTime.Now;
            var a = new SavePoint { at = Tm.Ms(now.AddHours(-3)), reason = "game", note = "改阈值", items = { new SaveItem { title = "Login.cs", context = "demo-lab", app = "VS Code", proc = "code" } } }; st.Write(a, new byte[] { 1 });
            var b = new SavePoint { at = a.at, reason = "idle" }; st.Write(b, null); Is(a.id != b.id, "同一秒的两份存档不互相覆盖"); Eq(st.List().Count, 2, "读回两份");
            Is(st.List().Any(x => x.note == "改阈值" && x.items[0].title == "Login.cs" && x.shot), "内容完整"); Is(Store.Match(new[] { "lab", "阈值" }, a) && !Store.Match(new[] { "lab", "没有" }, a), "多词搜索");
            st.WriteRolling(new SavePoint { at = Tm.Ms(now), items = { new SaveItem { title = "断电前" } } }, null); var p = st.PromoteRolling(); Is(p != null && p.reason == "crash" && st.Latest().items[0].title == "断电前", "断电后找回滚动档"); Is(st.PromoteRolling() == null, "只找回一次");
            st.WriteRolling(new SavePoint { at = a.at - 99999 }, null); Is(st.PromoteRolling() == null, "过期的滚动档不冒充");
            for (int i = 0; i < 3; i++) st.Append(new Segment { Start = now.AddMinutes(-30 + i), End = now.AddMinutes(-29 + i), Proc = "msedge", Title = "Redis \"索引\" 教程", Context = "", Cat = Cat.Work });
            st.Append(new Segment { Start = now, End = now.AddSeconds(2), Proc = "msedge", Title = "Redis 一闪而过", Cat = Cat.Work });
            var h = st.Search("redis 索引", 10); Is(h.Count == 1 && h[0].Times == 3 && Math.Abs(h[0].Seconds - 180) < 1, "历史合并计时，忽略一闪而过"); File.AppendAllText(Directory.GetFiles(Path.Combine(d, "history"))[0], "{坏行\n"); Eq(st.Search("redis", 10).Count, 1, "坏行不影响搜索");
            File.WriteAllText(Path.Combine(d, "saves", "99999999-000000.json"), "{坏"); Is(st.Latest() != null && st.List().Count == 3, "坏存档不影响其他存档");
            var c = new Config(); c.alsoGames.Add("a\"b\\{,:"); st.SaveConfig(c); Eq(st.LoadConfig().alsoGames[0], "a\"b\\{,:", "配置往返");
            File.WriteAllText(Path.Combine(d, "saves", "20260101-000000.json"), "{\"id\":\"20260101-000000\",\"at\":1767222000000,\"items\":[{\"proc\":\"claude\",\"title\":\"Claude\"},{\"proc\":\"claude\",\"title\":\"资料 — Claude\"}]}"); var o = st.List().First(x => x.id == "20260101-000000"); Is(o.items.Count == 1 && o.items[0].title == "资料" && o.agents.Count == 0, "1.0 的旧存档读得出来，标题顺手洗净");
            File.WriteAllText(Path.Combine(d, "config.json"), "{\"agreed\":true,\"screenshots\":true,\"idleMinutes\":10}"); var oc = st.LoadConfig(); Is(oc.agreed && !oc.aiSessions && !oc.webPages && !oc.askedNew, "从 1.0 升级，新开关默认关着");
            st.Purge(90); st.Wipe(); Eq(st.List().Count, 0, "清空");

            var w = Path.Combine(dir, "watch"); if (Directory.Exists(w)) Directory.Delete(w, true);
            Action<string> mk = f => { var x = Path.Combine(w, f); Directory.CreateDirectory(Path.GetDirectoryName(x)); File.WriteAllText(x, "x"); };
            mk(@"组\lab\package.json"); mk(@"组\lab\src\deep\a.cs"); mk(@"组\lab\src\b.cs"); mk(@"组\lab\node_modules\z.js"); mk(@"组\lab\Library\q.cs"); mk(@"My Games\save.json"); mk(@"资料\甲\outputs\a.md"); mk(@"资料\甲\outputs\b\~$a.docx"); mk(@"资料\甲\outputs\b\c.md"); mk(@"资料\旧.docx"); File.SetLastWriteTime(Path.Combine(w, @"资料\旧.docx"), now.AddDays(-1));
            var deep = Path.GetFullPath(Path.Combine(w, "深", new string('d', 120), new string('e', 120), "报告.md")); Directory.CreateDirectory(Native.Long(Path.GetDirectoryName(deep))); File.WriteAllText(Native.Long(deep), "x");
            var dc = AwayScan.Run(new[] { Path.Combine(w, "深") }, now.AddMinutes(-1), DateTime.Now.AddSeconds(5), 5000); Is(deep.Length > 260 && dc.Count == 1 && dc[0].latest == "报告.md" && !dc[0].dir.StartsWith(@"\\?"), "超过 260 字符的路径也扫得到"); if (dc.Count == 1) { var op = Native.Openable(dc[0].dir); Is(op.Length < 248 && Directory.Exists(Native.Long(op)), "并且能换成资源管理器认得的短路径"); } Directory.Delete(Native.Long(Path.GetFullPath(Path.Combine(w, "深"))), true);
            var ch = AwayScan.Run(new[] { w }, now.AddMinutes(-1), DateTime.Now.AddSeconds(5), 5000);
            Eq(string.Join(",", ch.Select(x => x.name + ":" + x.files)), "lab:3,甲 / outputs:2", "离开期间的改动按项目归拢，忽略依赖、缓存、游戏存档"); Eq(Resolver.Check(new List<SaveItem> { new SaveItem { proc = "nope", kind = "folder", path = w }, new SaveItem { proc = "nope", kind = "none" } })[0], Resolver.State.CanReopen, "关掉的文件夹可重开");
        }

        /// <summary>从采样一路走到磁盘上的存档。</summary>
        static void FlowTests(string dir)
        {
            var d = Path.Combine(dir, "flow"); if (Directory.Exists(d)) Directory.Delete(d, true);
            var rec = new Recorder(new Store(d), new Config { screenshots = false }); SavePoint got = null; var away = TimeSpan.Zero; int saved = 0, started = 0; rec.Returned += (a, b, c) => { got = a; away = b; }; rec.Saved += _ => saved++; rec.GameStarted += () => started++;
            var t = DateTime.Now.AddHours(-2); var idle = new Dictionary<int, string>(); var play = new Dictionary<int, string> { { 7, "darksoulsiii" } };
            Action<double, Cat, string, string> go = (min, c, p, title) => { for (double x = 0; x < min * 60; x += 2) { t = t.AddSeconds(2); rec.Step(new Sample { T = t, Cat = c, Proc = p, Title = title, Game = c == Cat.Game ? "黑暗之魂 III" : null }, IntPtr.Zero, c == Cat.Game ? play : idle); } };
            go(8, Cat.Work, "code", "Login.cs - 示例 - Visual Studio Code"); Is(File.Exists(Path.Combine(d, "rolling.json")), "干活时有滚动档兜底");
            go(40, Cat.Game, "darksoulsiii", "黑暗之魂 III"); Eq(saved + "/" + started, "1/1", "进游戏时存档一次"); Is(!File.Exists(Path.Combine(d, "rolling.json")), "正式存档后清掉滚动档"); Is(got == null, "游戏中不打扰");
            go(0.5, Cat.Neutral, "explorer", ""); Is(got != null && got.items[0].title == "Login.cs" && got.items[0].context == "示例" && got.game == "黑暗之魂 III" && Math.Abs(away.TotalMinutes - 40) < 1, "退出游戏后给出前情提要");
            Eq(new Store(d).Latest().items[0].app, "VS Code", "磁盘上读得回来"); Eq(new Store(d).Search("login", 5).Count, 1, "历史里搜得到");
            go(5, Cat.Work, "wps", "说明.docx - WPS Office"); var m = rec.SaveNow("改第二节", "manual"); Eq(m.note, "改第二节", "手动存档带留言"); go(4, Cat.Work, "wps", "说明.docx - WPS Office"); go(20, Cat.Game, "darksoulsiii", "黑暗之魂 III"); Eq(new Store(d).List().Count(x => x.note == "改第二节"), 2, "留言会带到紧接着的自动存档");
            go(1, Cat.Neutral, "explorer", ""); go(1, Cat.Work, "notepad", "收尾.txt - 记事本"); rec.Stop(); Eq(new Store(d).Search("收尾", 5).Count, 1, "退出时手头这段也写进历史");
            rec.Pause(); Is(rec.SaveNow("x", "manual") == null, "暂停后不再存"); rec.Forget(); Eq(new Store(d).List().Count, 0, "清空记录");
        }

        /// <summary>读真实系统，但不开任何窗口。只报数量不打印内容。</summary>
        static void LocalTests(string dir)
        {
            var c = new Classifier(new Config()); var sw = System.Diagnostics.Stopwatch.StartNew(); c.ScanSteam(); Console.WriteLine("  Steam 扫描 " + c.SteamCount + " 个，" + sw.ElapsedMilliseconds + "ms");
            foreach (var g in new[] { "darksoulsiii", "eldenring", "cyberpunk2077" }) Is(c.GameName(g) != null, "认得 " + g);
            foreach (var g in new[] { "wallpaper64", "unitycrashhandler64", "winrar", "code", "unity" }) Is(c.GameName(g) == null, "不把 " + g + " 当游戏");
            var me = System.Diagnostics.Process.GetCurrentProcess().Id; Is(Native.Aumid(me) == null, "普通程序没有商店身份");
            foreach (var p in Native.Processes().Where(x => x.Value == "claude").Take(1)) { var id = Native.Aumid(p.Key); dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")); Is(id != null && sh.NameSpace("shell:AppsFolder").ParseName(id) != null, "商店应用更新后仍能重新打开"); }
            sw.Restart(); var dk = Desk.Capture(c); var t1 = sw.ElapsedMilliseconds; sw.Restart(); Desk.Capture(c); Console.WriteLine("  整个桌面 " + dk.Count + " 个窗口，首次 " + t1 + "ms，之后 " + sw.ElapsedMilliseconds + "ms：" + string.Join(" ", dk.Select(x => x.proc + "/" + x.kind)));
            Is(dk.All(x => c.GameName(x.proc) == null && !(x.proc == "qq" || x.proc == "kook" || x.proc == "wechat") || x.title == ""), "不含游戏，聊天软件不带标题"); Is(Desk.Absent(dk).Count == 0, "刚记下的窗口全都认得回来");
            sw.Restart(); for (int i = 0; i < 20; i++) Native.Processes(); Console.WriteLine("  进程快照 " + sw.ElapsedMilliseconds / 20.0 + "ms，免打扰状态 " + Native.DoNotDisturb());
            sw.Restart(); var ch = AwayScan.Run(AwayScan.DefaultRoots(), DateTime.Now.AddHours(-3), DateTime.Now, 8000); Console.WriteLine("  改动扫描 " + sw.ElapsedMilliseconds + "ms，" + ch.Count + " 处");
            var uh = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); sw.Restart(); var ag = Agents.Run(uh, DateTime.Now.AddDays(-3), DateTime.Now, DateTime.Now); Console.WriteLine("  AI 会话 " + sw.ElapsedMilliseconds + "ms，" + ag.Count + " 个：" + string.Join(" ", ag.GroupBy(a => a.app + "/" + a.state).Select(g => g.Key + "×" + g.Count())) + "，有标题 " + ag.Count(a => a.title != "未命名会话") + "，有说明 " + ag.Count(a => a.text != null)); Is(!Directory.Exists(Path.Combine(uh, ".claude", "projects")) || ag.Count > 0, "读得到真实会话记录");
            int rn = 0, rt = 0; foreach (var l in Directory.GetFiles(Environment.GetFolderPath(Environment.SpecialFolder.Recent), "*.lnk").Take(60)) { var it = new SaveItem { proc = "x", title = Path.GetFileNameWithoutExtension(l) }; Resolver.Fill(it); rt++; if (it.kind == "file") rn++; } Console.WriteLine("  最近文件能找回路径 " + rn + "/" + rt); Is(rt == 0 || rn > 0, "由标题找回文件路径");

        }

        /// <summary>会在屏幕上短暂开几个窗口，自己开、自己关。</summary>
        static void SystemTests(string dir)
        {
            var w = new Window { Width = 400, Height = 300, Left = 40, Top = 40, Topmost = true, ShowActivated = false, WindowStyle = WindowStyle.None, ShowInTaskbar = false, Background = Brushes.OrangeRed }; w.Show(); Pump(0.4);
            var hw = new System.Windows.Interop.WindowInteropHelper(w).Handle; var jpg = Recorder.Capture(hw, false); Is(jpg != null, "能截到窗口"); if (jpg != null) using (var b = new System.Drawing.Bitmap(new MemoryStream(jpg))) { var p = b.GetPixel(b.Width / 2, b.Height / 2); Is(p.R > 230 && p.G > 40 && p.G < 100 && p.B < 30, "截图内容正确 " + p); } Is(Recorder.Capture(hw, true) == null, "不在前台就不截"); Is(!Native.CoversScreen(hw), "小窗口不算全屏"); w.Close();

            var f = Path.Combine(dir, "篝火测试 " + Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(f); var item = new SaveItem { proc = "explorer", title = Path.GetFileName(f), path = f, kind = "folder" };
            Eq(Resolver.Check(new List<SaveItem> { item })[0], Resolver.State.CanReopen, "文件夹未打开"); Is(Resolver.Open(item), "读档会打开文件夹"); Native.Win win = null; for (int i = 0; i < 20 && win == null; i++) { Pump(0.3); win = Native.Windows().FirstOrDefault(x => x.Title.Contains(item.title)); }
            Is(win != null, "窗口真的出现了"); if (win != null) { Pump(0.6); Eq(Resolver.ExplorerPath(win.H.ToInt64()), Path.GetFullPath(f), "认得出它是哪个文件夹"); Eq(Resolver.Check(new List<SaveItem> { item })[0], Resolver.State.Open, "再查就是“还开着”"); SendMessage(win.H, 0x10, IntPtr.Zero, IntPtr.Zero); }
            var tag = "篝火长路径" + Guid.NewGuid().ToString("N").Substring(0, 6); var top = Path.GetFullPath(Path.Combine(dir, tag)); var deep = Path.Combine(top, new string('d', 120), tag + new string('e', 90)); Directory.CreateDirectory(Native.Long(deep));
            Is(deep.Length > 260 && Resolver.OpenDir(deep), "发出打开超长文件夹的请求"); win = null; for (int i = 0; i < 20 && win == null; i++) { Pump(0.3); win = Native.Windows().FirstOrDefault(x => x.Title.Contains(tag) || x.Title.ToUpperInvariant().Contains("~1")); }
            Is(win != null, "超长文件夹真的打开了"); if (win != null) { Console.WriteLine("  长路径窗口标题长度 " + win.Title.Length); SendMessage(win.H, 0x10, IntPtr.Zero, IntPtr.Zero); } Pump(0.5); try { Directory.Delete(Native.Long(top), true); } catch { }
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        static void Pump(double sec) { var until = DateTime.Now.AddSeconds(sec); while (DateTime.Now < until) { System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); System.Threading.Thread.Sleep(10); } }

        // —— 用虚构数据把界面渲染成 PNG，不弹窗、不碰真实桌面 ——
        static readonly double Zoom = Environment.GetEnvironmentVariable("BF_ZOOM") == "1" ? 1 : 1.5;
        static void Shot(Window w, string file, double wd, double hd, Brush behind = null)
        {
            var c = (FrameworkElement)w.Content; w.Content = null; var host = new System.Windows.Controls.Border { Child = c, Background = behind ?? Ui.B("Ash") };
            System.Windows.Documents.TextElement.SetFontFamily(host, Ui.Plain); TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display); host.UseLayoutRounding = true;
            host.Measure(new Size(wd, hd > 0 ? hd : double.PositiveInfinity)); var h = hd > 0 ? hd : host.DesiredSize.Height; host.Arrange(new Rect(0, 0, wd, h)); host.UpdateLayout();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle); host.UpdateLayout();
            var r = new RenderTargetBitmap((int)(wd * Zoom), (int)(h * Zoom), 96 * Zoom, 96 * Zoom, PixelFormats.Pbgra32); r.Render(host); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var f = File.Create(file)) e.Save(f);
        }
        static void UnsavedTests(string dir)
        {
            Func<string, bool> mark = x => Unsaved.Mark.IsMatch(x), no = x => Unsaved.NoName.IsMatch(x);
            Is(mark("*待办.txt - 记事本") && mark("● main.py - proj - Visual Studio Code") && mark("Game - Main - Windows - Unity 6000.0.85f2 <DX12>*") && mark("Game - Main* - Windows - Unity 6000"), "认得出没保存的标记");
            Is(!mark("待办.txt - 记事本") && !mark("5*3 等于多少.txt - 记事本") && !mark("main.py - proj - Visual Studio Code"), "存过的不误报");
            Is(no("无标题") && no("Untitled") && no("文字文稿2") && no("新建 文本文档") && !no("newton.py") && !no("文档说明.docx") && !no("Booking.xlsx"), "没起名字的单独对待");
            var b = Path.Combine(dir, "bk", "1a2b"); Directory.CreateDirectory(Path.Combine(b, "file")); Directory.CreateDirectory(Path.Combine(b, "untitled"));
            File.WriteAllText(Path.Combine(b, "file", "x1"), "file:///d%3A/%E9%A1%B9%E7%9B%AE/a%20b.py {\"mtime\":1}\nprint(1)\n"); File.WriteAllText(Path.Combine(b, "file", "x2"), "vscode-remote://ssh/x.py {}\n"); File.WriteAllText(Path.Combine(b, "untitled", "y"), "untitled:Untitled-1 {}\nabc");
            var f = Unsaved.Backed(b, "file"); Is(f.Count == 1 && f[0].Equals(@"d:\项目\a b.py", StringComparison.OrdinalIgnoreCase), "读得懂 VS Code 的未保存登记 " + string.Join(";", f)); Is(Unsaved.Backed(b, "untitled").Count == 1 && Unsaved.Backed(b, "nothing").Count == 0, "没起名字的也数得出来");
            Is(Unsaved.Save(new Dirty { Name = "x", Why = "是只读的" }) == "是只读的", "存不了的不硬存"); Is(Unsaved.Save(new Dirty { Name = "x", How = "menu", H = new IntPtr(-5) }) == "窗口已经关掉了", "窗口没了会说明"); Is(new Config().saveFiles, "默认开着");
            Ui.Load(); // 存档窗口的决定，不显示窗口，也不会真的执行关机
            Func<string, string, NoteWindow> run = (then, fail) =>
            {
                var w = new NoteWindow(true, null, d => d.Name == fail ? "程序没有存上" : null); w.Fill(new List<Dirty> { new Dirty { App = "A", Name = "一" }, new Dirty { App = "B", Name = "二" }, new Dirty { App = "C", Name = "三", Why = "还没起文件名" } });
                var fr = new System.Windows.Threading.DispatcherFrame(); var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; t.Tick += (a, e) => { t.Stop(); fr.Continue = false; };
                w.Dispatcher.BeginInvoke(new Action(() => w.Go(then))); t.Start(); System.Windows.Threading.Dispatcher.PushFrame(fr); return w;
            };
            var x1 = run(null, null); Is(x1.Kept == 2 && x1.Result != null && x1.Then == null, "能存的都存，没起名字的跳过"); Is(run("shutdown", null).Then == "shutdown", "都存上了才放行关机");
            var x2 = run("shutdown", "二"); Is(x2.Kept == 1 && x2.Result != null && x2.Then == null, "有一份没存上就不关机，篝火的档照存"); Is(run("hibernate", "二").Then == "hibernate", "休眠不丢内容，不用拦");
        }
        static bool Same(string file, string dir) { return Path.GetFullPath(file).StartsWith(Path.GetFullPath(dir).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase); }
        static byte[] FakeShot(int seed)
        {
            var rnd = new Random(seed); var v = new DrawingVisual(); using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(30, 31, 34)), null, new Rect(0, 0, 960, 540)); dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(43, 45, 48)), null, new Rect(0, 0, 200, 540));
                for (int i = 0; i < 24; i++) { var x = 230 + rnd.Next(4) * 24; for (int k = 0; k < 4; k++) { var len = rnd.Next(30, 130); var cs = new[] { Color.FromRgb(86, 156, 214), Color.FromRgb(206, 145, 120), Color.FromRgb(156, 220, 254), Color.FromRgb(106, 153, 85) }; dc.DrawRectangle(new SolidColorBrush(cs[rnd.Next(4)]), null, new Rect(x, 20 + i * 21, len, 7)); x += len + 10; } }
            }
            var r = new RenderTargetBitmap(960, 540, 96, 96, PixelFormats.Pbgra32); r.Render(v); var e = new JpegBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); var m = new MemoryStream(); e.Save(m); return m.ToArray();
        }
        static void Render(string dir)
        {
            new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; Ui.Load(); var d = Path.Combine(dir, "demo"); if (Directory.Exists(d)) Directory.Delete(d, true); var st = new Store(d); var now = DateTime.Now; var ex = @"C:\Windows\explorer.exe"; var np = @"C:\Windows\System32\notepad.exe";
            Func<string, string, string, string, double, string, string, SaveItem> I = (p, app, t, c, s, k, path) => new SaveItem { proc = p, app = app, title = t, context = c, seconds = s, kind = k, path = path, exe = p == "explorer" ? ex : p == "notepad" ? np : null };
            var a = new SavePoint { at = Tm.Ms(now.AddMinutes(-133)), reason = "game", game = "黑暗之魂 III", note = "先把登录页的报错修掉，再跑一遍测试", items = { I("code", "VS Code", "LoginPage.cs", "示例项目", 2820, "folder", @"C:\Windows"), I("msedge", "Edge", "网页排版中的留白，什么时候该多留", "", 640, "none", null), I("explorer", "文件夹", "实验结果", "", 200, "folder", @"C:\Windows"), I("notepad", "记事本", "待办.txt", "", 90, "app", np) } }; a.items[1].last = true; st.Write(a, FakeShot(3));
            var b = new SavePoint { at = Tm.Ms(now.AddHours(-20)), reason = "shutdown", items = { I("wps", "WPS", "项目说明 第三版.docx", "", 1500, "app", null) } }; st.Write(b, FakeShot(9));
            var c2 = new SavePoint { at = Tm.Ms(now.AddHours(-26)), reason = "idle", items = { I("unity", "Unity", "Main", "示例项目", 3500, "none", null) } }; st.Write(c2, null);
            for (int i = 0; i < 3; i++) st.Append(new Segment { Start = now.AddHours(-3 - i), End = now.AddHours(-3 - i).AddMinutes(6), Proc = "msedge", Title = i == 1 ? "网页排版入门：从表格到网格" : "网页排版中的留白，什么时候该多留", Context = "", Cat = Cat.Work });
            var card = new CardWindow(a, st.ShotPath(a), TimeSpan.FromMinutes(133), () => { }); var news = new News { Agents = { new Agent { id = "1", app = "Claude", title = "选数据库", state = "ask", text = "数据量到百万级之前先用 SQLite，还是直接上 PostgreSQL？", at = Tm.Ms(now.AddMinutes(-50)) }, new Agent { id = "2", app = "Claude", title = "给登录写测试", state = "done", text = "24 个用例全部通过，顺手修了一处时区算错的问题。", files = 12, at = Tm.Ms(now.AddMinutes(-71)) }, new Agent { id = "3", app = "Codex", title = "整理实验记录", state = "busy", text = "正在汇总第三组数据", at = Tm.Ms(now) } }, Changes = { new Change { name = "实验结果", dir = "x", files = 3, latest = "对比.csv" } } };
            card.ShowNews(news); Shot(card, Path.Combine(dir, "card.png"), 450, 0); a.agents = news.Agents; a.changes = news.Changes; a.items[1].kind = "web"; a.items[1].url = "https://example.com/"; Shot(new CardWindow(a, st.ShotPath(a), TimeSpan.FromMinutes(24), () => { }, true), Path.Combine(dir, "brief.png"), 450, 0); a.items[1].kind = "none"; st.Write(a, null);
            var ds = new List<DeskWin> { W("demo1", "VS Code", "LoginPage.cs", "folder", @"C:\Windows"), W("demo2", "Edge", "网页排版中的留白，什么时候该多留", "browser"), W("demo3", "文件夹", "实验结果", "folder", @"C:\Windows"), W("demo3", "文件夹", "论文", "folder", @"C:\Windows"), W("demo4", "WPS", "项目说明 第三版.docx", "file", @"C:\Windows\win.ini"), W("demo5", "微信", "", "app"), W("cmd", "命令行", "ollama serve", "none") }; ds[1].exe = ds[5].exe = np;
            var off = new SavePoint { at = Tm.Ms(now.AddHours(-9)), reason = "shutdown", desk = ds, items = { I("code", "VS Code", "LoginPage.cs", "示例项目", 2820, "folder", @"C:\Windows"), I("notepad", "记事本", "待办.txt", "", 90, "app", np) } }; st.Write(off, FakeShot(3)); Shot(new CardWindow(off, st.ShotPath(off), TimeSpan.FromHours(9), () => { }, false, () => { }), Path.Combine(dir, "boot.png"), 450, 0);
            var st2 = new Store(Path.Combine(dir, "demo2")); st2.Wipe(); st2.Write(off, FakeShot(3)); var only = new SavePoint { at = Tm.Ms(now.AddHours(-30)), reason = "shutdown", desk = ds }; st2.Write(only, null); Shot(new MainWindow(st2, () => "正在记录。", null, x => { }), Path.Combine(dir, "maindesk.png"), 1040, 980);
            Shot(new SettingsWindow(new Config(), () => { }, true, x => { }), Path.Combine(dir, "settings.png"), 560, 0); Shot(new SettingsWindow(new Config(), () => { }, true, x => { }, true), Path.Combine(dir, "whatsnew.png"), 560, 0);
            Shot(new MainWindow(st, () => "正在记录。Ctrl+Alt+F5 存档，Ctrl+Alt+F9 读档"), Path.Combine(dir, "main.png"), 1040, 720);
            var m2 = new MainWindow(st, () => "正在记录。"); m2.Query("排版"); var until = DateTime.Now.AddSeconds(1); while (DateTime.Now < until) System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); Shot(m2, Path.Combine(dir, "search.png"), 1040, 720);
            Shot(new MainWindow(new Store(Path.Combine(dir, "empty")), () => "正在记录。"), Path.Combine(dir, "empty.png"), 1040, 560); Shot(new WelcomeWindow(), Path.Combine(dir, "welcome.png"), 560, 0); Shot(new NoteWindow(), Path.Combine(dir, "note.png"), 540, 0);
            var nw = new NoteWindow(); nw.Fill(new List<Dirty> { new Dirty { App = "VS Code", Name = "LoginPage.cs、settings.py" }, new Dirty { App = "WPS", Name = "项目说明 第三版.docx" }, new Dirty { App = "Unity", Name = "MainScene（示例项目）" }, new Dirty { App = "记事本", Name = "无标题", Why = "还没起文件名" } }); Shot(nw, Path.Combine(dir, "files.png"), 540, 0);
            off.reason = "crash"; Shot(new CardWindow(off, st.ShotPath(off), TimeSpan.FromMinutes(6), () => { }, false, () => { }), Path.Combine(dir, "died.png"), 450, 0);
            var desk = new LinearGradientBrush(Color.FromRgb(70, 96, 120), Color.FromRgb(168, 176, 170), 60); Shot(new Banner("篝火已燃", "已存档，连同桌面上 11 个窗口，存上了 3 处文件"), Path.Combine(dir, "banner.png"), 1600, 300, desk);
            using (var m = new System.Windows.Forms.ContextMenuStrip())
            {
                SoulsMenu.Dress(m); foreach (var t in new[] { "打开篝火", "存档，或存档后关机…\tCtrl+Alt+F5", "读取最近的存档\tCtrl+Alt+F9", "-", "暂停记录", "设置…", "哪些程序算游戏", "-", "打开数据文件夹", "清空所有记录…", "退出" }) if (t == "-") m.Items.Add(t); else m.Items.Add(SoulsMenu.Item(t));
                ((System.Windows.Forms.ToolStripMenuItem)m.Items[4]).Checked = true; ((System.Windows.Forms.ToolStripMenuItem)m.Items[6]).DropDownItems.Add("x"); m.CreateControl(); m.PerformLayout(); m.Items[1].Select(); m.Size = m.GetPreferredSize(System.Drawing.Size.Empty);
                using (var pic = new System.Drawing.Bitmap(m.Width, m.Height)) { m.DrawToBitmap(pic, new System.Drawing.Rectangle(0, 0, pic.Width, pic.Height)); pic.Save(Path.Combine(dir, "menu.png")); }
            }
            Shot(new Toast("正在恢复桌面，共 7 个窗口…"), Path.Combine(dir, "toast.png"), 300, 0); Shot(new AskWindow("清空所有记录？", "所有存档、截图和窗口历史都会被永久删除，无法恢复。", "永久删除"), Path.Combine(dir, "ask.png"), 460, 0);
        }

        [STAThread]
        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8; var dir = args[0]; Directory.CreateDirectory(dir);
            if (args.Contains("--save"))    // 只保存测试目录里的文件，用户自己的一律只数数不碰
            {
                using (var log = new StreamWriter(Path.Combine(dir, "save.txt"), true, new System.Text.UTF8Encoding(false)) { AutoFlush = true })
                {
                    var cd = Path.Combine(dir, "vscode"); if (Directory.Exists(cd)) Unsaved.CodeData = p => cd; var full = Path.GetFullPath(dir).TrimEnd('\\'); var sw = System.Diagnostics.Stopwatch.StartNew(); var l = Unsaved.Find(new Classifier(new Config())); log.WriteLine("找 " + sw.ElapsedMilliseconds + "ms");
                    Func<Dirty, bool> mine = d => (d.Path != null && Same(d.Path, dir)) || (d.Path == null && d.Why != null);
                    foreach (var d in l.Where(mine)) { sw.Restart(); var bad = Unsaved.Save(d); log.WriteLine(string.Join("|", d.App, d.Name, d.How, bad ?? "存上了", sw.ElapsedMilliseconds + "ms")); }
                    log.WriteLine("没碰的 " + l.Count(d => !mine(d)));
                }
                return 0;
            }
            if (args.Contains("--web"))     // 另开一个干净的 Edge 配置来验证，不碰用户自己的浏览器数据
            {
                Pages.On = true; Pages.Root = p => dir; var l = args.Skip(2).Select(t => new SaveItem { proc = "msedge", title = t, kind = "none" }).ToList(); var sw = System.Diagnostics.Stopwatch.StartNew(); Pages.Fill(l, DateTime.Now);
                foreach (var i in l) Console.WriteLine(i.title + " => " + i.url); Console.WriteLine(sw.ElapsedMilliseconds + "ms"); return l.Count(i => i.url == null);
            }
            EngineTests(); EveningTests(); RankTests(); CleanTests(); StoreTests(dir); FlowTests(dir); AgentTests(dir); PageTests(dir); DeskTests(dir); UnsavedTests(dir); if (args.Contains("--local") || args.Contains("--system")) LocalTests(dir); if (args.Contains("--system")) SystemTests(dir);
            Console.WriteLine("通过 " + pass + "，失败 " + fail); if (args.Contains("--render")) Render(dir);
            return fail;
        }
    }
}
