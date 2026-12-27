using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 检查更新窗：自检查 → 有无新版 → 下载 → 退出并替换。
    /// 视觉沿用野包体检卡那一套暗空底 + 细网格 + 斜切按钮，保证启动器里所有弹窗一个调子。
    /// </summary>
    public class UpdateForm : Form
    {
        public enum Stage { Checking, Found, Latest, Error, Downloading, Ready, Failed }

        private readonly string _url;
        private readonly string _current;
        private readonly string _targetExe;

        private UpdateInfo _info;
        private Stage _stage = Stage.Checking;
        private string _msg = "";
        private int _pct = -1;
        private string _speedText = "";
        private string _newExe = "";

        private Rectangle _btnMain, _btnAlt, _btnClose;
        private bool _hotMain, _hotAlt, _hotClose;
        private bool _downloading;
        private System.Windows.Forms.Timer _spin;

        private const int W = 760, H = 560;

        private UpdateForm(string url, string current, string targetExe)
        {
            _url = string.IsNullOrEmpty(url) ? Updater.DefaultUrl : url;
            _current = string.IsNullOrEmpty(current) ? Log.Version : current;
            _targetExe = targetExe;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(W, H);
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            BackColor = Color.FromArgb(4, 8, 16);
        }

        /// <summary>打开检查更新。silent=true 时不弹窗，只在有新版时返回信息（启动时自动跑）。</summary>
        public static DialogResult Open(IWin32Window owner, string url, string current, string targetExe)
        {
            using (UpdateForm f = new UpdateForm(url, current, targetExe))
                return f.ShowDialog(owner);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _spin = new System.Windows.Forms.Timer();
            _spin.Interval = 60;
            _spin.Tick += delegate { if (_stage == Stage.Checking) Invalidate(); else _spin.Stop(); };
            _spin.Start();
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo info = Updater.Check(_url, 8000);
                try { BeginInvoke((MethodInvoker)delegate { OnChecked(info); }); }
                catch { }
            });
        }

        private void OnChecked(UpdateInfo info)
        {
            _info = info;
            if (info == null || !info.Ok)
            {
                _stage = Stage.Error;
                _msg = info == null ? L.T("检查失败") : info.Error;
            }
            else if (info.IsNewer(_current))
            {
                _stage = Stage.Found;
                _msg = "";
            }
            else
            {
                _stage = Stage.Latest;
                _msg = "";
            }
            Cursor = Cursors.Default;
            Invalidate();
        }

        // ---------------- 鼠标 ----------------

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool a = _btnMain.Contains(e.Location), b = _btnAlt.Contains(e.Location) && _btnAlt.Width > 0,
                 c = _btnClose.Contains(e.Location);
            if (a != _hotMain || b != _hotAlt || c != _hotClose)
            {
                _hotMain = a; _hotAlt = b; _hotClose = c;
                Cursor = (a || b || c) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            if (e.Button == MouseButtons.Left) DragWindow();
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !_btnMain.Contains(e.Location) && !_btnAlt.Contains(e.Location)
                && !_btnClose.Contains(e.Location)) DragWindow();
            base.OnMouseDown(e);
        }

        private void DragWindow()
        {
            Native.ReleaseCapture();
            Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseUp(e); return; }
            if (_btnClose.Contains(e.Location)) { Close(); return; }
            if (_btnMain.Contains(e.Location)) { DoMain(); return; }
            if (_btnAlt.Width > 0 && _btnAlt.Contains(e.Location)) { DoAlt(); return; }
            base.OnMouseUp(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { if (!_downloading) Close(); return true; }
            if (keyData == Keys.Enter) { DoMain(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void DoMain()
        {
            if (_downloading) return;
            switch (_stage)
            {
                case Stage.Found: BeginDownload(); break;
                case Stage.Latest: Close(); break;
                case Stage.Error: Retry(); break;
                case Stage.Ready: ApplyAndExit(); break;
                case Stage.Failed: Retry(); break;
            }
        }

        private void DoAlt()
        {
            if (_downloading) return;
            if (_stage == Stage.Ready)
            {
                try { Process.Start("explorer.exe", "/select,\"" + _newExe + "\""); } catch { }
                return;
            }
            if (_info != null && !string.IsNullOrEmpty(_info.Url) && _stage == Stage.Found)
            {
                OpenUrl("https://github.com/shitaitai/astra-launcher/releases");
                return;
            }
            Close();
        }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private void Retry()
        {
            _stage = Stage.Checking;
            _msg = "";
            _pct = -1;
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo info = Updater.Check(_url, 8000);
                try { BeginInvoke((MethodInvoker)delegate { OnChecked(info); }); }
                catch { }
            });
        }

        private void BeginDownload()
        {
            _stage = Stage.Downloading;
            _downloading = true;
            _pct = 0;
            _speedText = L.T("准备连接…");
            Invalidate();
            ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                string path = Updater.Download(_info, delegate(int pct, string txt)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            _pct = pct;
                            _speedText = txt;
                            Invalidate();
                        });
                    }
                    catch { }
                }, out err);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        _downloading = false;
                        if (string.IsNullOrEmpty(path))
                        {
                            _stage = Stage.Failed;
                            _msg = err;
                        }
                        else
                        {
                            _newExe = path;
                            _stage = Stage.Ready;
                        }
                        Invalidate();
                    });
                }
                catch { }
            });
        }

        private void ApplyAndExit()
        {
            string err;
            string cmd = Updater.MakeReplacer(_newExe, _targetExe, out err);
            if (string.IsNullOrEmpty(cmd))
            {
                MessageBox.Show(this, L.T("更新脚本没能写出：") + err + L.T("\r\n\r\n新版本已经下载到：\r\n") + _newExe,
                    L.T("更新"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            Updater.RunHidden(cmd);
            Application.Exit();
        }

        // ---------------- 绘制 ----------------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(6, 12, 24), Color.FromArgb(2, 6, 14), 60f))
                g.FillRectangle(bg, 0, 0, W, H);
            using (Pen grid = new Pen(Color.FromArgb(14, 90, 160, 220), 1f))
            {
                for (int x = 0; x < W; x += 40) g.DrawLine(grid, x, 0, x, H);
                for (int y = 0; y < H; y += 40) g.DrawLine(grid, 0, y, W, y);
            }
            using (Pen edge = new Pen(Color.FromArgb(120, Pal.Accent), 1f)) g.DrawRectangle(edge, 0, 0, W - 1, H - 1);

            // 标题条
            using (SolidBrush tt = new SolidBrush(Color.FromArgb(70, 120, 240, 255))) g.FillRectangle(tt, 0, 0, W, 56);
            using (Pen line = new Pen(Color.FromArgb(160, Pal.Accent), 1f)) g.DrawLine(line, 0, 56, W, 56);
            Draw(g, L.T("检查更新"), Fonts.B(15f), Pal.TextMain, 24, 16);
            DrawRight(g, L.T("当前版本 v") + _current, Fonts.F(9f), Pal.TextSub, W - 56, 24);

            // 关闭叉
            _btnClose = new Rectangle(W - 46, 14, 30, 28);
            using (Pen xp = new Pen(_hotClose ? Pal.Accent : Color.FromArgb(150, 150, 190, 220), 1.6f))
            {
                g.DrawLine(xp, _btnClose.X + 9, _btnClose.Y + 8, _btnClose.Right - 9, _btnClose.Bottom - 8);
                g.DrawLine(xp, _btnClose.Right - 9, _btnClose.Y + 8, _btnClose.X + 9, _btnClose.Bottom - 8);
            }

            switch (_stage)
            {
                case Stage.Checking: PaintChecking(g); break;
                case Stage.Found: PaintFound(g); break;
                case Stage.Latest: PaintLatest(g); break;
                case Stage.Error: PaintError(g); break;
                case Stage.Downloading: PaintDownloading(g); break;
                case Stage.Ready: PaintReady(g); break;
                case Stage.Failed: PaintError(g); break;
            }

            PaintButtons(g);
        }

        private void PaintChecking(Graphics g)
        {
            int cx = W / 2, cy = 250;
            float t = (float)(Environment.TickCount % 2000) / 2000f;
            for (int i = 0; i < 12; i++)
            {
                float a = (float)((i * 30 + t * 360) * Math.PI / 180.0);
                int alpha = 40 + (i * 18) % 200;
                using (Pen p = new Pen(Color.FromArgb(Math.Min(240, alpha), Pal.Accent), 3f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    g.DrawLine(p, cx + (float)(36 * Math.Cos(a)), cy + (float)(36 * Math.Sin(a)),
                        cx + (float)(52 * Math.Cos(a)), cy + (float)(52 * Math.Sin(a)));
                }
            }
            DrawCentered(g, L.T("正在向发布台查询最新版本…"), Fonts.F(10f), Pal.TextSub, cy + 84);
        }

        private void PaintFound(Graphics g)
        {
            Draw(g, L.T("发现新版本"), Fonts.B(11f), Pal.Accent, 40, 84);
            using (Font fb = Fonts.B(30f))
                Draw(g, "v" + _info.Version, fb, Pal.OkGreen, 40, 104);
            Draw(g, L.T("你现在是 v") + _current + L.T("　·　") + (string.IsNullOrEmpty(_info.Date) ? "" : _info.Date + L.T(" 发布"))
                + L.T("　·　") + _info.SizeText(), Fonts.F(9f), Pal.TextSub, 40, 152);

            // 更新说明
            int boxY = 184, boxH = 212;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(24, 60, 120, 190))) g.FillRectangle(b, 40, boxY, W - 80, boxH);
            using (Pen p = new Pen(Color.FromArgb(90, Pal.Accent), 1f)) g.DrawRectangle(p, 40, boxY, W - 80, boxH);
            Draw(g, L.T("这次改了什么"), Fonts.B(9.5f), Pal.TextSub, 56, boxY + 12);
            string log = string.IsNullOrEmpty(_info.Changelog) ? L.T("（作者没写更新说明）") : _info.Changelog.Replace("\\n", "\n");
            Rectangle lr = new Rectangle(56, boxY + 36, W - 112, boxH - 48);
            TextRenderer.DrawText(g, log, Fonts.F(9f), lr, Pal.TextMain,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Top);

            Draw(g, L.T("更新会下载到本机更新目录，校验通过后自动替换启动器并重启。"), Fonts.F(8.5f), Pal.TextFaint, 40, boxY + boxH + 14);
        }

        private void PaintLatest(Graphics g)
        {
            int cy = 240;
            // 一个干净的对勾，不搞花活
            using (Pen p = new Pen(Pal.OkGreen, 4f))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                g.DrawArc(p, new Rectangle(W / 2 - 44, cy - 44, 88, 88), 0, 360);
                g.DrawLines(p, new Point[]{ new Point(W/2-20, cy+2), new Point(W/2-4, cy+18), new Point(W/2+22, cy-14) });
            }
            DrawCentered(g, L.T("已经是最新版本"), Fonts.B(15f), Pal.TextMain, cy + 78);
            DrawCentered(g, L.T("v") + _current + L.T("　·　") + (string.IsNullOrEmpty(_info.Date) ? "" : L.T("发布台：") + _info.Date), Fonts.F(9f), Pal.TextSub, cy + 108);
        }

        private void PaintError(Graphics g)
        {
            int y = 120;
            using (SolidBrush box = new SolidBrush(Color.FromArgb(40, 243, 38, 74))) g.FillRectangle(box, 40, y, W - 80, 96);
            using (Pen bd = new Pen(Color.FromArgb(180, Pal.Danger), 1f)) g.DrawRectangle(bd, 40, y, W - 80, 96);
            Draw(g, _stage == Stage.Failed ? L.T("下载没成功") : L.T("没能连上发布台"), Fonts.B(11f), Pal.TextMain, 56, y + 16);
            RectText(g, _msg, Fonts.F(9f), Pal.TextSub, new Rectangle(56, y + 44, W - 112, 46));

            Draw(g, L.T("可以这样排查"), Fonts.B(10f), Pal.Accent, 40, y + 130);
            string[] tips = new string[]
            {
                L.T("· 版本清单：") + _url,
                L.T("· 多半是网络或代理的问题，换个网络或者开/关梯子再试"),
                L.T("· 发布台开在本机的话，确认它还在跑（端口 8777）"),
                L.T("· 也可以点下面「下载页」手动下最新版"),
            };
            for (int i = 0; i < tips.Length; i++) Draw(g, tips[i], Fonts.F(9f), Pal.TextSub, 42, y + 162 + i * 26);
        }

        private void PaintDownloading(Graphics g)
        {
            Draw(g, L.T("正在下载新版本 v") + (_info == null ? "" : _info.Version), Fonts.B(12f), Pal.TextMain, 40, 110);
            Draw(g, _speedText, Fonts.F(9f), Pal.TextSub, 40, 142);

            int by = 196, bw = W - 80, bh = 18;
            using (SolidBrush b0 = new SolidBrush(Color.FromArgb(38, 120, 190, 240))) g.FillRectangle(b0, 40, by, bw, bh);
            int w = (int)(bw * Math.Max(0, Math.Min(100, _pct)) / 100f);
            using (LinearGradientBrush b1 = new LinearGradientBrush(new Rectangle(40, by, Math.Max(2, bw), bh),
                Pal.Accent, Color.FromArgb(255, 60, 210), 0f))
                g.FillRectangle(b1, 40, by, Math.Max(1, w), bh);
            Draw(g, _pct < 0 ? "" : _pct + "%", Fonts.B(10f), Pal.TextMain, 40, by + 30);
            Draw(g, L.T("下完会自动校验 SHA-256，校验不过会作废重来。"), Fonts.F(8.5f), Pal.TextFaint, 40, by + 60);
        }

        private void PaintReady(Graphics g)
        {
            Draw(g, L.T("v") + (_info == null ? "" : _info.Version) + L.T(" 已经下载好了"), Fonts.B(13f), Pal.OkGreen, 40, 100);
            Draw(g, L.T("点「退出并更新」会关掉启动器、覆盖旧版本、自动重新打开。"), Fonts.F(9f), Pal.TextSub, 40, 132);

            Draw(g, L.T("文件"), Fonts.F(8.5f), Pal.TextFaint, 40, 168);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(20, 60, 120, 190)))
                g.FillRectangle(b, 40, 190, W - 80, 34);
            using (Pen p = new Pen(Color.FromArgb(70, Pal.Accent), 1f)) g.DrawRectangle(p, 40, 190, W - 80, 34);
            RectText(g, _newExe, Fonts.F(8.5f), Pal.TextSub, new Rectangle(52, 197, W - 104, 22));

            // 这一版改了什么（只露前三行，长了自己去下载页看）
            if (_info != null && !string.IsNullOrEmpty(_info.Changelog))
            {
                Draw(g, L.T("这一版改了什么"), Fonts.F(8.5f), Pal.TextFaint, 40, 244);
                string[] lines = _info.Changelog.Replace("\\n", "\n").Split('\n');
                int shown = 0;
                for (int i = 0; i < lines.Length && shown < 3; i++)
                {
                    string ln = lines[i].Trim();
                    if (ln.Length == 0) continue;
                    Draw(g, ln, Fonts.F(8.5f), Pal.TextSub, 42, 266 + shown * 20);
                    shown++;
                }
            }

            Draw(g, L.T("旧版本不会被留成副本；想保底可以先自己备份一份 exe。"), Fonts.F(8.5f), Pal.TextFaint, 40, 344);
        }

        private void PaintButtons(Graphics g)
        {
            int bh = 44, by = H - 78;
            string main, alt;
            switch (_stage)
            {
                case Stage.Found: main = L.T("下载并更新"); alt = L.T("下载页"); break;
                case Stage.Latest: main = L.T("知道了"); alt = ""; break;
                case Stage.Error: main = L.T("重试"); alt = L.T("下载页"); break;
                case Stage.Failed: main = L.T("重试"); alt = L.T("打开更新目录"); break;
                case Stage.Downloading: main = L.T("下载中…"); alt = ""; break;
                case Stage.Ready: main = L.T("退出并更新"); alt = L.T("打开位置"); break;
                default: main = L.T("请稍候…"); alt = ""; break;
            }
            _btnMain = new Rectangle(W - 40 - 200, by, 200, bh);
            _btnAlt = string.IsNullOrEmpty(alt) ? Rectangle.Empty : new Rectangle(W - 40 - 200 - 12 - 110, by, 110, bh);

            bool canMain = _stage != Stage.Downloading && _stage != Stage.Checking;
            DrawButton(g, _btnMain, main, canMain && _hotMain, true, canMain);
            if (_btnAlt.Width > 0) DrawButton(g, _btnAlt, alt, _hotAlt, false, true);
            Draw(g, L.T("Enter 主按钮　·　Esc 关闭"), Fonts.F(8.5f), Pal.TextFaint, 40, by + bh / 2 - 8);
        }

        private void DrawButton(Graphics g, Rectangle r, string text, bool hot, bool primary, bool enabled)
        {
            Color fill = primary
                ? (enabled ? (hot ? Pal.Accent : Pal.AccentDeep) : Color.FromArgb(46, 70, 96))
                : (hot ? Color.FromArgb(40, 120, 190, 240) : Color.FromArgb(20, 60, 110));
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(Color.FromArgb(primary ? (enabled ? 220 : 90) : 120, Pal.Accent), 1f))
                g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            Color tc = primary ? (enabled ? Color.FromArgb(4, 14, 30) : Pal.TextFaint) : Pal.TextMain;
            using (Font f = Fonts.B(10.5f))
            {
                SizeF sz = g.MeasureString(text, f);
                Draw(g, text, f, tc, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f + 1);
            }
        }

        // ---------------- 小工具 ----------------

        private static void Draw(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s)) return;
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
        }

        private void DrawCentered(Graphics g, string s, Font f, Color c, int y)
        {
            if (string.IsNullOrEmpty(s)) return;
            SizeF sz = g.MeasureString(s, f);
            Draw(g, s, f, c, (W - sz.Width) / 2f, y);
        }

        private void DrawRight(Graphics g, string s, Font f, Color c, int right, int y)
        {
            if (string.IsNullOrEmpty(s)) return;
            SizeF sz = g.MeasureString(s, f);
            Draw(g, s, f, c, right - sz.Width, y);
        }

        private static void RectText(Graphics g, string s, Font f, Color c, Rectangle r)
        {
            if (string.IsNullOrEmpty(s)) return;
            TextRenderer.DrawText(g, s, f, r, c, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.Top);
        }

        // ---------------- 出图（视觉验收用） ----------------

        /// <summary>用假数据把四个状态画成 PNG，供无窗口检查版式。</summary>
        public static void SaveShots(string pngPath)
        {
            string[] names = new string[] { "", "_latest", "_error", "_ready" };
            for (int i = 0; i < names.Length; i++)
            {
                UpdateForm f = new UpdateForm(Updater.DefaultUrl, Log.Version, Application.ExecutablePath);
                f._info = new UpdateInfo();
                f._info.Ok = true;
                f._info.Version = "1.7.1";
                f._info.Size = 87880704;
                f._info.Date = "2026-12-24";
                f._info.Url = "https://example.com/astra-pc-1.7.1.exe";
                f._info.Changelog = L.T(
                    "· 野包兼容：第三方启动器打的整合包拖进来就能装，认不出结构会自动上报发布台留档\n"
                    + "· 野包体检：导入前先给包打分，列出可能的问题（缺排序、带 exe、没有工坊 ID 等）\n"
                    + "· 修正大包探测时把压缩包自身路径当成包内路径的问题\n"
                    + "· 二源通道：详情页网盘位改成维护中提示，不再让人白点");
                f._newExe = Path.Combine(Updater.Dir(), "astra-pc-1.7.1.exe");
                if (i == 0) f._stage = Stage.Found;
                else if (i == 1) { f._stage = Stage.Latest; f._info.Version = Log.Version; }
                else if (i == 2) { f._stage = Stage.Error; f._msg = L.T("无法连接到远程服务器"); }
                else f._stage = Stage.Ready;

                string p = i == 0 ? pngPath : Path.Combine(Path.GetDirectoryName(pngPath),
                    Path.GetFileNameWithoutExtension(pngPath) + names[i] + Path.GetExtension(pngPath));
                try
                {
                    f.CreateControl();
                    using (Bitmap b = new Bitmap(W, H))
                    {
                        f.DrawToBitmap(b, new Rectangle(0, 0, W, H));
                        b.Save(p, System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception ex) { Log.Warn("update shot: " + ex.Message); }
                finally { try { f.Dispose(); } catch { } }
            }
        }
    }
}
