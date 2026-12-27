using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace Bonfire
{
    /// <summary>石纹、边框、篝火、横幅。全部现画，不带任何图片素材。</summary>
    static class Art
    {
        /// <summary>系统里关掉了动画的人，看到的是静止的火。</summary>
        public static bool Moving { get { return SystemParameters.ClientAreaAnimation; } }
        public static Color C(string s) { return (Color)ColorConverter.ConvertFromString(s); }
        static Brush stone;
        /// <summary>几层可无缝拼接的噪声叠成的暗石纹，只生成一次。</summary>
        public static Brush Stone
        {
            get
            {
                if (stone != null) return stone;
                const int n = 512; var v = new double[n * n]; var rnd = new Random(7);
                foreach (var o in new[] { Tuple.Create(4, 1.0), Tuple.Create(9, .6), Tuple.Create(23, .38), Tuple.Create(64, .22) })
                {
                    int c = o.Item1; var g = new double[c * c]; for (int i = 0; i < g.Length; i++) g[i] = rnd.NextDouble() - .5;
                    for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
                        {
                            double fx = x * (double)c / n, fy = y * (double)c / n; int x0 = (int)fx, y0 = (int)fy, x1 = (x0 + 1) % c, y1 = (y0 + 1) % c; fx -= x0; fy -= y0; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                            v[y * n + x] += o.Item2 * ((g[y0 * c + x0] * (1 - fx) + g[y0 * c + x1] * fx) * (1 - fy) + (g[y1 * c + x0] * (1 - fx) + g[y1 * c + x1] * fx) * fy);
                        }
                }
                var px = new byte[n * n * 4];
                for (int i = 0; i < v.Length; i++) { double k = v[i] * 13 + (rnd.NextDouble() - .5) * 3.2; px[i * 4 + 2] = B(17 + k); px[i * 4 + 1] = B(15.5 + k * .95); px[i * 4] = B(13 + k * .85); px[i * 4 + 3] = 255; }
                var b = new ImageBrush(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4)) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, n, n), ViewportUnits = BrushMappingMode.Absolute }; b.Freeze(); return stone = b;
            }
        }
        static byte B(double x) { return (byte)Math.Max(0, Math.Min(255, x)); }

        /// <summary>两头隐去的细线，中间可以嵌一颗菱形。</summary>
        public static FrameworkElement Rule(bool gem = true, string brush = "FadeBoth")
        {
            var g = new Grid { Height = 9 }; g.Children.Add(new Rectangle { Height = 1, Fill = Ui.B(brush), VerticalAlignment = VerticalAlignment.Center });
            if (gem) g.Children.Add(new Path { Data = Geometry.Parse("M0,4 L4,0 L8,4 L4,8 Z"), Fill = Ui.B("Gold"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }); return g;
        }

        // —— 篝火：灰堆里插着一把剑 ——
        public const string Far = "M14,57 C9,50 12,43 15,38 C16,42 18,43 19,42 C17,34 20,28 25,22 C25,27 27,30 29,30 C28,23 31,17 35,10 C35,18 39,22 41,28 C42,27 43,25 43,22 C48,29 50,36 48,42 C50,41 51,39 51,37 C55,45 54,52 50,57 Z",
            Mid = "M19,57 C15,51 17,46 20,42 C21,45 22,46 24,45 C22,38 26,33 30,27 C30,32 33,34 34,38 C36,36 37,34 37,31 C41,37 44,41 42,47 C44,46 45,45 45,43 C48,49 47,54 45,57 Z",
            Core = "M25,57 C22,52 24,48 27,45 C28,47 29,47 30,46 C29,42 31,39 33,36 C34,40 38,43 38,48 C39,48 40,47 40,46 C42,50 41,54 39,57 Z",
            Sword = "M30,17 L34,17 L34,55 L32,58 L30,55 Z M23,14 L41,14 L41,17.2 L23,17.2 Z M30.7,5 L33.3,5 L33.3,14 L30.7,14 Z M32,0.8 A2.5,2.5 0 1 1 31.99,0.8 Z", Mound = "M3,62 C8,60.4 10,57.6 15,57 C18,55 22,56 25,54.6 C29,53.6 35,53.6 39,54.9 C43,55.6 46,55.4 49,57 C54,57.6 57,60.2 61,62 Z", Bits = "M11,60.4 L22,56.8 M41,56.4 L53,60.4 M19,61 L31,57.6 M35,58 L47,61 M26,55.6 L29,58.4";
        public static FrameworkElement Fire(double size, bool lit = true, bool alive = false)
        {
            var g = new Canvas { Width = 64, Height = 64 }; Path halo = null, f = null, m = null, k = null;
            if (lit)
            {
                halo = new Path { Data = new EllipseGeometry(new Point(32, 40), 36, 32), Fill = new RadialGradientBrush(C("#5CE07A28"), C("#00E07A28")) };
                f = new Path { Data = Geometry.Parse(Far), Fill = new LinearGradientBrush(C("#D05A16"), C("#8A2C0A"), 90), Opacity = .78 }; m = new Path { Data = Geometry.Parse(Mid), Fill = new LinearGradientBrush(C("#F39A3A"), C("#DB6A1B"), 90) }; k = new Path { Data = Geometry.Parse(Core), Fill = new LinearGradientBrush(C("#FFEBBE"), C("#FFB857"), 90) };
                foreach (var x in new[] { halo, f, m, k }) g.Children.Add(x);
            }
            g.Children.Add(new Path { Data = Geometry.Parse(Sword), Fill = lit ? new LinearGradientBrush(new GradientStopCollection { new GradientStop(C("#CDBE9C"), 0), new GradientStop(C("#B09A70"), .3), new GradientStop(C("#3B2413"), .42), new GradientStop(C("#2A170B"), 1) }, 90) : Ui.B("Muted") });
            g.Children.Add(new Path { Data = Geometry.Parse(Mound), Fill = lit ? new LinearGradientBrush(C("#A3937A"), C("#4A4033"), 90) : Ui.B("Line") }); if (size >= 40) g.Children.Add(new Path { Data = Geometry.Parse(Bits), Stroke = new SolidColorBrush(C(lit ? "#2B2118" : "#2A2419")), StrokeThickness = .9 });
            if (lit && alive && Moving) WhileOpen(g, () => { Sway(f, 1.09, 1.1, 32, 57); Sway(m, 1.08, .74, 32, 57); Sway(k, 1.15, .53, 32, 57); Fade(halo, .55, 1, 1.3); },
                () => { foreach (var x in new[] { f, m, k }) { x.RenderTransform = null; } halo.BeginAnimation(UIElement.OpacityProperty, null); });
            return new Viewbox { Width = size, Height = size, Child = g };
        }
        /// <summary>循环动画不会随窗口关闭自己停，不管它就会一直空转。</summary>
        static void WhileOpen(FrameworkElement e, Action start, Action stop)
        {
            bool on = false; Action end = () => { if (on) { on = false; stop(); } };
            e.Loaded += (s, x) => { if (on) return; on = true; start(); var w = Window.GetWindow(e); if (w != null) w.Closed += (a, b) => end(); }; e.Unloaded += (s, x) => end();
        }
        static void Sway(Path p, double top, double sec, double cx, double cy)
        {
            var t = new ScaleTransform(1, 1, cx, cy); p.RenderTransform = t;
            t.BeginAnimation(ScaleTransform.ScaleYProperty, Loop(.96, top, sec)); t.BeginAnimation(ScaleTransform.ScaleXProperty, Loop(1.03, .96, sec * 1.37));
        }
        static void Fade(UIElement p, double a, double b, double sec) { p.BeginAnimation(UIElement.OpacityProperty, Loop(a, b, sec)); }
        static DoubleAnimation Loop(double a, double b, double sec)
        {
            var d = new DoubleAnimation(a, b, TimeSpan.FromSeconds(sec)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } }; Timeline.SetDesiredFrameRate(d, 24); return d;
        }

        /// <summary>慢慢往上飘的火星。</summary>
        public static Canvas Sparks(double w, double h, int n)
        {
            var c = new Canvas { Width = w, Height = h, IsHitTestVisible = false }; if (!Moving) return c; var rnd = new Random();
            WhileOpen(c, () =>
            {
                c.Children.Clear();
                for (int i = 0; i < n; i++)
                {
                    double r = 1 + rnd.NextDouble() * 1.6, x = w * (.15 + .7 * rnd.NextDouble()), sec = 2.2 + rnd.NextDouble() * 2.6; var d = new Ellipse { Width = r, Height = r, Fill = Ui.B(i % 3 == 0 ? "EmberHot" : "Ember"), Opacity = 0 }; Canvas.SetLeft(d, x); Canvas.SetTop(d, h); c.Children.Add(d);
                    Func<double, double, DoubleAnimation> an = (a, b) => { var q = new DoubleAnimation(a, b, TimeSpan.FromSeconds(sec)) { RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(-rnd.NextDouble() * sec) }; Timeline.SetDesiredFrameRate(q, 30); return q; };
                    var up = an(h, 0); var side = an(x, x + (rnd.NextDouble() - .5) * 50); side.BeginTime = up.BeginTime; var gone = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(sec), RepeatBehavior = RepeatBehavior.Forever, BeginTime = up.BeginTime };
                    foreach (var k in new[] { 0, .85, .5, 0 }) gone.KeyFrames.Add(new LinearDoubleKeyFrame(k)); d.BeginAnimation(Canvas.TopProperty, up); d.BeginAnimation(Canvas.LeftProperty, side); d.BeginAnimation(UIElement.OpacityProperty, gone);
                }
            }, () => { foreach (UIElement d in c.Children) foreach (var dp in new[] { Canvas.TopProperty, Canvas.LeftProperty, UIElement.OpacityProperty }) d.BeginAnimation(dp, null); c.Children.Clear(); });
            return c;
        }

        /// <summary>给没有系统标题栏的窗口配一条自己的：能拖动、能关，主窗口还能缩放。</summary>
        public static void Dress(Window w, string title, FrameworkElement content, bool sizable = false)
        {
            var root = new Frame { Glow = true }; var g = new Grid(); g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) }); g.RowDefinitions.Add(new RowDefinition()); root.Child = g;
            var bar = new Grid { Background = Brushes.Transparent }; g.Children.Add(bar);
            var name = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }.M(0, 8, 0, 0); name.Children.Add(Fire(22).M(0, 0, 9, 0)); var t = Ui.T(title, 17, "Gold", true); name.Children.Add(t); bar.Children.Add(name);
            var line = Rule(); line.VerticalAlignment = VerticalAlignment.Bottom; line.M(40, 0, 40, -4); bar.Children.Add(line);
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }.M(0, 9, 10, 3); bar.Children.Add(tools);
            Action<string, string, Action> tool = (icon, tip, act) =>
            {
                var b = Ui.Btn("", "Row", act); b.Content = new Path { Data = Geometry.Parse(icon), Stroke = Ui.B("Muted"), StrokeThickness = 1.2, Width = 11, Height = 11 }; b.ToolTip = tip; b.Padding = new Thickness(10, 8, 10, 8); b.IsTabStop = false;
                System.Windows.Automation.AutomationProperties.SetName(b, tip); WindowChrome.SetIsHitTestVisibleInChrome(b, true); tools.Children.Add(b);
            };
            if (sizable) { tool("M0,8 L11,8", "最小化", () => w.WindowState = WindowState.Minimized); tool("M.5,.5 L10.5,.5 L10.5,10.5 L.5,10.5 Z", "最大化或还原", () => w.WindowState = w.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized); }
            tool("M.5,.5 L10.5,10.5 M10.5,.5 L.5,10.5", "关闭", w.Close);
            Grid.SetRow(content, 1); g.Children.Add(content); w.Content = root;
            if (sizable)
            {
                WindowChrome.SetWindowChrome(w, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false });
                w.StateChanged += (s, e) => root.Margin = new Thickness(w.WindowState == WindowState.Maximized ? 8 : 0);      // 最大化时系统会把边框推到屏幕外
            }
            else { w.WindowStyle = WindowStyle.None; bar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) w.DragMove(); }; }
            Rise(w);
        }
        /// <summary>窗口从黑里浮出来。</summary>
        public static void Rise(Window w)
        {
            if (!Moving) return; w.Loaded += (s, e) => { var c = w.Content as UIElement; if (c != null) c.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(.28)) { FillBehavior = FillBehavior.Stop }); };
        }
    }

    /// <summary>石底、压暗的四周、旧铜双线框，四角往里收。</summary>
    class Frame : Decorator
    {
        public bool Glow;
        static readonly Pen Edge = P("#000000", 1), Out = P("#3A3122", 1), In = P("#6B5A3B", 1);
        static Pen P(string c, double w) { var p = new Pen(new SolidColorBrush(Art.C(c)), w); p.Freeze(); return p; }
        static readonly Brush Dim = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Art.C("#00000000"), .45), new GradientStop(Art.C("#90000000"), 1) }) { RadiusX = .75, RadiusY = .8 };
        static readonly Brush Warm = new RadialGradientBrush(Art.C("#30C8641E"), Art.C("#00C8641E")) { Center = new Point(.5, 1.08), GradientOrigin = new Point(.5, 1.08), RadiusX = .62, RadiusY = .42 };
        protected override Size MeasureOverride(Size s) { if (Child == null) return new Size(); Child.Measure(s); return Child.DesiredSize; }
        protected override Size ArrangeOverride(Size s) { if (Child != null) Child.Arrange(new Rect(s)); return s; }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 30 || h < 24) return; var all = new Rect(0, 0, w, h);
            dc.DrawRectangle(Art.Stone, null, all); if (Glow) dc.DrawRectangle(Warm, null, all); dc.DrawRectangle(Dim, null, all);
            dc.DrawRectangle(null, Edge, new Rect(.5, .5, w - 1, h - 1)); dc.DrawRectangle(null, Out, new Rect(1.5, 1.5, w - 3, h - 3));
            double i = 5.5, k = Math.Min(13, h / 5); var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(i + k, i), false, true); c.LineTo(new Point(w - i - k, i), true, false); c.ArcTo(new Point(w - i, i + k), new Size(k, k), 0, false, SweepDirection.Counterclockwise, true, false);
                c.LineTo(new Point(w - i, h - i - k), true, false); c.ArcTo(new Point(w - i - k, h - i), new Size(k, k), 0, false, SweepDirection.Counterclockwise, true, false);
                c.LineTo(new Point(i + k, h - i), true, false); c.ArcTo(new Point(i, h - i - k), new Size(k, k), 0, false, SweepDirection.Counterclockwise, true, false);
                c.LineTo(new Point(i, i + k), true, false); c.ArcTo(new Point(i + k, i), new Size(k, k), 0, false, SweepDirection.Counterclockwise, true, false);
            }
            dc.DrawGeometry(null, In, g); double r = k * .2, o = i + k * .28;
            foreach (var p in new[] { new Point(o, o), new Point(w - o, o), new Point(o, h - o), new Point(w - o, h - o) }) { dc.PushTransform(new RotateTransform(45, p.X, p.Y)); dc.DrawRectangle(In.Brush, null, new Rect(p.X - r, p.Y - r, r * 2, r * 2)); dc.Pop(); }
        }
    }

    /// <summary>屏幕中间横过去的那条大字。鼠标能穿过去，不抢焦点，三秒就散。</summary>
    class Banner : Window
    {
        /// <summary>两头用平滑曲线淡出，不然黑带边上会看出一条硬印子。</summary>
        static Brush Soft(double angle, double edge, byte max)
        {
            var g = new GradientStopCollection(); for (int i = 0; i <= 12; i++) { double t = i / 12.0; var c = Color.FromArgb((byte)(max * t * t * t * (t * (t * 6 - 15) + 10)), 4, 3, 2); g.Add(new GradientStop(c, t * edge)); g.Add(new GradientStop(c, 1 - t * edge)); }
            return new LinearGradientBrush(g, angle);
        }
        public Banner(string big, string small, bool blood = false)
        {
            Ui.Prep(this); Title = big; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false;
            Width = SystemParameters.PrimaryScreenWidth; Height = 300; Left = 0; Top = (SystemParameters.PrimaryScreenHeight - Height) / 2;
            var g = new Grid(); Content = g;
            g.Children.Add(new Rectangle { Fill = Soft(90, .42, 222), OpacityMask = Soft(0, .4, 255) });
            var sparks = Art.Sparks(620, 210, 16); sparks.HorizontalAlignment = HorizontalAlignment.Center; g.Children.Add(sparks);
            var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }; g.Children.Add(p);
            var t = new TextBlock { Text = string.Join("\u2005", System.Linq.Enumerable.Select(big, c => c.ToString())), FontFamily = Ui.Serif, FontSize = 66, HorizontalAlignment = HorizontalAlignment.Center, Foreground = blood ? new LinearGradientBrush(Art.C("#C3301F"), Art.C("#7E130C"), 90) : new LinearGradientBrush(Art.C("#FFDFA0"), Art.C("#D9772A"), 90),
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 34, ShadowDepth = 0, Color = Art.C(blood ? "#A01A10" : "#E0701E"), Opacity = .9 } };
            TextOptions.SetTextFormattingMode(t, TextFormattingMode.Ideal); var grow = new ScaleTransform(1, 1); t.RenderTransform = grow; t.RenderTransformOrigin = new Point(.5, .5); p.Children.Add(t);
            var line = Art.Rule(true, "FadeHot"); line.Width = 460; p.Children.Add(line.M(0, 6, 0, 8)); var sub = Ui.T(small, 15, "Text"); sub.HorizontalAlignment = HorizontalAlignment.Center; p.Children.Add(sub);
            SourceInitialized += (s, e) => { var h = new WindowInteropHelper(this).Handle; Native.NoActivate(h); Native.ClickThrough(h); };
            Loaded += (s, e) =>
            {
                var a = new DoubleAnimationUsingKeyFrames(); foreach (var k in new[] { Tuple.Create(0.0, 0.0), Tuple.Create(1.0, .45), Tuple.Create(1.0, 2.5), Tuple.Create(0.0, 3.2) }) a.KeyFrames.Add(new LinearDoubleKeyFrame(k.Item1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(k.Item2))));
                a.Completed += (x, y) => Close(); g.BeginAnimation(OpacityProperty, a);
                if (Art.Moving) foreach (var dp in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty }) grow.BeginAnimation(dp, new DoubleAnimation(1, 1.055, TimeSpan.FromSeconds(3.2)));
            };
        }
    }

    /// <summary>删东西之前问一句。默认停在“算了”上。</summary>
    class AskWindow : Window
    {
        public bool Yes;
        public AskWindow(string title, string text, string yes)
        {
            Ui.Prep(this); Title = title; Width = 460; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen; Topmost = true;
            var p = new StackPanel().M(34, 22, 34, 26); var t = Ui.T(text, 14, "Text", false, true); t.LineHeight = 23; t.TextAlignment = TextAlignment.Center; p.Children.Add(t);
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }.M(0, 20, 0, 0); p.Children.Add(row);
            var no = Ui.Btn("算了", "Primary", Close).M(0, 0, 12, 0); no.Padding = new Thickness(36, 9, 36, 9); row.Children.Add(no); var ok = Ui.Btn(yes, "Btn", () => { Yes = true; Close(); }); ok.Foreground = Ui.B("Blood"); row.Children.Add(ok);
            Art.Dress(this, title, p); Loaded += (s, e) => { Activate(); no.Focus(); }; PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
    }

    /// <summary>托盘右键菜单也跟着换装。</summary>
    class SoulsMenu : WF.ToolStripProfessionalRenderer
    {
        static System.Drawing.Color D(int r, int g, int b) { return System.Drawing.Color.FromArgb(r, g, b); }
        /// <summary>制表符后面是快捷键，靠右单独显示</summary>
        public static WF.ToolStripMenuItem Item(string t) { var a = t.Split('\t'); var i = new WF.ToolStripMenuItem(a[0]); if (a.Length > 1) i.ShortcutKeyDisplayString = a[1]; return i; }
        public static void Dress(WF.ToolStripDropDown m) { m.Renderer = new SoulsMenu(); m.BackColor = D(14, 13, 11); m.ForeColor = D(221, 211, 191); m.Font = new System.Drawing.Font("Microsoft YaHei UI", 9.5f); }
        protected override void OnRenderToolStripBackground(WF.ToolStripRenderEventArgs e) { using (var b = new System.Drawing.SolidBrush(D(14, 13, 11))) e.Graphics.FillRectangle(b, e.AffectedBounds); }
        protected override void OnRenderImageMargin(WF.ToolStripRenderEventArgs e) { }
        protected override void OnRenderToolStripBorder(WF.ToolStripRenderEventArgs e) { using (var p = new System.Drawing.Pen(D(107, 90, 59))) e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1); }
        protected override void OnRenderMenuItemBackground(WF.ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return; var r = new System.Drawing.Rectangle(2, 0, e.Item.Width - 4, e.Item.Height); if (r.Width < 4 || r.Height < 2) return;
            using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(r, D(96, 50, 18), D(14, 13, 11), 0f)) e.Graphics.FillRectangle(b, r); using (var l = new System.Drawing.Drawing2D.LinearGradientBrush(r, D(160, 102, 46), D(14, 13, 11), 0f)) { e.Graphics.FillRectangle(l, r.Left, 0, r.Width, 1); e.Graphics.FillRectangle(l, r.Left, r.Bottom - 1, r.Width, 1); }
        }
        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e) { e.TextColor = !e.Item.Enabled ? D(110, 102, 87) : e.Item.Selected ? D(255, 231, 194) : D(221, 211, 191); base.OnRenderItemText(e); }
        protected override void OnRenderArrow(WF.ToolStripArrowRenderEventArgs e) { e.ArrowColor = D(179, 154, 104); base.OnRenderArrow(e); }
        protected override void OnRenderSeparator(WF.ToolStripSeparatorRenderEventArgs e) { using (var p = new System.Drawing.Pen(D(58, 49, 34))) e.Graphics.DrawLine(p, 12, e.Item.Height / 2, e.Item.Width - 12, e.Item.Height / 2); }
        protected override void OnRenderItemCheck(WF.ToolStripItemImageRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias; var r = e.ImageRectangle; using (var p = new System.Drawing.Pen(D(229, 143, 66), 2)) e.Graphics.DrawLines(p, new[] { new System.Drawing.PointF(r.Left + 3, r.Top + r.Height * .52f), new System.Drawing.PointF(r.Left + r.Width * .42f, r.Bottom - 4), new System.Drawing.PointF(r.Right - 3, r.Top + 4) });
        }
    }
}
