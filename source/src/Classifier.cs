using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Bonfire
{
    /// <summary>认出前台是工作、游戏还是闲聊，并把窗口标题洗成人话。</summary>
    public class Classifier
    {
        readonly Config cfg;
        volatile Dictionary<string, string> steam = new Dictionary<string, string>();
        readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> seen = new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

        static readonly Dictionary<string, string> KnownGames = new Dictionary<string, string> {
            {"league of legends","英雄联盟"},{"valorant-win64-shipping","无畏契约"},{"deltaforceclient-win64-shipping","三角洲行动"},
            {"r5apex","Apex 英雄"},{"r5apex_dx12","Apex 英雄"},{"rainbowsix","彩虹六号：围攻"},{"rainbowsix_be","彩虹六号：围攻"},{"rainbowsix_dx11","彩虹六号：围攻"},
            {"cyberpunk2077","赛博朋克 2077"},{"eldenring","艾尔登法环"},{"darksoulsiii","黑暗之魂 III"},{"b1-win64-shipping","黑神话：悟空"},
            {"cs2","CS2"},{"dota2","DOTA 2"},{"tslgame","PUBG"},{"overwatch","守望先锋"},{"genshinimpact","原神"},{"yuanshen","原神"},{"starrail","崩坏：星穹铁道"},{"rdr2","荒野大镖客 2"},
        };
        static readonly HashSet<string> Launchers = Set("steam steamwebhelper wegame riotclientservices riotclientux riot~client leagueclient leagueclientux eadesktop ealauncher upc ubisoftconnect epicgameslauncher battle.net redprelauncher redlauncher");
        static readonly HashSet<string> Lobbies = Set("leagueclient leagueclientux");   // 对局结束后还留着的客户端
        static readonly HashSet<string> Chats = Set("wechat weixin wechatappex qq qqnt tim wxwork dingtalk feishu lark telegram discord kook whatsapp whatsapp.root skype");
        static readonly HashSet<string> Players = Set("potplayer potplayermini potplayermini64 vlc mpv mpc-hc64 cloudmusic qqmusic spotify");
        static readonly HashSet<string> Noise = Set("篝火 searchapp searchhost startmenuexperiencehost shellexperiencehost lockapp textinputhost consent taskmgr logonui dwm idle wallpaper32 wallpaper64 wallpaperui sao~utils oc~desktop vpet-simulator.windows soundpad snippingtool screenclippinghost nvidia~overlay nvidia~app sunshine quickfox");
        static readonly HashSet<string> Vaults = Set("1password bitwarden keepass keepassxc");
        static readonly HashSet<string> Browsers = Set("msedge chrome firefox quark brave opera vivaldi 360se 360chrome qqbrowser");
        static HashSet<string> Set(string s) { return new HashSet<string>(s.Split(' ').Select(x => x.Replace('~', ' '))); }

        static readonly Dictionary<string, string> Apps = new Dictionary<string, string> {
            {"code","VS Code"},{"cursor","Cursor"},{"devenv","Visual Studio"},{"unity","Unity"},{"unity hub","Unity Hub"},{"msedge","Edge"},{"chrome","Chrome"},{"firefox","Firefox"},{"quark","夸克"},
            {"wps","WPS"},{"et","WPS 表格"},{"wpp","WPS 演示"},{"wpspdf","WPS PDF"},{"winword","Word"},{"excel","Excel"},{"powerpnt","PowerPoint"},{"explorer","文件夹"},
            {"windowsterminal","终端"},{"powershell","PowerShell"},{"pwsh","PowerShell"},{"cmd","命令行"},{"conhost","命令行"},{"claude","Claude"},{"codex","Codex"},{"chatgpt","ChatGPT"},{"notepad","记事本"},{"docker desktop","Docker"},{"ollama app","Ollama"},
        };
        static readonly Regex VideoTitle = new Regex("bilibili|哔哩哔哩|YouTube|Netflix|爱奇艺|优酷|腾讯视频|抖音|Twitch|斗鱼|虎牙|芒果TV", RegexOptions.IgnoreCase);
        static readonly Regex Dull = new Regex(@"^(新建标签页|新标签页|New Tab|起始页|about:blank|无标题|Untitled|设置|Program Manager|主页|此电脑|Claude|ChatGPT|Codex|Unity Hub|扩展|Microsoft Edge 加载项( - .*)?|)$", RegexOptions.IgnoreCase);

        public Classifier(Config c) { cfg = c; }

        public static bool IsBrowser(string p) { return Browsers.Contains(p); }
        public static bool IsShell(string p) { return p == "windowsterminal" || p == "powershell" || p == "pwsh" || p == "cmd" || p == "conhost"; }
        public static bool IsLobby(string p) { return Lobbies.Contains(p); }
        public static bool IsDull(string main) { return Dull.IsMatch(main ?? ""); }

        public string GameName(string proc)
        {
            if (cfg.notGames.Contains(proc)) return null;
            string n;
            if (KnownGames.TryGetValue(proc, out n) || steam.TryGetValue(proc, out n) || seen.TryGetValue(proc, out n)) return n;
            return cfg.alsoGames.Contains(proc) ? proc : null;
        }

        public Cat Classify(string proc, string title, string cls)
        {
            if (string.IsNullOrEmpty(proc) || Noise.Contains(proc)) return Cat.Neutral;
            if (GameName(proc) != null) return Cat.Game;
            if (Launchers.Contains(proc)) return Cat.Launcher;
            if (Vaults.Contains(proc)) return Cat.Private;
            if (Chats.Contains(proc)) return Cat.Chat;
            foreach (var w in cfg.privateWords) if (w.Length > 0 && title.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) return Cat.Private;
            if (Players.Contains(proc)) return Cat.Video;
            if (Browsers.Contains(proc) && VideoTitle.IsMatch(title)) return Cat.Video;
            if (proc == "explorer" && cls != "CabinetWClass") return Cat.Neutral;
            return title.Trim().Length == 0 ? Cat.Neutral : Cat.Work;
        }

        /// <summary>不在名单里、却无边框占满全屏的陌生程序，按游戏对待（托盘里可以改回来）。</summary>
        public bool LooksLikeGame(string proc, string title)
        {
            if (!MightBeGame(proc)) return false;
            seen[proc] = string.IsNullOrWhiteSpace(title) ? proc : title.Trim(); return true;
        }
        public bool MightBeGame(string proc)
        {
            if (Apps.ContainsKey(proc) || Browsers.Contains(proc) || cfg.notGames.Contains(proc) || proc == "mstsc" || proc == "moonlight" || proc == "applicationframehost") return false;
            return true;
        }

        public static string AppName(string proc, string exe)
        {
            string n; if (Apps.TryGetValue(proc, out n)) return n;
            try { if (exe != null) { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription; if (!string.IsNullOrWhiteSpace(d) && d.Length < 30) return d.Trim(); } } catch { }
            return proc.Length > 0 ? char.ToUpper(proc[0]) + proc.Substring(1) : proc;
        }

        /// <summary>“● Login.cs - demo-lab - Visual Studio Code” → 主体 Login.cs，所属 demo-lab。</summary>
        public static void Clean(string proc, string raw, out string main, out string context)
        {
            context = "";
            string t = Regex.Replace(raw ?? "", "[\u200b\u200e\u200f\u202a-\u202e\u2066-\u2069\ufeff]", "").Replace('\u00a0', ' ').Trim();
            t = Regex.Replace(t, @"^(?:[●•◐◑◒◓✳✶✻✽✢∗*·\u2800-\u28ff]\s*|\(\d+\+?\)\s*)+", "");
            t = Regex.Replace(t, @"^(管理员|Administrator)\s*[:：]\s*", "");
            t = Regex.Replace(t, @"\s*[\[(](Administrator|管理员)[\])]$", "");

            if (Browsers.Contains(proc))
            {
                t = Regex.Replace(t, @"\s*[-—]\s*(Microsoft\s*Edge|Google Chrome|Mozilla Firefox|Brave|Opera|Vivaldi|夸克|QQ浏览器)$", "");
                if (proc == "msedge") t = Regex.Replace(t, @"\s+-\s+(个人|工作|Personal|Work|用户配置 ?\d+|Profile ?\d+)$", "");
                t = Regex.Replace(t, @"\s*(和另外 \d+ 个页面|and \d+ more pages?)$", "");
                main = t.Trim(); return;
            }
            if (proc == "code" || proc == "cursor")
            {
                t = Regex.Replace(t, @"\s*-\s*(Visual Studio Code|Cursor)$", "");
                var a = Split(t);
                if (a.Length >= 2) { main = string.Join(" - ", a.Take(a.Length - 1)); context = Regex.Replace(a[a.Length - 1], @"\s*\((工作区|Workspace)\)$", ""); }
                else main = t;
                return;
            }
            if (proc == "devenv")
            {
                t = Regex.Replace(t, @"\s*-\s*Microsoft Visual Studio.*$", "");
                t = Regex.Replace(t, @"\s*\((正在运行|正在调试|Running|Debugging)\)", "");
                var a = Split(t); context = a[0]; main = a.Length > 1 ? a[1].TrimEnd('*') : a[0];
                if (main == context) context = "";
                return;
            }
            if (proc == "unity")
            {
                var a = Split(t);
                if (a.Length >= 3 && t.Contains("Unity")) { context = a[0]; main = a[1].TrimEnd('*', ' '); } else main = t;
                return;
            }
            if (proc == "wps" || proc == "et" || proc == "wpp" || proc == "wpspdf")
            { main = Regex.Replace(t, @"\s*-\s*WPS.*$", "").TrimEnd('*', ' '); return; }

            if (proc == "claude" || proc == "chatgpt" || proc == "codex") t = Regex.Replace(t, @"\s+[-–—]\s+(Claude|ChatGPT|Codex)$", "");
            main = Regex.Replace(t, @"\s+[-—]\s+(记事本|Notepad|Word|Excel|PowerPoint|文件资源管理器|File Explorer)$", "").TrimStart('*').Trim();
        }

        static string[] Split(string t) { return t.Split(new[] { " - " }, StringSplitOptions.None).Select(x => x.Trim()).ToArray(); }

        /// <summary>编辑器类按项目归并，其余按标题归并。</summary>
        public static string GroupKey(Segment s)
        {
            bool project = (s.Proc == "code" || s.Proc == "cursor" || s.Proc == "devenv" || s.Proc == "unity") && !string.IsNullOrEmpty(s.Context);
            return s.Proc + "|" + (project ? s.Context : (s.Path ?? s.Title));
        }

        // —— Steam 库扫描：只看文件名，得到“进程名 → 游戏名” ——
        static readonly Regex NotAGameDir = new Regex("wallpaper_engine|Steamworks|Steam Controller|SteamVR|Soundpad|VPet|VTube|SAO Utils|桌面伙伴|^bin$", RegexOptions.IgnoreCase);
        static readonly Regex NotAGameExe = new Regex("setup|install|redist|crash|unins|launcher|service|server|dotnet|7za|busybox|helper|report|cleaner|bootstrap|protected_game|patch|mod工坊|editor|createdump|DisableEdit|^beservice|_eac$|autorun", RegexOptions.IgnoreCase);

        public void ScanSteam()
        {
            var map = new Dictionary<string, string>();
            try
            {
                var root = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
                if (root == null) return;
                var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) return;
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
                {
                    var common = Path.Combine(m.Groups[1].Value.Replace(@"\\", @"\"), "steamapps", "common");
                    if (!Directory.Exists(common)) continue;
                    foreach (var dir in Directory.GetDirectories(common))
                    {
                        var name = Path.GetFileName(dir);
                        if (!NotAGameDir.IsMatch(name)) FindExe(dir, name, 0, map);
                    }
                }
            }
            catch { }
            if (map.Count > 0) steam = map;
        }

        static void FindExe(string dir, string game, int depth, Dictionary<string, string> map)
        {
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*.exe"))
                {
                    var n = Native.Normalize(Path.GetFileName(f));
                    if (!NotAGameExe.IsMatch(n) && !map.ContainsKey(n)) map[n] = game.Replace('_', ' ');
                }
                if (depth < 4) foreach (var d in Directory.EnumerateDirectories(dir)) FindExe(d, game, depth + 1, map);
            }
            catch { }
        }
        public int SteamCount { get { return steam.Count; } }
    }
}
