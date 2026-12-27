using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Bonfire
{
    /// <summary>某个程序里一份还没保存的文件。</summary>
    public class Dirty
    {
        public string App, Name, Path;
        /// <summary>不为空就是没法替你存，写着原因</summary>
        public string Why;
        internal string How; internal IntPtr H; internal List<string> Files;
    }

    /// <summary>
    /// 手动存档时，把别的程序里没保存的文件一起存上。三条路，按可靠程度排：
    ///   文档接口（WPS / Office）→ 窗口自带菜单里的“保存”（记事本、Unity）→ 发给那个窗口的 Ctrl+S（VS Code）。
    /// 还没起名字的一律不碰，免得弹出另存为；每份都核实过“没保存”的标记真的消失，才算存上。
    /// </summary>
    static class Unsaved
    {
        internal static readonly Regex Mark = new Regex(@"^\s*[*●•]|\*(?=\s|$)");
        internal static readonly Regex NoName = new Regex(@"^\s*(无标题|未命名|新建|Untitled|New\b|文档 ?\d+|工作簿 ?\d+|演示文稿 ?\d+|文字文稿 ?\d+|Document ?\d+|Book ?\d+|Presentation ?\d+)", RegexOptions.IgnoreCase);
        static readonly string[][] Office = {
            new[] { "KWPS.Application", "Documents", "WPS" }, new[] { "KET.Application", "Workbooks", "WPS 表格" }, new[] { "KWPP.Application", "Presentations", "WPS 演示" },
            new[] { "Word.Application", "Documents", "Word" }, new[] { "Excel.Application", "Workbooks", "Excel" }, new[] { "PowerPoint.Application", "Presentations", "PowerPoint" }, new[] { "VisualStudio.DTE.17.0", "Documents", "Visual Studio" } };
        public static Func<string, string> CodeData = p => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), p == "cursor" ? "Cursor" : "Code");

        // —— 找 ——
        /// <summary>某个程序卡住了也不会一直等：到点就返回已经找到的。</summary>
        public static List<Dirty> Find(Classifier cls, int waitMs = 4000)
        {
            var l = new List<Dirty>(); Action<Dirty> add = d => { lock (l) if (!l.Any(x => Same(x, d))) l.Add(d); };
            var a = Sta(() => FromOffice(add)); var b = Sta(() => FromWindows(cls, add)); var until = DateTime.Now.AddMilliseconds(waitMs);
            foreach (var t in new[] { a, b }) t.Join(Math.Max(1, (int)(until - DateTime.Now).TotalMilliseconds));
            lock (l) return l.OrderBy(d => d.Why != null).ToList();
        }
        static bool Same(Dirty a, Dirty b) { return a.Path != null && b.Path != null ? string.Equals(a.Path, b.Path, StringComparison.OrdinalIgnoreCase) : a.Name == b.Name && (a.H == b.H && (a.App == b.App || a.How == "office")); }
        static Thread Sta(Action a) { var t = new Thread(() => { try { a(); } catch { } }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); return t; }

        static void EachDoc(Func<string[], dynamic, bool> visit)
        {
            foreach (var o in Office)
            {
                dynamic app; try { app = Marshal.GetActiveObject(o[0]); } catch { continue; }      // 没在运行
                try
                {
                    dynamic docs = o[1] == "Documents" ? app.Documents : o[1] == "Workbooks" ? app.Workbooks : app.Presentations; int n = docs.Count;
                    for (int i = 1; i <= n; i++) { dynamic doc = o[1] == "Documents" ? docs.Item(i) : docs[i]; try { if (visit(o, doc)) return; } catch { } }
                }
                catch { }
            }
        }
        static bool Clean(dynamic doc) { return Convert.ToInt32(doc.Saved) != 0; }

        static void FromOffice(Action<Dirty> add)
        {
            EachDoc((o, doc) =>
            {
                if (Clean(doc)) return false;
                string dir = doc.Path, name = doc.Name; bool ro = Convert.ToInt32(doc.ReadOnly) != 0;
                add(new Dirty { App = o[2], Name = name, How = "office", Path = string.IsNullOrEmpty(dir) ? null : (string)doc.FullName, Why = string.IsNullOrEmpty(dir) ? "还没起文件名" : ro ? "是只读的" : null });
                return false;
            });
        }

        static void FromWindows(Classifier cls, Action<Dirty> add)
        {
            var procs = Native.Processes(); var wins = Native.TopWindows(); string p;
            foreach (var proc in new[] { "code", "cursor" }) { var mine = wins.Where(w => procs.TryGetValue(w.Pid, out p) && p == proc).ToList(); if (mine.Count > 0) FromCode(proc, mine, add); }
            foreach (var w in wins)
            {
                if (!Mark.IsMatch(w.Title) || !procs.TryGetValue(w.Pid, out p) || Skip(p) || cls.Classify(p, w.Title, w.Class) != Cat.Work) continue;
                string main, ctx; Classifier.Clean(p, w.Title, out main, out ctx); main = main.Trim('*', '●', '•', ' ');
                var it = new SaveItem { proc = p, title = main, context = ctx, pid = w.Pid, hwnd = w.H.ToInt64() }; Resolver.Fill(it);
                var d = new Dirty { App = it.app, Name = p == "unity" && ctx != "" ? main + "（" + ctx + "）" : main, H = w.H, Path = it.kind == "file" ? it.path : null };
                if (NoName.IsMatch(main)) d.Why = "还没起文件名";
                else if (d.Path == null && p != "unity" && !Regex.IsMatch(main, @"\.\w{1,8}$")) continue;      // 标题里的星号未必是“没保存”，认不出文件就不动它
                else
                {
                    int id = MenuSave(w.H); d.How = id > 0 ? "menu" : "keys";
                    if (id < 0) d.Why = "它的“保存”现在是灰的";
                }
                add(d);
            }
        }
        static bool Skip(string p) { return p == "code" || p == "devenv" || p == "cursor" || p == "explorer" || p == "claude" || p == "chatgpt" || p == "codex" || Classifier.IsBrowser(p) || Classifier.IsShell(p); }

        /// <summary>VS Code 把每个没保存的文件都登记在 Backups 里：第一行是文件地址，后面是内容。这里只读第一行。</summary>
        static void FromCode(string proc, List<Native.Top> wins, Action<Dirty> add)
        {
            var app = Classifier.AppName(proc, null); var root = Path.Combine(CodeData(proc), "Backups"); if (!Directory.Exists(root)) return;
            var all = new DirectoryInfo(root).GetDirectories().Select(d => new { Files = Backed(d.FullName, "file"), Loose = Backed(d.FullName, "untitled").Count }).Where(x => x.Files.Count + x.Loose > 0).ToList();
            foreach (var w in wins)
            {
                string main, ctx; Classifier.Clean(proc, w.Title, out main, out ctx); main = main.Trim('●', '•', ' ');
                Func<string, bool> mine = f => (ctx.Length > 0 && f.IndexOf("\\" + ctx + "\\", StringComparison.OrdinalIgnoreCase) >= 0) || string.Equals(Path.GetFileName(f), main, StringComparison.OrdinalIgnoreCase);
                var g = all.FirstOrDefault(x => x.Files.Any(mine)); if (g == null) continue;      // 别的项目留下的，窗口没开着
                var names = g.Files.Select(Path.GetFileName).ToList();
                add(new Dirty { App = app, H = w.H, How = "code", Files = g.Files, Path = g.Files[0], Name = names.Count == 1 ? names[0] : names.Count <= 3 ? string.Join("、", names) : names[0] + " 等 " + names.Count + " 个文件",
                    Why = g.Loose > 0 ? "同一个窗口里有没起名字的文件" : null });
            }
        }
        internal static List<string> Backed(string dir, string kind)
        {
            var l = new List<string>(); var d = Path.Combine(dir, kind); if (!Directory.Exists(d)) return l;
            foreach (var f in Directory.GetFiles(d)) try
                {
                    string line; using (var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8)) line = r.ReadLine() ?? "";
                    var u = line.Split(' ')[0]; if (kind != "file") { l.Add(u); continue; }
                    if (u.StartsWith("file:///")) l.Add(Path.GetFullPath(Uri.UnescapeDataString(u.Substring(8)).Replace('/', '\\')));
                }
                catch { }
            return l;
        }

        // —— 存 ——
        /// <summary>存一份，并核实真的存上了。返回 null 表示成功，否则是原因。</summary>
        public static string Save(Dirty d, int waitMs = 15000)
        {
            if (d.Why != null) return d.Why;
            string bad = "它没有回应，可能在等你确认什么"; var t = Sta(() => { try { bad = d.How == "office" ? SaveOffice(d) : SaveWindow(d); } catch (Exception e) { bad = e.GetBaseException().Message; } });
            t.Join(waitMs); return bad;
        }

        static string SaveOffice(Dirty d)
        {
            string r = "文档已经关掉了";
            EachDoc((o, doc) =>
            {
                if (!string.Equals((string)doc.FullName, d.Path, StringComparison.OrdinalIgnoreCase)) return false;
                if (!Clean(doc)) doc.Save(); r = Clean(doc) ? null : "程序没有存上"; return true;
            });
            return r;
        }

        static string SaveWindow(Dirty d)
        {
            if (!Native.IsWindow(d.H)) return "窗口已经关掉了";
            var pid = Native.Pid(d.H); var had = Dialogs(pid);
            if (d.How == "menu") { int id = MenuSave(d.H); if (id <= 0) return "它的“保存”现在用不了"; PostMessage(d.H, 0x111, new IntPtr(id), IntPtr.Zero); }
            else return InFront(d.H, () =>
            {
                if (d.How == "code") Keys(d.H, new Key(0x4B, true), new Key(0x53, false));      // Ctrl+K S：保存全部
                else Keys(d.H, new Key(0x53, true));
                return Wait(d, pid, had);
            });
            return Wait(d, pid, had);
        }
        static string Wait(Dirty d, int pid, int had)
        {
            for (int i = 0; i < 80; i++)
            {
                Thread.Sleep(100);
                if (Dialogs(pid) > had) return "它弹了个窗口，等你确认";
                if (d.How == "code" ? !StillBacked(d) : !Mark.IsMatch(Native.Title(d.H))) return null;
            }
            return "发了保存，但它还显示没保存";
        }

        /// <summary>
        /// 有的程序（VS Code 等）只在自己是当前窗口时才认快捷键：切过去，办完事，再把最小化状态、前后层次和原来的当前窗口都还回去。
        /// 切之前先等手离开键盘，不然按着没松的回车会打进别人的文档。
        /// </summary>
        static string InFront(IntPtr h, Func<string> act)
        {
            for (int i = 0; Enumerable.Range(1, 254).Any(k => (GetAsyncKeyState(k) & 0x8000) != 0); i++) { if (i > 60) return "你还按着键，没敢切过去"; Thread.Sleep(50); }
            var was = GetForegroundWindow(); bool mini = IsIconic(h); var above = GetWindow(h, 3); while (above != IntPtr.Zero && !IsWindowVisible(above)) above = GetWindow(above, 3);
            try
            {
                if (mini) ShowWindow(h, 9);
                SetForegroundWindow(h); for (int i = 0; i < 20 && GetForegroundWindow() != h; i++) Thread.Sleep(50);
                var now = GetForegroundWindow(); if (now != h && now != IntPtr.Zero) return "没能切到它的窗口";
                if (now == IntPtr.Zero && !mini) { ShowWindow(h, 6); ShowWindow(h, 9); }      // 不在当前桌面上，没有“前台”可言，靠还原来激活
                Thread.Sleep(250); return act();
            }
            finally
            {
                if (mini) ShowWindow(h, 7); else SetWindowPos(h, above, 0, 0, 0, 0, 0x13);      // above 为空就是本来就在最前
                if (was != IntPtr.Zero && was != h) SetForegroundWindow(was);
            }
        }
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint c);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
        static bool StillBacked(Dirty d)
        {
            foreach (var proc in new[] { "code", "cursor" }) { var root = Path.Combine(CodeData(proc), "Backups"); if (Directory.Exists(root) && Directory.GetDirectories(root).SelectMany(x => Backed(x, "file")).Any(f => d.Files.Contains(f, StringComparer.OrdinalIgnoreCase))) return true; }
            return false;
        }
        static int Dialogs(int pid) { return Native.Windows().Count(w => w.Pid == pid && Native.Class(w.H) == "#32770"); }

        // —— 窗口自带的菜单 ——
        [DllImport("user32.dll")] static extern IntPtr GetMenu(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetSubMenu(IntPtr m, int i);
        [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
        [DllImport("user32.dll")] static extern int GetMenuItemID(IntPtr m, int i);
        [DllImport("user32.dll")] static extern int GetMenuState(IntPtr m, int i, int f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetMenuStringW(IntPtr m, int i, StringBuilder s, int n, int f);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr w, IntPtr l, uint f, uint ms, out IntPtr r);

        /// <summary>菜单里快捷键是 Ctrl+S 的那一项。0 没有，-1 有但不能用。认快捷键而不认文字，中英文界面都行。</summary>
        static int MenuSave(IntPtr h)
        {
            var m = GetMenu(h); if (m == IntPtr.Zero) return 0; IntPtr r;
            for (int i = 0, n = Math.Min(GetMenuItemCount(m), 20); i < n; i++)
            {
                var sub = GetSubMenu(m, i); if (sub == IntPtr.Zero) continue;
                SendMessageTimeout(h, 0x117, sub, new IntPtr(i), 2, 500, out r);      // 很多程序在菜单弹出前才更新各项状态
                for (int j = 0, k = Math.Min(GetMenuItemCount(sub), 60); j < k; j++)
                {
                    var s = new StringBuilder(200); GetMenuStringW(sub, j, s, 200, 0x400);
                    if (Regex.IsMatch(s.ToString(), @"\tCtrl\s*\+\s*S$", RegexOptions.IgnoreCase)) return (GetMenuState(sub, j, 0x400) & 3) != 0 ? -1 : GetMenuItemID(sub, j);
                }
            }
            return 0;
        }

        // —— 只发给那一个窗口的按键，不经过全局输入，别的程序收不到 ——
        struct Key { public int Vk; public bool Ctrl; public Key(int vk, bool ctrl) { Vk = vk; Ctrl = ctrl; } }
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] s);
        [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] s);
        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint c, uint t);
        static void Keys(IntPtr h, params Key[] keys)
        {
            uint me = GetCurrentThreadId(), it = GetWindowThreadProcessId(h, IntPtr.Zero); IntPtr r; if (!AttachThreadInput(me, it, true)) throw new Exception("它不接受保存指令");
            var was = new byte[256]; GetKeyboardState(was);
            try
            {
                foreach (var k in keys)
                {
                    var now = new byte[256]; if (k.Ctrl) now[0x11] = now[0xA2] = 0x80; long scan = MapVirtualKey((uint)k.Vk, 0) << 16;
                    now[k.Vk] = 0x80; SetKeyboardState(now); SendMessageTimeout(h, 0x100, new IntPtr(k.Vk), new IntPtr(1 | scan), 2, 2000, out r);
                    now[k.Vk] = 0; SetKeyboardState(now); SendMessageTimeout(h, 0x101, new IntPtr(k.Vk), new IntPtr(unchecked((int)(0xC0000001 | (uint)scan))), 2, 2000, out r); Thread.Sleep(120);
                }
            }
            finally { SetKeyboardState(was); AttachThreadInput(me, it, false); }
        }
    }
}
