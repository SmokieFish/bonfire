using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Bonfire
{
    /// <summary>
    /// 全部 Win32 调用都集中在这里。
    /// 约定：绝不对游戏进程调用 OpenProcess。进程名一律来自系统的进程快照，
    /// 不碰游戏句柄、不装键鼠钩子、不注入，和反作弊井水不犯河水。
    /// </summary>
    static class Native
    {
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        /// <summary>置顶但不抢焦点。</summary>
        public static void Raise(IntPtr h) { SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x13); }
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("kernel32.dll")] static extern uint GetTickCount();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int s);
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr CreateToolhelp32Snapshot(uint f, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(IntPtr s, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(IntPtr s, ref PROCESSENTRY32 e);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint f, StringBuilder s, ref uint n);

        delegate bool EnumProc(IntPtr h, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cb; public uint time; }
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct PROCESSENTRY32
        {
            public uint size, usage, pid; public IntPtr heap; public uint module, threads, parent; public int pri; public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string exe;
        }

        public static string Title(IntPtr h) { var s = new StringBuilder(512); GetWindowText(h, s, s.Capacity); return s.ToString(); }
        public static string Class(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, s.Capacity); return s.ToString(); }
        public static int Pid(IntPtr h) { uint p; GetWindowThreadProcessId(h, out p); return (int)p; }

        public static double IdleSeconds()
        {
            var i = new LASTINPUTINFO { cb = 8 };
            return GetLastInputInfo(ref i) ? unchecked(GetTickCount() - i.time) / 1000.0 : 0;
        }

        /// <summary>pid → 小写进程名（不含 .exe）。只读系统快照，不打开任何进程。</summary>
        public static Dictionary<int, string> Processes()
        {
            var map = new Dictionary<int, string>();
            IntPtr snap = CreateToolhelp32Snapshot(2, 0);
            if (snap == new IntPtr(-1)) return map;
            try
            {
                var e = new PROCESSENTRY32(); e.size = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32FirstW(snap, ref e))
                    do { map[(int)e.pid] = Normalize(e.exe); } while (Process32NextW(snap, ref e));
            }
            finally { CloseHandle(snap); }
            return map;
        }

        public static string Normalize(string exe)
        {
            exe = (exe ?? "").ToLowerInvariant();
            return exe.EndsWith(".exe") ? exe.Substring(0, exe.Length - 4) : exe;
        }

        /// <summary>只应对工作类程序调用。</summary>
        public static string ExePath(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, (uint)pid);
            if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(1024); uint n = 1024; return QueryFullProcessImageNameW(h, 0, s, ref n) ? s.ToString() : null; }
            finally { CloseHandle(h); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(IntPtr h, ref uint n, StringBuilder s);
        /// <summary>商店应用的身份，普通程序返回 null。只应对工作类程序调用。</summary>
        public static string Aumid(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, (uint)pid);
            if (h == IntPtr.Zero) return null;
            try { var s = new StringBuilder(512); uint n = 512; return GetApplicationUserModelId(h, ref n, s) == 0 ? s.ToString() : null; }
            finally { CloseHandle(h); }
        }

        // —— 整个桌面 ——
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
        [StructLayout(LayoutKind.Sequential)] struct PLACEMENT { public int len, flags, show, minX, minY, maxX, maxY; public RECT normal; }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h, ref PLACEMENT p);
        [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref PLACEMENT p);

        public class Top : Win { public string Class; public RECT R; public int State; }
        /// <summary>Alt+Tab 里看得到的那些窗口，从最前面到最后面。别的虚拟桌面上的也算。</summary>
        public static List<Top> TopWindows()
        {
            var l = new List<Top>();
            EnumWindows((h, _) =>
            {
                if (!IsWindowVisible(h)) return true;
                int ex = GetWindowLong(h, -20); if ((ex & 0x80) != 0 || (GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0)) return true;
                var title = Title(h); if (title.Length == 0) return true;
                var cls = Class(h); bool uwp = cls == "ApplicationFrameWindow" || cls == "Windows.UI.Core.CoreWindow"; int cloak;
                if (DwmGetWindowAttribute(h, 14, out cloak, 4) == 0 && cloak != 0 && (uwp || cloak != 2)) return true;
                var t = new Top { H = h, Pid = Pid(h), Title = title, Class = cls };
                if (uwp) { var core = FindWindowExW(h, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null); if (core != IntPtr.Zero) t.Pid = Pid(core); }      // 外壳里真正的那个程序
                var p = new PLACEMENT { len = 44 }; GetWindowPlacement(h, ref p); t.State = p.show == 3 ? 1 : p.show == 2 ? 2 : 0;
                if (t.State == 0) GetWindowRect(h, out t.R); else t.R = p.normal;
                l.Add(t); return true;
            }, IntPtr.Zero);
            return l;
        }

        /// <summary>把窗口放回原位。那块屏幕已经不在了就只恢复状态，不把窗口扔到看不见的地方。</summary>
        public static void Place(IntPtr h, int x, int y, int w, int hh, int state)
        {
            var r = new System.Drawing.Rectangle(x, y, w, hh); bool seen = false;
            foreach (var s in System.Windows.Forms.Screen.AllScreens) { var i = System.Drawing.Rectangle.Intersect(s.WorkingArea, r); if (i.Width >= 80 && i.Height >= 40) seen = true; }
            if (w < 60 || hh < 40) seen = false;
            var p = new PLACEMENT { len = 44 }; GetWindowPlacement(h, ref p);
            if (state == 0 && !seen && p.show == 1) return;
            p.flags = 4; p.show = state == 1 ? 3 : state == 2 ? 7 : 4;      // 7 和 4：不抢焦点
            if (seen) p.normal = new RECT { L = x, T = y, R = x + w, B = y + hh };
            SetWindowPlacement(h, ref p);
            if (state == 0 && seen) SetWindowPos(h, IntPtr.Zero, x, y, w, hh, 0x4014);
        }
        public static void ToFront(IntPtr h) { SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x4013); }

        [DllImport("ntdll.dll")] static extern int NtQueryInformationProcess(IntPtr h, int cls, IntPtr buf, int len, out int need);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CommandLineToArgvW(string s, out int n);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        /// <summary>程序启动时带的参数，用来找它打开的是哪个文件。只应对工作类程序调用。</summary>
        public static string[] Args(int pid)
        {
            IntPtr h = OpenProcess(0x1000, false, (uint)pid); if (h == IntPtr.Zero) return new string[0]; IntPtr buf = Marshal.AllocHGlobal(66000);
            try
            {
                int n; if (NtQueryInformationProcess(h, 60, buf, 66000, out n) != 0) return new string[0];
                var line = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buf, 8), (ushort)Marshal.ReadInt16(buf) / 2); if (line.Length == 0) return new string[0];
                var a = CommandLineToArgvW(line, out n); if (a == IntPtr.Zero) return new string[0]; var r = new string[n];
                for (int i = 0; i < n; i++) r[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(a, i * IntPtr.Size)); LocalFree(a); return r;
            }
            finally { Marshal.FreeHGlobal(buf); CloseHandle(h); }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WTSINFO
        {
            public int state, session, a, b, c, d, e, f; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string station; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 17)] public string domain;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 21)] public string user; public long connect, disconnect, input, logon, now;
        }
        [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW")] static extern bool WTSQuerySessionInformation(IntPtr srv, int session, int cls, out IntPtr buf, out int n);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr p);
        /// <summary>这次登录的时刻。开了“快速启动”时关机不会重置开机时间，只有登录时刻靠得住。</summary>
        public static long LogonMs()
        {
            IntPtr b; int n; if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 24, out b, out n)) return 0;
            try { var i = (WTSINFO)Marshal.PtrToStructure(b, typeof(WTSINFO)); return i.logon <= 0 ? 0 : Tm.Ms(DateTime.FromFileTimeUtc(i.logon)); } finally { WTSFreeMemory(b); }
        }

        [DllImport("kernel32.dll")] static extern bool SetProcessShutdownParameters(uint level, uint flags);
        /// <summary>关机时第一个被通知，赶在别的程序关掉窗口之前拍下桌面。</summary>
        public static void ShutdownFirst() { SetProcessShutdownParameters(0x3FF, 0); }
        [DllImport("powrprof.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool IsPwrHibernateAllowed();
        public static bool CanHibernate { get { try { return IsPwrHibernateAllowed(); } catch { return false; } } }

        // —— 长路径：Claude 的工作区动辄超过 260 个字符，不加前缀就什么都读不到 ——
        const string LongPrefix = @"\\?\";
        public static string Long(string p) { return p.StartsWith(@"\\") ? p : LongPrefix + p; }
        public static string Unlong(string p) { return p != null && p.StartsWith(LongPrefix) ? p.Substring(LongPrefix.Length) : p; }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetShortPathNameW(string p, StringBuilder s, uint n);
        /// <summary>资源管理器打不开超长路径：先试短名，不行就退到打得开的上级。</summary>
        public static string Openable(string p)
        {
            if (p.Length < 240) return p;
            var s = new StringBuilder(1024); uint n = GetShortPathNameW(Long(p), s, 1024);
            if (n > 0 && n < 1024) { var q = Unlong(s.ToString()); if (q.Length < 240) return q; }
            while (p.Length >= 240) p = System.IO.Path.GetDirectoryName(p);
            return p;
        }

        public static RECT Bounds(IntPtr h)
        {
            RECT r;
            if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
            return r;
        }

        /// <summary>无边框、不是最大化、却盖满整块屏幕：几乎只有游戏会这样。</summary>
        public static bool CoversScreen(IntPtr h)
        {
            int style = GetWindowLong(h, -16);
            if ((style & 0xC00000) == 0xC00000 || (style & 0x1000000) != 0) return false;
            RECT r; if (!GetWindowRect(h, out r)) return false;
            var s = System.Windows.Forms.Screen.FromHandle(h).Bounds;
            return r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom;
        }

        /// <summary>全屏游戏、演示、全屏视频时返回 true：此时不弹任何东西。</summary>
        public static bool DoNotDisturb()
        {
            int s; if (SHQueryUserNotificationState(out s) != 0) return false;
            return s == 2 || s == 3 || s == 4;
        }

        public static void NoActivate(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80); }
        /// <summary>鼠标直接穿过去，点到的是下面的窗口</summary>
        public static void ClickThrough(IntPtr h) { SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x20); }
        public static void DarkTitle(IntPtr h) { int v = 1; if (DwmSetWindowAttribute(h, 20, ref v, 4) != 0) DwmSetWindowAttribute(h, 19, ref v, 4); }

        public static void Focus(IntPtr h)
        {
            if (IsIconic(h)) ShowWindow(h, 9);
            SetForegroundWindow(h);
        }

        public class Win { public IntPtr H; public int Pid; public string Title; }
        public static List<Win> Windows()
        {
            var l = new List<Win>();
            EnumWindows((h, _) =>
            {
                if (IsWindowVisible(h)) { var t = Title(h); if (t.Length > 0) l.Add(new Win { H = h, Pid = Pid(h), Title = t }); }
                return true;
            }, IntPtr.Zero);
            return l;
        }
    }
}
