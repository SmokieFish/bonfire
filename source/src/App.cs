using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;

[assembly: AssemblyTitle("篝火")]
[assembly: AssemblyDescription("给真实生活加上自动存档")]
[assembly: AssemblyProduct("篝火")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.1", FrameworkDisplayName = ".NET Framework 4.7.1")]

namespace Bonfire
{
    class App : Application
    {
        const string Ver = "1.4";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Bonfire";
        Store store; Config cfg; Recorder rec; WF.NotifyIcon tray; MainWindow main; CardWindow card; SettingsWindow settings; HwndSource keys; NoteWindow noting;
        System.Drawing.Icon lit, cold; bool ending;

        [STAThread]
        static void Main(string[] args)
        {
            int di = Array.IndexOf(args, "--data");
            string dir = di >= 0 && di + 1 < args.Length ? args[di + 1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".bonfire");
            string tag = @"Local\Bonfire-" + BitConverter.ToString(System.Security.Cryptography.MD5.Create().ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(dir).ToLowerInvariant()))).Replace("-", "").Substring(0, 12);
            bool first; using (var mx = new Mutex(true, tag, out first))
            {
                string[] verbs = { "show", "save", "quit" };
                var evs = verbs.Select(v => new EventWaitHandle(false, EventResetMode.AutoReset, tag + "-" + v)).ToArray();
                // 正在跑的是别的版本：请它存档退出，由这个版本接班
                EventWaitHandle same = null;
                if (!first && !args.Contains("--save") && !args.Contains("--quit") && !EventWaitHandle.TryOpenExisting(tag + "-v" + Ver, out same))
                { evs[2].Set(); try { first = mx.WaitOne(20000); } catch (AbandonedMutexException) { first = true; } evs[2].Reset(); }
                if (same != null) same.Dispose();
                if (!first) { Native.AllowSetForegroundWindow(-1); evs[args.Contains("--save") ? 1 : args.Contains("--quit") ? 2 : 0].Set(); return; }
                if (args.Contains("--quit")) return;
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.Startup += (s, e) => app.Begin(dir, args.Contains("--autostart"), evs, di >= 0);
                using (new EventWaitHandle(false, EventResetMode.ManualReset, tag + "-v" + Ver)) app.Run();
            }
        }

        void Begin(string dir, bool auto, EventWaitHandle[] evs, bool custom)
        {
            store = new Store(dir); cfg = store.LoadConfig(); Ui.Load();
            DispatcherUnhandledException += (s, e) => { store.Log(e.Exception); e.Handled = true; };
            if (!cfg.agreed)
            {
                var w = new WelcomeWindow(); w.ShowDialog();
                if (!w.Agreed) { Shutdown(); return; }
                cfg.agreed = true; cfg.screenshots = w.Shots.IsChecked == true; cfg.aiSessions = w.Ai.IsChecked == true; cfg.webPages = w.Web.IsChecked == true; cfg.askedNew = true; store.SaveConfig(cfg);
                if (w.Auto.IsChecked == true) SetAuto(true);
            }
            else if (!custom && IsAuto()) SetAuto(true);      // 程序被挪了位置也能跟上；另开数据目录的副本不许改
            Pages.On = cfg.webPages; store.Purge(cfg.keepDays);

            rec = new Recorder(store, cfg);
            rec.Returned += (sp, away, again) => Post(() => Back(sp, away, again));
            rec.GameStarted += () => Post(CloseCard);
            rec.Saved += sp => Post(() => { if (main != null) main.Reload(); });
            SystemEvents.SessionSwitch += (s, e) => { if (e.Reason == SessionSwitchReason.SessionLock) rec.Locked = true; else if (e.Reason == SessionSwitchReason.SessionUnlock) rec.Locked = false; };
            Native.ShutdownFirst(); var hidden = Hidden();
            if (hidden != IntPtr.Zero) end = new EndWatch(hidden, rec.EndSession, () => { ending = true; Quit(); });
            else SessionEnding += (s, e) => { ending = true; rec.EndSession(); rec.Stop(); };

            MakeTray(); MakeKeys();
            for (int i = 0; i < evs.Length; i++) { int n = i; ThreadPool.RegisterWaitForSingleObject(evs[i], (a, b) => Post(() => { if (n == 0) ShowMain(); else if (n == 1) Note(); else Quit(); }), null, -1, false); }

            var lost = store.PromoteRolling();
            var woke = store.AdoptDesk(Native.LogonMs()); var last = woke ?? lost ?? store.Latest();
            rec.Start();
            bool unread = last != null && last.returned == 0;
            var gone = last == null ? TimeSpan.Zero : DateTime.Now - Tm.At(last.at);
            if (!auto) ShowMain(); else if (unread && (woke != null || gone.TotalMinutes >= 5)) Back(last, gone, false);
            if (auto && woke != null && cfg.autoRestore) After(8, () => RestoreDesk(woke));      // 让别的自启程序先起来，免得重复打开
        }

        void Post(Action a) { Dispatcher.BeginInvoke(a); }
        static void After(double sec, Action a) { var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(sec) }; t.Tick += (s, e) => { t.Stop(); a(); }; t.Start(); }

        /// <summary>
        /// 关机分两步：先问每个窗口“可以吗”，都同意了才真的关。WPF 默认在第一步就退出程序，
        /// 于是你一取消关机，篝火就没了。这里改成：第一步只存档，确定要关才退出。
        /// </summary>
        IntPtr Hidden()      // WPF 接收关机消息的隐藏窗口没有公开；.NET Framework 已定型，取不到就退回默认做法
        {
            try
            {
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public; var box = typeof(Application).GetField("_parkingHwnd", f).GetValue(this);
                var w = box.GetType().GetProperty("Value", f) == null ? box : box.GetType().GetProperty("Value", f).GetValue(box); return (IntPtr)w.GetType().GetProperty("Handle", f).GetValue(w);
            }
            catch { return IntPtr.Zero; }
        }
        class EndWatch : WF.NativeWindow
        {
            readonly Action ask, go;
            public EndWatch(IntPtr h, Action ask, Action go) { this.ask = ask; this.go = go; AssignHandle(h); }
            protected override void WndProc(ref WF.Message m)
            {
                if (m.Msg == 0x11) { try { ask(); } catch { } m.Result = new IntPtr(1); return; }
                if (m.Msg == 0x16) { if (m.WParam != IntPtr.Zero) go(); m.Result = IntPtr.Zero; return; }
                base.WndProc(ref m);
            }
        }
        EndWatch end;

        // —— 恢复整个桌面 ——
        bool restoring;
        void RestoreDesk(SavePoint sp)
        {
            if (restoring || sp.desk.Count == 0) return;
            restoring = true; CloseCard(); new Toast("正在恢复桌面，共 " + sp.desk.Count + " 个窗口…").Show();
            var th = new Thread(() =>
            {
                Desk.Result r = null; try { r = Desk.Restore(sp.desk); } catch (Exception e) { store.Log(e); }
                Post(() => { restoring = false; if (r != null && r.Back > 0 && r.Missing.Count == 0) new Banner("重返篝火", r.Text).Show(); else new Toast(r == null ? "恢复桌面时出错了" : r.Text, 8).Show(); });
            }) { IsBackground = true }; th.SetApartmentState(ApartmentState.STA); th.Start();
        }

        // —— 前情提要 ——
        void Back(SavePoint sp, TimeSpan away, bool again)
        {
            var back = DateTime.Now; var scan = Task.Run(() => News.Scan(cfg, back - away, back));
            scan.ContinueWith(t => { if (t.IsFaulted) store.Log(t.Exception); else Post(() => Keep(sp, t.Result, back)); });
            if (!again) ShowCard(sp, away, scan, false);
            else scan.ContinueWith(t => { if (!t.IsFaulted && t.Result.Worth) Post(() => ShowCard(sp, away, scan, true)); });   // 刚提醒过，有新消息才再弹
        }

        /// <summary>把离开期间的新消息写回那份存档。</summary>
        void Keep(SavePoint sp, News n, DateTime back)
        {
            foreach (var a in n.Agents) { sp.agents.RemoveAll(x => x.id == a.id); sp.agents.Add(a); }
            foreach (var c in n.Changes) { sp.changes.RemoveAll(x => x.dir == c.dir); sp.changes.Add(c); }
            if (sp.returned == 0) sp.returned = Tm.Ms(back);
            try { if (File.Exists(Path.ChangeExtension(store.ShotPath(sp), ".json"))) store.Write(sp, null); } catch (Exception e) { store.Log(e); }
            if (main != null) main.Reload();
        }

        void ShowCard(SavePoint sp, TimeSpan away, Task<News> news, bool brief, int tries = 0)
        {
            // 还在全屏里就等一等，最多等 15 分钟
            if (Native.DoNotDisturb() || rec.InGame)
            {
                if (tries > 30 || rec.InGame) return;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; t.Tick += (s, e) => { t.Stop(); ShowCard(sp, away, news, brief, tries + 1); }; t.Start(); return;
            }
            CloseCard();
            var c = card = new CardWindow(sp, store.ShotPath(sp), away, ShowMain, brief, () => RestoreDesk(sp)); c.Closed += (s, e) => { if (card == c) card = null; }; c.Show();
            news.ContinueWith(t => { if (!t.IsFaulted) Post(() => { if (card == c) c.ShowNews(t.Result); }); });
        }
        void CloseCard() { if (card != null) card.Close(); }

        void ShowMain()
        {
            CloseCard();
            if (main == null) { main = new MainWindow(store, Status, () => Settings(false), RestoreDesk); main.Closed += (s, e) => { main = null; GC.Collect(); }; main.Topmost = true; main.Show(); }
            if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
            // 系统有时不给焦点。那就先置顶几秒，保证它露在最上面，之后恢复成普通窗口
            var m = main; m.Topmost = true; Native.Raise(new WindowInteropHelper(m).Handle); m.Activate();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Native.GetForegroundWindow() == new WindowInteropHelper(m).Handle ? 0.1 : 6) };
            t.Tick += (s, e) => { t.Stop(); m.Topmost = false; }; t.Start();
            if (!cfg.askedNew) { cfg.askedNew = true; store.SaveConfig(cfg); Settings(true); }
        }
        void Settings(bool whatsNew)
        {
            if (settings != null) { settings.Activate(); return; }
            settings = new SettingsWindow(cfg, () => store.SaveConfig(cfg), IsAuto(), SetAuto, whatsNew); settings.Closed += (s, e) => settings = null;
            if (main != null) { settings.Owner = main; settings.WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            settings.Show(); settings.Activate();
        }
        string Status() { return rec.Paused ? "已暂停记录" : "正在记录。Ctrl+Alt+F5 存档，Ctrl+Alt+F9 读档"; }

        void Note()
        {
            if (noting != null || rec.InGame || rec.Paused) return;
            noting = new NoteWindow(cfg.wholeDesk, cfg.saveFiles ? () => Unsaved.Find(new Classifier(cfg)) : (Func<List<Dirty>>)null, d => Unsaved.Save(d)); noting.ShowDialog(); var text = noting.Result; var then = noting.Then; int kept = noting.Kept; noting = null;
            if (text == null) return;
            var sp = rec.SaveNow(text, "manual");
            if (then == null)
            {
                if (sp == null) new Toast("还没有可存的内容" + (kept > 0 ? "，不过存上了 " + kept + " 处文件" : "")).Show();
                else new Banner("篝火已燃", (sp.desk.Count > 0 ? "已存档，连同桌面上 " + sp.desk.Count + " 个窗口" : "已存档") + (kept > 0 ? "，存上了 " + kept + " 处文件" : "")).Show();
                return;
            }
            // 正常关机，不强制：有没保存的文档时，Windows 会停下来等你。/t 必须是 0，大于 0 会变成强制关闭
            if (then == "shutdown") System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });
            else WF.Application.SetSuspendState(WF.PowerState.Hibernate, false, false);
        }

        void QuickLoad()
        {
            if (rec.InGame) return;
            if (card != null) { card.LoadAll(); return; }
            var sp = store.Latest(); if (sp == null) { new Toast("还没有存档").Show(); return; }
            var l = sp.items.Take(5).ToList();
            Task.Run(() => { Pages.Fill(l, Tm.At(sp.at)); return Resolver.OpenAll(l); }).ContinueWith(t => Post(() => new Toast(t.Result > 0 ? "已读档：" + Trim(Ui.Headline(sp), 24) : "那些窗口都找不回来了").Show()));
        }
        static string Trim(string s, int n) { return s.Length > n ? s.Substring(0, n) + "…" : s; }

        // —— 热键与托盘 ——
        void MakeKeys()
        {
            keys = new HwndSource(new HwndSourceParameters("BonfireKeys") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            keys.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg == 0x0312) { handled = true; if (w.ToInt32() == 1) Post(Note); else Post(QuickLoad); }
                return IntPtr.Zero;
            });
            const uint mod = 0x4003; // Ctrl+Alt，不连发
            bool a = Native.RegisterHotKey(keys.Handle, 1, mod, 0x74), b = Native.RegisterHotKey(keys.Handle, 2, mod, 0x78);
            if (!a || !b) tray.ShowBalloonTip(6000, "篝火", (a ? "Ctrl+Alt+F9" : b ? "Ctrl+Alt+F5" : "Ctrl+Alt+F5 和 F9") + " 被别的程序占用了，可以从托盘菜单操作。", WF.ToolTipIcon.Info);
        }

        static System.Drawing.Icon Ico(string n) { using (var s = typeof(App).Assembly.GetManifestResourceStream(n)) return new System.Drawing.Icon(s, WF.SystemInformation.SmallIconSize); }
        void MakeTray()
        {
            lit = Ico("bonfire.ico"); cold = Ico("cold.ico");
            tray = new WF.NotifyIcon { Icon = lit, Text = "篝火：正在记录", Visible = true, ContextMenuStrip = new WF.ContextMenuStrip() };
            SoulsMenu.Dress(tray.ContextMenuStrip); tray.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) ShowMain(); };
            tray.ContextMenuStrip.Opening += (s, e) => { Menu(tray.ContextMenuStrip); e.Cancel = false; };
        }
        void Menu(WF.ContextMenuStrip m)
        {
            m.Items.Clear();
            Action<WF.ToolStripItemCollection, string, bool, Action> add = (c, t, on, a) => { var i = SoulsMenu.Item(t); i.Checked = on; i.Click += (s, e) => a(); c.Add(i); };
            add(m.Items, "打开篝火", false, ShowMain);
            add(m.Items, "存档，或存档后关机…\tCtrl+Alt+F5", false, () => Post(Note));
            add(m.Items, "读取最近的存档\tCtrl+Alt+F9", false, QuickLoad);
            m.Items.Add(new WF.ToolStripSeparator());
            add(m.Items, "暂停记录", rec.Paused, () => { if (rec.Paused) rec.Resume(); else rec.Pause(); tray.Icon = rec.Paused ? cold : lit; tray.Text = rec.Paused ? "篝火：已暂停" : "篝火：正在记录"; if (main != null) main.Reload(); });
            add(m.Items, "设置…", false, () => Post(() => Settings(false)));
            var g = new WF.ToolStripMenuItem("哪些程序算游戏"); m.Items.Add(g); SoulsMenu.Dress(g.DropDown);
            List<string> ps; lock (rec.RecentProcs) ps = rec.RecentProcs.ToList();
            foreach (var p in ps) { var n = p; bool on = rec.Cls.GameName(n) != null; add(g.DropDownItems, Classifier.AppName(n, null), on, () => { if (on) { cfg.alsoGames.Remove(n); cfg.notGames.Add(n); } else { cfg.notGames.Remove(n); cfg.alsoGames.Add(n); } store.SaveConfig(cfg); }); }
            if (ps.Count == 0) g.Enabled = false;
            m.Items.Add(new WF.ToolStripSeparator());
            add(m.Items, "打开数据文件夹", false, () => System.Diagnostics.Process.Start("explorer.exe", "\"" + store.Dir + "\""));
            add(m.Items, "清空所有记录…", false, () =>
            {
                var ask = new AskWindow("清空所有记录？", "所有存档、截图和窗口历史都会被永久删除，无法恢复。", "永久删除"); ask.ShowDialog(); if (!ask.Yes) return;
                rec.Forget(); if (main != null) main.Reload();
            });
            add(m.Items, "退出", false, Quit);
        }

        static string Exe { get { return Assembly.GetExecutingAssembly().Location; } }
        static bool IsAuto() { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null; }
        static void SetAuto(bool on)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(RunName, "\"" + Exe + "\" --autostart"); else k.DeleteValue(RunName, false);
        }

        void Quit()
        {
            if (!ending) { rec.SaveNow(null, "quit"); store.ClearDesk(); }
            rec.Stop(); store.ClearRolling(); tray.Visible = false; tray.Dispose();
            Native.UnregisterHotKey(keys.Handle, 1); Native.UnregisterHotKey(keys.Handle, 2);
            Shutdown();
        }
    }
}
