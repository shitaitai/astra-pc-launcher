using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Zogos
{
    // =====================================================================
    //  启动器内置浏览器：直接看创意工坊「界面」本身
    //
    //  为什么不是简单的 Process.Start(网页)：
    //    · 系统浏览器可能没装 / 被别的代理占着 / 用户不希望跳出去；
    //    · 这里可以在「加速没接管系统代理」时，临时把本进程的 WinINET 代理
    //      指到 Steam++ 的本地反代（127.0.0.1:2650x），窗口关掉再还原 ——
    //      既不影响系统其它软件，也能让内置浏览器照样打开被墙的工坊页面。
    // =====================================================================
    public class WorkshopBrowserForm : Form
    {
        private Settings _st;
        private PackContext _ctx;
        private WebBrowser _web;
        private TextBox _txtUrl;
        private Label _lbStatus, _lbTip;
        private ZButton _btnGo, _btnHome, _btnBack, _btnFwd, _btnReload, _btnOuter, _btnGet, _btnClose, _btnRetry, _btnSteamPP;
        private bool _proxyApplied;
        private bool _autoStart;      // 一键模式：进来先自动准备加速，再开页面
        private bool _preparing;
        private int _lastPort;        // 上次确认可用的反代端口，0 = 没有

        public WorkshopBrowserForm(Settings st, PackContext ctx) : this(st, ctx, false) { }

        public WorkshopBrowserForm(Settings st, PackContext ctx, bool autoStart)
        {
            _autoStart = autoStart;
            _st = st;
            _ctx = ctx;
            Text = L.T("创意工坊界面（内置浏览器）   [") + SteamBundle.BuildStamp + "]";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1120, 720);
            MinimumSize = new Size(820, 540);
            BackColor = Color.FromArgb(4, 7, 16);
            Font = Fonts.F(9f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // 必须在 WebBrowser 实例化之前设，否则还是 IE7 文档模式，现代网页一片乱
            SteamPlusPlus.EnableModernBrowserMode();

            _txtUrl = new TextBox();
            _txtUrl.Font = Fonts.F(9.5f);
            _txtUrl.BorderStyle = BorderStyle.FixedSingle;
            _txtUrl.BackColor = Color.FromArgb(10, 18, 32);
            _txtUrl.ForeColor = Color.FromArgb(226, 246, 255);
            _txtUrl.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; NavigateTo(_txtUrl.Text); }
            };
            Controls.Add(_txtUrl);

            _btnBack = MkBtn(L.T("←"), 42, 30);
            _btnBack.Click += delegate(object s, EventArgs e) { try { _web.GoBack(); } catch { } };
            _btnFwd = MkBtn(L.T("→"), 42, 30);
            _btnFwd.Click += delegate(object s, EventArgs e) { try { _web.GoForward(); } catch { } };
            _btnReload = MkBtn(L.T("刷新"), 62, 30);
            _btnReload.Click += delegate(object s, EventArgs e) { try { _web.Refresh(); } catch { } };
            _btnGo = MkBtn(L.T("前往"), 62, 30);
            _btnGo.Click += delegate(object s, EventArgs e) { NavigateTo(_txtUrl.Text); };
            _btnHome = MkBtn(L.T("工坊首页"), 90, 30);
            _btnHome.Click += delegate(object s, EventArgs e) { NavigateTo(SteamPlusPlus.WorkshopUrl()); };
            _btnOuter = MkBtn(L.T("用系统浏览器打开"), 150, 30);
            _btnOuter.Click += delegate(object s, EventArgs e) { OpenOuter(); };
            _btnRetry = MkBtn(L.T("重试加速"), 110, 28);
            _btnRetry.Click += delegate(object s, EventArgs e) { RunAuto(); };
            Controls.Add(_btnRetry);
            _btnSteamPP = MkBtn(L.T("打开 Steam++"), 120, 28);
            _btnSteamPP.Click += delegate(object s, EventArgs e) { ShowSteamPlusPlus(); };
            Controls.Add(_btnSteamPP);
            _btnGet = MkBtn(L.T("按 ID 下载（steamcmd）"), 190, 30);
            _btnGet.Click += delegate(object s, EventArgs e) { DownloadCurrentId(); };
            _btnClose = MkBtn(L.T("关闭"), 90, 30);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };

            Controls.Add(_btnBack); Controls.Add(_btnFwd); Controls.Add(_btnReload);
            Controls.Add(_btnGo); Controls.Add(_btnHome); Controls.Add(_btnOuter);
            Controls.Add(_btnGet); Controls.Add(_btnClose);

            _web = new WebBrowser();
            _web.ScriptErrorsSuppressed = true;
            _web.IsWebBrowserContextMenuEnabled = true;
            _web.WebBrowserShortcutsEnabled = true;
            _web.AllowNavigation = true;
            _web.ScriptErrorsSuppressed = true;
            _web.DocumentCompleted += delegate(object s, WebBrowserDocumentCompletedEventArgs e) { OnDocDone(e); };
            _web.Navigated += delegate(object s, WebBrowserNavigatedEventArgs e) { SyncAddress(); };
            Controls.Add(_web);

            _lbStatus = new Label();
            _lbStatus.Font = Fonts.B(8.6f);
            _lbStatus.ForeColor = Color.FromArgb(150, 200, 224);
            _lbStatus.AutoEllipsis = true;
            Controls.Add(_lbStatus);

            _lbTip = new Label();
            _lbTip.Font = Fonts.F(8.5f);
            _lbTip.ForeColor = Color.FromArgb(255, 196, 120);
            _lbTip.AutoEllipsis = true;
            _lbTip.Visible = false;
            Controls.Add(_lbTip);

            Resize += delegate(object s, EventArgs e) { LayoutControls(); };
            LayoutControls();

            Shown += delegate(object s, EventArgs e)
            {
                if (_autoStart) RunAuto();
                else PrepareProxyThenLoad();
            };
            FormClosed += delegate(object s, FormClosedEventArgs e) { RestoreProxy(); };
        }

        private ZButton MkBtn(string text, int w, int h)
        {
            ZButton b = new ZButton();
            b.Text = text;
            b.SetFont(Fonts.B(9f));
            b.BackNormal = Color.FromArgb(12, 26, 46);
            b.BackHover = Color.FromArgb(22, 52, 84);
            b.BackDown = Color.FromArgb(8, 38, 64);
            b.BorderColor = Color.FromArgb(120, 0, 229, 255);
            b.TextColor = Color.FromArgb(226, 246, 255);
            b.CornerColor = Color.FromArgb(4, 7, 16);
            b.Radius = 8;
            b.Size = new Size(w, h);
            return b;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try
            {
                CyberTheme.DrawBackdrop(e.Graphics, ClientRectangle, 0f, Pal.Accent);
            }
            catch { base.OnPaintBackground(e); }
        }

        private void LayoutControls()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            // 第一行：后退 / 前进 / 刷新 / 地址栏 / 前往 / 关闭
            int y = 10;
            int x = 12;
            _btnBack.Bounds = new Rectangle(x, y, 42, 30); x += 46;
            _btnFwd.Bounds = new Rectangle(x, y, 42, 30); x += 46;
            _btnReload.Bounds = new Rectangle(x, y, 62, 30); x += 66;

            int rx = w - 12;
            rx -= 90; _btnClose.Bounds = new Rectangle(rx, y, 90, 30);
            rx -= 8 + 62; _btnGo.Bounds = new Rectangle(rx, y, 62, 30);
            _txtUrl.Bounds = new Rectangle(x, y + 3, Math.Max(180, rx - x - 8), 26);

            // 第二行：工坊首页 / 系统浏览器 / 按 ID 下载
            int y2 = 46;
            int x2 = 12;
            _btnHome.Bounds = new Rectangle(x2, y2, 90, 28); x2 += 98;
            _btnRetry.Bounds = new Rectangle(x2, y2, 110, 28); x2 += 118;
            _btnSteamPP.Bounds = new Rectangle(x2, y2, 120, 28); x2 += 128;
            _btnOuter.Bounds = new Rectangle(x2, y2, 150, 28); x2 += 158;
            _btnGet.Bounds = new Rectangle(x2, y2, 190, 28);

            int top = 82, bottom = 52;
            _web.Bounds = new Rectangle(12, top, w - 24, Math.Max(120, h - top - bottom));
            _lbTip.Bounds = new Rectangle(12, h - 46, w - 24, 18);
            _lbStatus.Bounds = new Rectangle(12, h - 26, w - 24, 18);
        }

        // ------------------------------------------------------------ 代理

        // =========================================================
        //  一键模式：解包组件 → 启动 Steam++ → 等反代就绪 → 开页面
        //  全程只在这一个窗口里显示进度，不弹对话框、不额外开窗口
        // =========================================================
        private void RunAuto()
        {
            if (_preparing) return;
            _preparing = true;
            _btnRetry.Enabled = false;
            _lbTip.Text = L.T("正在准备加速通道…");
            _lbTip.Visible = true;
            _lbStatus.Text = L.T("一键准备中：解包组件 → 启动 Steam++ → 等反代就绪");
            try { _txtUrl.Text = SteamPlusPlus.WorkshopUrl(); } catch { }

            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                WorkshopAuto.Result r;
                try
                {
                    r = WorkshopAuto.Prepare(25, delegate(string m)
                    {
                        try
                        {
                            if (IsDisposed || !IsHandleCreated) return;
                            BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) { _lbTip.Text = m; _lbTip.Visible = true; } });
                        }
                        catch { }
                    }, null);
                }
                catch (Exception ex)
                {
                    r = new WorkshopAuto.Result();
                    r.Message = ex.Message;
                }
                try
                {
                    if (!IsDisposed && IsHandleCreated)
                        BeginInvoke((MethodInvoker)delegate { OnAutoDone(r); });
                }
                catch { }
            });
        }

        private void OnAutoDone(WorkshopAuto.Result r)
        {
            if (IsDisposed || Disposing) return;
            _preparing = false;
            _btnRetry.Enabled = true;
            _lastPort = r.ProxyPort > 0 ? r.ProxyPort : CurrentPort();

            // 系统代理没被 Steam++ 接管时，只给本进程挂上
            if (r.ChannelOk && !_proxyApplied)
            {
                string sv;
                if (!SteamPlusPlus.SystemProxyEnabled(out sv)) _proxyApplied = WinInetProxy.Apply(r.ProxyPort);
            }

            if (r.PageOk)
            {
                _lbTip.Text = L.T("加速通道：") + r.PageRoute + L.T("    已经可以直接逛了");
            }
            else if (r.ChannelOk)
            {
                _lbTip.Text = L.T("加速已就绪，但工坊页面还没取到；稍等再「刷新」，或点「重试加速」。");
            }
            else if (r.NeedUserAction)
            {
                _lbTip.Text = L.T("第一次用：在 Steam++ 窗口里勾「Steam 社区 / 创意工坊」→ 点「一键加速」，然后回这个窗口点「重试加速」。");
                if (SteamPlusPlus.ShowMainWindow())
                    _lbTip.Text += L.T("（已把 Steam++ 窗口提到前面）");
            }
            else if (!r.ComponentsOk)
            {
                _lbTip.Text = r.Message + L.T("；用安装包重装，或把 tools\\steam 一起拷过来。");
            }
            else
            {
                _lbTip.Text = (r.Message.Length > 0 ? r.Message : L.T("加速没起来")) + L.T("；点「重试加速」再试一次。");
            }
            _lbTip.Visible = true;

            // 状态栏直接写"通道/证书/页面"，不依赖页面加载事件（打不开时那个事件不会来）
            int np = CurrentPort();
            string subj;
            bool hasCert = SteamPlusPlus.IsRootCertInstalled(out subj);
            _lbStatus.Text = L.T("通道：") + (np > 0 ? (L.T("已就绪 127.0.0.1:") + np) : L.T("未就绪"))
                + L.T("   ·   根证书：") + (hasCert ? L.T("已装") : L.T("未装"))
                + L.T("   ·   页面：") + (r.PageOk ? L.T("可访问") : L.T("暂不可访问"));

            NavigateTo(SteamPlusPlus.WorkshopUrl());
        }

        /// <summary>多实例时补一句，避免"点了加速却没反应"的困惑。</summary>
        private string MultiInstanceHint()
        {
            string info;
            int n = SteamPlusPlus.RunningInstances(out info);
            if (n <= 1) return "";
            return L.T("  （检测到 ") + n + L.T(" 个 Steam++ 实例，建议在「诊断…」里点「重启 Steam++」只留一个）");
        }

        private void ShowSteamPlusPlus()
        {
            if (SteamPlusPlus.ShowMainWindow())
            {
                _lbTip.Text = L.T("Steam++ 窗口已提到前面：勾上「Steam 社区 / 创意工坊」→ 点「一键加速」。");
                _lbTip.Visible = true;
                return;
            }
            string err;
            if (SteamPlusPlus.Start(out err))
            {
                _lbTip.Text = L.T("已启动 Steam++：在里面点「一键加速」，回来点「重试加速」。");
                _lbTip.Visible = true;
            }
            else
            {
                _lbTip.Text = L.T("启动 Steam++ 失败：") + err;
                _lbTip.Visible = true;
            }
        }

        private void PrepareProxyThenLoad()
        {
            try
            {
                string detail;
                int port = SteamPlusPlus.FindWorkingPort(out detail);
                _lastPort = port;
                string sv;
                bool sys = SteamPlusPlus.SystemProxyEnabled(out sv);
                if (port > 0)
                {
                    if (!sys)
                    {
                        // 系统代理没接管 → 只给本进程挂上，窗口关了还原
                        _proxyApplied = WinInetProxy.Apply(port);
                        if (_proxyApplied)
                            _lbTip.Text = L.T("本窗口的浏览器已临时指向内置 Steam++ 加速通道（127.0.0.1:") + port + L.T("），关闭窗口后自动还原。");
                        _lbTip.Visible = _proxyApplied;
                    }
                    else
                    {
                        _lbTip.Text = L.T("系统代理已被 Steam++ 接管（") + sv + L.T("），创意工坊应该能直接打开。");
                        _lbTip.Visible = true;
                    }
                }
                else
                {
                    _lbTip.Text = L.T("加速通道还没就绪（") + detail + L.T("）。点「重试加速」自动准备，或直接刷新试试。");
                    _lbTip.Visible = true;
                }
            }
            catch { }
            NavigateTo(SteamPlusPlus.WorkshopUrl());
        }

        private void RestoreProxy()
        {
            if (!_proxyApplied) return;
            try { WinInetProxy.Restore(); } catch { }
            _proxyApplied = false;
        }

        // ------------------------------------------------------------ 导航

        private void NavigateTo(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            url = url.Trim();
            if (url.Length == 0) return;
            if (!Regex.IsMatch(url, "^[a-zA-Z]+://")) url = "https://" + url;
            try
            {
                _lbStatus.Text = L.T("正在打开：") + url;
                WinInetProxy.RefreshSettings();
                _web.Navigate(url);
            }
            catch (Exception ex)
            {
                _lbStatus.Text = L.T("导航失败：") + ex.Message;
            }
        }

        /// <summary>轻量探测：只连端口，不做 CONNECT 握手（状态栏要快）。</summary>
        private int CurrentPort()
        {
            if (_lastPort > 0 && SteamPlusPlus.IsPortOpen(_lastPort, 150)) return _lastPort;
            for (int p = SteamBundle.DefaultProxyPort; p <= SteamBundle.DefaultProxyPort + 2; p++)
            {
                if (SteamPlusPlus.IsPortOpen(p, 80)) { _lastPort = p; return p; }
            }
            _lastPort = 0;
            return 0;
        }

        private void SyncAddress()
        {
            try
            {
                if (_web.Url != null) _txtUrl.Text = _web.Url.ToString();
                int port = CurrentPort();
                string certSubject;
                bool hasCert = SteamPlusPlus.IsRootCertInstalled(out certSubject);
                _lbStatus.Text = L.T("当前页：") + (_web.Url == null ? "" : _web.Url.ToString())
                    + L.T("   ·   通道：") + (port > 0 ? (L.T("已就绪 127.0.0.1:") + port) : L.T("未就绪"))
                    + L.T("   ·   根证书：") + (hasCert ? L.T("已装") : L.T("未装（HTTPS 会被拦）"));
            }
            catch { }
        }

        private void OnDocDone(WebBrowserDocumentCompletedEventArgs e)
        {
            try
            {
                if (e.Url == null || _web.Url == null) return;
                if (!string.Equals(e.Url.ToString(), _web.Url.ToString(), StringComparison.OrdinalIgnoreCase)) return;
                SyncAddress();
                string txt = "";
                try { txt = _web.DocumentText; } catch { }
                if (IsErrorPage(txt))
                {
                    int port = CurrentPort();
                    string subject;
                    bool hasCert = SteamPlusPlus.IsRootCertInstalled(out subject);
                    if (port == 0)
                    {
                        _lbTip.Text = L.T("这一页没打开：加速通道还没起来（127.0.0.1:26501 没有监听）。")
                            + (SteamPlusPlus.IsRunning()
                                ? L.T(" Steam++ 已经开着，但没有开加速 —— 点「打开 Steam++」，在里面点「一键加速」，再回来「重试加速」。") + MultiInstanceHint()
                                : L.T(" 点「重试加速」会自动启动并等待，或在 Steam++ 里点「一键加速」。"));
                    }
                    else if (!hasCert)
                    {
                        _lbTip.Text = L.T("通道已就绪（127.0.0.1:") + port + L.T("），但 Steam++ 根证书还没装 —— HTTPS 会被系统拦下。")
                            + L.T(" 去 Steam++ 里点「安装证书」，回来点「重试加速」；急着看就先「用系统浏览器打开」。");
                    }
                    else
                    {
                        _lbTip.Text = L.T("通道和证书都正常，但页面没加载出来：可能是站点临时抽风，稍后「刷新」或「用系统浏览器打开」。");
                    }
                    _lbTip.Visible = true;
                }
                else
                {
                    _lbTip.Visible = false;
                }
            }
            catch { }
        }

        private static bool IsErrorPage(string html)
        {
            if (string.IsNullOrEmpty(html)) return true;
            if (html.IndexOf("ERR_TUNNEL_CONNECTION_FAILED", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (html.IndexOf("ERR_CONNECTION", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (html.IndexOf("无法访问此网站", StringComparison.Ordinal) >= 0) return true;
            if (html.IndexOf("无法显示此页", StringComparison.Ordinal) >= 0) return true;
            if (html.IndexOf("This page can", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            if (html.IndexOf("已取消网页导航", StringComparison.Ordinal) >= 0) return true;
            return false;
        }

        // ------------------------------------------------------------ 动作

        private void OpenOuter()
        {
            try
            {
                string url = SteamPlusPlus.WorkshopUrl();
                try { if (_web.Url != null && _web.Url.AbsoluteUri.StartsWith("http", StringComparison.OrdinalIgnoreCase)) url = _web.Url.AbsoluteUri; } catch { }
                string err;
                if (!SteamPlusPlus.OpenWorkshopInBrowser(url, out err)) { _lbStatus.Text = L.T("打开失败：") + err; return; }
                _lbStatus.Text = L.T("已交给系统浏览器：") + url;
            }
            catch (Exception ex) { _lbStatus.Text = L.T("打开失败：") + ex.Message; }
        }

        private void DownloadCurrentId()
        {
            string source = _txtUrl.Text;
            try { if (_web.Url != null) source = source + " " + _web.Url.ToString(); } catch { }
            List<string> ids = WorkshopSync.ExtractWorkshopIds(source);
            if (ids.Count == 0)
            {
                MessageBox.Show(this, L.T("当前页面里没有工坊 id。") + Environment.NewLine
                    + L.T("先打开一个模组页面（地址里带 ?id=123456789），或者在地址栏粘一个 id 再点这个按钮。"),
                    L.T("没有 id"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string id = ids[0];
            if (MessageBox.Show(this, L.T("用 steamcmd 下载工坊条目 ") + id + L.T(" 并复制到整合包 Mods？")
                + Environment.NewLine + Environment.NewLine
                + L.T("下载走 Steam 内容 CDN，不需要开 Steam 客户端，也不需要登录。"),
                L.T("下载模组"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            _btnGet.Enabled = false;
            _lbStatus.Text = L.T("正在用 steamcmd 下载 ") + id + L.T("…");
            string dest, err;
            PackContext ctx = _ctx;
            Settings st = _st;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                bool ok = WorkshopClient.DownloadById(st, ctx, id, false,
                    delegate(string m)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { _lbStatus.Text = m; }); } catch { }
                    }, out dest, out err);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed) return;
                        _btnGet.Enabled = true;
                        _lbStatus.Text = ok ? L.T("下载完成：") + dest : L.T("下载失败：") + err;
                    });
                }
                catch { }
            });
        }
    }

    // =====================================================================
    //  只改「本进程」的 WinINET 代理（WebBrowser 走的就是它）
    //  不影响系统其它软件，窗口关掉后按注册表原值还原。
    // =====================================================================
    public static class WinInetProxy
    {
        private const int INTERNET_OPTION_REFRESH = 37;
        private const int INTERNET_OPTION_PER_CONNECTION_OPTION = 75;
        private const int INTERNET_OPTION_SETTINGS_CHANGED = 39;
        private const int INTERNET_PER_CONN_FLAGS = 1;
        private const int INTERNET_PER_CONN_PROXY_SERVER = 2;
        private const int INTERNET_PER_CONN_PROXY_BYPASS = 3;
        private const int PROXY_TYPE_DIRECT = 1;
        private const int PROXY_TYPE_PROXY = 2;

        [StructLayout(LayoutKind.Sequential)]
        private struct INTERNET_PER_CONN_OPTION_LIST
        {
            public int dwSize;
            public IntPtr pszConnection;
            public int dwOptionCount;
            public int dwOptionError;
            public IntPtr pOptions;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INTERNET_PER_CONN_OPTION
        {
            public int dwOption;
            public INTERNET_PER_CONN_OPTION_Value Value;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct INTERNET_PER_CONN_OPTION_Value
        {
            [FieldOffset(0)] public int dwValue;
            [FieldOffset(0)] public IntPtr pszValue;
            [FieldOffset(0)] public long ftValue;
        }

        [DllImport("wininet.dll", SetLastError = true)]
        private static extern bool InternetSetOption(IntPtr hInternet, int dwOption, IntPtr lpBuffer, int dwBufferLength);

        /// <summary>
        /// 让 WinINET 重新读取代理设置。Steam++ 切"系统代理"后，已经起着的 IE/WebBrowser
        /// 不会自动跟着变，必须 refresh 一次才会用上新代理。
        /// </summary>
        public static void RefreshSettings()
        {
            try
            {
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
            }
            catch { }
        }

        /// <summary>把本进程的 HTTP 代理指到 127.0.0.1:port。</summary>
        public static bool Apply(int port)
        {
            if (port <= 0) return false;
            try
            {
                return SetOptions(PROXY_TYPE_DIRECT | PROXY_TYPE_PROXY, "http=127.0.0.1:" + port, "<local>");
            }
            catch { return false; }
        }

        /// <summary>按 HKCU 里现有的 Internet Settings 还原（没开代理就设成直连）。</summary>
        public static bool Restore()
        {
            try
            {
                bool enabled = false;
                string server = "";
                string bypass = "";
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings"))
                {
                    if (k != null)
                    {
                        object en = k.GetValue("ProxyEnable");
                        enabled = en != null && Convert.ToInt32(en) == 1;
                        object sv = k.GetValue("ProxyServer");
                        server = sv == null ? "" : Convert.ToString(sv);
                        object bp = k.GetValue("ProxyOverride");
                        bypass = bp == null ? "" : Convert.ToString(bp);
                    }
                }
                if (enabled && server.Length > 0) return SetOptions(PROXY_TYPE_DIRECT | PROXY_TYPE_PROXY, server, bypass);
                return SetOptions(PROXY_TYPE_DIRECT, null, null);
            }
            catch { return false; }
        }

        private static bool SetOptions(int flags, string server, string bypass)
        {
            IntPtr optPtr = IntPtr.Zero;
            IntPtr listPtr = IntPtr.Zero;
            List<IntPtr> strings = new List<IntPtr>();
            try
            {
                int count = server == null ? 1 : (bypass == null ? 2 : 3);
                int optSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION));
                optPtr = Marshal.AllocHGlobal(optSize * count);
                INTERNET_PER_CONN_OPTION opt = new INTERNET_PER_CONN_OPTION();
                long baseAddr = optPtr.ToInt64();

                opt.dwOption = INTERNET_PER_CONN_FLAGS;
                opt.Value.dwValue = flags;
                Marshal.StructureToPtr(opt, new IntPtr(baseAddr), false);

                if (count >= 2)
                {
                    opt = new INTERNET_PER_CONN_OPTION();
                    opt.dwOption = INTERNET_PER_CONN_PROXY_SERVER;
                    opt.Value.pszValue = Marshal.StringToHGlobalAnsi(server);
                    strings.Add(opt.Value.pszValue);
                    Marshal.StructureToPtr(opt, new IntPtr(baseAddr + optSize), false);
                    if (count >= 3)
                    {
                        opt = new INTERNET_PER_CONN_OPTION();
                        opt.dwOption = INTERNET_PER_CONN_PROXY_BYPASS;
                        opt.Value.pszValue = Marshal.StringToHGlobalAnsi(bypass);
                        strings.Add(opt.Value.pszValue);
                        Marshal.StructureToPtr(opt, new IntPtr(baseAddr + optSize * 2), false);
                    }
                }

                INTERNET_PER_CONN_OPTION_LIST list = new INTERNET_PER_CONN_OPTION_LIST();
                list.dwSize = Marshal.SizeOf(typeof(INTERNET_PER_CONN_OPTION_LIST));
                list.pszConnection = IntPtr.Zero;
                list.dwOptionCount = count;
                list.dwOptionError = 0;
                list.pOptions = optPtr;

                listPtr = Marshal.AllocHGlobal(list.dwSize);
                Marshal.StructureToPtr(list, listPtr, false);

                bool ok = InternetSetOption(IntPtr.Zero, INTERNET_OPTION_PER_CONNECTION_OPTION, listPtr, list.dwSize);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_SETTINGS_CHANGED, IntPtr.Zero, 0);
                InternetSetOption(IntPtr.Zero, INTERNET_OPTION_REFRESH, IntPtr.Zero, 0);
                return ok;
            }
            catch { return false; }
            finally
            {
                for (int i = 0; i < strings.Count; i++)
                {
                    try { Marshal.FreeHGlobal(strings[i]); } catch { }
                }
                try { if (optPtr != IntPtr.Zero) Marshal.FreeHGlobal(optPtr); } catch { }
                try { if (listPtr != IntPtr.Zero) Marshal.FreeHGlobal(listPtr); } catch { }
            }
        }
    }
}
