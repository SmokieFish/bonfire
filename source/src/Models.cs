using System;
using System.Collections.Generic;

namespace Bonfire
{
    public enum Cat { Work, Game, Launcher, Chat, Video, Neutral, Private }

    /// <summary>某一瞬间：前台是谁，人在不在。</summary>
    public class Sample
    {
        public DateTime T; public Cat Cat; public string Proc = "", Title = "", Path;
        public long Hwnd; public int Pid; public double Idle; public bool Locked, GameRunning, LobbyOpen; public string Game;
    }

    /// <summary>连续停留在同一个窗口上的一段时间。</summary>
    public class Segment
    {
        public DateTime Start, End; public Cat Cat; public string Proc, Title, Context, Path; public long Hwnd; public int Pid;
        public double Seconds { get { return Math.Max(0, (End - Start).TotalSeconds); } }
    }

    // —— 以下类型会写进 JSON，时间一律用 Unix 毫秒 ——

    public class SaveItem
    {
        public string proc { get; set; }
        public string app { get; set; }
        public string title { get; set; }
        public string context { get; set; }
        public double seconds { get; set; }
        public long hwnd { get; set; }
        public int pid { get; set; }
        public string exe { get; set; }
        /// <summary>商店应用的身份。它们的 exe 路径带版本号，一更新就失效，得靠这个重新打开</summary>
        public string aumid { get; set; }
        /// <summary>这个程序是带着文件路径启动的，恢复时就用它来打开，而不是默认程序</summary>
        public bool direct { get; set; }
        internal string url;   // 读档时现查，不写进存档
        public SaveItem Copy() { return (SaveItem)MemberwiseClone(); }
        public string path { get; set; }
        /// <summary>file / folder / vscode / unity / app / none —— 窗口没了以后能不能、怎么重新打开</summary>
        public string kind { get; set; }
        public bool last { get; set; }
    }

    public class Change
    {
        public string name { get; set; }
        public string dir { get; set; }
        public int files { get; set; }
        public string latest { get; set; }
        internal string common;
        public long at { get; set; }
    }

    /// <summary>离开期间，某个 AI 会话走到了哪一步。</summary>
    public class Agent
    {
        public string id { get; set; }
        public string app { get; set; }
        public string title { get; set; }
        /// <summary>done 做完了 / ask 在等你回答 / stuck 停在半路 / error 出错 / busy 还在干</summary>
        public string state { get; set; }
        public string text { get; set; }
        public string cwd { get; set; }
        public long at { get; set; }
        public int files { get; set; }
    }

    public class SavePoint
    {
        public string id { get; set; }
        public long at { get; set; }
        public string reason { get; set; }
        public string game { get; set; }
        public string note { get; set; }
        public double work { get; set; }
        public bool shot { get; set; }
        public long returned { get; set; }
        public List<SaveItem> items { get; set; }
        public List<Change> changes { get; set; }
        public List<Agent> agents { get; set; }
        /// <summary>那一刻的整个桌面，从最前面的窗口到最后面的</summary>
        public List<DeskWin> desk { get; set; }
        public SavePoint() { desk = new List<DeskWin>(); items = new List<SaveItem>(); changes = new List<Change>(); agents = new List<Agent>(); }
    }

    public class HistoryRow
    {
        public long s { get; set; }
        public long e { get; set; }
        public string p { get; set; }
        public string t { get; set; }
        public string c { get; set; }
        public string f { get; set; }
    }

    public class Config
    {
        public bool agreed { get; set; }
        public bool screenshots { get; set; }
        public bool aiSessions { get; set; }     // 读本机 Claude Code / Codex 的会话记录。默认关，问过才开
        public bool webPages { get; set; }       // 读浏览器历史找回网址。默认关，问过才开
        public bool askedNew { get; set; }
        public bool wholeDesk { get; set; }      // 存档时记下整个桌面
        public bool autoRestore { get; set; }    // 重新开机后自动恢复桌面
        public bool saveFiles { get; set; }      // 手动存档时顺便保存别的程序里没存的文件
        public int idleMinutes { get; set; }
        public int cardAfterGameMinutes { get; set; }
        public int cardAfterAwayMinutes { get; set; }
        public int keepDays { get; set; }
        public List<string> alsoGames { get; set; }
        public List<string> notGames { get; set; }
        public List<string> privateWords { get; set; }
        public List<string> watchFolders { get; set; }
        public Config()
        {
            screenshots = true; wholeDesk = true; saveFiles = true; idleMinutes = 10; cardAfterGameMinutes = 10; cardAfterAwayMinutes = 20; keepDays = 90;
            alsoGames = new List<string>(); notGames = new List<string>(); watchFolders = new List<string>();
            privateWords = new List<string> { "InPrivate", "Incognito", "无痕", "隐私浏览", "密码", "password", "网上银行", "支付宝" };
        }
    }

    public static class Tm
    {
        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        public static long Ms(DateTime t) { return (long)(t.ToUniversalTime() - Epoch).TotalMilliseconds; }
        public static DateTime At(long ms) { return Epoch.AddMilliseconds(ms).ToLocalTime(); }

        public static string Span(double seconds)
        {
            int m = (int)Math.Round(seconds / 60);
            if (m < 1) return "不到 1 分钟";
            if (m < 60) return m + " 分钟";
            if (m < 1440) return (m / 60) + " 小时" + (m % 60 > 0 ? " " + (m % 60) + " 分" : "");
            int h = (m % 1440) / 60; return (m / 1440) + " 天" + (h > 0 ? " " + h + " 小时" : "");
        }

        public static string Day(DateTime d, DateTime today)
        {
            int n = (today.Date - d.Date).Days;
            if (n == 0) return "今天"; if (n == 1) return "昨天"; if (n == 2) return "前天";
            return d.Month + " 月 " + d.Day + " 日 周" + "日一二三四五六"[(int)d.DayOfWeek];
        }
        public static string When(DateTime d) { return Day(d, DateTime.Now) + " " + d.ToString("HH:mm"); }
    }
}
