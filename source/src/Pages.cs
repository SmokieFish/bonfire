using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Bonfire
{
    /// <summary>
    /// 由网页标题找回网址：读档那一刻，去浏览器自己的历史里查。
    /// 用系统自带的 winsqlite3，以只读、不加锁的方式打开；网址只留在内存里，不另外保存。
    /// </summary>
    static class Pages
    {
        public static bool On;                 // 由设置决定，默认关
        public static Func<string, string> Root = DefaultRoot;

        static string DefaultRoot(string proc)
        {
            var l = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            switch (proc)
            {
                case "msedge": return Path.Combine(l, "Microsoft", "Edge", "User Data");
                case "chrome": return Path.Combine(l, "Google", "Chrome", "User Data");
                case "brave": return Path.Combine(l, "BraveSoftware", "Brave-Browser", "User Data");
                case "vivaldi": return Path.Combine(l, "Vivaldi", "User Data");
                default: return null;
            }
        }

        [DllImport("winsqlite3")] static extern int sqlite3_open_v2(byte[] name, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3")] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport("winsqlite3")] static extern int sqlite3_prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr st, IntPtr tail);
        [DllImport("winsqlite3")] static extern int sqlite3_bind_int64(IntPtr st, int i, long v);
        [DllImport("winsqlite3")] static extern int sqlite3_step(IntPtr st);
        [DllImport("winsqlite3")] static extern IntPtr sqlite3_column_text(IntPtr st, int i);
        [DllImport("winsqlite3")] static extern int sqlite3_column_bytes(IntPtr st, int i);
        [DllImport("winsqlite3")] static extern int sqlite3_finalize(IntPtr st);

        static byte[] Z(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        static string Text(IntPtr st, int i)
        {
            var p = sqlite3_column_text(st, i); if (p == IntPtr.Zero) return "";
            var b = new byte[sqlite3_column_bytes(st, i)]; Marshal.Copy(p, b, 0, b.Length); return Encoding.UTF8.GetString(b);
        }

        /// <summary>给还没有网址的网页条目补上网址，返回补了几个。</summary>
        public static int Fill(List<SaveItem> items, DateTime at)
        {
            int n = 0; if (!On) return 0;
            foreach (var g in items.Where(i => i.url == null && Classifier.IsBrowser(i.proc) && !string.IsNullOrEmpty(i.title)).GroupBy(i => i.proc))
            {
                var root = Root(g.Key); if (root == null || !Directory.Exists(root)) continue;
                var want = g.GroupBy(i => i.title).ToDictionary(x => x.Key, x => x.ToList());
                foreach (var prof in Directory.GetDirectories(root).Where(d => { var x = Path.GetFileName(d); return x == "Default" || x.StartsWith("Profile "); }))
                {
                    var db = Path.Combine(prof, "History"); if (!File.Exists(db)) continue;
                    try { Scan(db, g.Key, at, (title, url) => { List<SaveItem> l; if (!want.TryGetValue(title, out l)) return; foreach (var i in l) { i.url = url; i.kind = "web"; n++; } want.Remove(title); }, () => want.Count == 0); } catch { }
                }
            }
            return n;
        }

        static void Scan(string file, string proc, DateTime at, Action<string, string> hit, Func<bool> done)
        {
            IntPtr db, st;
            // 浏览器开着时独占这个库；immutable 让我们跳过锁直接读，不影响它，也不用另存一份副本
            if (sqlite3_open_v2(Z(new Uri(file).AbsoluteUri + "?immutable=1"), out db, 0x1 | 0x40, IntPtr.Zero) != 0) { sqlite3_close_v2(db); return; }
            try
            {
                // 离存档时刻最近的那次访问优先；1601 年起的微秒
                long t = at.ToFileTimeUtc() / 10, week = 7L * 86400 * 1000000;
                if (sqlite3_prepare_v2(db, Z("SELECT title,url FROM urls WHERE last_visit_time>?1 AND title<>'' ORDER BY abs(last_visit_time-?2)"), -1, out st, IntPtr.Zero) != 0) return;
                try
                {
                    sqlite3_bind_int64(st, 1, t - week); sqlite3_bind_int64(st, 2, t);
                    while (!done() && sqlite3_step(st) == 100)
                    {
                        string m, c; Classifier.Clean(proc, Text(st, 0), out m, out c); var u = Safe(Text(st, 1)); if (u != null) hit(m, u);
                    }
                }
                finally { sqlite3_finalize(st); }
            }
            finally { sqlite3_close_v2(db); }
        }

        /// <summary>只认 http(s)，并转成不含空格和引号的形式，才能放心交给浏览器。</summary>
        public static string Safe(string url)
        {
            Uri u; return Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == "https" || u.Scheme == "http") && !u.AbsoluteUri.Contains("\"") && !u.AbsoluteUri.Contains(" ") ? u.AbsoluteUri : null;
        }
    }
}
