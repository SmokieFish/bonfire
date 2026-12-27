using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading;

namespace Bonfire
{
    /// <summary>后台线程：每 2 秒看一眼前台窗口，喂给状态机，落实存档。</summary>
    public class Recorder
    {
        public readonly Store Store; public readonly Config Cfg; public readonly Classifier Cls;
        readonly Engine eng;
        readonly object gate = new object();
        readonly ManualResetEvent quit = new ManualResetEvent(false);
        readonly Dictionary<string, byte[]> shots = new Dictionary<string, byte[]>();
        readonly List<string> shotOrder = new List<string>();
        readonly HashSet<string> sessionGames = new HashSet<string>();
        public readonly List<string> RecentProcs = new List<string>();
        Thread th; DateTime lastShot, lastRolling; long pathHwnd; string pathTitle, path;
        Dictionary<int, string> procs; DateTime procsAt; int procsPid; static readonly int Me = System.Diagnostics.Process.GetCurrentProcess().Id;
        Func<Dictionary<int, string>> fresh; Func<List<DeskWin>> desk = () => new List<DeskWin>(); DateTime deskAt; long logon;
        string pendingNote; DateTime pendingNoteAt;
        public volatile bool Locked, Paused;
        public event Action<SavePoint, TimeSpan, bool> Returned = (a, b, c) => { };
        public event Action<SavePoint> Saved = _ => { };
        public event Action GameStarted = () => { };

        public Recorder(Store s, Config c)
        {
            Store = s; Cfg = c; Cls = new Classifier(c); eng = new Engine(c);
            eng.Closed = g => { try { Store.Append(g); } catch (Exception e) { Store.Log(e); } };
        }

        public void Start()
        {
            fresh = Native.Processes; desk = () => { try { return Cfg.wholeDesk ? Desk.Capture(Cls) : new List<DeskWin>(); } catch (Exception e) { Store.Log(e); return new List<DeskWin>(); } }; logon = Native.LogonMs(); deskAt = DateTime.Now;
            th = new Thread(Loop) { IsBackground = true, Name = "recorder", Priority = ThreadPriority.BelowNormal };
            th.SetApartmentState(ApartmentState.STA); th.Start();
            ThreadPool.QueueUserWorkItem(_ => Cls.ScanSteam());
        }
        /// <summary>停下，并把手头这一段写进历史。</summary>
        public void Stop() { quit.Set(); Paused = true; lock (gate) eng.Suspend(); }

        void Loop()
        {
            do { if (!Paused) try { Tick(); } catch (Exception e) { Store.Log(e); } } while (!quit.WaitOne(2000));
        }

        void Tick()
        {
            var h = Native.GetForegroundWindow(); var now = DateTime.Now;
            var s = new Sample { T = now, Hwnd = h.ToInt64(), Pid = Native.Pid(h), Idle = Native.IdleSeconds(), Locked = Locked };
            // 进程快照是最贵的一步：前台换了程序才重拍，平时 10 秒一次
            if (procs == null || s.Pid != procsPid || (now - procsAt).TotalSeconds >= 10 || now < procsAt) { procs = Native.Processes(); procsAt = now; procsPid = s.Pid; }
            string name; procs.TryGetValue(s.Pid, out name); s.Proc = name ?? "";
            if (s.Pid == Me) s.Cat = Cat.Neutral;
            else
            {
                s.Title = Native.Title(h);
                s.Cat = Cls.Classify(s.Proc, s.Title, s.Proc == "explorer" ? Native.Class(h) : "");
                if (s.Cat == Cat.Work && s.Proc != "explorer" && Native.CoversScreen(h) && Cls.LooksLikeGame(s.Proc, s.Title)) s.Cat = Cat.Game;
            }
            s.Game = s.Cat == Cat.Game ? Cls.GameName(s.Proc) : null;
            if (s.Proc.Length > 0 && s.Cat != Cat.Neutral && s.Cat != Cat.Private) lock (RecentProcs) { RecentProcs.Remove(s.Proc); RecentProcs.Insert(0, s.Proc); if (RecentProcs.Count > 10) RecentProcs.RemoveAt(10); }

            if (s.Proc == "explorer" && s.Cat == Cat.Work)
            {
                if (pathHwnd != s.Hwnd || pathTitle != s.Title) { path = Resolver.ExplorerPath(s.Hwnd); pathHwnd = s.Hwnd; pathTitle = s.Title; }
                s.Path = path;
            }

            Step(s, h, procs);

            // 整个桌面单独留一份底，突然断电也能恢复；玩游戏时放慢
            if (Cfg.wholeDesk && ((now - deskAt).TotalSeconds >= (InGame ? 120 : 30) || now < deskAt)) { deskAt = now; var d = desk(); if (d.Count > 0) lock (gate) if (!Paused) Store.WriteDesk(d, logon, false); }
        }

        /// <summary>Windows 正要关机或注销：此刻别的窗口都还在。</summary>
        public void EndSession()
        {
            if (Paused) return;
            var d = desk(); SaveNow(null, "shutdown"); if (d.Count > 0) lock (gate) Store.WriteDesk(d, logon, true);
        }

