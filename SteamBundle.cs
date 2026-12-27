using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Zogos
{
    // =====================================================================
    //  内置组件：Watt Toolkit（原名 Steam++，GitHub: BeyondDimension/SteamTools）
    //              + Valve steamcmd
    //
    //  为什么要内置：
    //    · steamcommunity.com / api.steampowered.com 在国内容易被拦，
    //      创意工坊「界面」根本打不开 —— Steam++ 用本地反代 + 注入脚本解决这个问题；
    //    · steamcmd 能按 id 直接把工坊内容拉到本地，不需要开 Steam 客户端、不需要登录。
    //
    //  目录约定（都相对启动器 exe）：
    //    tools\steam\Steam++\Steam++.exe      解包后的便携版主程序
    //    tools\steam\Steam++_portable.7z      安装包内置的压缩包（Setup 会优先解包成上面的目录）
    //    tools\steam\steamcmd.zip             Valve 官方 steamcmd 引导包
    //
    //  取不到内置目录时（没装安装包、只拷了单个 exe）会自动回落到
    //    %LOCALAPPDATA%\ZOGOS创世神启动器\steam\...
    //  也就是说「绿色版单文件」也能用，只是首次要解一次包。
    // =====================================================================
    public static class SteamBundle
    {
        /// <summary>构建戳：每次出包手动改一下，界面上会显示，方便确认"跑的是不是新构建"。</summary>
        public const string BuildStamp = "2026-12-25 5.1.1";

        public const string AppId = "294100";
        public const int DefaultProxyPort = 26501;
        public const int MinProxyPort = 26500;      // 用户可能改过端口，往下多扫一个
        public const int MaxProxyPort = 26520;

        // ---------------------------------------------------------------- 路径

        public static string AppDir()
        {
            try
            {
                string d = Path.GetDirectoryName(Application.ExecutablePath);
                if (!string.IsNullOrEmpty(d)) return d;
            }
            catch { }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        /// <summary>内置工具根目录：&lt;启动器目录&gt;\tools\steam</summary>
        public static string ToolsRoot()
        {
            return Path.Combine(Path.Combine(AppDir(), "tools"), "steam");
        }

        public static string SteamPPDir()
        {
            return Path.Combine(ToolsRoot(), "Steam++");
        }

        public static string SteamPPExe()
        {
            return Path.Combine(SteamPPDir(), "Steam++.exe");
        }

        /// <summary>安装包内置的 Steam++ 压缩包（7z 优先，也认 zip）。</summary>
        public static string SteamPPArchive()
        {
            string[] names = new string[] {
                "Steam++_portable.7z", "Steam++.7z", "SteamPP.7z",
                "Steam++_portable.zip", "Steam++.zip", "SteamPP.zip"
            };
            for (int i = 0; i < names.Length; i++)
            {
                string p = Path.Combine(ToolsRoot(), names[i]);
                if (File.Exists(p)) return p;
            }
            return "";
        }

        public static string SteamCmdDir()
        {
            return Path.Combine(ToolsRoot(), "steamcmd");
        }

        public static string SteamCmdExe()
        {
            return Path.Combine(SteamCmdDir(), "steamcmd.exe");
        }

        public static string SteamCmdZip()
        {
            string p = Path.Combine(ToolsRoot(), "steamcmd.zip");
            return File.Exists(p) ? p : "";
        }

        /// <summary>回落到用户目录时的安装位置（安装目录不可写时用）。</summary>
        public static string UserRoot()
        {
            return Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                L.T("ZOGOS创世神启动器")), "steam");
        }

        public static string UserSteamPPDir() { return Path.Combine(UserRoot(), "Steam++"); }
        public static string UserSteamPPExe() { return Path.Combine(UserSteamPPDir(), "Steam++.exe"); }
        public static string UserSteamCmdDir() { return Path.Combine(UserRoot(), "steamcmd"); }
        public static string UserSteamCmdExe() { return Path.Combine(UserSteamCmdDir(), "steamcmd.exe"); }

        // ------------------------------------------------------------ 查找 exe

        /// <summary>找 Steam++.exe：内置目录 → 用户目录 → 已安装的 Watt Toolkit。</summary>
        public static string FindSteamPP()
        {
            List<string> cands = new List<string>();
            cands.Add(SteamPPExe());
            cands.Add(UserSteamPPExe());
            // tools 下任意一层叫 Steam++.exe 的（用户手动解包常见）
            try
            {
                if (Directory.Exists(ToolsRoot()))
                {
                    string[] deep = Directory.GetFiles(ToolsRoot(), "Steam++.exe", SearchOption.AllDirectories);
                    for (int i = 0; i < deep.Length && i < 8; i++) cands.Add(deep[i]);
                }
            }
            catch { }
            cands.Add(Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Steam++"), "Steam++.exe"));
            cands.Add(Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam++"), "Steam++.exe"));
            cands.Add(Path.Combine(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam++"), "Steam++.exe"));

            for (int i = 0; i < cands.Count; i++)
            {
                string p = cands[i];
                if (string.IsNullOrEmpty(p)) continue;
                try
                {
                    if (File.Exists(p) && new FileInfo(p).Length > 1024 * 1024) return p;
                }
                catch { }
            }
            return "";
        }

        public static string FindSteamCmd()
        {
            string[] cands = new string[] {
                SteamCmdExe(),
                UserSteamCmdExe(),
                Path.Combine("C:\\steamcmd", "steamcmd.exe"),
                Path.Combine("D:\\steamcmd", "steamcmd.exe")
            };
            for (int i = 0; i < cands.Length; i++)
            {
                try
                {
                    if (File.Exists(cands[i]) && new FileInfo(cands[i]).Length > 100000) return cands[i];
                }
                catch { }
            }
            return "";
        }

        /// <summary>组件是否随包内置（决定界面上写「内置」还是「需下载」）。</summary>
        public static bool HasBuiltinSteamPP()
        {
            return FindSteamPP().Length > 0 || SteamPPArchive().Length > 0;
        }

        public static bool HasBuiltinSteamCmd()
        {
            return FindSteamCmd().Length > 0 || SteamCmdZip().Length > 0;
        }

        // -------------------------------------------------------------- 解包

        public static string Find7Zip()
        {
            string[] cands = new string[] {
                Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip"), "7z.exe"),
                Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip"), "7z.exe"),
                Path.Combine(AppDir(), "7z.exe"),
                Path.Combine(Path.Combine(AppDir(), "tools"), "7z.exe")
            };
            for (int i = 0; i < cands.Length; i++)
            {
                try { if (File.Exists(cands[i])) return cands[i]; } catch { }
            }
            return "";
        }

        /// <summary>
        /// 解包 zip / 7z。7z 走系统自带的 tar.exe（Win10 1803 起自带 bsdtar，能读 7z），
        /// 没有再退回本地 7-Zip。
        /// </summary>
        public static bool ExtractArchive(string archive, string dest, out string err)
        {
            err = null;
            if (string.IsNullOrEmpty(archive) || !File.Exists(archive))
            {
                err = L.T("找不到压缩包：") + archive;
                return false;
            }
            try
            {
                if (!Directory.Exists(dest)) Directory.CreateDirectory(dest);
            }
            catch (Exception ex) { err = ex.Message; return false; }

            string ext = Path.GetExtension(archive) == null ? "" : Path.GetExtension(archive).ToLowerInvariant();
            if (ext == ".zip")
            {
                try
                {
                    ZipFile.ExtractToDirectory(archive, dest);
                    return true;
                }
                catch (Exception ex)
                {
                    Log.Warn(L.T("ZipFile 解压失败，改用外部解压器：") + ex.Message);
                }
            }

            // tar.exe（bsdtar）优先：不需要额外依赖
            string tarArgs = "-xf \"" + archive + "\" -C \"" + dest.TrimEnd('\\') + "\"";
            if (RunTool("tar.exe", tarArgs, 600000)) return true;

            string sevenZip = Find7Zip();
            if (sevenZip.Length > 0)
            {
                string args = "x -y -o\"" + dest.TrimEnd('\\') + "\" \"" + archive + "\"";
                if (RunTool(sevenZip, args, 600000)) return true;
            }

            err = L.T("解包失败：系统没有可用的解压器（需要 Windows 10 1803 以上自带的 tar.exe，或装一个 7-Zip）。")
                + L.T("也可以手动把 ") + archive + L.T(" 解压到 ") + dest;
            return false;
        }

        private static bool RunTool(string exe, string args, int timeoutMs)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = Process.Start(psi))
                {
                    try { p.BeginOutputReadLine(); p.BeginErrorReadLine(); } catch { }
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.T("调用解压器失败：") + exe + " → " + ex.Message);
                return false;
            }
        }

        /// <summary>确保 Steam++ 已解包可用（不联网，只用随包压缩包）。</summary>
        public static bool EnsureSteamPP(Action<string> progress, out string err)
        {
            err = null;
            string found = FindSteamPP();
            if (found.Length > 0) return true;

            string archive = SteamPPArchive();
            if (archive.Length == 0)
            {
                err = L.T("没有找到内置的 Steam++（") + Path.Combine(SteamPPDir(), "Steam++.exe")
                    + L.T("）。请用安装包安装，或把 Steam++ 便携版解压到该目录。");
                return false;
            }

            // 先尝试解到安装目录（安装包内置场景），不可写再解到用户目录
            string[] targets = new string[] { SteamPPDir(), UserSteamPPDir() };
            string lastErr = null;
            for (int i = 0; i < targets.Length; i++)
            {
                string dir = targets[i];
                if (progress != null) progress(L.T("正在解包内置 Steam++（143 MB 左右，第一次会慢一点）…"));
                string e;
                if (!ExtractArchive(archive, dir, out e)) { lastErr = e; continue; }
                if (File.Exists(Path.Combine(dir, "Steam++.exe"))) return true;
                lastErr = L.T("解包完成但没找到 Steam++.exe：") + dir;
            }
            err = lastErr == null ? L.T("解包内置 Steam++ 失败") : lastErr;
            return false;
        }

        /// <summary>确保 steamcmd 可用；随包 zip 有就直接解，不联网。</summary>
        public static bool EnsureSteamCmd(Action<string> progress, out string err)
        {
            err = null;
            string found = FindSteamCmd();
            if (found.Length > 0) return true;

            string zip = SteamCmdZip();
            if (zip.Length == 0)
            {
                err = L.T("没有找到内置的 steamcmd.zip（") + Path.Combine(ToolsRoot(), "steamcmd.zip")
                    + L.T("），可以手动下载后放进去。");
                return false;
            }
            string[] targets = new string[] { SteamCmdDir(), UserSteamCmdDir() };
            string lastErr = null;
            for (int i = 0; i < targets.Length; i++)
            {
                string dir = targets[i];
                if (progress != null) progress(L.T("正在解包内置 steamcmd…"));
                string e;
                if (!ExtractArchive(zip, dir, out e)) { lastErr = e; continue; }
                if (File.Exists(Path.Combine(dir, "steamcmd.exe"))) { err = null; return true; }
                lastErr = L.T("解包完成但没找到 steamcmd.exe：") + dir;
            }
            err = lastErr == null ? L.T("解包内置 steamcmd 失败") : lastErr;
            return false;
        }
    }

    // =====================================================================
    //  Steam++ 进程 / 本地反代
    //
    //  Steam++（Watt Toolkit）的网络加速是「本地反代」：它在 127.0.0.1:26501
    //  起一个 HTTP 代理，把 steamcommunity.com 等域名反代到可用线路，
    //  再用自签根证书做 HTTPS 中间人。两种使用方式：
    //    · 加速模式 = 系统代理：设 WinINET 代理，浏览器 / WinForms WebBrowser 全都跟着走；
    //    · 只开反代不开系统代理：我们自己的 HTTP 请求可以显式指定这个代理端口。
    //  本模块把两种都支持 —— 所以即使「系统代理」被别的软件占着，启动器内部
    //  的工坊搜索 / 内置浏览窗口也能借 Steam++ 的通道走出去。
    // =====================================================================
    public static class SteamPlusPlus
    {
        private static bool _certHooked;

        // ------------------------------------------------------- 根证书检查

        private static bool _certChecked;
        private static bool _certFound;
        private static string _certSubject = "";

        /// <summary>
        /// Steam++ 的根证书有没有装进「受信任的根证书颁发机构」。
        /// 没装的话，它做的 HTTPS 中间人一定会被系统/IE 拦掉（表现就是"已取消网页导航"、
        /// 证书不受信任），所以界面必须能把这一条单独说出来，而不是笼统说"打不开"。
        /// 结果做缓存：枚举证书存储不算慢，但没必要每次都查。
        /// </summary>
        public static bool IsRootCertInstalled(out string subject)
        {
            if (!_certChecked)
            {
                _certChecked = true;
                string[] needles = new string[] { "Steam++", "SteamTools", "Watt Toolkit" };
                StoreLocation[] locs = new StoreLocation[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine };
                for (int i = 0; i < locs.Length && !_certFound; i++)
                {
                    try
                    {
                        using (X509Store store = new X509Store(StoreName.Root, locs[i]))
                        {
                            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
                            foreach (X509Certificate2 c in store.Certificates)
                            {
                                string n = c.Subject == null ? "" : c.Subject;
                                for (int k = 0; k < needles.Length; k++)
                                {
                                    if (n.IndexOf(needles[k], StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        _certFound = true;
                                        _certSubject = n;
                                        break;
                                    }
                                }
                                if (_certFound) break;
                            }
                        }
                    }
                    catch { }
                }
                Log.Info(_certFound
                    ? L.T("Steam++ 根证书：已安装 → ") + _certSubject
                    : L.T("Steam++ 根证书：未安装（HTTPS 中间人会被拦，需要先在 Steam++ 里装证书）"));
            }
            subject = _certSubject;
            return _certFound;
        }

        /// <summary>强制下次重新检测证书（用户刚装了证书时用）。</summary>
        public static void InvalidateCertCache()
        {
            _certChecked = false;
            _certFound = false;
            _certSubject = "";
        }

        /// <summary>
        /// 通道状态一句话，给状态栏用。
        /// 注意：不要拿「进程在跑」当成「加速可用」——这两件事差着十万八千里。
        /// </summary>
        public static string ChannelStatus()
        {
            string d;
            int port = FindWorkingPort(out d);
            if (port > 0) return L.T("已就绪 127.0.0.1:") + port;
            if (IsRunning()) return L.T("未就绪（Steam++ 在跑，但加速没开）");
            return L.T("未就绪（Steam++ 没启动）");
        }

        public static bool IsRunning()
        {
            try
            {
                if (Process.GetProcessesByName("Steam++").Length > 0) return true;
                if (Process.GetProcessesByName("Steam++.Accelerator").Length > 0) return true;
            }
            catch { }
            return false;
        }

        public static string ExePath() { return SteamBundle.FindSteamPP(); }
        public static bool IsAvailable() { return ExePath().Length > 0; }

        /// <summary>启动 Steam++。不传参数：GUI 起来后它会按自己上次的加速设置工作。</summary>
        public static bool Start(out string err)
        {
            err = null;
            string exe = ExePath();
            if (exe.Length == 0)
            {
                err = L.T("没有找到内置 Steam++：") + SteamBundle.SteamPPExe() + Environment.NewLine + Environment.NewLine
                    + L.T("三种修法（任选一种）：") + Environment.NewLine
                    + L.T("1) 绿色版：把 tools\\steam\\ 整个目录和启动器放在一起 —— 只拷 exe 是不够的；") + Environment.NewLine
                    + L.T("2) 安装包：装一次，安装时会自动把 Steam++ 解到 tools\\steam\\Steam++\\；") + Environment.NewLine
                    + L.T("3) 手动：把 Steam++ 便携版直接解压到上面这个目录。");
                return false;
            }
            if (IsRunning()) return true;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = true;
                Process.Start(psi);
                Log.Info(L.T("已启动内置 Steam++：") + exe);
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                Log.Warn(L.T("启动 Steam++ 失败：") + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 列出正在跑的 Steam++ 实例（多实例是"点了加速但端口不起"的常见原因）。
        /// 返回 0 表示没在跑；text 形如 "2 个（PID 23936 / 51956，最早 09:12 启动）"。
        /// </summary>
        public static int RunningInstances(out string text)
        {
            text = "";
            List<string> pids = new List<string>();
            DateTime earliest = DateTime.MaxValue;
            int count = 0;
            try
            {
                Process[] ps = Process.GetProcessesByName("Steam++");
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        pids.Add(ps[i].Id.ToString());
                        if (ps[i].StartTime < earliest) earliest = ps[i].StartTime;
                    }
                    catch { }
                }
                count = ps.Length;
            }
            catch { }
            if (count == 0) return 0;
            text = count + L.T(" 个（PID ") + string.Join(" / ", pids.ToArray());
            if (earliest != DateTime.MaxValue) text += L.T("，最早 ") + earliest.ToString("HH:mm") + L.T(" 启动");
            text += "）";
            return count;
        }

        /// <summary>
        /// 把已经在跑的 Steam++ 窗口提到前面（用户点"一键加速"时需要它在前台）。
        /// 返回 false 表示没找到可见窗口，调用方可以改用 Start() 重新拉起。
        /// </summary>
        public static bool ShowMainWindow()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("Steam++");
                for (int i = 0; i < ps.Length; i++)
                {
                    try
                    {
                        if (ps[i].MainWindowHandle == IntPtr.Zero) continue;
                        ShowWindow(ps[i].MainWindowHandle, 9);          // SW_RESTORE
                        SetForegroundWindow(ps[i].MainWindowHandle);
                        Log.Info(L.T("已把 Steam++ 窗口提到前台"));
                        return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        /// <summary>结束 Steam++ 与它的加速子进程（只是本启动器拉起来的那个也会一起结束）。</summary>
        public static bool Stop()
        {
            bool any = false;
            string[] names = new string[] { "Steam++.Accelerator", "Steam++" };
            for (int i = 0; i < names.Length; i++)
            {
                try
                {
                    Process[] ps = Process.GetProcessesByName(names[i]);
                    for (int k = 0; k < ps.Length; k++)
                    {
                        try
                        {
                            if (!ps[k].CloseMainWindow()) ps[k].Kill();
                            else ps[k].WaitForExit(3000);
                        }
                        catch { }
                        try { if (!ps[k].HasExited) ps[k].Kill(); } catch { }
                        any = true;
                    }
                }
                catch { }
            }
            if (any) Log.Info(L.T("已停止 Steam++ 相关进程"));
            return any;
        }

        // --------------------------------------------------------- 代理探测

        public static bool IsPortOpen(int port, int timeoutMs)
        {
            if (port <= 0 || port > 65535) return false;
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(timeoutMs)) return false;
                    c.EndConnect(ar);
                    return c.Connected;
                }
            }
            catch { return false; }
        }

        /// <summary>扫描 26501~26510，返回所有在监听的端口（Steam++ 加速开着的证据）。</summary>
        public static List<int> ListeningPorts()
        {
            List<int> list = new List<int>();
            for (int p = SteamBundle.MinProxyPort; p <= SteamBundle.MaxProxyPort; p++)
            {
                if (IsPortOpen(p, 120)) list.Add(p);
            }
            return list;
        }

        /// <summary>
        /// 真正验证「加速是否生效」：连上本地代理，让它 CONNECT 到目标站点的 443。
        /// 只是端口在监听不够 —— 加速没真正跑起来时，CONNECT 会被拒。
        /// </summary>
        public static bool ProxyConnectTest(int proxyPort, string host, out string detail)
        {
            detail = "";
            if (string.IsNullOrEmpty(host)) host = "steamcommunity.com";
            try
            {
                using (TcpClient c = new TcpClient())
                {
                    IAsyncResult ar = c.BeginConnect(IPAddress.Loopback, proxyPort, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(2000)) { detail = L.T("连接 127.0.0.1:") + proxyPort + L.T(" 超时"); return false; }
                    c.EndConnect(ar);
                    c.ReceiveTimeout = 6000;
                    using (NetworkStream ns = c.GetStream())
                    {
                        byte[] req = Encoding.ASCII.GetBytes(
                            "CONNECT " + host + ":443 HTTP/1.1\r\n" +
                            "Host: " + host + ":443\r\n" +
                            "Proxy-Connection: close\r\n\r\n");
                        ns.Write(req, 0, req.Length);
                        ns.Flush();
                        byte[] buf = new byte[1024];
                        int n = 0;
                        try { n = ns.Read(buf, 0, buf.Length); } catch (Exception ex) { detail = ex.Message; return false; }
                        if (n <= 0) { detail = L.T("代理没有回应"); return false; }
                        string resp = Encoding.ASCII.GetString(buf, 0, n);
                        int nl = resp.IndexOf("\r\n");
                        string status = nl > 0 ? resp.Substring(0, nl) : resp;
                        detail = status.Trim();
                        return status.IndexOf(" 200") > 0;
                    }
                }
            }
            catch (Exception ex) { detail = ex.Message; return false; }
        }

        /// <summary>
        /// 找「可用的」加速端口：端口在监听 + CONNECT 到 steamcommunity.com 成功。
        /// 返回 0 表示加速没生效。
        /// </summary>
        public static int FindWorkingPort(out string detail)
        {
            detail = "";
            List<int> ports = ListeningPorts();
            if (ports.Count == 0)
            {
                detail = L.T("本机没有监听的本地反代端口（Steam++ 没启动，或加速没打开）");
                return 0;
            }
            string last = null;
            for (int i = 0; i < ports.Count; i++)
            {
                string d;
                if (ProxyConnectTest(ports[i], "steamcommunity.com", out d)) { detail = "127.0.0.1:" + ports[i]; return ports[i]; }
                last = d;
            }
            detail = L.T("端口在监听，但代理连不通 steamcommunity.com") + (string.IsNullOrEmpty(last) ? "" : "：" + last);
            return 0;
        }

        // ------------------------------------------------------- 系统代理状态

        public static bool SystemProxyEnabled(out string server)
        {
            server = "";
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings"))
                {
                    if (k == null) return false;
                    object en = k.GetValue("ProxyEnable");
                    object sv = k.GetValue("ProxyServer");
                    server = sv == null ? "" : Convert.ToString(sv);
                    return en != null && Convert.ToInt32(en) == 1;
                }
            }
            catch { return false; }
        }

        // --------------------------------------------------- 给 .NET 请求挂代理

        /// <summary>
        /// Steam++ 用自签根证书做 HTTPS 中间人，.NET 默认会判定证书不受信任。
        /// 这里只对「走本地回环代理」的请求放行，直连请求仍按默认校验。
        /// </summary>
        public static void InstallCertHook()
        {
            if (_certHooked) return;
            _certHooked = true;
            try
            {
                ServicePointManager.ServerCertificateValidationCallback = OnValidateCertificate;
                Log.Info(L.T("已安装本地反代证书放行回调（仅对 127.0.0.1 代理生效）"));
            }
            catch (Exception ex) { Log.Warn(L.T("安装证书放行回调失败：") + ex.Message); }
        }

        private static bool OnValidateCertificate(object sender, X509Certificate certificate,
            X509Chain chain, SslPolicyErrors errors)
        {
            if (errors == SslPolicyErrors.None) return true;
            try
            {
                HttpWebRequest req = sender as HttpWebRequest;
                if (req != null)
                {
                    WebProxy wp = req.Proxy as WebProxy;
                    if (wp != null && wp.Address != null && wp.Address.IsLoopback) return true;
                }
            }
            catch { }
            return false;
        }

        /// <summary>打开 IE11（Edge）文档模式，否则 WebBrowser 默认 IE7 模式打不开现代网页。</summary>
        public static void EnableModernBrowserMode()
        {
            try
            {
                string name = Path.GetFileName(Application.ExecutablePath);
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(
                    "Software\\Microsoft\\Internet Explorer\\Main\\FeatureControl\\FEATURE_BROWSER_EMULATION"))
                {
                    if (k != null) k.SetValue(name, 11001, RegistryValueKind.DWord);
                }
            }
            catch (Exception ex) { Log.Warn(L.T("设置浏览器文档模式失败：") + ex.Message); }
        }

        public static string WorkshopUrl()
        {
            return "https://steamcommunity.com/app/" + SteamBundle.AppId + "/workshop/";
        }

        public static string ItemUrl(string id)
        {
            return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + id;
        }

        /// <summary>打开创意工坊界面：能用内置 Steam++ 就先确保加速，再用浏览器打开。</summary>
        public static bool OpenWorkshopInBrowser(string url, out string err)
        {
            err = null;
            if (string.IsNullOrEmpty(url)) url = WorkshopUrl();
            try
            {
                Process.Start(url);
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }
    }

    // =====================================================================
    //  一键流程：把「解包组件 → 启动 Steam++ → 等反代就绪」串成一次调用，
    //  界面只负责显示进度，不需要用户再点第二次、也不用开第二个窗口。
    // =====================================================================
    public static class WorkshopAuto
    {
        public class Result
        {
            public bool ChannelOk;        // 反代通道可用（真正能走 Steam++）
            public bool ComponentsOk;     // 组件在 / 解包成功
            public bool PageOk;           // 顺手探一下工坊页面通不通
            public string PageRoute = "";
            public int ProxyPort;
            public string Message = "";   // 给界面一行状态用
            public bool NeedUserAction;   // 需要用户去 Steam++ 里点一次「一键加速」
        }

        /// <summary>
        /// 一键准备加速通道。progress 接收"当前在做什么"，waitSeconds 是等反代起来的上限。
        /// 不会弹任何窗口。
        /// </summary>
        public static Result Prepare(int waitSeconds, Action<string> progress, System.Threading.CancellationToken? cancel)
        {
            Result r = new Result();
            Action<string> say = delegate(string m) { if (progress != null) { try { progress(m); } catch { } } };

            // 1) 组件：没有就解包（不联网）
            if (SteamBundle.FindSteamPP().Length == 0)
            {
                if (SteamBundle.SteamPPArchive().Length == 0)
                {
                    r.ComponentsOk = false;
                    r.Message = L.T("组件缺失：这个目录里没有 Steam++");
                    say(L.T("没有找到内置 Steam++（tools\\steam\\）"));
                    return r;
                }
                say(L.T("正在解包内置 Steam++（第一次要几十秒）…"));
                string err;
                if (!SteamBundle.EnsureSteamPP(say, out err))
                {
                    r.ComponentsOk = false;
                    r.Message = L.T("解包 Steam++ 失败：") + err;
                    return r;
                }
            }
            r.ComponentsOk = true;

            // 2) 已经在加速了？直接用
            string d;
            int port = SteamPlusPlus.FindWorkingPort(out d);
            if (port > 0)
            {
                r.ChannelOk = true;
                r.ProxyPort = port;
                say(L.T("加速通道已就绪：127.0.0.1:") + port);
                ProbePage(r, say);
                return r;
            }

            // 3) 没起就拉起来，然后轮询等端口
            say(L.T("正在启动 Steam++…"));
            string serr;
            if (!SteamPlusPlus.Start(out serr))
            {
                r.Message = serr;
                ProbePage(r, say);
                return r;
            }

            DateTime end = DateTime.Now.AddSeconds(waitSeconds <= 0 ? 25 : waitSeconds);
            int waited = 0;
            while (DateTime.Now < end)
            {
                if (cancel.HasValue && cancel.Value.IsCancellationRequested) { r.Message = L.T("已取消"); return r; }
                port = SteamPlusPlus.FindWorkingPort(out d);
                if (port > 0) break;
                waited += 2;
                say(L.T("等待加速通道就绪…已等 ") + waited + L.T(" 秒（首次启动会装证书，稍慢）"));
                System.Threading.Thread.Sleep(2000);
            }

            if (port > 0)
            {
                r.ChannelOk = true;
                r.ProxyPort = port;
                say(L.T("加速通道已就绪：127.0.0.1:") + port);
            }
            else
            {
                r.ChannelOk = false;
                r.NeedUserAction = SteamPlusPlus.IsRunning();
                r.Message = L.T("Steam++ 起来了，但加速还没开");
                say(L.T("Steam++ 已在运行，但本地反代没开。"));
            }
            ProbePage(r, say);
            return r;
        }

        private static void ProbePage(Result r, Action<string> say)
        {
            string perr, route;
            string html = SteamHttp.Get(SteamPlusPlus.ItemUrl("2009463077"), 7000, out perr, out route);
            r.PageOk = html != null && html.Length > 32;
            r.PageRoute = route;
            if (r.PageOk) say(L.T("工坊页面可访问（通道：") + route + "）");
            else say(L.T("工坊页面暂时取不到：") + (perr == null ? L.T("无响应") : perr));
        }
    }

    // =====================================================================
    //  走「直连 → Steam++ 本地反代」的 HTTP 取页工具
    //  给 WorkshopClient / WorkshopWebApi 共用。
    // =====================================================================
    public static class SteamHttp
    {
        /// <summary>
        /// 依次尝试：直连 → 系统代理（.NET 默认行为）→ Steam++ 本地反代（127.0.0.1:2650x）。
        /// route 回写实际走通的通道，便于界面提示。
        /// </summary>
        public static string Get(string url, int timeoutMs, out string err, out string route)
        {
            err = null;
            route = "";
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
            SteamPlusPlus.InstallCertHook();

            // 1) 直连（默认代理设置，可能已经有梯子/系统代理）
            string e1;
            string r1 = GetCore(url, timeoutMs, 0, out e1);
            if (r1 != null && r1.Length > 32)
            {
                route = L.T("直连");
                return r1;
            }

            // 2) 借 Steam++ 的本地反代
            string pd;
            int port = SteamPlusPlus.FindWorkingPort(out pd);
            if (port > 0)
            {
                string e2;
                string r2 = GetCore(url, timeoutMs, port, out e2);
                if (r2 != null && r2.Length > 32)
                {
                    route = L.T("内置 Steam++ 加速（127.0.0.1:") + port + "）";
                    return r2;
                }
                err = L.T("直连失败（") + (e1 == null ? L.T("无响应") : e1) + L.T("）；加速代理也失败（")
                    + (e2 == null ? L.T("无响应") : e2) + "）";
                return null;
            }

            err = L.T("直连失败（") + (e1 == null ? L.T("无响应") : e1) + L.T("）；") + pd;
            return null;
        }

        /// <summary>proxyPort = 0 表示按系统代理设置走；&gt;0 表示显式走该本地代理。</summary>
        public static string GetCore(string url, int timeoutMs, int proxyPort, out string err)
        {
            err = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = false;
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZOGOS-Launcher/" + Log.Version;
                req.Accept = "text/html,application/xhtml+xml,application/json";
                try { req.Headers["Accept-Language"] = "zh-CN,zh;q=0.9,en;q=0.8"; } catch { }
                if (proxyPort > 0)
                {
                    WebProxy wp = new WebProxy("http://127.0.0.1:" + proxyPort);
                    wp.BypassProxyOnLocal = false;
                    req.Proxy = wp;
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException wex)
            {
                err = wex.Message;
                return null;
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }

        /// <summary>POST 版本（Steam Web API 用）。</summary>
        public static string Post(string url, string body, int timeoutMs, int proxyPort, out string err)
        {
            err = null;
            try
            {
                byte[] data = Encoding.UTF8.GetBytes(body == null ? "" : body);
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/x-www-form-urlencoded";
                req.ContentLength = data.Length;
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.KeepAlive = false;
                req.UserAgent = "ZOGOS-Launcher/" + Log.Version;
                if (proxyPort > 0)
                {
                    WebProxy wp = new WebProxy("http://127.0.0.1:" + proxyPort);
                    wp.BypassProxyOnLocal = false;
                    req.Proxy = wp;
                }
                using (Stream rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    return sr.ReadToEnd();
            }
            catch (WebException wex) { err = wex.Message; return null; }
            catch (Exception ex) { err = ex.Message; return null; }
        }
    }
}
