using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Microsoft.Win32;

namespace Zogos
{
    /// <summary>
    /// 自动加速：点「打开创意工坊」之前先把网络通道打通。
    /// 顺序：直连探测 → 系统代理（Clash Verge / v2rayN 等本地代理客户端）→ 自动拉起代理客户端并轮询。
    /// 本机实测：系统代理 127.0.0.1:7897 打开后 steamcommunity.com 立刻 200，所以"加速"的本质
    /// 就是把这个客户端拉起来，不需要 Steam++、也不需要管理员权限。
    /// </summary>
    public static class Accel
    {
        public class Result
        {
            public bool Ready;
            public string Proxy = "";
            public string Route = "";
            public string Message = "";
        }

        public static string LastProxy = "";
        public static bool LastReady = false;

        private const string ProbeUrl = "https://steamcommunity.com/app/294100/workshop/";
        private const string UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";

        // ───────────────────────── 探测 ─────────────────────────

        /// <summary>读 Windows 系统代理设置（IE/Edge/.NET 都吃这一份）。</summary>
        public static string ReadSystemProxy(out bool enabled)
        {
            enabled = false;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (k == null) return "";
                    object v = k.GetValue("ProxyEnable");
                    try { enabled = v != null && Convert.ToInt32(v) != 0; } catch { enabled = false; }
                    object s = k.GetValue("ProxyServer");
                    if (s == null) return "";
                    string raw = s.ToString().Trim();
                    if (raw.Length == 0) return "";
                    if (raw.IndexOf('=') >= 0)
                    {
                        string first = "";
                        string[] parts = raw.Split(';');
                        for (int i = 0; i < parts.Length; i++)
                        {
                            string t = parts[i].Trim();
                            int eq = t.IndexOf('=');
                            if (eq <= 0) continue;
                            string kk = t.Substring(0, eq).Trim().ToLower();
                            string vv = t.Substring(eq + 1).Trim();
                            if (vv.Length == 0) continue;
                            if (kk == "http" || kk == "https") return vv;
                            if (first.Length == 0) first = vv;
                        }
                        return first;
                    }
                    return raw;
                }
            }
            catch { return ""; }
        }

        public static int SplitProxy(string proxy, out string host)
        {
            host = "";
            if (string.IsNullOrEmpty(proxy)) return 0;
            string p = proxy.Trim();
            if (p.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) p = p.Substring(7);
            if (p.EndsWith("/")) p = p.Substring(0, p.Length - 1);
            int c = p.LastIndexOf(':');
            if (c <= 0) return 0;
            host = p.Substring(0, c);
            int port;
            if (!int.TryParse(p.Substring(c + 1), out port)) return 0;
            return port;
        }

        public static bool PortOpen(string proxy, int ms)
        {
            string host;
            int port = SplitProxy(proxy, out host);
            if (port <= 0 || host.Length == 0) return false;
            TcpClient t = new TcpClient();
            try
            {
                IAsyncResult ar = t.BeginConnect(host, port, null, null);
                bool ok = ar.AsyncWaitHandle.WaitOne(ms, false);
                if (!ok) return false;
                t.EndConnect(ar);
                return true;
            }
            catch { return false; }
            finally { try { t.Close(); } catch { } }
        }

        /// <summary>走指定代理（null = 直连）访问工坊首页，判断通道是否真的能用。</summary>
        public static bool Probe(string proxy, int timeoutMs, out int code, out string err)
        {
            code = 0;
            err = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ProbeUrl);
                req.Method = "GET";
                req.UserAgent = UA;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                if (string.IsNullOrEmpty(proxy)) req.Proxy = null;
                else req.Proxy = new WebProxy("http://" + proxy.Trim());
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    code = (int)resp.StatusCode;
                }
                return code >= 200 && code < 400;
            }
            catch (WebException wex)
            {
                if (wex.Response != null)
                {
                    try { code = (int)((HttpWebResponse)wex.Response).StatusCode; } catch { }
                    err = "HTTP " + code;
                    return code >= 200 && code < 400;
                }
                err = wex.Status.ToString() + " " + wex.Message;
                return false;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        // ───────────────────────── 拉起代理客户端 ─────────────────────────

        public static List<string> AppCandidates()
        {
            List<string> list = new List<string>();
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string lad = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] known = new string[] {
                pf  + @"\Clash Verge\clash-verge.exe",
                pf  + @"\Clash Verge\Clash Verge.exe",
                pf86+ @"\Clash Verge\clash-verge.exe",
                pf  + @"\Clash Verge Rev\clash-verge.exe",
                lad + @"\Programs\Clash Verge\clash-verge.exe",
                @"G:\Clash Verge\clash-verge.exe",
                @"D:\Clash Verge\clash-verge.exe",
                @"C:\Clash Verge\clash-verge.exe",
                pf  + @"\v2rayN\v2rayN.exe",
                lad + @"\Programs\v2rayN\v2rayN.exe",
                pf  + @"\NekoRay\nekoray.exe",
                pf  + @"\Hiddify\Hiddify.exe"
            };
            for (int i = 0; i < known.Length; i++)
                if (File.Exists(known[i]) && !list.Contains(known[i])) list.Add(known[i]);

            // 只在浅层目录扫一遍，别去递归整个磁盘
            string[] roots = new string[] { pf, pf86, lad + @"\Programs", "D:\\", "G:\\" };
            string[] pats = new string[] { "clash-verge.exe", "v2rayN.exe", "nekoray.exe", "Hiddify.exe" };
            for (int r = 0; r < roots.Length; r++)
            {
                string root = roots[r];
                try { if (!Directory.Exists(root)) continue; } catch { continue; }
                for (int p = 0; p < pats.Length; p++)
                {
                    try
                    {
                        string[] hit = Directory.GetFiles(root, pats[p], SearchOption.AllDirectories);
                        for (int i = 0; i < hit.Length && i < 4; i++)
                            if (!list.Contains(hit[i])) list.Add(hit[i]);
                    }
                    catch { }
                }
            }
            return list;
        }

        /// <summary>把代理客户端拉起来；返回启动成功的路径，失败返回 null。</summary>
        public static string StartProxyApp(Action<string> progress)
        {
            List<string> cands = AppCandidates();
            for (int i = 0; i < cands.Count; i++)
            {
                string exe = cands[i];
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(exe);
                    psi.UseShellExecute = true;
                    psi.WorkingDirectory = Path.GetDirectoryName(exe);
                    if (progress != null) progress("正在启动加速客户端：" + Path.GetFileNameWithoutExtension(exe));
                    Process.Start(psi);
                    Log.Info("自动加速：已启动 " + exe);
                    return exe;
                }
                catch (Exception ex)
                {
                    try { Log.Warn("自动加速：启动失败 " + exe + " → " + ex.Message); } catch { }
                }
            }
            if (progress != null) progress("没找到可用的加速客户端，直接尝试连接…");
            return null;
        }

        // ───────────────────────── 主流程 ─────────────────────────

        /// <summary>确保通道可用：直连 → 系统代理 → 拉起客户端（最多等 waitSeconds 秒）。</summary>
        public static Result Ensure(int waitSeconds, Action<string> progress)
        {
            Result r = new Result();
            if (waitSeconds <= 0) waitSeconds = 20;

            int code;
            string e;

            // 1. 直连（有些网络本来就没被墙）
            if (Probe(null, 3500, out code, out e))
            {
                r.Ready = true;
                r.Route = "直连";
                r.Message = "网络直连可用，不需要加速";
                LastProxy = ""; LastReady = true;
                return r;
            }

            bool en;
            string proxy = ReadSystemProxy(out en);
            if (progress != null) progress("直连不通，正在检查本地加速通道…");

            // 2. 系统代理已经在跑
            if (!string.IsNullOrEmpty(proxy) && PortOpen(proxy, 900))
            {
                string e2;
                if (Probe(proxy, 8000, out code, out e2))
                {
                    r.Ready = true; r.Proxy = proxy; r.Route = "系统代理";
                    r.Message = "加速通道已就绪（" + proxy + "）";
                    LastProxy = proxy; LastReady = true;
                    return r;
                }
                if (progress != null) progress("加速端口在但连不通（" + proxy + "），换节点或重试一下…");
            }
            else if (progress != null && !string.IsNullOrEmpty(proxy))
            {
                progress("加速端口 " + proxy + " 没开，正在启动加速客户端…");
            }

            // 3. 拉起客户端并轮询（端口在但连不通，也重启一次客户端——常见于主程序被关、内核残留）
            string launched = StartProxyApp(progress);

            int waited = 0;
            string lastErr = "";
            while (waited < waitSeconds * 1000)
            {
                Thread.Sleep(900);
                waited += 900;
                bool en2;
                string p2 = ReadSystemProxy(out en2);
                if (string.IsNullOrEmpty(p2)) p2 = proxy;
                if (!string.IsNullOrEmpty(p2) && PortOpen(p2, 700))
                {
                    string e3;
                    if (Probe(p2, 6000, out code, out e3))
                    {
                        r.Ready = true; r.Proxy = p2; r.Route = "自动加速";
                        r.Message = "加速已自动开启（" + p2 + "）";
                        LastProxy = p2; LastReady = true;
                        try { Log.Info("自动加速成功：" + p2 + " 用时 " + (waited / 1000) + "s"); } catch { }
                        return r;
                    }
                    lastErr = e3;
                }
                if (progress != null) progress("加速启动中… " + (waited / 1000) + "s");
            }

            // 4. 兜底：只有在完全找不到本地代理客户端时，才去拉内置 Steam++。
            //    注意：Steam++ 需要管理员，runas 会弹 UAC，绝不能在这里同步等待，
            //    否则整个流程会卡在系统授权框上（实测过）。
            if (string.IsNullOrEmpty(launched))
            {
                if (progress != null) progress("本地加速没起来，正在尝试内置 Steam++…");
                try
                {
                    string sp = SteamBundle.FindSteamPP();
                    if (!string.IsNullOrEmpty(sp) && File.Exists(sp))
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(sp);
                        psi.UseShellExecute = true;
                        psi.WorkingDirectory = Path.GetDirectoryName(sp);
                        Process.Start(psi);
                    }
                }
                catch (Exception ex)
                {
                    try { Log.Warn("自动加速：Steam++ 也没起来 → " + ex.Message); } catch { }
                }
            }
            else if (progress != null)
            {
                progress("加速客户端已启动但通道还没通…");
            }

            r.Ready = false;
            r.Proxy = proxy;
            r.Route = "无";
            r.Message = "加速没能自动开启" + (string.IsNullOrEmpty(lastErr) ? "" : "（" + lastErr + "）")
                + "：请手动打开加速器后重试" + (launched.Length == 0 ? "" : "（已尝试：" + Path.GetFileNameWithoutExtension(launched) + "）");
            LastReady = false;
            try { Log.Warn("自动加速失败：" + r.Message); } catch { }
            return r;
        }
    }
}
