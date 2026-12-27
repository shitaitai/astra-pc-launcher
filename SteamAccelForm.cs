using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  内置加速器面板：Steam++（Watt Toolkit）状态 / 一键启动 / 连通性自检
    //
    //  设计目标：用户不需要懂「反代」「系统代理」「根证书」这些词，
    //  打开这个面板点「一键启动并自检」，看到三行绿字就说明创意工坊能开了。
    // =====================================================================
    public class SteamAccelForm : Form
    {
        private Settings _st;
        private PackContext _ctx;
        private Label _lbTitle, _lbDesc, _lbAccel, _lbProxy, _lbSysProxy, _lbCmd;
        private TextBox _txtLog;
        private ZButton _btnStart, _btnStop, _btnCheck, _btnWorkshop, _btnBrowser, _btnRepair, _btnDir, _btnClose, _btnRestart;
        private BackgroundWorker _worker;

        public SteamAccelForm(Settings st, PackContext ctx)
        {
            _st = st;
            _ctx = ctx;
            Text = L.T("内置加速器（Steam++ / 创意工坊通道）   [") + SteamBundle.BuildStamp + "]";
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(860, 600);
            MinimumSize = new Size(760, 520);
            BackColor = Color.FromArgb(4, 7, 16);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _lbTitle = new Label();
            _lbTitle.Text = L.T("内置 Steam++ 加速通道");
            _lbTitle.Font = Fonts.B(13f);
            _lbTitle.ForeColor = Color.FromArgb(0, 229, 255);
            _lbTitle.Bounds = new Rectangle(22, 14, 560, 28);
            Controls.Add(_lbTitle);

            _lbDesc = new Label();
            _lbDesc.Text = L.T("Steam++（Watt Toolkit，GitHub 开源）用本地反代把 steamcommunity.com 打通，创意工坊界面才能打开；"
                + "steamcmd 负责按 id 下载模组。两个组件都已经随安装包内置，不需要另外装。");
            _lbDesc.Font = Fonts.F(8.5f);
            _lbDesc.ForeColor = Color.FromArgb(160, 196, 218);
            _lbDesc.Bounds = new Rectangle(22, 44, 812, 34);
            Controls.Add(_lbDesc);

            _lbAccel = MkStatus(22, 86);
            _lbProxy = MkStatus(22, 112);
            _lbSysProxy = MkStatus(22, 138);
            _lbCmd = MkStatus(22, 164);

            _txtLog = new TextBox();
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.WordWrap = true;
            _txtLog.BackColor = Color.FromArgb(7, 12, 24);
            _txtLog.ForeColor = Color.FromArgb(206, 238, 250);
            _txtLog.BorderStyle = BorderStyle.None;
            _txtLog.Font = Fonts.F(8.8f);
            Controls.Add(_txtLog);

            _btnStart = MkBtn(L.T("一键启动加速"), 150, 34);
            _btnStart.Click += delegate(object s, EventArgs e) { StartAccel(); };
            _btnStop = MkBtn(L.T("停止 Steam++"), 130, 34);
            _btnStop.Click += delegate(object s, EventArgs e) { StopAccel(); };
            _btnRestart = MkBtn(L.T("重启 Steam++"), 130, 34);
            _btnRestart.Click += delegate(object s, EventArgs e) { RestartAccel(); };
            Controls.Add(_btnRestart);
            _btnCheck = MkBtn(L.T("重新自检"), 120, 34);
            _btnCheck.Click += delegate(object s, EventArgs e) { RunCheck(null); };
            _btnWorkshop = MkBtn(L.T("打开创意工坊界面"), 180, 34);
            _btnWorkshop.Click += delegate(object s, EventArgs e) { OpenWorkshopPage(); };
            _btnBrowser = MkBtn(L.T("启动器内置浏览器"), 170, 34);
            _btnBrowser.Click += delegate(object s, EventArgs e) { OpenBuiltinBrowser(); };
            _btnRepair = MkBtn(L.T("重新解包组件"), 140, 34);
            _btnRepair.Click += delegate(object s, EventArgs e) { RepairComponents(); };
            _btnDir = MkBtn(L.T("打开组件目录"), 130, 34);
            _btnDir.Click += delegate(object s, EventArgs e) { OpenToolsDir(); };
            _btnClose = MkBtn(L.T("关闭"), 90, 34);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };

            Controls.Add(_btnStart); Controls.Add(_btnStop); Controls.Add(_btnCheck);
            Controls.Add(_btnWorkshop); Controls.Add(_btnBrowser); Controls.Add(_btnRepair);
            Controls.Add(_btnDir); Controls.Add(_btnClose);

            Resize += delegate(object s, EventArgs e) { LayoutControls(); };
            LayoutControls();
            foreach (Control c in Controls) if (c is Label) c.BackColor = Color.Transparent;

            Shown += delegate(object s, EventArgs e) { RunCheck(null); };
            FormClosed += delegate(object s, FormClosedEventArgs e)
            {
                try
                {
                    if (_watch != null) { _watch.Stop(); _watch.Dispose(); _watch = null; }
                }
                catch { }
            };
        }

        private Label MkStatus(int x, int y)
        {
            Label l = new Label();
            l.Font = Fonts.B(9f);
            l.ForeColor = Color.FromArgb(230, 248, 255);
            l.Bounds = new Rectangle(x, y, 812, 24);
            l.AutoEllipsis = true;
            Controls.Add(l);
            return l;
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
                CyberTheme.DrawGridOverlay(e.Graphics, ClientRectangle, 0f, Pal.Accent);
            }
            catch { base.OnPaintBackground(e); }
        }

        private void LayoutControls()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int row2 = h - 46;      // 主操作
            int row1 = h - 88;      // 次操作
            _txtLog.Bounds = new Rectangle(22, 196, w - 44, Math.Max(120, row1 - 12 - 196));

            int x = 22;
            _btnStart.Bounds = new Rectangle(x, row2, 150, 34); x += 158;
            _btnStop.Bounds = new Rectangle(x, row2, 130, 34); x += 138;
            _btnRestart.Bounds = new Rectangle(x, row2, 130, 34); x += 138;
            _btnCheck.Bounds = new Rectangle(x, row2, 120, 34); x += 128;
            _btnWorkshop.Bounds = new Rectangle(x, row2, 180, 34);

            int x1 = 22;
            _btnBrowser.Bounds = new Rectangle(x1, row1, 170, 34); x1 += 178;
            _btnRepair.Bounds = new Rectangle(x1, row1, 140, 34); x1 += 148;
            _btnDir.Bounds = new Rectangle(x1, row1, 130, 34);
            _btnClose.Bounds = new Rectangle(w - 22 - 90, row1, 90, 34);

            _lbDesc.Bounds = new Rectangle(22, 44, w - 44, 34);
            _lbAccel.Width = _lbProxy.Width = _lbSysProxy.Width = _lbCmd.Width = w - 44;
        }

        // ------------------------------------------------------------ 动作

        private void RunCheck(Action after)
        {
            if (_worker != null && _worker.IsBusy) return;
            SetBusy(true);
            _txtLog.Text = "";
            AppendLog(L.T("正在自检…（网络探测最长约 15 秒，下面是边查边显示的结果）"));
            StartWatch();
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                e.Result = SelfCheck.Build(_st, delegate(string line) { AppendLogSafe(line); });
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                StopWatch_();
                SetBusy(false);
                if (IsDisposed || Disposing) return;
                // 后台抛异常时也必须说话，否则界面就永远停在「正在自检…」
                if (e.Error != null)
                {
                    AppendLog(L.T("自检过程中出错：") + e.Error.GetType().Name + "：" + e.Error.Message);
                    AppendLog(L.T("  可以点「重新自检」再试；反复失败请把这段发给维护者。"));
                    return;
                }
                SelfCheckResult r = e.Result as SelfCheckResult;
                if (r == null)
                {
                    AppendLog(L.T("自检没有返回结果（可能是被中断）。"));
                    return;
                }
                ApplyResult(r);
                if (after != null) after();
            };
            _worker.RunWorkerAsync();
        }

        // ---- 自检看门狗：网络卡住时也要让用户知道在干什么，别干等 ----
        private Timer _watch;
        private int _watchSec;

        private void StartWatch()
        {
            _watchSec = 0;
            if (_watch == null)
            {
                _watch = new Timer();
                _watch.Interval = 1000;
                _watch.Tick += delegate(object s, EventArgs e) { OnWatchTick(); };
            }
            _watch.Start();
        }

        private void StopWatch_()
        {
            try { if (_watch != null) _watch.Stop(); } catch { }
        }

        private void OnWatchTick()
        {
            if (_worker == null || !_worker.IsBusy) { StopWatch_(); return; }
            _watchSec++;
            if (_watchSec == 12)
                AppendLog(L.T("   …还在探测（网络不通时每步都要等超时，最长约 15 秒）"));
            else if (_watchSec == 28)
                AppendLog(L.T("   …已经 28 秒了，多半是 DNS 或代理卡住；可以先点「一键启动加速」，或关掉面板重开。"));
        }

        private void SetBusy(bool busy)
        {
            _btnStart.Enabled = !busy;
            _btnStop.Enabled = !busy;
            _btnCheck.Enabled = !busy;
            _btnRepair.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void AppendLog(string line)
        {
            try
            {
                _txtLog.AppendText(line + Environment.NewLine);
                _txtLog.SelectionStart = _txtLog.TextLength;
                _txtLog.ScrollToCaret();
            }
            catch { }
        }

        /// <summary>后台线程搬日志回 UI 线程。</summary>
        private void AppendLogSafe(string line)
        {
            try
            {
                if (IsDisposed || Disposing || !IsHandleCreated) return;
                BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) AppendLog(line); });
            }
            catch { }
        }

        private void ApplyResult(SelfCheckResult r)
        {
            _lbAccel.Text = (r.PageOk ? L.T("● 创意工坊页面：") : L.T("○ 创意工坊页面：")) + r.PageText
                + (r.PageOk && r.PageRoute.Length > 0 ? L.T("   ·   通道：") + r.PageRoute : "");
            _lbAccel.ForeColor = r.PageOk ? Color.FromArgb(0, 240, 170) : Color.FromArgb(255, 176, 120);
            _lbProxy.Text = (r.ProxyPort > 0 ? L.T("● 本地反代：127.0.0.1:") + r.ProxyPort : L.T("○ 本地反代：没有监听的端口  ")) + r.ProxyText;
            _lbProxy.ForeColor = r.ProxyPort > 0 ? Color.FromArgb(0, 240, 170) : Color.FromArgb(255, 176, 120);
            _lbSysProxy.Text = (r.SystemProxy ? L.T("● 系统代理：已接管  ") : L.T("○ 系统代理：未接管  ")) + r.SystemProxyText;
            _lbSysProxy.ForeColor = r.SystemProxy ? Color.FromArgb(0, 240, 170) : Color.FromArgb(160, 196, 218);
            _lbCmd.Text = (r.SteamCmdOk ? L.T("● steamcmd：已就位  ") : L.T("○ steamcmd：未就位  ")) + r.SteamCmdText;
            _lbCmd.ForeColor = r.SteamCmdOk ? Color.FromArgb(0, 240, 170) : Color.FromArgb(255, 176, 120);
            _txtLog.Text = r.Report;
            _txtLog.SelectionStart = 0;
        }

        private void StartAccel()
        {
            string err;
            if (!SteamPlusPlus.Start(out err))
            {
                AppendLog(L.T("启动失败：") + err);
                return;
            }
            AppendLog(L.T("已拉起 Steam++，正在等加速通道就绪（首次会装证书，稍慢）…"));
            RunCheck(delegate
            {
                if (SelfCheck.LastPort > 0)
                    AppendLog(L.T("✔ 加速通道已就绪：127.0.0.1:") + SelfCheck.LastPort + L.T("  现在可以开创意工坊了。"));
                else if (SelfCheck.LastPageOk)
                    AppendLog(L.T("• 工坊页面现在直连就能开，加速没起来也不影响使用。"));
                else
                    AppendLog(L.T("✘ 加速还没起来：到 Steam++ 窗口点一次「一键加速」（首次要装根证书），再点「重新自检」。"));
            });
        }
        private void RestartAccel()
        {
            AppendLog(L.T("正在结束所有 Steam++ 实例…"));
            SteamPlusPlus.Stop();
            System.Threading.Thread.Sleep(1500);
            string err;
            if (!SteamPlusPlus.Start(out err))
            {
                AppendLog(L.T("重新启动失败：") + err);
                return;
            }
            AppendLog(L.T("已重新启动一个 Steam++ 实例。等通道就绪…"));
            RunCheck(delegate
            {
                if (SelfCheck.LastPort > 0) AppendLog(L.T("✔ 通道已就绪：127.0.0.1:") + SelfCheck.LastPort);
                else AppendLog(L.T("✘ 通道仍未就绪：请在刚起来的 Steam++ 窗口里点「一键加速」。"));
            });
        }

        private void StopAccel()
        {
            SteamPlusPlus.Stop();
            RunCheck(null);
        }

        private void OpenWorkshopPage()
        {
            string err;
            if (!SteamPlusPlus.OpenWorkshopInBrowser(SteamPlusPlus.WorkshopUrl(), out err))
            {
                AppendLog(L.T("打开失败：") + err);
                return;
            }
            if (SelfCheck.LastPort == 0)
            {
                if (SelfCheck.LastPort == 0)
                    AppendLog(L.T("页面已用系统浏览器打开；但加速通道还没就绪，打不开就先点「一键启动加速」。"));
                else
                    AppendLog(L.T("页面已用系统浏览器打开。"));
            }
        }

        private void OpenBuiltinBrowser()
        {
            using (WorkshopBrowserForm f = new WorkshopBrowserForm(_st, _ctx))
                f.ShowDialog(this);
        }

        private void RepairComponents()
        {
            string archive = SteamBundle.SteamPPArchive();
            if (archive.Length == 0 && SteamBundle.FindSteamPP().Length == 0)
            {
                AppendLog(L.T("这个目录里没有内置组件：") + SteamBundle.ToolsRoot());
                AppendLog(L.T("  用安装包重装，或先把 Steam++_portable.7z 放进去，再点「重新解包组件」。"));
                return;
            }
            SetBusy(true);
            _txtLog.Text = L.T("正在解包内置 Steam++…") + Environment.NewLine;
            BackgroundWorker w = new BackgroundWorker();
            w.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string me;
                List<string> log = new List<string>();
                bool ok = SteamBundle.EnsureSteamPP(delegate(string m) { lock (log) log.Add(m); }, out me);
                e.Result = new object[] { ok, me, log };
            };
            w.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                SetBusy(false);
                if (IsDisposed || Disposing) return;
                object[] arr = e.Result as object[];
                bool ok = arr != null && (bool)arr[0];
                string me = arr != null ? Convert.ToString(arr[1]) : "";
                StringBuilder sb = new StringBuilder();
                if (arr != null && arr[2] is List<string>)
                    foreach (string ln in (List<string>)arr[2]) sb.AppendLine(ln);
                if (!ok) sb.AppendLine(L.T("失败：") + me);
                _txtLog.Text = sb.ToString();
                RunCheck(null);
            };
            w.RunWorkerAsync();
        }

        private void OpenToolsDir()
        {
            try
            {
                string dir = SteamBundle.ToolsRoot();
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, L.T("打开失败"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    // =====================================================================
    //  自检：把「创意工坊到底能不能开」一次性说清楚
    //
    //  三层含义必须分开，否则界面会说胡话：
    //    · 通道  —— Steam++ 本地反代能不能用（端口在听 + CONNECT 拿到 200）
    //    · 可达  —— 工坊页面到底取不取得到，只探一次，并记下「走的是哪条路」
    //    · 组件  —— Steam++ / steamcmd 在不在
    //  「直连就能开」绝不能写成「加速已生效」，否则用户会以为是自己开的加速起了作用。
    // =====================================================================
    public class SelfCheckResult
    {
        public bool PageOk;             // 工坊页面取到了没有
        public string PageRoute = "";   // 走通的那条路：直连 / 内置 Steam++ 加速（127.0.0.1:26501）
        public string PageText = "";    // 顶部状态行用的一句话
        public int ProxyPort;           // 可用反代端口，0 = 没有
        public string ProxyText = "";
        public bool SystemProxy;
        public string SystemProxyText = "";
        public bool SteamCmdOk;
        public string SteamCmdText = "";
        public string Report = "";
    }

    public static class SelfCheck
    {
        public static int LastPort;
        public static bool LastPageOk;

        public static SelfCheckResult Build(Settings st, Action<string> progress)
        {
            SelfCheckResult r = new SelfCheckResult();
            StringBuilder sb = new StringBuilder();
            Action<string> say = delegate(string line)
            {
                sb.AppendLine(line);
                if (progress != null) { try { progress(line); } catch { } }
            };

            // ── 1. 内置组件 ───────────────────────────────────────────
            say(L.T("── 内置组件 ──"));
            string pp = SteamBundle.FindSteamPP();
            bool ppOk = pp.Length > 0;
            if (ppOk)
            {
                bool builtin = pp.StartsWith(SteamBundle.ToolsRoot(), StringComparison.OrdinalIgnoreCase);
                say(L.T("[就位] Steam++：") + pp);
                say(L.T("       来源：") + (builtin ? L.T("随安装包内置") : L.T("本机已有安装")));
            }
            else
            {
                string arc = SteamBundle.SteamPPArchive();
                if (arc.Length > 0)
                {
                    say(L.T("[待解包] 找到内置压缩包：") + arc);
                    say(L.T("       点右下「重新解包组件」就会解开（不需要联网）。"));
                }
                else
                {
                    say(L.T("[缺失] 这个目录里没有内置 Steam++：") + SteamBundle.SteamPPDir());
                    say(L.T("       绿色版必须带上 tools\\steam\\ 一起拷；只拷 exe 是不行的。"));
                    say(L.T("       也可以用安装包重装，或把 Steam++ 便携版解压到上面这个目录。"));
                }
            }

            // ── 2. 进程与端口 ─────────────────────────────────────────
            say("");
            say(L.T("── 进程与端口 ──"));
            string instText;
            int instCount = SteamPlusPlus.RunningInstances(out instText);
            if (instCount == 0) say(L.T("[未运行] 没有检测到 Steam++ 进程"));
            else
            {
                say(L.T("[运行中] Steam++ 实例：") + instText);
                if (instCount > 1)
                    say(L.T("       ⚠ 有多个实例：你点的「一键加速」可能作用在另一个副本上。点「重启 Steam++」只留一个。"));
            }

            List<int> ports = SteamPlusPlus.ListeningPorts();
            StringBuilder pb = new StringBuilder();
            for (int i = 0; i < ports.Count; i++)
            {
                if (pb.Length > 0) pb.Append(", ");
                pb.Append("127.0.0.1:").Append(ports[i]);
            }
            say(ports.Count > 0
                ? L.T("[监听] 本地反代端口：") + pb
                : L.T("[空闲] 26501~26510 没有监听（说明加速没开）"));

            // ── 3. 反代通道是否真能用 ─────────────────────────────────
            say("");
            say(L.T("── 加速通道（本地反代）──"));
            string detail;
            int working = SteamPlusPlus.FindWorkingPort(out detail);
            LastPort = working;
            r.ProxyPort = working;
            r.ProxyText = detail;
            if (working > 0)
            {
                say(L.T("[通过] CONNECT steamcommunity.com:443 → 200  127.0.0.1:") + working);
            }
            else
            {
                say(L.T("[未开启] ") + detail);
            }

            // ── 4. 工坊页面到底能不能开（只探一次，结果复用）──────────
            if (progress != null) { try { progress(L.T("   正在取工坊页面（直连/系统代理 → 内置反代，最长约 15 秒）…")); } catch { } }
            say("");
            say(L.T("── 工坊页面可达性 ──"));
            string route;
            string perr;
            string html = SteamHttp.Get(SteamPlusPlus.ItemUrl("2009463077"), 7000, out perr, out route);
            r.PageOk = html != null && html.Length > 32;
            r.PageRoute = route;
            bool viaAccel = r.PageOk && route.IndexOf("Steam++", StringComparison.Ordinal) >= 0;
            if (r.PageOk)
            {
                say(L.T("[通] 已取到工坊页面（") + html.Length + L.T(" 字节）  通道：") + route);
                if (viaAccel) say(L.T("       这一条是经内置 Steam++ 反代走出去的 = 加速确实生效。"));
                else say(L.T("       这一条是直连/你自己的系统代理走通的，和 Steam++ 无关。"));
            }
            else
            {
                say(L.T("[不通] 取工坊页面失败：") + (perr == null ? L.T("无响应") : perr));
                if (working == 0) say(L.T("       处理：先点「一键启动加速」，再「重新自检」。"));
                else say(L.T("       反代在但页面取不到：在 Steam++ 里关一次再开加速，确认勾了「Steam 社区/创意工坊」。"));
            }

            r.PageText = !r.PageOk
                ? L.T("不可用")
                : (viaAccel ? L.T("可用（内置 Steam++ 加速）") : L.T("可用（直连，未用加速）"));

            // ── 5. 系统代理 ───────────────────────────────────────────
            string sv;
            bool sys = SteamPlusPlus.SystemProxyEnabled(out sv);
            r.SystemProxy = sys;
            r.SystemProxyText = sys ? L.T("代理服务器 = ") + sv : L.T("没接管（浏览器要打开工坊，需先在 Steam++ 里选「系统代理」模式）");
            say("");
            say(L.T("── 系统代理 ──"));
            say(sys ? L.T("[已接管] ") + sv : L.T("[未接管] 系统代理关闭"));

            // ── 6. steamcmd ───────────────────────────────────────────
            say("");
            say(L.T("── steamcmd ──"));
            string cmd = SteamCmd.Find(st);
            if (cmd.Length > 0)
            {
                r.SteamCmdOk = true;
                r.SteamCmdText = cmd;
                say(L.T("[就位] ") + cmd);
            }
            else if (SteamBundle.SteamCmdZip().Length > 0)
            {
                r.SteamCmdOk = false;
                r.SteamCmdText = L.T("内置包待解包");
                say(L.T("[待解包] 有内置 steamcmd.zip，第一次下载模组时自动解开"));
            }
            else
            {
                r.SteamCmdOk = false;
                r.SteamCmdText = L.T("缺失");
                say(L.T("[缺失] 没有 steamcmd.zip（工坊同步页点「内置 steamcmd」可联网补装）"));
            }

            // ── 7. 结论 ───────────────────────────────────────────────
            say("");
            say(L.T("── 结论 ──"));
            if (r.PageOk && viaAccel)
            {
                say(L.T("✔ 创意工坊界面可以开，而且确实是走内置 Steam++ 的。"));
                say(L.T("   → 点「打开创意工坊界面」或「启动器内置浏览器」就行。"));
            }
            else if (r.PageOk)
            {
                say(L.T("✔ 创意工坊界面现在就能开 —— 但走的是直连，不是 Steam++。"));
                say(L.T("   → 说明你本机已有可用的代理/网络；不需要动加速器。"));
                say(L.T("   → 想统一走启动器内置通道，再点「一键启动加速」（可选）。"));
            }
            else if (!ppOk && SteamBundle.SteamPPArchive().Length == 0)
            {
                say(L.T("✘ 开不了，而且根子上是组件缺失：这个目录里没有 Steam++。"));
                say(L.T("   → 用安装包装一次，或把绿色版的 tools\\steam\\ 一起拷过来。"));
            }
            else
            {
                say(L.T("✘ 开不了：加速通道没起来。"));
                say(L.T("   → 点「一键启动加速」→ 在 Steam++ 窗口点「一键加速」→ 回来自检。"));
            }
            if (r.SteamCmdOk)
                say(L.T("✔ 模组下载走 steamcmd：不用开 Steam 客户端、不用登录。"));
            else
                say(L.T("• steamcmd 还没解包：第一次点下载会自动释放内置包。"));

            r.Report = sb.ToString();
            LastPageOk = r.PageOk;
            return r;
        }
    }
}

