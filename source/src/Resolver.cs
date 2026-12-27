using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Bonfire
{
    /// <summary>把“窗口标题”落实成“能重新打开的东西”，以及真正去打开它。</summary>
    static class Resolver
    {
        // —— 存档时：补全路径 ——
        public static void Fill(SaveItem it)
        {
            try
            {
                it.exe = it.pid > 0 ? Native.ExePath(it.pid) : null;
                it.app = Classifier.AppName(it.proc, it.exe);
                it.kind = "none";
                if (it.proc == "explorer") { if (it.path != null) it.kind = "folder"; return; }
                if (it.proc == "code" || it.proc == "cursor")
                {
                    if (!string.IsNullOrEmpty(it.context)) { var d = CodeFolder(it.proc, it.context); if (d != null) { it.path = d; it.kind = "vscode"; return; } }
                }
                if (it.proc == "unity") { var d = UnityProject(it.pid); if (d != null) { it.path = d; it.kind = "unity"; } return; }
                if (it.proc == "devenv") { var s = Recent((string.IsNullOrEmpty(it.context) ? it.title : it.context) + ".sln"); if (s != null) { it.path = s; it.kind = "file"; } return; }
                if (Classifier.IsBrowser(it.proc) || Classifier.IsShell(it.proc)) return;
                var f = FromArgs(it.pid, it.title); it.direct = f != null; f = f ?? Recent(it.title);
                if (f != null) { it.path = f; it.kind = "file"; return; }
                if (it.exe != null) { it.kind = "app"; it.aumid = Native.Aumid(it.pid); }
            }
            catch { }
        }

        static string RecentDir { get { return Environment.GetFolderPath(Environment.SpecialFolder.Recent); } }

        /// <summary>借 Windows 自己的“最近使用的文件”，由文件名找回完整路径。</summary>
        static string Recent(string name)
        {
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            foreach (var n in new[] { name, Path.GetFileNameWithoutExtension(name) })
            {
                var lnk = Path.Combine(RecentDir, n + ".lnk");
                if (!File.Exists(lnk)) continue;
                dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string target = sh.CreateShortcut(lnk).TargetPath;
                if (!string.IsNullOrEmpty(target) && File.Exists(target) &&
                    (string.Equals(Path.GetFileName(target), name, StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileNameWithoutExtension(target), name, StringComparison.OrdinalIgnoreCase))) return target;
            }
            return null;
        }

        static string CodeFolder(string proc, string folder)
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), proc == "cursor" ? "Cursor" : "Code", "User", "workspaceStorage");
            if (!Directory.Exists(root)) return null;
            foreach (var d in new DirectoryInfo(root).GetDirectories().OrderByDescending(x => x.LastWriteTime))
            {
                var f = Path.Combine(d.FullName, "workspace.json"); if (!File.Exists(f)) continue;
                var j = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                object u; if (!j.TryGetValue("folder", out u) || !((string)u).StartsWith("file:///")) continue;
                var p = Uri.UnescapeDataString(((string)u).Substring(8)).Replace('/', '\\');
                if (string.Equals(Path.GetFileName(p), folder, StringComparison.OrdinalIgnoreCase) && Directory.Exists(p)) return p;
            }
            return null;
        }

        static string UnityProject(int pid)
        {
            var a = Native.Args(pid);
            for (int i = 0; i + 1 < a.Length; i++) if ((a[i].Equals("-projectPath", StringComparison.OrdinalIgnoreCase) || a[i].Equals("-createProject", StringComparison.OrdinalIgnoreCase)) && Directory.Exists(a[i + 1])) return a[i + 1];
            return null;
        }

        /// <summary>双击文件打开的程序，文件路径就在启动参数里。标题里有这个文件名才算数。</summary>
        static string FromArgs(int pid, string title)
        {
            if (pid <= 0 || string.IsNullOrEmpty(title)) return null;
            return Native.Args(pid).Skip(1).FirstOrDefault(a => a.Length > 3 && a[1] == ':' && a.IndexOfAny(Path.GetInvalidPathChars()) < 0 && title.IndexOf(Path.GetFileNameWithoutExtension(a), StringComparison.OrdinalIgnoreCase) >= 0 && File.Exists(a));
        }

        /// <summary>资源管理器窗口当前所在的文件夹。</summary>
        public static string ExplorerPath(long hwnd) { string p; ExplorerPaths().TryGetValue(hwnd, out p); return p; }

        /// <summary>所有资源管理器窗口 → 各自所在的文件夹。</summary>
        public static Dictionary<long, string> ExplorerPaths()
        {
            var map = new Dictionary<long, string>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic w in shell.Windows())
                {
                    try { if (w == null) continue; string url = w.LocationURL; map[(long)w.HWND] = !string.IsNullOrEmpty(url) && url.StartsWith("file:") ? new Uri(url).LocalPath : null; } catch { }
                }
            }
            catch { }
            return map;
        }

        // —— 读档时 ——
        public enum State { Open, CanReopen, Gone }

        static IntPtr Find(SaveItem it, List<Native.Win> wins, Dictionary<int, string> procs)
        {
            Func<Native.Win, bool> same = w => { string n; return procs.TryGetValue(w.Pid, out n) && n == it.proc; };
            string want = it.kind == "vscode" || it.proc == "unity" || it.proc == "devenv" ? (string.IsNullOrEmpty(it.context) ? it.title : it.context) : it.title;
            var titled = wins.FirstOrDefault(w => same(w) && !string.IsNullOrEmpty(want) && w.Title.IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0);
            if (titled != null) return titled.H;
            if (it.url != null) return IntPtr.Zero;     // 知道网址就直接开那一页，不必拿别的标签页凑数
            // 句柄还在、还是同一个进程，说明窗口没关，只是换了标题（比如浏览器切了标签页）
            var orig = wins.FirstOrDefault(w => w.H.ToInt64() == it.hwnd && w.Pid == it.pid && same(w));
            return orig != null && it.proc != "explorer" ? orig.H : IntPtr.Zero;
        }

        public static List<State> Check(List<SaveItem> items)
        {
            var wins = Native.Windows(); var procs = Native.Processes();
            return items.Select(i => Find(i, wins, procs) != IntPtr.Zero ? State.Open : Reopenable(i) ? State.CanReopen : State.Gone).ToList();
        }

        static bool Reopenable(SaveItem i)
        {
            switch (i.kind)
            {
                case "file": return File.Exists(i.path);
                case "folder": case "vscode": case "unity": return Directory.Exists(i.path);
                case "app": return i.aumid != null || (i.exe != null && File.Exists(i.exe));
                case "web": return i.url != null;
                case "browser": return i.exe != null && File.Exists(i.exe);
                default: return false;
            }
        }

        // 这些“文件”双击等于执行。读档只负责让你看见它们，绝不替你运行。
        static readonly Regex Runs = new Regex(@"\.(exe|com|bat|cmd|ps1|psm1|vbs|vbe|js|jse|wsf|wsh|msi|msp|scr|hta|lnk|url|reg|jar|py|pyw|cpl|pif|appref-ms|sh)$", RegexOptions.IgnoreCase);

        public static bool Open(SaveItem it)
        {
            try
            {
                var h = Find(it, Native.Windows(), Native.Processes());
                if (h != IntPtr.Zero) { Native.Focus(h); return true; }
                return Launch(it);
            }
            catch { return false; }
        }

        /// <summary>
        /// Edge 会在开机时先在后台起一个没有窗口的自己（启动增强），这时“恢复上次会话”会被忽略。
        /// 只针对这种从没开过窗口的预启动进程：请它退出，好让真正的启动带着恢复参数来。
        /// </summary>
        public static void LeavePrelaunched(string proc)
        {
            var pids = Native.Processes().Where(p => p.Value == proc).Select(p => p.Key).ToList(); if (pids.Count == 0) return;
            if (Native.TopWindows().Any(w => pids.Contains(w.Pid))) return;       // 有窗口在用，绝不动它
            foreach (var pid in pids)
            {
                var a = Native.Args(pid); if (a.Length == 0 || a.Any(x => x.StartsWith("--type=")) || !a.Contains("--no-startup-window")) continue;
                try { using (var p = System.Diagnostics.Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(4000); } } catch { }
            }
            System.Threading.Thread.Sleep(500);
        }

        static readonly HashSet<string> Editors = new HashSet<string> { "notepad", "notepad++", "sublime_text", "typora" };
        /// <summary>不管现在开没开着，直接打开它。</summary>
        public static bool Launch(SaveItem it)
        {
            try
            {
                if (!Reopenable(it)) return false;
                // explorer 不认正斜杠，会悄悄改开“文档”
                string path = it.path == null ? null : it.kind == "folder" ? Native.Openable(Path.GetFullPath(it.path)) : Path.GetFullPath(it.path);
                switch (it.kind)
                {
                    case "vscode": Start(it.exe, "\"" + path + "\""); return true;
                    case "unity": Start(it.exe, "-projectPath \"" + path + "\""); return true;
                    case "folder": Start("explorer.exe", "\"" + path + "\""); return true;
                    case "app":
                        if (it.aumid != null && Regex.IsMatch(it.aumid, @"^[\w.\-]+![\w.\-]+$")) Start("explorer.exe", "shell:AppsFolder\\" + it.aumid); else Start(it.exe, "");
                        return true;
                    case "browser":      // 浏览器自己记得上次的全部窗口和标签页
                        if (it.proc == "firefox") { Start(it.exe, ""); return true; }
                        LeavePrelaunched(it.proc); Start(it.exe, "--restore-last-session"); return true;
                    case "web":
                        var url = Pages.Safe(it.url); if (url == null) return false;
                        if (it.exe != null && File.Exists(it.exe)) Start(it.exe, "\"" + url + "\""); else Start(url, "");
                        return true;
                    default:
                        if ((Editors.Contains(it.proc) || (it.direct && !Runs.IsMatch(path))) && it.exe != null && File.Exists(it.exe)) Start(it.exe, "\"" + path + "\""); else OpenFile(path);
                        return true;
                }
            }
            catch { return false; }
        }

        public static void OpenFile(string path)
        {
            if (Runs.IsMatch(path)) Start("explorer.exe", "/select,\"" + path + "\"");
            else Start(path, "");
        }

        static void Start(string file, string args) { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, args) { UseShellExecute = true }); }

        /// <summary>倒着恢复，让主线任务最后落到最前面。</summary>
        public static int OpenAll(List<SaveItem> items)
        {
            int ok = 0; var wins = Native.Windows(); var done = new HashSet<IntPtr>();
            // 同一个窗口只切一次；原来的浏览器窗口还开着，标签页多半也都在，不重复开
            foreach (var i in Enumerable.Reverse(items))
            {
                var h = i.url != null && wins.Any(w => w.H.ToInt64() == i.hwnd && w.Pid == i.pid) ? new IntPtr(i.hwnd) : Find(i, wins, Native.Processes());
                if (h != IntPtr.Zero) { if (done.Add(h)) { Native.Focus(h); System.Threading.Thread.Sleep(120); } ok++; if (i == items[0]) Native.Focus(h); }
                else if (Open(i)) { ok++; System.Threading.Thread.Sleep(i.kind == "web" ? 400 : 120); }
            }
            return ok;
        }

        /// <summary>切到某个 AI 会话所在的窗口；没开着就打开它的工作文件夹。</summary>
        public static bool OpenAgent(Agent a)
        {
            try
            {
                var wins = Native.Windows(); var procs = Native.Processes(); string n;
                var apps = a.app == "Codex" ? new[] { "chatgpt", "codex" } : a.app == "Claude" ? new[] { "claude" } : new[] { "windowsterminal", "powershell", "pwsh", "cmd", "code", "cursor" };
                var mine = wins.Where(w => procs.TryGetValue(w.Pid, out n) && apps.Contains(n)).ToList();
                var hit = mine.FirstOrDefault(w => w.Title.IndexOf(a.title, StringComparison.OrdinalIgnoreCase) >= 0) ?? (a.app == "Claude Code" ? null : mine.FirstOrDefault());
                if (hit != null) { Native.Focus(hit.H); return true; }
                return OpenDir(a.cwd);
            }
            catch { return false; }
        }
        public static bool OpenDir(string dir)
        {
            try { if (string.IsNullOrEmpty(dir) || !Directory.Exists(Native.Long(Path.GetFullPath(dir)))) return false; Start("explorer.exe", "\"" + Native.Openable(Path.GetFullPath(dir)) + "\""); return true; } catch { return false; }
        }

        static readonly Dictionary<string, string> exes = new Dictionary<string, string>();
        /// <summary>存档里的 exe 可能因为更新换了路径，拿同名的运行中程序顶上（只为显示图标）。</summary>
        public static string CurrentExe(SaveItem it)
        {
            if (it.exe == null || File.Exists(it.exe)) return it.exe;
            string r; if (exes.TryGetValue(it.proc, out r)) return r;
            foreach (var p in Native.Processes()) if (p.Value == it.proc) { r = Native.ExePath(p.Key); if (r != null) break; }
            return exes[it.proc] = r;
        }
    }

    /// <summary>“你不在的时候”：找出离开期间被改动过的项目——多半是还在替你干活的 AI。</summary>
    static class AwayScan
    {
        static readonly HashSet<string> Skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".git", ".svn", ".vs", ".idea", "node_modules", "Library", "Temp", "obj", "bin", "Logs", "UserSettings", "__pycache__", ".venv", "venv", "env", ".cache", ".pytest_cache", "dist", "build", "target",
            "My Games", "League of Legends", "Riot Games", "Electronic Arts", "Rockstar Games", "WeChat Files", "xwechat_files", "Tencent Files", "WPS Cloud Files", "KingsoftData", "EA Games", "BioWare" };
        static readonly HashSet<string> Ext = new HashSet<string>(("cs py js ts jsx tsx mjs vue html css scss md mdx txt docx doc xlsx xls csv pptx ppt pdf cpp cc c h hpp java kt go rs rb php lua sql sh ps1 yaml yml toml ini json jsonl ipynb unity prefab asset mat shader hlsl compute uxml uss asmdef sln csproj gguf png jpg svg psd blend fbx wav").Split(' ').Select(x => "." + x), StringComparer.OrdinalIgnoreCase);
        static readonly string[] Marks = { ".git", "package.json", "pyproject.toml", "requirements.txt", "ProjectSettings", "CLAUDE.md", "AGENTS.md", "Cargo.toml", "go.mod", "CMakeLists.txt" };

        public static List<string> DefaultRoots()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new[] {
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Path.Combine(home, "source", "repos"), Path.Combine(home, "projects"), Path.Combine(home, "code"),
                Path.Combine(home, "AppData", "Local", "Claude-Data"),
            }.Where(Directory.Exists).Distinct().ToList();
        }

        public static List<Change> Run(IEnumerable<string> roots, DateTime from, DateTime to, int budgetMs)
        {
            var found = new Dictionary<string, Change>(StringComparer.OrdinalIgnoreCase);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            foreach (var r0 in roots)
            {
                var r = Native.Long(Path.GetFullPath(r0)); var start = r;
                if (r.EndsWith("Claude-Data")) // Claude 的临时工作区埋得很深，直接去那一层
                    foreach (var ws in Glob(r, "*", "scratch-workspaces", "*", "*")) Walk(ws, ws, null, 0, from, to, found, clock, budgetMs);
                else Walk(start, start, null, 0, from, to, found, clock, budgetMs);
            }
            foreach (var c in found.Values)
            {
                // 没有项目标志的大文件夹，缩小到真正有改动的那一层
                if (!IsProject(c.dir) && c.common != null) c.dir = c.common;
                c.dir = Native.Unlong(c.dir);
                c.name = Path.GetFileName(c.dir.TrimEnd('\\'));
                if (Vague.Contains(c.name)) c.name = Path.GetFileName(Path.GetDirectoryName(c.dir)) + " / " + c.name;
                c.name = Regex.Replace(c.name, @"^scratch-\d{4}-(\d\d)-(\d\d)-\w+", m => "Claude 工作区（" + int.Parse(m.Groups[1].Value) + " 月 " + int.Parse(m.Groups[2].Value) + " 日）");
            }
            return found.Values.OrderByDescending(c => c.files).ThenByDescending(c => c.at).Take(6).ToList();
        }

        static readonly HashSet<string> Vague = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "output", "outputs", "work", "src", "source", "code", "docs", "data", "代码", "文档" };
        static bool IsProject(string dir) { return Marks.Any(m => File.Exists(Path.Combine(dir, m)) || Directory.Exists(Path.Combine(dir, m))); }
        static string Common(string a, string b)
        {
            while (!(b + "\\").StartsWith(a + "\\", StringComparison.OrdinalIgnoreCase)) { var up = Path.GetDirectoryName(a); if (up == null) return a; a = up; }
            return a;
        }

        static IEnumerable<string> Glob(string root, params string[] parts)
        {
            IEnumerable<string> cur = new[] { root };
            foreach (var p in parts) cur = cur.SelectMany(d => { try { return Directory.GetDirectories(d, p); } catch { return new string[0]; } }).ToList();
            return cur;
        }

        static void Walk(string dir, string root, string project, int depth, DateTime from, DateTime to, Dictionary<string, Change> found, System.Diagnostics.Stopwatch clock, int budget)
        {
            if (depth > 12 || clock.ElapsedMilliseconds > budget) return;
            try
            {
                if (dir != root)
                {
                    if (IsProject(dir)) project = dir;
                    else if (project == null) project = dir;
                }
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles())
                {
                    if (f.LastWriteTime <= from || f.LastWriteTime > to || !Ext.Contains(f.Extension) || f.Name.StartsWith("~$") || f.Name.StartsWith(".~")) continue;
                    var key = project ?? dir; Change c;
                    if (!found.TryGetValue(key, out c)) found[key] = c = new Change { dir = key, name = Path.GetFileName(key) };
                    c.common = c.common == null ? dir : Common(c.common, dir);
                    c.files++; var at = Tm.Ms(f.LastWriteTime); if (at > c.at) { c.at = at; c.latest = f.Name; }
                }
                foreach (var d in new DirectoryInfo(dir).EnumerateDirectories())
                    if (!Skip.Contains(d.Name) && (d.Attributes & (FileAttributes.ReparsePoint | FileAttributes.System)) == 0) Walk(d.FullName, root, project, depth + 1, from, to, found, clock, budget);
            }
            catch { }
        }
    }
}