        /// <summary>一次采样之后的全部决策。不直接看表、不直接看屏幕，方便用假时间测试。</summary>
        public void Step(Sample s, IntPtr h, Dictionary<int, string> procs)
        {
            var now = s.T;
            lock (gate)
            {
                var was = eng.State;
                if (s.Cat == Cat.Game) sessionGames.Add(s.Proc); else if (was == Engine.St.Active) sessionGames.Clear();
                s.GameRunning = was == Engine.St.Game && sessionGames.Count > 0 && procs.Values.Any(sessionGames.Contains);
                s.LobbyOpen = was == Engine.St.Game && procs.Values.Any(Classifier.IsLobby);
                foreach (var ev in eng.Tick(s))
                {
                    if (ev.IsSave) Commit(ev, null);
                    else { var sp = Store.Latest(); if (sp != null) Returned(sp, ev.Away, ev.Again); }
                }
                if (was != Engine.St.Game && eng.State == Engine.St.Game) GameStarted();

                // 截图：只在干活时、只截前台那一个窗口、只留在内存里；有游戏在跑就完全不截
                if (Cfg.screenshots && s.Cat == Cat.Work && eng.State == Engine.St.Active && eng.Cur != null && s.Idle < 60 && !s.Locked
                    && ((now - lastShot).TotalSeconds > 60 || !shots.ContainsKey(Classifier.GroupKey(eng.Cur))) && !(fresh != null ? fresh() : procs).Values.Any(p => Cls.GameName(p) != null))
                {
                    lastShot = now; var key = Classifier.GroupKey(eng.Cur); byte[] jpg = null;
                    try { jpg = Capture(h, true); } catch (Exception e) { Store.Log(e); }
                    if (jpg != null) { shots[key] = jpg; shotOrder.Remove(key); shotOrder.Add(key); if (shotOrder.Count > 8) { shots.Remove(shotOrder[0]); shotOrder.RemoveAt(0); } }
                }

                if (eng.State == Engine.St.Active && eng.Work >= Engine.MinWork && (now - lastRolling).TotalMinutes >= 3)
                {
                    lastRolling = now;
                    var sp = Build(new Ev { LeftAt = now, Reason = "crash", Work = eng.Work, Segments = eng.Segs.ToList() }, null);
                    if (sp.items.Count > 0) Store.WriteRolling(sp, ShotFor(sp));
                }
            }
        }

        SavePoint Build(Ev ev, string note)
        {
            var sp = new SavePoint { at = Tm.Ms(ev.LeftAt), reason = ev.Reason, game = ev.Game, work = Math.Round(ev.Work), note = note, items = Ranker.Rank(ev.Segments, ev.LeftAt, 6) };
            if (note == null && pendingNote != null && (DateTime.Now - pendingNoteAt).TotalMinutes < 20) sp.note = pendingNote;
            foreach (var i in sp.items) Resolver.Fill(i);
            sp.desk = desk();
            return sp;
        }

        SavePoint Commit(Ev ev, string note)
        {
            var sp = Build(ev, note);
            if (sp.items.Count == 0 && string.IsNullOrEmpty(sp.note) && (ev.Reason != "manual" || sp.desk.Count == 0)) return null;
            Store.Write(sp, ShotFor(sp)); Store.ClearRolling(); lastRolling = DateTime.Now;
            if (ev.Reason != "manual") { pendingNote = null; shots.Clear(); shotOrder.Clear(); }
            Saved(sp);
            return sp;
        }

        /// <summary>手动“坐火”。</summary>
        public SavePoint SaveNow(string note, string why)
        {
            lock (gate)
            {
                if (Paused) return null;
                var ev = eng.Force(DateTime.Now, why); if (ev == null) return null;
                if (why == "manual") { pendingNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim(); pendingNoteAt = DateTime.Now; }
                else if (ev.Work < Engine.MinWork) return null;
                return Commit(ev, string.IsNullOrWhiteSpace(note) ? null : note.Trim());
            }
        }
        public void Pause() { SaveNow(null, "pause"); Paused = true; lock (gate) { eng.Suspend(); Store.ClearDesk(); } }
        public void Resume() { lock (gate) eng.Suspend(); Paused = false; }
        public bool InGame { get { return eng.State == Engine.St.Game; } }

        /// <summary>清空时连内存里的也一起忘掉。</summary>
        public void Forget()
        {
            lock (gate) { eng.Cur = null; eng.Segs.Clear(); eng.Work = 0; shots.Clear(); shotOrder.Clear(); pendingNote = null; Store.Wipe(); }
        }

        byte[] ShotFor(SavePoint sp)
        {
            if (!Cfg.screenshots) return null;
            foreach (var i in sp.items)
            {
                byte[] b; if (shots.TryGetValue(Classifier.GroupKey(new Segment { Proc = i.proc, Title = i.title, Context = i.context, Path = i.proc == "explorer" ? i.path : null }), out b)) return b;
            }
            return null;
        }

        public static byte[] Capture(IntPtr h, bool mustBeFront)
        {
            var r = Native.Bounds(h);
            var rect = Rectangle.Intersect(Rectangle.FromLTRB(r.L, r.T, r.R, r.B), System.Windows.Forms.Screen.FromHandle(h).Bounds);
            if (rect.Width < 200 || rect.Height < 150) return null;
            using (var full = new Bitmap(rect.Width, rect.Height, PixelFormat.Format32bppRgb))
            {
                using (var g = Graphics.FromImage(full)) g.CopyFromScreen(rect.Location, Point.Empty, rect.Size);
                if (mustBeFront && Native.GetForegroundWindow() != h) return null;   // 截的瞬间切走了，宁可不要
                double k = Math.Min(1, 960.0 / rect.Width);
                using (var small = new Bitmap((int)(rect.Width * k), (int)(rect.Height * k), PixelFormat.Format24bppRgb))
                {
                    using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.DrawImage(full, 0, 0, small.Width, small.Height); }
                    using (var ms = new MemoryStream())
                    using (var p = new EncoderParameters(1))
                    {
                        p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 80L);
                        small.Save(ms, ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid), p);
                        return ms.ToArray();
                    }
                }
            }
        }
    }
}
