using System;
using System.Collections.Generic;
using System.Linq;

namespace Bonfire
{
    public class Ev
    {
        public bool IsSave;          // true = 该存档了；false = 人回来了
        public DateTime LeftAt; public string Reason, Game; public double Work; public TimeSpan Away;
        public bool Again;           // 这份存档刚提醒过：没有新鲜事就别再弹
        public List<Segment> Segments;
    }

    /// <summary>
    /// 核心状态机，只吃 Sample，不碰系统，因此可以用假时间测试。
    ///   在干活 ──进游戏/离开/锁屏/睡眠──▶ 存档 ──回来──▶ 前情提要
    /// </summary>
    public class Engine
    {
        public enum St { Active, Game, Away }
        public const double MinWork = 180;     // 干活不足 3 分钟，不值得占一个档位
        const double Lobby = 60;               // 对局之间切出来瞄一眼，不算玩完了
        const double Gap = 60;                 // 两次采样隔了这么久，说明电脑睡过去了
        readonly Config cfg;
        public St State = St.Active;
        public double Work;                    // 上次存档以来的有效工作秒数
        public readonly List<Segment> Segs = new List<Segment>();
        public Segment Cur;
        public Action<Segment> Closed = _ => { };
        bool fresh; DateTime shownAt = DateTime.MinValue;
        Sample last; DateTime leftAt; string reason, game;
        DateTime gameSince = DateTime.MaxValue, backSince = DateTime.MaxValue, workSince = DateTime.MaxValue;

        public Engine(Config c) { cfg = c; }

        public List<Ev> Tick(Sample s)
        {
            var evs = new List<Ev>();
            double dt = last == null ? 0 : (s.T - last.T).TotalSeconds;
            if (dt < 0) dt = 0;
            if (last != null && dt > Gap)
            {
                if (State == St.Active) Leave(last.T, "sleep", null, evs); else Close(last.T);
                dt = 0;
            }

            gameSince = s.Cat == Cat.Game ? Min(gameSince, s.T) : DateTime.MaxValue;
            workSince = s.Cat == Cat.Work ? Min(workSince, s.T) : DateTime.MaxValue;
            bool inGame = (s.T - gameSince).TotalSeconds >= 8 && s.Cat == Cat.Game;
            // 看视频、用手柄打游戏时没有键鼠输入，不能算离开
            double idle = s.Cat == Cat.Video || s.Cat == Cat.Game ? 0 : s.Idle;

            if (State == St.Active)
            {
                if (inGame) { Leave(gameSince, "game", s.Game, evs); State = St.Game; }
                else if (s.Locked) Leave(s.T, "lock", null, evs);
                else if (idle >= cfg.idleMinutes * 60) Leave(s.T.AddSeconds(-idle), "idle", null, evs);
                else { Track(s); if (s.Cat == Cat.Work && idle < 120) Work += dt; }
            }
            else if (State == St.Game)
            {
                if (s.Cat == Cat.Game) game = s.Game ?? game;
                bool stillPlaying = s.Cat == Cat.Game || s.Cat == Cat.Launcher || s.GameRunning || s.Locked;
                backSince = stillPlaying ? DateTime.MaxValue : Min(backSince, s.T);
                bool closed = (s.T - backSince).TotalSeconds >= (s.LobbyOpen ? Lobby : 4) && !stillPlaying;
                bool switched = !s.Locked && (s.T - workSince).TotalSeconds >= 60 && s.Cat == Cat.Work;   // 游戏挂着，人已经在干活
                if (s.Cat == Cat.Work || s.Cat == Cat.Video) Track(s); else Close(s.T);   // 切出来看过什么，历史里要有
                if ((closed || switched) && s.Idle < 60) Return(s, evs);
            }
            else // Away
            {
                if (inGame) { State = St.Game; reason = "game"; game = s.Game; }
                else if (!s.Locked && s.Idle < 5 && s.Cat != Cat.Game) Return(s, evs);
            }
            last = s;
            return evs;
        }

        static DateTime Min(DateTime a, DateTime b) { return a < b ? a : b; }

