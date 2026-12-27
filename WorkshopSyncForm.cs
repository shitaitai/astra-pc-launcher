using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  创意工坊同步 / 按排序补齐缺失 —— 独立窗口
    // =====================================================================
    public class WorkshopSyncForm : Form
    {
        private Settings _st;
        private PackContext _ctx;

        private Label _lbTitle, _lbDirs, _lbStatus;
        private TextBox _txtReport;
        private CheckBox _chkReplace;
        private ZButton _btnScan, _btnApply, _btnFill, _btnDiag, _btnSteamCmd, _btnOpenMods, _btnClose, _btnSaveKey, _btnBundleCmd, _btnGetKey;
        private Label _lbApi;
        private TextBox _txtApiKey;
        private Label _lbImport;
        private TextBox _txtImport;
        private ZButton _btnImport;
        private BackgroundWorker _worker;
        private List<SyncAction> _plan;
        private LoadingOverlay _overlay;

        private string _modsDir = "";
        private string _wspDir = "";
        private string _modsConfig = "";

        public WorkshopSyncForm(Settings st, PackContext ctx)
        {
            _st = st;
            _ctx = ctx;
            Text = L.T("创意工坊同步 · 按排序补齐");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(980, 660);
            MinimumSize = new Size(820, 560);
            BackColor = Color.FromArgb(4, 7, 16);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _lbTitle = new Label();
            _lbTitle.Text = L.T("创意工坊 → 本地 Mods 同步");
            _lbTitle.Font = Fonts.B(13f);
            _lbTitle.ForeColor = Color.FromArgb(198, 62, 112);
            _lbTitle.Bounds = new Rectangle(22, 14, 600, 30);
            Controls.Add(_lbTitle);

            _lbDirs = new Label();
            _lbDirs.Font = Fonts.F(8.5f);
            _lbDirs.ForeColor = Color.FromArgb(210, 231, 246);
            _lbDirs.Bounds = new Rectangle(22, 46, 936, 46);
            Controls.Add(_lbDirs);

            _btnScan = MkBtn(L.T("① 扫描预览"), 118, 32);
            _btnScan.Click += delegate(object s, EventArgs e) { DoScan(); };
            Controls.Add(_btnScan);

            _btnApply = MkBtn(L.T("② 执行同步"), 118, 32);
            _btnApply.Click += delegate(object s, EventArgs e) { DoApply(); };
            Controls.Add(_btnApply);

            _btnFill = MkBtn(L.T("③ 按排序补齐缺失"), 158, 32);
            _btnFill.Click += delegate(object s, EventArgs e) { DoFill(); };
            Controls.Add(_btnFill);

            _btnDiag = MkBtn(L.T("连通性自检"), 110, 32);
            _btnDiag.Click += delegate(object s, EventArgs e) { DoDiag(); };
            Controls.Add(_btnDiag);

            _btnSteamCmd = MkBtn(L.T("设置 steamcmd"), 126, 32);
            _btnSteamCmd.Click += delegate(object s, EventArgs e) { PickSteamCmd(); };
            Controls.Add(_btnSteamCmd);

            _btnOpenMods = MkBtn(L.T("打开 Mods"), 96, 32);
            _btnOpenMods.Click += delegate(object s, EventArgs e) { FileOps.OpenInExplorer(_modsDir); };
            Controls.Add(_btnOpenMods);

            _chkReplace = new CheckBox();
            _chkReplace.Text = L.T("本地已有也覆盖（谨慎）");
            _chkReplace.Font = Fonts.F(8.5f);
            _chkReplace.ForeColor = Color.FromArgb(225, 246, 255);
            _chkReplace.Bounds = new Rectangle(22, 92, 220, 22);
            Controls.Add(_chkReplace);

            _lbApi = new Label();
            _lbApi.Text = "Steam API Key";
            _lbApi.Font = Fonts.F(8.5f);
            _lbApi.ForeColor = Color.FromArgb(225, 246, 255);
            Controls.Add(_lbApi);

            _txtApiKey = new TextBox();
            _txtApiKey.Font = Fonts.F(9f);
            _txtApiKey.BorderStyle = BorderStyle.None;
            _txtApiKey.BackColor = Color.FromArgb(8, 15, 28);
            _txtApiKey.ForeColor = Color.White;
            _txtApiKey.UseSystemPasswordChar = false;
            Controls.Add(_txtApiKey);

            _btnSaveKey = MkBtn(L.T("保存"), 76, 28);
            _btnSaveKey.Click += delegate(object s, EventArgs e) { SaveApiKey(); };
            Controls.Add(_btnSaveKey);

            _btnGetKey = MkBtn(L.T("获取 Key"), 104, 26);
            _btnGetKey.Click += delegate(object s, EventArgs e) { GetApiKey(); };
            Controls.Add(_btnGetKey);

            _btnBundleCmd = MkBtn(L.T("内置 steamcmd"), 150, 28);
            _btnBundleCmd.Click += delegate(object s, EventArgs e) { BundleSteamCmd(); };
            Controls.Add(_btnBundleCmd);

            _lbImport = new Label();
            _lbImport.Text = L.T("工坊 ID / 链接（可多行，也支持合集链接）");
            _lbImport.Font = Fonts.F(8.5f);
            _lbImport.ForeColor = Color.FromArgb(225, 246, 255);
            Controls.Add(_lbImport);

            _txtImport = new TextBox();
            _txtImport.Multiline = true;
            _txtImport.ScrollBars = ScrollBars.Vertical;
            _txtImport.Font = Fonts.F(8.5f);
            _txtImport.BorderStyle = BorderStyle.None;
            _txtImport.BackColor = Color.FromArgb(8, 15, 28);
            _txtImport.ForeColor = Color.White;
            Controls.Add(_txtImport);

            _btnImport = MkBtn(L.T("导入并下载"), 130, 52);
            _btnImport.Click += delegate(object s, EventArgs e) { DoImport(); };
            Controls.Add(_btnImport);

            _txtReport = new TextBox();
            _txtReport.Multiline = true;
            _txtReport.ReadOnly = true;
            _txtReport.ScrollBars = ScrollBars.Both;
            _txtReport.WordWrap = false;
            _txtReport.BorderStyle = BorderStyle.None;
            _txtReport.BackColor = Color.FromArgb(6, 11, 22);
            _txtReport.ForeColor = Color.FromArgb(190, 226, 240);
            _txtReport.Font = Fonts.F(9f);
            Controls.Add(_txtReport);

            _lbStatus = new Label();
            _lbStatus.Text = L.T("先点「扫描预览」看会发生什么，再点「执行同步」。");
            _lbStatus.Font = Fonts.B(9f);
            _lbStatus.ForeColor = Color.FromArgb(252, 253, 255);
            _lbStatus.AutoEllipsis = true;
            Controls.Add(_lbStatus);

            _btnClose = MkBtn(L.T("关闭"), 90, 32);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };
            Controls.Add(_btnClose);

            _overlay = new LoadingOverlay();
            _overlay.Bounds = ClientRectangle;
            Controls.Add(_overlay);

            // 贴在渐变背景上的标签必须透明，否则会画出深色方块
            foreach (Control c in Controls)
            {
                if (c is Label) c.BackColor = Color.Transparent;
            }

            Resize += delegate(object s, EventArgs e) { LayoutControls(); };
            LayoutControls();
            DetectPaths();
            _lbStatus.BackColor = Color.FromArgb(10, 14, 24);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try { CyberTheme.DrawBackdrop(e.Graphics, ClientRectangle, 0f, Pal.Accent); }
            catch { base.OnPaintBackground(e); }
        }

        private void LayoutControls()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            _lbDirs.Bounds = new Rectangle(22, 46, w - 44, 58);

            _lbApi.Bounds = new Rectangle(22, 110, 98, 22);
            _txtApiKey.Bounds = new Rectangle(124, 108, 220, 24);
            _btnSaveKey.Bounds = new Rectangle(348, 107, 70, 26);
            _btnGetKey.Bounds = new Rectangle(422, 107, 104, 26);
            _btnBundleCmd.Bounds = new Rectangle(530, 107, 130, 26);
            _chkReplace.Bounds = new Rectangle(664, 110, Math.Max(120, w - 664 - 22), 22);

            int bx = 22;
            int by = 148;
            _btnScan.Bounds = new Rectangle(bx, by, 118, 32); bx += 126;
            _btnApply.Bounds = new Rectangle(bx, by, 118, 32); bx += 126;
            _btnFill.Bounds = new Rectangle(bx, by, 158, 32); bx += 166;
            _btnDiag.Bounds = new Rectangle(bx, by, 110, 32); bx += 118;
            _btnSteamCmd.Bounds = new Rectangle(bx, by, 126, 32); bx += 134;
            _btnOpenMods.Bounds = new Rectangle(bx, by, 96, 32);

            _lbImport.Bounds = new Rectangle(22, by + 46, w - 44, 20);
            _txtImport.Bounds = new Rectangle(22, by + 68, w - 182, 52);
            _btnImport.Bounds = new Rectangle(w - 152, by + 68, 130, 52);

            int ry = by + 128;
            _txtReport.Bounds = new Rectangle(22, ry, w - 44, Math.Max(120, h - ry - 100));
            if (_overlay != null) _overlay.Bounds = ClientRectangle;
            _lbStatus.Bounds = new Rectangle(22, h - 52, w - 150, 22);
            _btnClose.Bounds = new Rectangle(w - 112, h - 58, 90, 32);
        }

        private ZButton MkBtn(string text, int w, int h)
        {
            ZButton b = new ZButton();
            b.Text = text;
            b.SetFont(Fonts.B(9f));
            b.BackNormal = Color.FromArgb(226, 74, 130);
            b.BackHover = Color.FromArgb(238, 96, 148);
            b.BackDown = Color.FromArgb(200, 60, 112);
            b.TextColor = Color.White;
            b.BorderColor = Color.FromArgb(226, 74, 130);
            b.CornerColor = Color.FromArgb(6, 11, 22);
            b.ClipCorners = true;
            b.Size = new Size(w, h);
            return b;
        }

        // ---------------------------------------------------------------
        //  路径探测
        // ---------------------------------------------------------------
        private void DetectPaths()
        {
            if (_ctx != null) _modsDir = _ctx.ModsDir;
            if (string.IsNullOrEmpty(_modsDir)) _modsDir = "";

            _wspDir = WorkshopSync.FindWorkshopContentDir();
            if (string.IsNullOrEmpty(_wspDir)) _wspDir = "";

            _modsConfig = ResolveModsConfig();
            ModIdIndex.Load(IndexPath());
            if (_st != null) _txtApiKey.Text = _st.SteamApiKey == null ? "" : _st.SteamApiKey;
            RefreshDirLabel();
        }

        private string IndexPath()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), L.T("ZOGOS创世神启动器"));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return Path.Combine(dir, "workshop_index.txt");
            }
            catch { return ""; }
        }

        private string ResolveModsConfig()
        {
            List<string> cands = new List<string>();
            try
            {
                if (_ctx != null)
                {
                    if (!string.IsNullOrEmpty(_ctx.TargetConfigDir)) cands.Add(Path.Combine(_ctx.TargetConfigDir, "ModsConfig.xml"));
                    if (!string.IsNullOrEmpty(_ctx.PackConfigDir)) cands.Add(Path.Combine(_ctx.PackConfigDir, "ModsConfig.xml"));
                    if (!string.IsNullOrEmpty(_ctx.GameConfigDir)) cands.Add(Path.Combine(_ctx.GameConfigDir, "ModsConfig.xml"));
                    if (!string.IsNullOrEmpty(_ctx.SaveDataDir)) cands.Add(Path.Combine(Path.Combine(_ctx.SaveDataDir, "Config"), "ModsConfig.xml"));
                }
                cands.Add(Path.Combine(Path.Combine(PathHelp.LocalLowRimWorldDir(), "Config"), "ModsConfig.xml"));
            }
            catch { }
            for (int i = 0; i < cands.Count; i++)
                if (!string.IsNullOrEmpty(cands[i]) && File.Exists(cands[i])) return cands[i];
            return "";
        }

        private void RefreshDirLabel()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.T("工坊缓存 : ") + (string.IsNullOrEmpty(_wspDir) ? L.T("（没找到）") : _wspDir));
            sb.AppendLine(L.T("本地 Mods : ") + (string.IsNullOrEmpty(_modsDir) ? L.T("（没找到）") : _modsDir));
            sb.Append(L.T("排序文件 : ") + (string.IsNullOrEmpty(_modsConfig) ? L.T("（没找到）") : _modsConfig));
            _lbDirs.Text = sb.ToString();
        }

        // ---------------------------------------------------------------
        //  报告面板
        // ---------------------------------------------------------------
        private void Clear()
        {
            _txtReport.Text = "";
        }

        private void Append(string text)
        {
            if (text == null) return;
            if (InvokeRequired) { try { Invoke(new Action<string>(Append), new object[] { text }); } catch { } return; }
            _txtReport.AppendText(text + Environment.NewLine);
        }

        private void SetBusy(bool busy, string text)
        {
            _btnScan.Enabled = !busy;
            _btnApply.Enabled = !busy;
            _btnFill.Enabled = !busy;
            _btnDiag.Enabled = !busy;
            _btnSteamCmd.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (!string.IsNullOrEmpty(text)) _lbStatus.Text = text;
            if (_overlay != null)
            {
                if (busy) _overlay.ShowOverlay(L.T("正在加载中，请稍候…"), text);
                else _overlay.HideOverlay();
            }
        }

        // ---------------------------------------------------------------
        //  ① 扫描预览
        // ---------------------------------------------------------------
        private void DoScan()
        {
            if (_worker != null && _worker.IsBusy) return;
            if (string.IsNullOrEmpty(_wspDir) || string.IsNullOrEmpty(_modsDir))
            {
                _lbStatus.Text = L.T("工坊缓存或 Mods 目录没找到，先确认整合包已绑定。");
                return;
            }
            bool replace = _chkReplace.Checked;
            SetBusy(true, L.T("正在扫描并比对…"));
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                e.Result = WorkshopSync.Plan(_wspDir, _modsDir, replace);
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                SetBusy(false, "");
                SyncReport rep = e.Result as SyncReport;
                if (rep == null) { _lbStatus.Text = L.T("扫描失败。"); return; }
                _plan = rep.Actions;
                Clear();
                Append(L.T("── 同步预览 ──"));
                Append(L.T("工坊缓存：") + _wspDir);
                Append(L.T("本地 Mods：") + _modsDir);
                Append("");
                int nCopy = 0, nRepl = 0, nSkip = 0;
                for (int i = 0; i < rep.Actions.Count; i++)
                {
                    SyncAction a = rep.Actions[i];
                    if (a.Action == L.T("复制")) nCopy++;
                    else if (a.Action == L.T("覆盖")) nRepl++;
                    else nSkip++;
                }
                Append(L.T("工坊共解析到 ") + rep.Actions.Count + L.T(" 个模组：待复制 ") + nCopy + L.T("，待覆盖 ") + nRepl + L.T("，跳过 ") + nSkip);
                Append("");
                for (int i = 0; i < rep.Actions.Count; i++)
                {
                    SyncAction a = rep.Actions[i];
                    if (a.Action == L.T("跳过")) continue;
                    Append("[" + a.Action + "] " + a.Name + "  (" + a.PublishedId + ")");
                    Append("        " + a.SourceDir);
                    Append("     →  " + a.TargetDir);
                }
                if (rep.Errors.Count > 0)
                {
                    Append("");
                    Append(L.T("── 问题 ──"));
                    for (int i = 0; i < rep.Errors.Count; i++) Append("· " + rep.Errors[i]);
                }
                Append("");
                Append(L.T("── 注意 ──"));
                Append(L.T("· 如果这台机器上的游戏会直接读取工坊目录，那么复制到 Mods 后同一个模组会同时存在于两处，"));
                Append(L.T("  游戏可能报「重复 packageId」。只把 Mods 目录打进整合包使用就没有这个问题。"));
                Append(L.T("· 复制进来的模组不会自动勾选，需要在游戏 Mod 管理器里启用。"));
                Append("");
                Append(L.T("确认无误后点「② 执行同步」。"));
                _lbStatus.Text = L.T("预览完成：待复制 ") + nCopy + L.T("，待覆盖 ") + nRepl + L.T("，已存在 ") + nSkip;
            };
            _worker.RunWorkerAsync();
        }

        // ---------------------------------------------------------------
        //  ② 执行同步
        // ---------------------------------------------------------------
        private void DoApply()
        {
            if (_worker != null && _worker.IsBusy) return;
            if (_plan == null || _plan.Count == 0)
            {
                _lbStatus.Text = L.T("先点「① 扫描预览」。");
                return;
            }
            bool replace = _chkReplace.Checked;
            SetBusy(true, L.T("正在复制到 Mods…"));
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                SyncReport rep = WorkshopSync.Plan(_wspDir, _modsDir, replace);
                WorkshopSync.Apply(rep, _modsDir);
                ModIdIndex.Save(IndexPath());
                e.Result = rep;
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                SetBusy(false, "");
                SyncReport rep = e.Result as SyncReport;
                if (rep == null) { _lbStatus.Text = L.T("同步失败。"); return; }
                Clear();
                Append(L.T("── 同步结果 ──"));
                Append(rep.Summary());
                Append("");
                if (rep.Errors.Count > 0)
                {
                    Append(L.T("── 失败明细 ──"));
                    for (int i = 0; i < rep.Errors.Count; i++) Append("· " + rep.Errors[i]);
                }
                else Append(L.T("全部完成，没有报错。"));
                Append("");
                Append(L.T("提示：复制进来的模组需要在游戏「Mod 管理器」里勾选启用；"));
                Append(L.T("      或者用启动器的【部署排序】把排序方案写进 ModsConfig.xml。"));
                _plan = null;
                _lbStatus.Text = L.T("同步完成：") + rep.Summary();
            };
            _worker.RunWorkerAsync();
        }

        // ---------------------------------------------------------------
        //  ③ 按排序补齐缺失
        // ---------------------------------------------------------------
        private void DoFill()
        {
            if (_worker != null && _worker.IsBusy) return;
            if (string.IsNullOrEmpty(_modsConfig)) { _lbStatus.Text = L.T("没有找到 ModsConfig.xml，无法读取排序。"); return; }
            if (string.IsNullOrEmpty(_modsDir)) { _lbStatus.Text = L.T("没有找到本地 Mods 目录。"); return; }

            string cfg = _modsConfig;
            string mods = _modsDir;
            string wsp = _wspDir;
            Settings st = _st;

            SetBusy(true, L.T("正在按排序比对缺失…"));
            Clear();

            // 补齐要下几十个模组，用同一根进度条显示，不让人对着不动的窗口猜
            ProgressForm pf = new ProgressForm(L.T("按排序补齐缺失模组"));
            pf.Show(this);
            PackProgress pp = pf.Progress;
            pp.Set(L.T("比对排序"), L.T("正在读本地模组索引…"), 2);

            _worker = new BackgroundWorker();
            _worker.WorkerReportsProgress = true;
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                BackgroundWorker me = (BackgroundWorker)s;

                me.ReportProgress(0, L.T("读取排序：") + cfg);
                List<string> order = WorkshopSync.ReadActiveMods(cfg);
                me.ReportProgress(0, L.T("排序里共 ") + order.Count + L.T(" 个模组"));
                pp.Set(L.T("比对排序"), L.T("排序里共 ") + order.Count + L.T(" 个模组"), 5);

                List<string> missing = WorkshopSync.FindMissing(cfg, mods, wsp);
                me.ReportProgress(0, L.T("本地缺失 ") + missing.Count + L.T(" 个"));
                pp.Set(L.T("比对排序"), L.T("本地缺失 ") + missing.Count + L.T(" 个"), 8);

                if (missing.Count == 0)
                {
                    e.Result = new List<string>(new string[] { "__NONE__" });
                    return;
                }

                // 解析 id
                List<string> resolvedIds = new List<string>();
                List<string> resolvedPkg = new List<string>();
                List<string> unresolved = new List<string>();
                for (int i = 0; i < missing.Count; i++)
                {
                    string pub = ModIdIndex.PublishedOf(missing[i]);
                    if (!string.IsNullOrEmpty(pub))
                    {
                        resolvedIds.Add(pub);
                        resolvedPkg.Add(missing[i]);
                    }
                    else unresolved.Add(missing[i]);
                }
                me.ReportProgress(0, L.T("能解析到工坊 id 的 ") + resolvedIds.Count + L.T(" 个，无法解析 ") + unresolved.Count + L.T(" 个"));

                // 下载
                string sc = SteamCmd.Find(st);
                List<string> lines = new List<string>();
                lines.Add("__RESULT__");
                lines.Add(L.T("排序模组总数 : ") + order.Count);
                lines.Add(L.T("本地缺失     : ") + missing.Count);
                lines.Add(L.T("可解析 id    : ") + resolvedIds.Count);
                lines.Add(L.T("无法解析     : ") + unresolved.Count);
                lines.Add(L.T("下载后端     : ") + (string.IsNullOrEmpty(sc) ? L.T("Steam 客户端协议（steam://）") : "steamcmd"));
                lines.Add("");
                if (unresolved.Count > 0)
                {
                    lines.Add(L.T("── 无法解析工坊 id（本地索引里没有）──"));
                    for (int i = 0; i < unresolved.Count; i++) lines.Add("· " + unresolved[i]);
                    lines.Add(L.T("（这些通常是被删档/私人模组，或从没在本机出现过的新模组）"));
                    lines.Add("");
                }

                if (resolvedIds.Count > 0)
                {
                    lines.Add(L.T("── 开始下载 ──"));
                    int totalN = resolvedIds.Count;
                    pp.Set(L.T("下载模组"), L.T("一共 ") + totalN + L.T(" 个"), 10);
                    for (int i = 0; i < resolvedIds.Count; i++)
                    {
                        string id = resolvedIds[i];
                        string pkg = resolvedPkg[i];
                        me.ReportProgress(0, L.T("下载 ") + (i + 1) + "/" + resolvedIds.Count + "  id=" + id);
                        int idx = i;
                        if (!string.IsNullOrEmpty(sc))
                        {
                            pp.Set(L.T("下载模组 ") + (i + 1) + "/" + totalN, id, 10 + 85.0 * i / totalN, 0, "");
                            Action<double> onSub = delegate(double v)
                            {
                                pp.Set(null, null, 10 + 85.0 * (idx + v / 100.0) / totalN, v, "");
                            };
                            string log, err;
                            string content = SteamCmd.DownloadItem(sc, id, 420, onSub, out log, out err);
                            if (content != null)
                            {
                                string dest, cerr;
                                if (WorkshopSync.CopyItemToMods(content, id, mods, out dest, out cerr))
                                    lines.Add(L.T("[下载+复制] ") + id + "  → " + dest);
                                else
                                    lines.Add(L.T("[下载成功/复制失败] ") + id + " : " + cerr);
                            }
                            else lines.Add(L.T("[下载失败] ") + id + " : " + err);
                        }
                        else
                        {
                            string oerr;
                            if (WorkshopClient.OpenSteamDownload(id, out oerr))
                                lines.Add(L.T("[已交给 Steam] ") + id + L.T("  —— 等 Steam 下完后点「② 执行同步」把它复制进来"));
                            else
                                lines.Add(L.T("[失败] ") + id + " : " + oerr);
                        }
                    }
                }

                ModIdIndex.Save(IndexPath());
                pp.Set(L.T("收尾"), L.T("写入模组索引…"), 97);
                e.Result = lines;
            };
            _worker.ProgressChanged += delegate(object s, ProgressChangedEventArgs e)
            {
                string msg = e.UserState as string;
                if (!string.IsNullOrEmpty(msg)) _lbStatus.Text = msg;
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) { try { pf.Close(); } catch { } return; }
                bool ok = e.Error == null && e.Result != null;
                if (ok) pp.Done(L.T("补齐完成")); else pp.Fail(e.Error == null ? L.T("补齐失败") : e.Error.Message);
                System.Windows.Forms.Timer tc = new System.Windows.Forms.Timer();
                tc.Interval = ok ? 900 : 2200;
                tc.Tick += delegate { tc.Stop(); tc.Dispose(); try { pf.Close(); } catch { } };
                tc.Start();
                SetBusy(false, L.T("补齐完成。"));
                List<string> lines = e.Result as List<string>;
                Clear();
                if (lines == null) { Append(L.T("补齐失败：没有结果。")); return; }
                if (lines.Count == 1 && lines[0] == "__NONE__")
                {
                    Append(L.T("本地已经齐全，排序里的模组全都在，不需要补下载。"));
                    _lbStatus.Text = L.T("本地已齐全。");
                    return;
                }
                for (int i = 0; i < lines.Count; i++)
                {
                    if (lines[i] == "__RESULT__") continue;
                    Append(lines[i]);
                }
            };
            _worker.RunWorkerAsync();
        }

        // ---------------------------------------------------------------
        //  连通性自检
        // ---------------------------------------------------------------
        private void DoDiag()
        {
            if (_worker != null && _worker.IsBusy) return;
            SetBusy(true, L.T("正在测试网络端点…"));
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e) { e.Result = WorkshopApi.SelfTest(); };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                SetBusy(false, L.T("自检完成。"));
                List<string> lines = e.Result as List<string>;
                Clear();
                if (lines == null) { Append(L.T("自检没有结果。")); return; }
                for (int i = 0; i < lines.Count; i++) Append(lines[i]);
            };
            _worker.RunWorkerAsync();
        }

        private void DoImport()
        {
            if (_worker != null && _worker.IsBusy) return;
            string raw = _txtImport.Text == null ? "" : _txtImport.Text;
            List<string> ids = WorkshopSync.ExtractWorkshopIds(raw);
            if (ids.Count == 0)
            {
                _lbStatus.Text = L.T("没识别到工坊 id —— 粘贴纯数字 id 或创意工坊链接都可以。");
                return;
            }
            if (string.IsNullOrEmpty(_modsDir))
            {
                _lbStatus.Text = L.T("没有找到本地 Mods 目录，先确认整合包已绑定。");
                return;
            }

            string modsDir = _modsDir;
            Settings st = _st;
            SetBusy(true, L.T("正在导入…"));
            Clear();

            _worker = new BackgroundWorker();
            _worker.WorkerReportsProgress = true;
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                BackgroundWorker me = (BackgroundWorker)s;
                List<string> lines = new List<string>();
                lines.Add("__RESULT__");
                lines.Add(L.T("识别到 ") + ids.Count + L.T(" 个 id"));
                lines.Add("");

                string sc = SteamCmd.Find(st);
                if (string.IsNullOrEmpty(sc))
                {
                    me.ReportProgress(0, L.T("没找到 steamcmd，正在自动安装…"));
                    Action<string> plog = delegate(string m) { me.ReportProgress(0, m); };
                    string ierr;
                    if (SteamCmdInstall.Ensure(plog, 300, out ierr)) sc = SteamCmdInstall.ExePath();
                    else lines.Add(L.T("!! 内置 steamcmd 安装失败：") + ierr);
                }
                bool useCmd = !string.IsNullOrEmpty(sc);
                lines.Add(useCmd ? L.T("下载后端：steamcmd（不需要梯子、不需要 Steam 客户端）")
                                 : L.T("下载后端：Steam 客户端协议（需要 Steam 已登录）"));
                lines.Add("");

                List<string> all = new List<string>();
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < ids.Count; i++)
                {
                    string cerr;
                    List<string> kids = WorkshopWebApi.GetCollectionChildren(ids[i], out cerr);
                    if (kids != null && kids.Count > 0)
                    {
                        lines.Add(L.T("合集 ") + ids[i] + L.T(" → 展开出 ") + kids.Count + L.T(" 个物品"));
                        for (int k = 0; k < kids.Count; k++) if (seen.Add(kids[k])) all.Add(kids[k]);
                    }
                    else if (seen.Add(ids[i])) all.Add(ids[i]);
                }
                lines.Add("");
                lines.Add(L.T("共待处理 ") + all.Count + L.T(" 个物品"));
                if (all.Count == 0) { e.Result = lines; return; }

                Dictionary<string, string> titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    string terr;
                    for (int i = 0; i < all.Count; i += 50)
                    {
                        List<string> chunk = all.GetRange(i, Math.Min(50, all.Count - i));
                        Dictionary<string, string> part = WorkshopWebApi.GetTitles(chunk, out terr);
                        foreach (KeyValuePair<string, string> kv in part) titles[kv.Key] = kv.Value;
                    }
                }
                catch { }
                lines.Add("");

                for (int i = 0; i < all.Count; i++)
                {
                    string id = all[i];
                    string title;
                    if (!titles.TryGetValue(id, out title)) title = "";
                    me.ReportProgress(0, L.T("正在处理 ") + (i + 1) + "/" + all.Count + "：" + (title.Length > 0 ? title : id));

                    if (useCmd)
                    {
                        string dlog, derr;
                        string content = SteamCmd.DownloadItem(sc, id, 480, out dlog, out derr);
                        if (content != null)
                        {
                            string dest, cerr2;
                            if (WorkshopSync.CopyItemToMods(content, id, modsDir, out dest, out cerr2))
                                lines.Add(L.T("[成功] ") + id + "  " + title + "  →  " + dest);
                            else
                                lines.Add(L.T("[已下载/复制失败] ") + id + "  " + title + "  : " + cerr2);
                        }
                        else lines.Add(L.T("[下载失败] ") + id + "  " + title + "  : " + derr);
                    }
                    else
                    {
                        string oerr;
                        if (WorkshopClient.OpenSteamDownload(id, out oerr))
                            lines.Add(L.T("[已交给 Steam] ") + id + "  " + title + L.T("  —— 下完后点「② 执行同步」复制进 Mods"));
                        else lines.Add(L.T("[失败] ") + id + "  " + title + "  : " + oerr);
                    }
                }
                e.Result = lines;
            };
            _worker.ProgressChanged += delegate(object s, ProgressChangedEventArgs e)
            {
                string m = e.UserState as string;
                if (!string.IsNullOrEmpty(m)) _lbStatus.Text = m;
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                SetBusy(false, L.T("导入结束。"));
                List<string> lines = e.Result as List<string>;
                Clear();
                if (lines == null) { Append(L.T("导入失败：没有结果。")); return; }
                for (int i = 0; i < lines.Count; i++) { if (lines[i] == "__RESULT__") continue; Append(lines[i]); }
            };
            _worker.RunWorkerAsync();
        }

        private void SaveApiKey()
        {
            string k = _txtApiKey.Text == null ? "" : _txtApiKey.Text.Trim();
            if (_st == null) return;
            _st.SteamApiKey = k;
            _st.Save();
            Clear();
            if (k.Length < 16)
            {
                Append(L.T("API Key 已清空。搜索将退回网页抓取（需要梯子）。"));
                _lbStatus.Text = L.T("API Key 已清空。");
            }
            else
            {
                Append(L.T("Steam API Key 已保存（") + k.Substring(0, 6) + "…）。");
                Append(L.T("之后「搜索创意工坊」会优先走 api.steampowered.com —— 这个地址不被墙，不需要梯子。"));
                _lbStatus.Text = L.T("API Key 已保存。");
            }
        }

        /// <summary>
        /// 引导用户自己去申请一个 Steam API Key。
        /// 申请页在被墙的那一侧，必须开梯子才能打开；
        /// 但 key 拿到手后，本软件的搜索走不被墙的地址，可以关掉梯子。
        /// </summary>
        private void GetApiKey()
        {
            Clear();
            Append(L.T("── 获取你自己的 Steam API Key ──"));
            Append("");
            Append(L.T("1. 已经帮你在浏览器打开了申请页：https://steamcommunity.com/dev/apikey"));
            Append(L.T("   打不开就说明需要先开梯子/加速器（那个页面在被墙的一侧，没办法）。"));
            Append(L.T("2. 页面里 Domain Name 随便填一个，例如：zogos.local ，勾选同意后点 Register。"));
            Append(L.T("3. 页面会出现一串 32 位的十六进制字符，那就是 API Key。"));
            Append(L.T("4. 复制它，粘到上面「Steam API Key」输入框，点「保存」。"));
            Append(L.T("5. 保存之后就可以把梯子关掉了 —— 搜索走的是不被墙的地址。"));
            Append("");
            Append(L.T("※ 每位用户请用自己申请的 key。多人共用一个 key 会互相挤占调用配额，"));
            Append(L.T("  被滥用时 Valve 会直接吊销。也请不要把自己的 key 发到群里或公开。"));
            Append("");
            Append(L.T("打不开页面时，也可以手动在浏览器输入：https://steamcommunity.com/dev/apikey"));
            try { System.Diagnostics.Process.Start("https://steamcommunity.com/dev/apikey"); }
            catch (Exception ex) { Append(L.T("【打不开浏览器】请手动访问上面的地址：") + ex.Message); }
            _lbStatus.Text = L.T("已尝试打开申请页；如果没反应，请手动在浏览器输入那个地址。");
        }

        private void BundleSteamCmd()
        {
            if (_worker != null && _worker.IsBusy) return;
            SetBusy(true, L.T("正在安装内置 steamcmd…"));
            Clear();
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string err;
                Action<string> log = delegate(string m) { Append("· " + m); };
                bool ok = SteamCmdInstall.Ensure(log, 300, out err);
                e.Result = new object[] { ok, err };
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                SetBusy(false, "");
                object[] arr = e.Result as object[];
                bool ok = arr != null && (bool)arr[0];
                string err = arr == null ? "" : Convert.ToString(arr[1]);
                Append("");
                if (ok)
                {
                    Append(L.T("steamcmd 已就位，之后下载工坊内容不需要梯子，也不需要开 Steam 客户端。"));
                    if (_st != null && string.IsNullOrEmpty(_st.SteamCmdPath))
                    {
                        _st.SteamCmdPath = SteamCmdInstall.ExePath();
                        _st.Save();
                    }
                    _lbStatus.Text = L.T("steamcmd 安装完成。");
                }
                else
                {
                    Append(L.T("安装失败：") + err);
                    Append(L.T("可以手动下载 steamcmd.zip 解压到：") + SteamCmdInstall.RootDir());
                    _lbStatus.Text = L.T("steamcmd 安装失败。");
                }
            };
            _worker.RunWorkerAsync();
        }

        private void PickSteamCmd()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = L.T("选择 steamcmd.exe");
                d.Filter = L.T("steamcmd.exe|steamcmd.exe|可执行文件|*.exe");
                if (d.ShowDialog(this) == DialogResult.OK)
                {
                    if (_st != null) { _st.SteamCmdPath = d.FileName; _st.Save(); }
                    Clear();
                    Append(L.T("steamcmd 已设为：") + d.FileName);
                    Append("");
                    Append(L.T("有了 steamcmd，就可以不开 Steam 客户端、不开梯子直接下载工坊内容。"));
                    _lbStatus.Text = L.T("steamcmd 路径已保存。");
                }
            }
        }
    }
}
