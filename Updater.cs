using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Zogos
{
    /// <summary>一个版本条目：pc-version.json 里的内容（与安卓版的 version.json 同源同构）。</summary>
    public class UpdateInfo
    {
        public bool Ok;                 // 检查过程本身成功（网络、解析）
        public string Error = "";       // Ok=false 时的原因
        public string Version = "";     // 最新版本号
        public string Url = "";         // exe 下载直链
        public long Size;               // 字节
        public string Sha256 = "";
        public string Date = "";
        public string Changelog = "";
        public string MinVersion = "";  // 低于这个版本必须整包替换（不做增量说明）
        public string Raw = "";

        /// <summary>拿服务器上的版本号和本机比，服务器更新则为 true。</summary>
        public bool IsNewer(string current)
        {
            if (!Ok || string.IsNullOrEmpty(Version)) return false;
            return Updater.CompareVersion(Version, current) > 0;
        }

        public string SizeText()
        {
            if (Size <= 0) return "-";
            double mb = Size / 1048576.0;
            return mb >= 1024 ? (mb / 1024.0).ToString("0.00") + " GB" : mb.ToString("0.0") + " MB";
        }
    }

    /// <summary>检查更新：读版本清单、比对、下载、校验、生成自替换脚本。</summary>
    public static class Updater
    {
        /// <summary>默认版本清单（GitHub raw，和安卓端同一个启动器仓库）。</summary>
        public const string DefaultUrl = "https://raw.githubusercontent.com/shitaitai/astra-launcher/main/pc-version.json";

        public static string Dir()
        {
            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                L.T("ZOGOS创世神启动器"), "更新");
            try { if (!Directory.Exists(d)) Directory.CreateDirectory(d); } catch { }
            return d;
        }

        // ---------------- 版本号比较 ----------------

        /// <summary>把 "1.7.0-beta+3" 切成数字段，缺位补 0；返回 -1/0/1。</summary>
        public static int CompareVersion(string a, string b)
        {
            int[] x = Parts(a), y = Parts(b);
            int n = Math.Max(x.Length, y.Length);
            for (int i = 0; i < n; i++)
            {
                int p = i < x.Length ? x[i] : 0;
                int q = i < y.Length ? y[i] : 0;
                if (p != q) return p > q ? 1 : -1;
            }
            return 0;
        }

        private static int[] Parts(string v)
        {
            List<int> list = new List<int>();
            if (string.IsNullOrEmpty(v)) return list.ToArray();
            // 只取主版本段：1.7.2-beta+3 里的 beta 与 3 不算版本号，否则会被判成 1.7.2.3 而误报有新版
            string core = v.Trim();
            int cut = core.IndexOfAny(new char[] { '-', '+', ' ', '\t' });
            if (cut > 0) core = core.Substring(0, cut);
            MatchCollection ms = Regex.Matches(core, "\\d+");
            for (int i = 0; i < ms.Count && i < 4; i++)
            {
                int n;
                int.TryParse(ms[i].Value, out n);
                list.Add(n);
            }
            return list.ToArray();
        }

        // ---------------- 检查 ----------------

        /// <summary>老 .NET 4.0 默认只开 TLS 1.0，GitHub 会拒；这里兜一层，别指望调用方先设过。</summary>
        internal static void EnsureTls()
        {
            try
            {
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
            }
            catch { }
            try { ServicePointManager.Expect100Continue = false; } catch { }
        }

        /// <summary>同步检查；后台线程调用，内部自己吞异常只写 Error。
        /// 清单地址是 raw.githubusercontent 时，主地址失败会自动再试国内镜像（ghproxy / jsdelivr）。</summary>
        public static UpdateInfo Check(string url, int timeoutMs)
        {
            if (string.IsNullOrEmpty(url)) url = DefaultUrl;
            UpdateInfo first = CheckOne(url, timeoutMs);
            if (first.Ok) return first;
            string[] mirrors = Mirrors(url);
            for (int i = 0; i < mirrors.Length; i++)
            {
                UpdateInfo t = CheckOne(mirrors[i], timeoutMs);
                if (t.Ok) return t;
            }
            return first;
        }

        /// <summary>raw.githubusercontent 地址 → 国内可访问的镜像地址列表。</summary>
        private static string[] Mirrors(string url)
        {
            List<string> list = new List<string>();
            const string rawPrefix = "https://raw.githubusercontent.com/";
            if (!string.IsNullOrEmpty(url) && url.StartsWith(rawPrefix, StringComparison.OrdinalIgnoreCase))
            {
                list.Add("https://ghproxy.net/" + url);
                string rest = url.Substring(rawPrefix.Length);
                string[] seg = rest.Split(new char[] { '/' }, 4);
                if (seg.Length == 4)
                    list.Add("https://cdn.jsdelivr.net/gh/" + seg[0] + "/" + seg[1] + "@" + seg[2] + "/" + seg[3]);
            }
            return list.ToArray();
        }

        private static UpdateInfo CheckOne(string url, int timeoutMs)
        {
            UpdateInfo info = new UpdateInfo();
            EnsureTls();
            try
            {
                string body = HttpGet(url, timeoutMs);
                if (string.IsNullOrEmpty(body))
                {
                    info.Error = L.T("版本清单是空的");
                    return info;
                }
                info.Raw = body;
                info.Version = Json(body, "version");
                info.Url = FirstNonEmpty(Json(body, "exe"), Json(body, "url"), Json(body, "apk"));
                info.Sha256 = Json(body, "sha256");
                info.Date = Json(body, "date");
                info.Changelog = Json(body, "changelog");
                info.MinVersion = Json(body, "minVersion");
                long size;
                if (long.TryParse(Json(body, "size"), out size)) info.Size = size;
                info.Ok = !string.IsNullOrEmpty(info.Version);
                if (!info.Ok) info.Error = L.T("版本清单里没有 version 字段");
            }
            catch (Exception ex)
            {
                info.Ok = false;
                info.Error = ex.Message;
            }
            return info;
        }

        private static string FirstNonEmpty(params string[] xs)
        {
            for (int i = 0; i < xs.Length; i++) if (!string.IsNullOrEmpty(xs[i])) return xs[i];
            return "";
        }

        private static string HttpGet(string url, int timeoutMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "zogos-launcher/" + Log.Version;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
            using (Stream s = res.GetResponseStream())
            using (StreamReader r = new StreamReader(s, Encoding.UTF8))
                return r.ReadToEnd();
        }

        /// <summary>从扁平 JSON 里抠一个字段（字符串或数字），够用就行，不引第三方库。</summary>
        public static string Json(string text, string key)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(key)) return "";
            Match m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (m.Success) return Unescape(m.Groups[1].Value);
            m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(-?\\d+(?:\\.\\d+)?)");
            if (m.Success) return m.Groups[1].Value;
            return "";
        }

        private static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
                char n = s[++i];
                if (n == 'n') sb.Append('\n');
                else if (n == 'r') sb.Append('\r');
                else if (n == 't') sb.Append('\t');
                else if (n == 'u' && i + 4 < s.Length)
                {
                    int code;
                    if (int.TryParse(s.Substring(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out code))
                    {
                        sb.Append((char)code);
                        i += 4;
                    }
                }
                else sb.Append(n);
            }
            return sb.ToString();
        }

        // ---------------- 下载 ----------------

        /// <summary>下载到更新目录，边下边报进度（0-100）。返回本地路径，失败返回空。</summary>
        public static string Download(UpdateInfo info, Action<int, string> progress, out string err)
        {
            err = "";
            EnsureTls();
            if (info == null || string.IsNullOrEmpty(info.Url)) { err = L.T("没有下载地址"); return ""; }
            string name = "astra-pc-" + (string.IsNullOrEmpty(info.Version) ? "latest" : info.Version) + ".exe";
            string tmp = Path.Combine(Dir(), name + ".part");
            string dst = Path.Combine(Dir(), name);
            try
            {
                if (File.Exists(tmp)) File.Delete(tmp);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(info.Url);
                req.UserAgent = "zogos-launcher/" + Log.Version;
                req.Timeout = 20000;
                req.ReadWriteTimeout = 60000;
                using (HttpWebResponse res = (HttpWebResponse)req.GetResponse())
                {
                    long total = res.ContentLength;
                    if (total <= 0) total = info.Size;
                    using (Stream s = res.GetResponseStream())
                    using (FileStream f = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 81920))
                    {
                        byte[] buf = new byte[81920];
                        long got = 0;
                        int lastPct = -1;
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0)
                        {
                            f.Write(buf, 0, n);
                            got += n;
                            if (progress != null && total > 0)
                            {
                                int pct = (int)(got * 100 / total);
                                if (pct != lastPct)
                                {
                                    lastPct = pct;
                                    progress(pct, got / 1048576.0 + " / " + (total / 1048576.0) + " MB");
                                }
                            }
                        }
                    }
                }
                if (!string.IsNullOrEmpty(info.Sha256))
                {
                    string sha = Sha256Of(tmp);
                    if (!string.Equals(sha, info.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        err = L.T("下载完成但校验不一致（可能被拦截或文件损坏）");
                        try { File.Delete(tmp); } catch { }
                        return "";
                    }
                }
                if (File.Exists(dst)) File.Delete(dst);
                File.Move(tmp, dst);
                return dst;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                return "";
            }
        }

        public static string Sha256Of(string path)
        {
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream f = File.OpenRead(path))
                {
                    byte[] h = sha.ComputeHash(f);
                    StringBuilder sb = new StringBuilder(h.Length * 2);
                    for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2"));
                    return sb.ToString();
                }
            }
            catch { return ""; }
        }

        // ---------------- 替换自己 ----------------

        /// <summary>
        /// 生成一个延迟替换脚本：等本进程退出 → 覆盖 exe → 重新启动。
        /// 之所以要脚本，是因为运行中的 exe 自己没法覆盖自己。
        /// </summary>
        public static string MakeReplacer(string newExe, string targetExe, out string err)
        {
            err = "";
            try
            {
                if (!File.Exists(newExe)) { err = L.T("新版本文件不见了"); return ""; }
                string cmd = Path.Combine(Dir(), "apply-update.cmd");
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("@echo off");
                sb.AppendLine("chcp 65001 >nul");
                sb.AppendLine("setlocal");
                sb.AppendLine("set SRC=\"" + newExe + "\"");
                sb.AppendLine("set DST=\"" + targetExe + "\"");
                sb.AppendLine("ping 127.0.0.1 -n 3 >nul");
                sb.AppendLine(":retry");
                sb.AppendLine("copy /y %SRC% %DST% >nul 2>&1");
                sb.AppendLine("if errorlevel 1 (");
                sb.AppendLine("  ping 127.0.0.1 -n 2 >nul");
                sb.AppendLine("  goto retry");
                sb.AppendLine(")");
                sb.AppendLine("start \"\" %DST%");
                sb.AppendLine("del \"%~f0\"");
                File.WriteAllText(cmd, sb.ToString(), new UTF8Encoding(false));
                return cmd;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return "";
            }
        }

        public static void RunHidden(string cmdPath)
        {
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(cmdPath);
                si.UseShellExecute = true;
                si.WindowStyle = ProcessWindowStyle.Hidden;
                si.WorkingDirectory = Path.GetDirectoryName(cmdPath);
                Process.Start(si);
            }
            catch (Exception ex) { Log.Warn(L.T("启动更新脚本失败: ") + ex.Message); }
        }

        /// <summary>清掉历史下载（保留最近一次）。</summary>
        public static void CleanOld()
        {
            try
            {
                string d = Dir();
                if (!Directory.Exists(d)) return;
                string[] fs = Directory.GetFiles(d, "astra-pc-*.exe");
                for (int i = 0; i < fs.Length; i++)
                {
                    try
                    {
                        FileInfo fi = new FileInfo(fs[i]);
                        if (fi.LastWriteTime < DateTime.Now.AddDays(-7)) fi.Delete();
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