        void Track(Sample s)
        {
            if (s.Cat == Cat.Private || s.Cat == Cat.Neutral) { Close(s.T); return; }
            string main, ctx;
            if (s.Cat == Cat.Work || s.Cat == Cat.Video) Classifier.Clean(s.Proc, s.Title, out main, out ctx);
            else { main = ""; ctx = ""; }      // 聊天软件不记标题：那里面是别人的名字
            if (s.Path != null) { main = System.IO.Path.GetFileName(s.Path.TrimEnd('\\')); if (main.Length == 0) main = s.Path; }
            if (Cur != null && Cur.Proc == s.Proc && Cur.Title == main && Cur.Context == ctx && Cur.Path == s.Path) { Cur.End = s.T; Cur.Hwnd = s.Hwnd; Cur.Pid = s.Pid; return; }
            Close(s.T);
            Cur = new Segment { Start = s.T, End = s.T, Cat = s.Cat, Proc = s.Proc, Title = main, Context = ctx, Path = s.Path, Hwnd = s.Hwnd, Pid = s.Pid };
            Segs.Add(Cur);
            Segs.RemoveAll(x => (s.T - x.End).TotalHours > 4);
        }

        void Close(DateTime at)
        {
            if (Cur == null) return;
            Cur.End = at < Cur.Start ? Cur.Start : at;
            var c = Cur; Cur = null; Closed(c);
        }

        void Leave(DateTime at, string why, string g, List<Ev> evs)
        {
            Close(at);
            foreach (var x in Segs) if (x.End > at) x.End = at < x.Start ? x.Start : at;
            State = St.Away; leftAt = at; reason = why; game = g; backSince = DateTime.MaxValue;
            if (Work >= MinWork)
            {
                evs.Add(new Ev { IsSave = true, LeftAt = at, Reason = why, Game = g, Work = Work, Segments = Segs.ToList() });
                Segs.Clear(); Work = 0; fresh = true;
            }
        }

        void Return(Sample s, List<Ev> evs)
        {
            State = St.Active; gameSince = backSince = DateTime.MaxValue;
            var away = s.T - leftAt;
            if (away.TotalMinutes >= (reason == "game" ? cfg.cardAfterGameMinutes : cfg.cardAfterAwayMinutes))
            {
                bool again = !fresh && (s.T - shownAt).TotalMinutes < 30;
                evs.Add(new Ev { LeftAt = leftAt, Reason = reason, Game = game, Away = away, Again = again });
                fresh = false; if (!again) shownAt = s.T;
            }
        }

        /// <summary>暂停记录：断开时间线，恢复后从零开始，中间这段不算离开。</summary>
        public void Suspend() { if (last != null) Close(last.T); Segs.Clear(); Work = 0; last = null; State = St.Active; }

        /// <summary>手动存档 / 关机前存档。</summary>
        public Ev Force(DateTime now, string why)
        {
            if (State != St.Active) return null;
            if (Cur != null) Cur.End = now;
            var ev = new Ev { IsSave = true, LeftAt = now, Reason = why, Work = Work, Segments = Segs.ToList() };
            Work = 0; fresh = true;
            return ev;
        }
    }

    public static class Ranker
    {
        /// <summary>离开那一刻脑子里装着什么：停留越久越重要，越靠近离开越重要。</summary>
        public static List<SaveItem> Rank(IEnumerable<Segment> segs, DateTime leftAt, int max)
        {
            var all = segs.Where(s => (s.Cat == Cat.Work || (s.Cat == Cat.Video && Classifier.IsBrowser(s.Proc))) && !Classifier.IsDull(s.Title)).ToList();
            var lastWork = all.LastOrDefault(s => s.Cat == Cat.Work && s.Seconds >= 5);
            var groups = all.GroupBy(Classifier.GroupKey).Select(g =>
            {
                double score = g.Sum(s => s.Seconds * Math.Exp(-(leftAt - s.End).TotalMinutes / 30) * (s.Cat == Cat.Video ? 0.35 : 1));
                var recent = g.Last();
                return new
                {
                    score, total = g.Sum(s => s.Seconds), video = recent.Cat == Cat.Video,
                    item = new SaveItem { proc = recent.Proc, title = recent.Title, context = recent.Context, path = recent.Path, hwnd = recent.Hwnd, pid = recent.Pid,
                        seconds = Math.Round(g.Sum(s => s.Seconds)), last = lastWork != null && g.Contains(lastWork) }
                };
            }).Where(x => x.total >= 10 || x.item.last).OrderByDescending(x => x.score).ToList();
            // 视频可以上榜，但不当主线
            var main = groups.FirstOrDefault(x => !x.video);
            if (main != null) { groups.Remove(main); groups.Insert(0, main); }
            return groups.Take(max).Select(x => x.item).ToList();
        }
    }
}
