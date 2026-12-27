using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Bonfire
{
    static class Ui
    {
        public static ResourceDictionary Theme;
        public static void Load()
        {
            using (var s = typeof(Ui).Assembly.GetManifestResourceStream("Theme.xaml")) Theme = (ResourceDictionary)XamlReader.Load(s);
            if (Application.Current != null) Application.Current.Resources.MergedDictionaries.Add(Theme);
        }
        public static Brush B(string k) { return (Brush)Theme[k]; }
        public static readonly FontFamily Font = new FontFamily("Palatino Linotype, Microsoft YaHei UI");
        /// <summary>大字用：石刻感的宋体，西文配 Palatino。小字仍用雅黑，宋体在 14px 以下太细</summary>
        public static readonly FontFamily Serif = new FontFamily("Palatino Linotype, SimSun"), Hand = new FontFamily("KaiTi, SimSun");
        public static readonly FontFamily Plain = new FontFamily("Microsoft YaHei UI");

        public static TextBlock T(string text, double size, string brush, bool bold = false, bool wrap = false)
        {
            return new TextBlock { Text = text, FontSize = size, Foreground = B(brush), FontFamily = bold && size >= 15 ? Serif : Plain, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        }
        public static T M<T>(this T e, double l, double t = 0, double r = 0, double b = 0) where T : FrameworkElement { e.Margin = new Thickness(l, t, r, b); return e; }
        public static Button Btn(string text, string style, Action click)
        {
            var b = new Button { Content = text, Style = (Style)Theme[style], FontFamily = style == "Row" ? Plain : Serif }; b.Click += (s, e) => click(); return b;
        }
        public static void Prep(Window w)
        {
            w.Background = B("Ash"); w.FontFamily = Plain; w.UseLayoutRounding = true; w.SnapsToDevicePixels = true;
            if (Application.Current == null) w.Resources.MergedDictionaries.Add(Theme);
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            w.Icon = Icon;
            w.SourceInitialized += (s, e) => Native.DarkTitle(new WindowInteropHelper(w).Handle);
        }
        static ImageSource icon;
        public static ImageSource Icon { get { if (icon == null) using (var s = typeof(Ui).Assembly.GetManifestResourceStream("bonfire.ico")) icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); return icon; } }

        /// <summary>分区的小标题。</summary>
        public static TextBlock Label(string s) { return T(s, 12, "Gold"); }
        /// <summary>放图标的小格子，像背包里的一格。</summary>
        public static FrameworkElement Slot(ImageSource ic) { return new Border { Width = 26, Height = 26, BorderBrush = B("Line"), BorderThickness = new Thickness(1), Background = B("Panel"), Child = ic == null ? null : new Image { Source = ic, Width = 18, Height = 18 } }.M(0, 0, 10, 0); }

        public static BitmapSource Jpg(string path, int width)
        {
            try
            {
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad;
                if (width > 0) b.DecodePixelWidth = width; b.StreamSource = new MemoryStream(File.ReadAllBytes(path)); b.EndInit(); b.Freeze(); return b;
            }
            catch { return null; }
        }

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();
        public static ImageSource AppIcon(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null; ImageSource r;
            if (icons.TryGetValue(exe, out r)) return r;
            try { using (var i = System.Drawing.Icon.ExtractAssociatedIcon(exe)) { r = Imaging.CreateBitmapSourceFromHIcon(i.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); r.Freeze(); } } catch { }
            return icons[exe] = r;
        }

        public static string Reason(SavePoint s)
        {
            switch (s.reason)
            {
                case "game": return "去玩《" + (s.game ?? "游戏") + "》之前";
                case "idle": return "离开座位之前"; case "lock": return "锁屏之前"; case "sleep": return "电脑睡眠之前";
                case "shutdown": return "关机之前"; case "crash": return "意外中断之前"; case "quit": return "退出篝火之前"; case "pause": return "暂停记录之前";
                default: return "手动存档";
            }
        }
        public static string Headline(SavePoint s) { return s.items.Count > 0 ? s.items[0].title : !string.IsNullOrEmpty(s.note) ? s.note : s.desk.Count > 0 ? "整个桌面，" + s.desk.Count + " 个窗口" : "空存档"; }
    }

    /// <summary>一份存档的内容。弹出的卡片和主窗口右侧共用它。</summary>
    class RecapView : StackPanel
    {
        public Action Done = () => { }, Refreshed = () => { };
        readonly StackPanel away = new StackPanel(), list = new StackPanel().M(-9, 0, -9, 0);
        readonly bool brief;
        readonly List<SaveItem> items;

        /// <param name="brief">这份存档已经提醒过：先说新消息，当时在做什么放后面，不再放截图</param>
        public RecapView(SavePoint sp, string shot, double shotHeight, bool card, bool brief = false)
        {
            items = sp.items; this.brief = brief;
            if (brief) Children.Add(away);
            var img = sp.shot && !brief ? Ui.Jpg(shot, 960) : null;
            if (img != null)
                Children.Add(new Border { Height = shotHeight, BorderThickness = new Thickness(1), BorderBrush = Ui.B("Line"),
                    Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top, AlignmentX = AlignmentX.Left } }.M(0, 0, 0, 16));

            if (!string.IsNullOrEmpty(sp.note))
            {
                Children.Add(Ui.Label("你留的话"));
                var said = Ui.T(sp.note, card ? 21 : 25, "Ember", true, true).M(0, 7, 0, 18); said.FontFamily = Ui.Hand; Children.Add(said);
            }
            if (items.Count > 0)
            {
                Children.Add(Ui.Label("当时在做"));
                Children.Add(list); double big = brief ? 15 : !string.IsNullOrEmpty(sp.note) ? 17 : card ? 19 : 22; int max = brief ? 3 : card ? 5 : 6;
                FillList(big, max);
                // 网址要去浏览器历史里查，查到了再把“切过去”换成“打开网页”
                if (Pages.On && items.Any(i => Classifier.IsBrowser(i.proc)))
                {
                    var ui = Dispatcher; var at = Tm.At(sp.at);
                    Task.Run(() => Pages.Fill(items, at)).ContinueWith(t => { if (!t.IsFaulted && t.Result > 0) ui.BeginInvoke(new Action(() => { FillList(big, max); Refreshed(); })); });
                }
            }
            if (!brief) Children.Add(away);
            ShowNews(sp.agents, sp.changes, card);
            if (sp.desk.Count > 0) ShowDesk(sp.desk, card);
        }

        /// <summary>重新开机后还没打开的窗口数。卡片据此决定要不要提“恢复整个桌面”。</summary>
        public int Absent;
        void ShowDesk(List<DeskWin> desk, bool card)
        {
            Absent = Desk.Absent(desk).Count;
            if (card && Absent < 2) return;       // 窗口都还在，就别提了
            Children.Add(Art.Rule().M(0, 12, 0, 9));
            Children.Add(Ui.Label("当时整个桌面，" + desk.Count + " 个窗口"));
            if (card) { var s = Ui.T(Desk.Summary(desk), 13, "Text", false, true).M(0, 4, 0, 0); s.LineHeight = 20; s.MaxHeight = 60; Children.Add(s); return; }
            var states = Resolver.Check(desk.Cast<SaveItem>().ToList()); var p = new StackPanel().M(-9, 4, -9, 0); Children.Add(p);
            for (int i = 0; i < desk.Count; i++) p.Children.Add(Row(desk[i], states[i], 0));
        }

        void FillList(double big, int max)
        {
            var states = Resolver.Check(items); list.Children.Clear();
            list.Children.Add(Row(items[0], states[0], big));
            if (items.Count > 1) list.Children.Add(Ui.Label("前后还用过").M(9, 10, 0, 2));
            for (int i = 1; i < items.Count && i < max; i++) list.Children.Add(Row(items[i], states[i], 0));
        }

        /// <param name="big">大于 0 时按主线任务排版，用这个字号</param>
        UIElement Row(SaveItem it, Resolver.State st, double big)
        {
            var d = new DockPanel { LastChildFill = true };
            var ic = Ui.AppIcon(Resolver.CurrentExe(it));
            if (big > 0) { }
            else d.Children.Add(Ui.Slot(ic));
            var status = Ui.T(st == Resolver.State.Open ? "切过去" : st == Resolver.State.CanReopen ? (it.kind == "web" ? "打开网页" : it.kind == "browser" ? "恢复标签页" : "重新打开") : it is DeskWin ? "要自己开" : "已关闭", 12, st == Resolver.State.Gone ? "Muted" : "Ember").M(12, 0, 0, 0);
            DockPanel.SetDock(status, Dock.Right); d.Children.Add(status);
            if (it.last) { var tag = Ui.T("最后停在这", 12, "Muted").M(12, 0, 0, 0); DockPanel.SetDock(tag, Dock.Right); d.Children.Add(tag); }
            if (big > 0)
            {
                var p = new StackPanel(); var h = Ui.T(it.title, big, "Text", true, true); h.MaxHeight = big * 2.9; p.Children.Add(h);
                p.Children.Add(Ui.T((string.IsNullOrEmpty(it.context) ? "" : it.context + "，") + it.app + "，前后 " + Tm.Span(it.seconds), 13, "Muted").M(0, 3, 0, 0)); d.Children.Add(p);
            }
            else d.Children.Add(Ui.T(Desk.Name(it), 13, st == Resolver.State.Gone ? "Muted" : "Text"));
            var b = new Button { Style = (Style)Ui.Theme["Row"], Content = d, ToolTip = it.app + "：" + it.title + (it.path != null ? "\n" + it.path : "") + (st == Resolver.State.Gone && Classifier.IsBrowser(it.proc) ? "\n浏览器窗口已关闭，可在浏览器里按 Ctrl+Shift+T 找回" + (Pages.On ? "" : "。\n想直接回到这一页，可以在设置里打开“找回具体网页”") : "") };
            if (st != Resolver.State.Gone) b.Click += (s, e) => { if (Resolver.Open(it)) Done(); else { status.Text = "没打开"; status.Foreground = Ui.B("Muted"); } };
            else b.Cursor = Cursors.Arrow;
            return b;
        }

        public bool CanLoad { get { return items.Count > 0 && Resolver.Check(items).Any(s => s != Resolver.State.Gone); } }
        public void LoadAll() { var l = items.Take(5).ToList(); Done(); Task.Run(() => Resolver.OpenAll(l)); }

        static string StateText(Agent a)
        {
            switch (a.state) { case "ask": return "在等你回答"; case "error": return "出错停下了"; case "stuck": return "停在半路"; case "busy": return "还在干"; default: return Tm.At(a.at).ToString("HH:mm") + " 做完"; }
        }

        public void ShowNews(List<Agent> ags, List<Change> cs, bool card)
        {
            away.Children.Clear();
            if (cs.Count + ags.Count == 0) return;
            if (!brief) away.Children.Add(Art.Rule().M(0, 10, 0, 9));
            if (ags.Count > 0)
            {
                int wait = ags.Count(a => a.state != "busy");
                away.Children.Add(Ui.T(wait > 0 ? "你不在的时候，有 " + wait + " 个 AI 会话在等你" : "你不在的时候，AI 还在干活", 12, "Gold").M(0, 0, 0, 4));
                var al = new StackPanel().M(-9, 0, -9, brief || cs.Count > 0 ? 12 : 0); away.Children.Add(al);
                foreach (var x in ags.Take(card ? 3 : 8))
                {
                    var a = x; var p = new StackPanel(); var top = new DockPanel();
                    var st = Ui.T(StateText(a), 12, a.state == "busy" ? "Muted" : "Ember").M(12, 0, 0, 0); DockPanel.SetDock(st, Dock.Right); top.Children.Add(st);
                    top.Children.Add(Ui.T(a.title, 13, "Text", true)); p.Children.Add(top);
                    string sub = (a.files > 0 ? "改了 " + a.files + " 个文件。" : "") + (a.state == "stuck" ? "可能在等你批准。" : "") + a.text;
                    if (sub.Length > 0) { var t = Ui.T(sub, 12, "Muted", false, true).M(0, 3, 0, 0); t.LineHeight = 18; t.MaxHeight = card ? 36 : 54; p.Children.Add(t); }
                    var b = Ui.Btn("", "Row", () => { if (Resolver.OpenAgent(a)) Done(); else { st.Text = "没打开"; st.Foreground = Ui.B("Muted"); } });
                    b.Content = p; b.ToolTip = "切到 " + a.app + "，会话叫“" + a.title + "”"; al.Children.Add(b);
                }
                if (card && ags.Count > 3) al.Children.Add(Ui.T("还有 " + (ags.Count - 3) + " 个，在“所有存档”里", 12, "Muted").M(9, 4, 0, 0));
            }
            if (cs.Count == 0) return;
            away.Children.Add(Ui.T(ags.Count > 0 ? "另外这些地方也有改动" : "你不在的时候，这些地方有动静", 12, "Gold").M(0, 0, 0, 4));
            var list = new StackPanel().M(-8, 0, -8, brief ? 12 : 0); away.Children.Add(list);
            foreach (var c in cs.Take(card && ags.Count > 0 ? 2 : 4))
            {
                var d = new DockPanel();
                var n = Ui.T(c.files + " 个文件", 12, "Ember").M(12, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n);
                var t = Ui.T(c.name, 13, "Text"); t.Inlines.Add(new System.Windows.Documents.Run("　最近是 " + c.latest) { Foreground = Ui.B("Muted"), FontSize = 12 }); d.Children.Add(t);
                var dir = c.dir; var b = Ui.Btn("", "Row", () => { if (!Resolver.OpenDir(dir)) { n.Text = "没打开"; n.Foreground = Ui.B("Muted"); } });
                b.Content = d; b.ToolTip = dir; list.Children.Add(b);
            }
        }
    }

    /// <summary>右下角的“前情提要”。不抢焦点，不盖全屏。</summary>
    class CardWindow : Window
    {
        readonly RecapView view; readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; int left = 60;
        public CardWindow(SavePoint sp, string shot, TimeSpan away, Action openMain, bool brief = false, Action restoreDesk = null)
        {
            Ui.Prep(this); Title = "篝火"; Width = 450; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false; ShowActivated = false; Topmost = true;
            view = new RecapView(sp, shot, 170, true, brief) { Done = Close };

            // 断电、蓝屏回来，用那句大家都懂的话
            bool died = sp.reason == "crash"; var head = new DockPanel();
            head.Children.Add(Art.Fire(46, !died).M(-4, 0, 10, 0));
            var x = Ui.Btn("✕", "Row", Close); x.Foreground = Ui.B("Muted"); x.ToolTip = "关掉"; x.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; head.Children.Add(names); names.Children.Add(Ui.T(died ? "你死了" : "灰烬大人，欢迎归来", died ? 23 : 19, died ? "Blood" : "Text", true));
            names.Children.Add(Ui.T((died ? "电脑意外中断，进度还在。" : "") + "离开了 " + Tm.Span(away.TotalSeconds), 12, "Muted").M(0, 4, 0, 0));
            var top = new StackPanel(); top.Children.Add(head); top.Children.Add(Art.Rule().M(0, 8, 0, 9));

            var foot = new Grid().M(0, 16, 0, 0); foot.ColumnDefinitions.Add(new ColumnDefinition()); foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool whole = restoreDesk != null && view.Absent >= 2;
            if (whole) { primary = () => { Close(); restoreDesk(); }; var rb = Ui.Btn("恢复整个桌面", "Primary", primary); rb.ToolTip = "把当时的窗口都打开，放回原来的位置（Ctrl+Alt+F9）"; foot.Children.Add(rb); }
            var load = Ui.Btn(whole ? "只读档" : "读档，接着干", whole ? "Btn" : "Primary", view.LoadAll); if (whole) { load.M(8); Grid.SetColumn(load, 1); if (sp.items.Count == 0) load.Visibility = Visibility.Collapsed; }
             load.IsEnabled = view.CanLoad; load.ToolTip = whole ? "只打开手头在做的那几件" : "把这些窗口都找回来（Ctrl+Alt+F9）"; view.Refreshed = () => load.IsEnabled = view.CanLoad; foot.Children.Add(load);
            var all = Ui.Btn("所有存档", "Btn", () => { Close(); openMain(); }).M(8); Grid.SetColumn(all, 2); foot.Children.Add(all);

            // 内容再多也不超出屏幕：头尾固定，中间滚动
            var body = new DockPanel().M(24, 18, 24, 22); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); body.Children.Add(top); body.Children.Add(foot);
            body.Children.Add(new ScrollViewer { Content = view, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); MaxHeight = SystemParameters.WorkArea.Height - 24;
            Content = new Frame { Glow = !died, Child = body }; Art.Rise(this);
            SourceInitialized += (s, e) => Native.NoActivate(new WindowInteropHelper(this).Handle);
            SizeChanged += (s, e) => Place(); Loaded += (s, e) => Place();
            timer.Tick += (s, e) => { if (IsMouseOver) left = Math.Max(left, 15); else if (--left <= 0) Close(); };
            Loaded += (s, e) => timer.Start(); Closed += (s, e) => timer.Stop();
        }
        void Place() { var a = SystemParameters.WorkArea; Left = a.Right - ActualWidth - 16; Top = Math.Max(a.Top + 8, a.Bottom - ActualHeight - 16); }
        Action primary;
        public void LoadAll() { if (primary != null) primary(); else if (view.CanLoad) view.LoadAll(); }
        public void ShowNews(News n) { view.ShowNews(n.Agents, n.Changes, true); }
    }

    /// <summary>Ctrl+Alt+F5：坐火，并给回来的自己留一句话。</summary>
    class NoteWindow : Window
    {
        public string Result, Then;
        /// <summary>顺便存上了几份别的程序里的文件</summary>
        public int Kept;
        readonly TextBox box; readonly TextBlock hint; readonly StackPanel files = new StackPanel(); readonly WrapPanel row = new WrapPanel(); readonly Func<Dirty, string> save;
        readonly List<Tuple<Dirty, CheckBox, TextBlock>> rows = new List<Tuple<Dirty, CheckBox, TextBlock>>(); Task<List<Dirty>> looking; bool busy;

        public NoteWindow(bool wholeDesk = true, Func<List<Dirty>> find = null, Func<Dirty, string> saveOne = null)
        {
            save = saveOne;
            Ui.Prep(this); Title = "存档"; Width = 540; SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            box = new TextBox { Style = (Style)Ui.Theme["Input"], Tag = "比如：先把登录页的报错修掉", FontFamily = Ui.Plain, MaxLength = 200 };
            var body = new StackPanel().M(32, 20, 32, 24);
            var fire = new Grid { Height = 78, HorizontalAlignment = HorizontalAlignment.Center }; fire.Children.Add(Art.Sparks(130, 78, 9)); fire.Children.Add(Art.Fire(74, true, true)); body.Children.Add(fire);
            var ask = Ui.T("回来以后，第一件事做什么？", 20, "Text", true).M(0, 10, 0, 0); ask.HorizontalAlignment = HorizontalAlignment.Center; body.Children.Add(ask); body.Children.Add(Art.Rule().M(30, 10, 30, 12));
            body.Children.Add(box); hint = Ui.T("不写也行。" + (wholeDesk ? "桌面上所有窗口和位置会一起记下。" : "") + "回车存档，Esc 取消", 12, "Muted", false, true).M(0, 10, 0, 0); body.Children.Add(hint);
            body.Children.Add(new ScrollViewer { Content = files, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); row.HorizontalAlignment = HorizontalAlignment.Center; body.Children.Add(row.M(0, 18, 0, 0));
            var keep = Ui.Btn("存档", "Primary", () => Go(null)).M(0, 0, 8, 0); keep.Padding = new Thickness(38, 9, 38, 9); row.Children.Add(keep);
            Button off = null; bool sure = false; off = Ui.Btn("存档并关机", "Btn", () => { if (!sure) { sure = true; off.Content = "再点一次，关机"; return; } Go("shutdown"); }).M(0, 0, 8, 0); off.ToolTip = "正常关机。开机后篝火会问你要不要恢复整个桌面"; row.Children.Add(off);
            if (Native.CanHibernate) { var hib = Ui.Btn("存档并休眠", "Btn", () => Go("hibernate")); hib.ToolTip = "同样会断电，但回来时一切原封不动，包括没保存的内容和正在运行的程序"; row.Children.Add(hib); }
            Content = new Frame { Glow = true, Child = body }; Art.Rise(this);
            Loaded += async (s, e) => { Activate(); box.Focus(); if (find == null) return; looking = Task.Run(find); try { Fill(await looking); } catch { } };
            PreviewKeyDown += (s, e) => { if (busy) e.Handled = true; else if (e.Key == Key.Escape) Close(); else if (e.Key == Key.Enter && e.ImeProcessedKey == Key.None && box.IsKeyboardFocused) { e.Handled = true; Go(null); } };
            Closing += (s, e) => { if (busy) e.Cancel = true; };
        }

        public void Fill(List<Dirty> l)
        {
            if (rows.Count > 0 || l.Count == 0) return;
            files.Children.Add(Ui.T(l.Any(d => d.Why == null) ? "这些文件还没保存，会先替你存上" : "这些文件还没保存，得你自己来", 12, "Gold").M(0, 18, 0, 2));
            foreach (var d in l)
            {
                var g = new DockPanel().M(0, 8, 0, 0); var note = Ui.T(d.Why ?? d.App, 12, "Muted").M(12, 0, 4, 0); DockPanel.SetDock(note, Dock.Right); g.Children.Add(note);
                var c = new CheckBox { Content = Ui.T(d.Name, 14, d.Why == null ? "Text" : "Muted"), IsChecked = d.Why == null, IsEnabled = d.Why == null, ToolTip = d.Files != null ? string.Join("\n", d.Files) : d.Path }; g.Children.Add(c);
                files.Children.Add(g); rows.Add(Tuple.Create(d, c, note));
            }
        }

        /// <summary>先存别人的文件，再存篝火自己的档，这样记下的窗口标题也是存好以后的。</summary>
        internal async void Go(string then)
        {
            if (busy) return; busy = true; Result = box.Text; Then = then; row.IsEnabled = box.IsEnabled = files.IsEnabled = false; int bad = 0;
            try
            {
                if (looking != null) Fill(await looking);
                foreach (var r in rows.Where(x => x.Item2.IsChecked == true))
                {
                    r.Item3.Text = "正在存"; var why = await Task.Run(() => save(r.Item1)); r.Item3.Text = why ?? "存上了"; r.Item3.Foreground = Ui.B(why == null ? "Muted" : "Ember"); if (why == null) Kept++; else bad++;
                }
            }
            catch { }
            busy = false; if (bad == 0 || then == "hibernate") { Close(); return; }      // 休眠不会丢没保存的内容，不用停下来
            Activate(); row.IsEnabled = files.IsEnabled = true; foreach (var r in rows) r.Item2.IsEnabled = false; row.Children.Clear(); hint.Text = "有 " + bad + " 份没存上，篝火自己的存档不受影响。"; hint.Foreground = Ui.B("Text");
            Then = null; row.Children.Add(Ui.Btn(then == null ? "知道了" : "先不关机", "Primary", Close).M(0, 0, 8, 0)); if (then != null) row.Children.Add(Ui.Btn("仍然关机", "Btn", () => { Then = then; Close(); }));
        }
    }

    /// <summary>一闪而过的小提示。</summary>
    class Toast : Window
    {
        public Toast(string text, double seconds = 2.4)
        {
            Ui.Prep(this); SizeToContent = SizeToContent.WidthAndHeight; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            var p = new StackPanel { Orientation = Orientation.Horizontal }.M(22, 15, 26, 15); p.Children.Add(Art.Fire(26).M(0, 0, 10, 0)); p.Children.Add(Ui.T(text, 13, "Text"));
            Content = new Frame { Glow = true, Child = p }; Art.Rise(this);
            SourceInitialized += (s, e) => Native.NoActivate(new WindowInteropHelper(this).Handle);
            Loaded += (s, e) =>
            {
                var a = SystemParameters.WorkArea; Left = a.Right - ActualWidth - 16; Top = a.Bottom - ActualHeight - 16;
                var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) }; t.Tick += (x, y) => { t.Stop(); Close(); }; t.Start();
            };
        }
    }

    class WelcomeWindow : Window
    {
        public bool Agreed; public readonly CheckBox Shots, Auto, Ai, Web;
        public WelcomeWindow()
        {
            Ui.Prep(this); Title = "篝火"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var p = new StackPanel().M(42, 16, 42, 32);
            var fire = new Grid { Height = 128, HorizontalAlignment = HorizontalAlignment.Center }; fire.Children.Add(Art.Sparks(220, 128, 14)); fire.Children.Add(Art.Fire(120, true, true)); p.Children.Add(fire);
            var big = Ui.T("给真实生活加上自动存档", 26, "Text", true).M(0, 12, 0, 0); big.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(big); p.Children.Add(Art.Rule().M(60, 10, 60, 0));
            Add(p, "你去打游戏、离开座位、锁屏或关机时，篝火会记下你正做到哪。回来时，它在右下角告诉你刚才在干什么、最后停在哪、你不在时哪些项目被改动过。点一下“读档”，窗口就都回来了。");
            p.Children.Add(Ui.T("它会记录", 16, "Gold", true).M(0, 20, 0, 0));
            Add(p, "前台窗口的标题和停留时长，桌面上开着哪些窗口、各在什么位置。存档时附一张当时那个窗口的截图。全部只存在这台电脑上，程序没有任何联网功能。", 4);
            p.Children.Add(Ui.T("它不碰", 16, "Gold", true).M(0, 14, 0, 0));
            Add(p, "键盘输入、聊天内容和对象、无痕窗口、密码管理器。认出有游戏在运行就不截图，也不会打开游戏进程或往里注入任何东西。", 4);
            Shots = new CheckBox { Content = Ui.T("存档附带窗口截图", 13, "Text"), IsChecked = true }.M(0, 22, 0, 0); p.Children.Add(Shots);
            Ai = new CheckBox { Content = Ui.T("回来时告诉我 AI 干完了什么（读本机 Claude Code 和 Codex 的会话记录）", 13, "Text"), IsChecked = false }.M(0, 10, 0, 0); p.Children.Add(Ai);
            Web = new CheckBox { Content = Ui.T("读档时找回具体网页（按标题查浏览器历史里的网址）", 13, "Text"), IsChecked = false }.M(0, 10, 0, 0); p.Children.Add(Web);
            Auto = new CheckBox { Content = Ui.T("开机时自动启动（关机前的进度，要靠它在开机后告诉你）", 13, "Text"), IsChecked = false }.M(0, 10, 0, 0); p.Children.Add(Auto);
            var go = Ui.Btn("点燃篝火", "Primary", () => { Agreed = true; Close(); }).M(0, 26, 0, 0); go.HorizontalAlignment = HorizontalAlignment.Center; go.Padding = new Thickness(56, 11, 56, 11); go.FontSize = 17; p.Children.Add(go);
            Art.Dress(this, "篝火", p);
        }
        static void Add(StackPanel p, string s, double top = 12) { var t = Ui.T(s, 14, "Text", false, true).M(0, top, 0, 0); t.LineHeight = 23; p.Children.Add(t); }
    }

    /// <summary>设置。每一项改了立刻生效。升级后第一次打开时，只问两个新开关。</summary>
    class SettingsWindow : Window
    {
        public SettingsWindow(Config c, Action save, bool auto, Action<bool> setAuto, bool whatsNew = false)
        {
            Ui.Prep(this); Title = whatsNew ? "篝火更新了" : "设置"; Width = 560; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var p = new StackPanel().M(40, 18, 40, 30);
            if (whatsNew)
            {
                p.Children.Add(Ui.T("这几件事由你定", 21, "Text", true));
                var t = Ui.T("前两项要读一些之前没读过的东西，所以默认关着。只在本机读，不联网。", 14, "Muted", false, true).M(0, 8, 0, 0); t.LineHeight = 23; p.Children.Add(t);
            }
            else Head(p, "回来时", 0);
            Check(p, "告诉我 AI 干完了什么", "读 Claude Code 和 Codex 存在本机的会话记录，列出哪些会话做完了、哪些在等你回答。会话标题和最后一句话会写进存档。", c.aiSessions, v => { c.aiSessions = v; save(); }, whatsNew ? 20 : 10);
            Check(p, "找回具体网页", "读档时按标题去浏览器历史里查网址，窗口关了也能回到那一页。支持 Edge、Chrome、Brave、Vivaldi。网址不另外保存。", c.webPages, v => { c.webPages = v; Pages.On = v; save(); }, 16);
            if (whatsNew) DeskChecks(p, c, save, 16);
            else
            {
                Head(p, "整个桌面", 26); DeskChecks(p, c, save, 10);
                Head(p, "记录", 26);
                Check(p, "存档附带窗口截图", null, c.screenshots, v => { c.screenshots = v; save(); }, 10);
                Check(p, "开机时自动启动", null, auto, setAuto, 12);
                Head(p, "时机", 26);
                Step(p, "多久没动键鼠，算离开", c.idleMinutes, new[] { 3, 5, 10, 15, 20, 30, 60 }, "分钟", v => { c.idleMinutes = v; save(); });
                Step(p, "打游戏至少多久，回来才提醒", c.cardAfterGameMinutes, new[] { 5, 10, 20, 30, 60 }, "分钟", v => { c.cardAfterGameMinutes = v; save(); });
                Step(p, "其他离开至少多久，回来才提醒", c.cardAfterAwayMinutes, new[] { 10, 15, 20, 30, 60, 120 }, "分钟", v => { c.cardAfterAwayMinutes = v; save(); });
                Step(p, "记录保留多久（带留言的存档不会过期）", c.keepDays, new[] { 7, 14, 30, 60, 90, 180, 365 }, "天", v => { c.keepDays = v; save(); });
            }
            var ok = Ui.Btn(whatsNew ? "就这样" : "完成", "Primary", Close).M(0, 26, 0, 0); ok.HorizontalAlignment = HorizontalAlignment.Center; ok.Padding = new Thickness(56, 10, 56, 10); p.Children.Add(ok);
            if (whatsNew) { var later = Ui.T("以后随时能在设置里改。", 12, "Muted").M(0, 12, 0, 0); later.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(later); }
            Art.Dress(this, Title, new ScrollViewer { Content = p, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); MaxHeight = SystemParameters.WorkArea.Height - 24;
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
        static void DeskChecks(StackPanel p, Config c, Action save, double top)
        {
            Check(p, "记下整个桌面", "每次存档都记下开着哪些窗口、各在什么位置，关机重启后能一键摆回原样。聊天软件只记开着，不记标题；无痕窗口和游戏不记。", c.wholeDesk, v => { c.wholeDesk = v; save(); }, top);
            Check(p, "重新开机后自动恢复", "关着的话，会先弹卡片问你。", c.autoRestore, v => { c.autoRestore = v; save(); }, 16);
            Check(p, "手动存档时，顺便保存没存的文件", "存档窗口会列出 VS Code、WPS、记事本、Unity 等程序里还没保存的文件，可以逐个取消。没起过文件名的不会动。", c.saveFiles, v => { c.saveFiles = v; save(); }, 16);
        }
        static void Head(StackPanel p, string s, double top) { p.Children.Add(Ui.T(s, 17, "Gold", true).M(0, top, 0, 0)); p.Children.Add(Art.Rule(false, "FadeRight").M(0, 1, 0, 0)); }
        static void Check(StackPanel p, string title, string more, bool on, Action<bool> set, double top)
        {
            var b = new CheckBox { Content = Ui.T(title, 14, "Text"), IsChecked = on }.M(0, top, 0, 0); b.Click += (s, e) => set(b.IsChecked == true); p.Children.Add(b);
            if (more != null) { var t = Ui.T(more, 12, "Muted", false, true).M(28, 4, 0, 0); t.LineHeight = 19; p.Children.Add(t); }
        }
        static void Step(StackPanel p, string title, int val, int[] steps, string unit, Action<int> set)
        {
            var d = new DockPanel().M(0, 8, 0, 0); var show = Ui.T(val + " " + unit, 13, "Text"); show.Width = 72; show.TextAlignment = TextAlignment.Center; Button less = null, more = null;
            Action<int> move = k => { var n = k > 0 ? steps.FirstOrDefault(x => x > val) : steps.LastOrDefault(x => x < val); if (n > 0) { val = n; show.Text = val + " " + unit; set(val); } less.IsEnabled = steps.Any(x => x < val); more.IsEnabled = steps.Any(x => x > val); };
            less = Ui.Btn("", "Row", () => move(-1)); more = Ui.Btn("", "Row", () => move(1));
            foreach (var b in new[] { less, more }) { b.Padding = new Thickness(12, 7, 12, 7); b.Content = new System.Windows.Shapes.Path { Data = Geometry.Parse(b == less ? "M7,0 L0,5.5 L7,11 Z" : "M0,0 L7,5.5 L0,11 Z"), Fill = Ui.B("Gold") }; System.Windows.Automation.AutomationProperties.SetName(b, (b == less ? "调小：" : "调大：") + title); }
            less.ToolTip = "调小：" + title; more.ToolTip = "调大：" + title; less.IsEnabled = steps.Any(x => x < val); more.IsEnabled = steps.Any(x => x > val);
            DockPanel.SetDock(more, Dock.Right); DockPanel.SetDock(show, Dock.Right); DockPanel.SetDock(less, Dock.Right); d.Children.Add(more); d.Children.Add(show); d.Children.Add(less); d.Children.Add(Ui.T(title, 14, "Text")); p.Children.Add(d);
        }
    }

    class MainWindow : Window
    {
        readonly Store store; readonly Func<string> status; readonly Action<SavePoint> restore;
        readonly StackPanel list = new StackPanel(); readonly ScrollViewer right = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        readonly TextBox search; readonly TextBlock foot; Button selected; int searchNo;
        List<SavePoint> saves = new List<SavePoint>();

        public MainWindow(Store st, Func<string> statusText, Action openSettings = null, Action<SavePoint> restoreDesk = null)
        {
            restore = restoreDesk; store = st; status = statusText;
            Ui.Prep(this); Title = "篝火"; Width = 1040; Height = 720; MinWidth = 820; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new DockPanel();
            search = new TextBox { Style = (Style)Ui.Theme["Input"], Tag = "搜存档，也搜你看过的每个窗口", FontFamily = Ui.Plain }.M(22, 12, 18, 8); DockPanel.SetDock(search, Dock.Top); l.Children.Add(search);
            var bar = new DockPanel().M(24, 6, 16, 14); DockPanel.SetDock(bar, Dock.Bottom); l.Children.Add(bar);
            var set = Ui.Btn("设置", "Row", openSettings ?? (() => { })); set.Foreground = Ui.B("Muted"); set.FontSize = 12; DockPanel.SetDock(set, Dock.Right); bar.Children.Add(set);
            foot = Ui.T("", 12, "Muted"); bar.Children.Add(foot);
            l.Children.Add(new ScrollViewer { Content = list.M(16, 0, 10, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto }); g.Children.Add(l);
            right.Margin = new Thickness(0, 6, 15, 12); Grid.SetColumn(right, 1); g.Children.Add(right); var cut = new System.Windows.Shapes.Rectangle { Width = 1, Fill = Ui.B("FadeDown"), HorizontalAlignment = HorizontalAlignment.Left }.M(0, 10, 0, 18); Grid.SetColumn(cut, 1); g.Children.Add(cut); Art.Dress(this, "篝火", g, true);
            var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) }; wait.Tick += (s, e) => { wait.Stop(); Fill(); }; search.TextChanged += (s, e) => { wait.Stop(); wait.Start(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { if (search.Text != "") search.Text = ""; else Close(); } else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) search.Focus(); };
            Reload();
        }

        public void Reload() { saves = store.List(); Fill(); }
        public void Query(string q) { search.Text = q; Fill(); }

        void Fill()
        {
            int no = ++searchNo;
            list.Children.Clear(); selected = null; foot.Text = status();
            var words = search.Text.Split(new[] { ' ', '　' }, StringSplitOptions.RemoveEmptyEntries);
            var show = words.Length == 0 ? saves : saves.Where(s => Store.Match(words, s)).ToList();
            string day = null; Button first = null;
            foreach (var s in show.Take(200))
            {
                var d = Tm.Day(Tm.At(s.at), DateTime.Now); if (d != day) { day = d; list.Children.Add(Ui.Label(d).M(9, 12, 0, 6)); }
                var b = SaveRow(s); list.Children.Add(b); first = first ?? b;
            }
            if (first != null) first.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            else right.Content = Empty(words.Length > 0);
            if (words.Length == 0) return;
            var q = search.Text; var ui = Dispatcher;
            Task.Run(() => store.Search(q, 60)).ContinueWith(t => ui.BeginInvoke(new Action(() =>
            {
                if (no != searchNo || t.IsFaulted) return;
                list.Children.Add(Ui.T(t.Result.Count == 0 ? "窗口历史里没有匹配的" : "窗口历史", 12, "Gold").M(9, 16, 0, 6));
                foreach (var h in t.Result) list.Children.Add(HitRow(h));
            })));
        }

        FrameworkElement Empty(bool searching)
        {
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 380 }.M(24, 70, 24, 24);
            p.Children.Add(Art.Fire(132, !searching, true).M(0, 0, 0, 14));
            p.Children.Add(Ui.T(searching ? "没有存档提到它" : "篝火已经点燃", 24, "Text", true));
            var t = Ui.T(searching ? "左边列出了窗口历史里的结果。" : "照常用电脑就好。干活满 3 分钟后，你去打游戏或离开座位时，第一份存档会自动出现在这里。\n\n想现在就存一份，按 Ctrl+Alt+F5。", 14, "Muted", false, true).M(0, 8, 0, 0); t.LineHeight = 23; p.Children.Add(t);
            t.TextAlignment = TextAlignment.Center; p.HorizontalAlignment = HorizontalAlignment.Center; foreach (FrameworkElement e in p.Children) e.HorizontalAlignment = HorizontalAlignment.Center;
            return p;
        }

        Button SaveRow(SavePoint s)
        {
            var d = new DockPanel(); var img = s.shot ? Ui.Jpg(store.ShotPath(s), 240) : null;
            d.Children.Add(new Border { Width = 104, Height = 62, BorderBrush = Ui.B("Line"), BorderThickness = new Thickness(1), Child = img == null ? Art.Fire(38, false) : null,
                Background = img != null ? new ImageBrush(img) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top, AlignmentX = AlignmentX.Left } : Ui.B("Panel") }.M(0, 0, 12, 0));
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            p.Children.Add(Ui.T(Ui.Headline(s), 15, "Text", true));
            p.Children.Add(Ui.T(string.IsNullOrEmpty(s.note) || s.items.Count == 0 ? (s.items.Count > 0 && !string.IsNullOrEmpty(s.items[0].context) ? s.items[0].context : s.items.Count > 0 ? s.items[0].app : Desk.Summary(s.desk)) : s.note, 12, string.IsNullOrEmpty(s.note) ? "Muted" : "Ember").M(0, 3, 0, 0));
            var when = Ui.T(Tm.At(s.at).ToString("HH:mm") + "　" + Ui.Reason(s), 12, s.reason == "crash" ? "Blood" : "Muted").M(0, 3, 0, 0); when.FontFamily = Ui.Font; p.Children.Add(when);
            d.Children.Add(p);
            var b = new Button { Style = (Style)Ui.Theme["Row"], Content = d };
            b.Click += (x, e) => { if (selected != null) selected.Tag = null; selected = b; b.Tag = "on"; Detail(s); };
            return b;
        }

        Button HitRow(Store.Hit h)
        {
            var p = new StackPanel(); p.Children.Add(Ui.T(h.Row.t, 13, "Text"));
            var t = Ui.T(Tm.When(Tm.At(h.Row.e)) + "　" + Classifier.AppName(h.Row.p, null) + "　共 " + Tm.Span(h.Seconds), 12, "Muted").M(0, 3, 0, 0); t.FontFamily = Ui.Font; p.Children.Add(t);
            var b = new Button { Style = (Style)Ui.Theme["Row"], Content = p, ToolTip = h.Row.t + (h.Row.f != null ? "\n" + h.Row.f : "") };
            b.Click += (s, e) => { if (selected != null) selected.Tag = null; selected = b; b.Tag = "on"; HitDetail(h); };
            return b;
        }

        void HitDetail(Store.Hit h)
        {
            var p = new StackPanel().M(32, 28, 32, 28);
            p.Children.Add(Ui.T(Classifier.AppName(h.Row.p, null), 12, "Muted")); p.Children.Add(Ui.T(h.Row.t, 22, "Text", true, true).M(0, 4, 0, 10));
            if (!string.IsNullOrEmpty(h.Row.c)) p.Children.Add(Ui.T("属于 " + h.Row.c, 14, "Muted").M(0, 0, 0, 4));
            p.Children.Add(Ui.T("最近一次是 " + Tm.When(Tm.At(h.Row.e)) + "，来过 " + h.Times + " 次，共 " + Tm.Span(h.Seconds), 14, "Muted", false, true));
            var row = new WrapPanel().M(0, 20, 0, 0); p.Children.Add(row);
            if (h.Row.f != null) { var f = h.Row.f; row.Children.Add(Ui.Btn("打开这个文件夹", "Primary", () => { if (Directory.Exists(f)) Resolver.OpenFile(f); }).M(0, 0, 8, 0)); }
            row.Children.Add(Ui.Btn("复制标题", "Btn", () => { try { Clipboard.SetText(h.Row.t); } catch { } }));
            var near = saves.OrderBy(s => Math.Abs(s.at - h.Row.e)).FirstOrDefault(s => Math.Abs(s.at - h.Row.e) < 4 * 3600000L);
            if (near != null) row.Children.Add(Ui.Btn("看那时的存档", "Btn", () => Detail(near)).M(8));
            right.Content = p;
        }

        void Detail(SavePoint s)
        {
            var p = new StackPanel { MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Stretch }.M(32, 24, 32, 28);
            var at = Tm.At(s.at); var head = Ui.T(Tm.When(at) + "　" + Ui.Reason(s), 14, "Gold"); head.FontFamily = Ui.Font;
            if (s.returned > 0) head.Text += "，离开了 " + Tm.Span((s.returned - s.at) / 1000.0);
            p.Children.Add(head.M(0, 0, 0, 14));
            var v = new RecapView(s, store.ShotPath(s), 250, false); p.Children.Add(v);
            var row = new WrapPanel().M(0, 22, 0, 0); p.Children.Add(row);
            var load = Ui.Btn("读档", "Primary", v.LoadAll).M(0, 0, 8, 0); load.Padding = new Thickness(28, 9, 28, 9); load.IsEnabled = v.CanLoad; v.Refreshed = () => load.IsEnabled = v.CanLoad; row.Children.Add(load);
            if (s.items.Count == 0) load.Visibility = Visibility.Collapsed;
            if (s.desk.Count > 0) { var rb = Ui.Btn("恢复整个桌面", s.items.Count == 0 ? "Primary" : "Btn", () => { if (restore != null) restore(s); }).M(0, 0, 8, 0); rb.ToolTip = "把当时的 " + s.desk.Count + " 个窗口打开，放回原来的位置"; row.Children.Add(rb); }
            Button del = null; bool sure = false;
            del = Ui.Btn("删除", "Btn", () => { if (!sure) { sure = true; del.Content = "再点一次，永久删除"; return; } store.Delete(s); Reload(); }); row.Children.Add(del);
            right.Content = p; right.ScrollToTop();
        }
    }
}
