using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>糖水限定装「Astra典藏版」缘神启动器 - 安装程序（自带启动器，不需要管理员权限）</summary>
    public class SetupForm : Form
    {
        public const string PayloadExe = "Zogos.Setup.Payload.exe";
        public const string PayloadReadme = "Zogos.Setup.Readme.txt";
        public const string PayloadCli = "Zogos.Setup.Cli.exe";
        public const string PayloadFFmpeg = "Zogos.Setup.FFmpeg.exe";
        // 内置创意工坊组件：GitHub 开源的 Steam++（Watt Toolkit）便携版 + Valve steamcmd 引导包
        public const string PayloadSteamPP = "Zogos.Setup.SteamPP.7z";
        public const string PayloadSteamCmd = "Zogos.Setup.SteamCmd.zip";
        // 内置 RimCrow 模组管理器（v0.23.9，67 MB zip）。解包后落在 安装目录\RimCrow\RimCrow.exe
        public const string PayloadRimCrow = "Zogos.Setup.RimCrow.zip";

        /// <summary>装出来的主程序名 / 桌面快捷方式名。</summary>
        public const string AppName = "Astra5.1A年度版";

        private P5SetupBack _back;
        private P5Paper _card;
        private ZButton _btnMin, _btnX;
        private Panel _pgIntro, _pgOpt;

        // 引导页
        private P5Title _tIntro;
        private Label _lbIntroText;
        private ZIntroPanel _intro;
        private ZButton _btnNext;

        // 选项页
        private P5Title _tOpt;
        private Label _lbDir, _lbHint, _lbStatus, _lbHowto, _lbFoot;
        private TextBox _tDir;
        private ZButton _btnBrowse, _btnToUser, _btnInstall, _btnManual;
        private TransparentPanel _pgKey;
        private P5Title _tKey;
        private Label _lbKeyInfo, _lbKeyStatus, _lbKeyNote, _lbBili, _lbKeyFoot, _lbAntiResale;
        private P5Field _fKey;
        private ZButton _btnVerify, _btnGetKey;
        private bool _licensed;
        private P5Check _cDesktop, _cStart, _cRimSort, _cRun;

        private string _packRoot = "";
        private bool _busy;

        public SetupForm()
        {
            Text = AppName + L.T(" - 安装");
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(780, 672);
            BackColor = P3.NavyDeep;
            Font = P5Font.Body(9f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Build();
            try { _packRoot = PackLocator.Detect(); } catch { }
            UpdatePackUi();
            try
            {
                string saved = Gate.Load();
                if (saved.Length > 0) { _licensed = true; _fKey.Value = saved; }
            }
            catch { }
            ShowPage(StartPage);
        }

        public static int StartPage = 0;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            LayoutAll();
        }

        private Label Mk(string text, Font f, Color c, ContentAlignment a)
        {
            Label l = new Label();
            l.Text = text; l.Font = f; l.ForeColor = c; l.TextAlign = a;
            l.AutoSize = false; l.BackColor = Color.Transparent; l.UseMnemonic = false;
            return l;
        }

        private ZButton MkB(string text, int w, int h)
        {
            ZButton b = new ZButton();
            b.Text = text; b.Size = new Size(w, h);
            b.CornerColor = P3.Paper;
            return b;
        }

        private P5Check MkCheck(string text, bool val)
        {
            P5Check c = new P5Check();
            c.Text = text; c.Checked = val;
            c.Font = P5Font.Body(9f);
            return c;
        }

        private void Build()
        {
            _back = new P5SetupBack();
            _back.BigTitle = "SUGAR";
            _back.SubTitle = AppName + (Edition.Sponsor ? L.T(" // 赞助版 安装") : L.T(" // 安装"));
            _back.EditionTag = Edition.Sponsor ? L.T("❤ 赞助版") : L.T("普通版");
            _back.StepNames = new string[] { L.T("引导"), L.T("密钥"), L.T("选项") };
            _back.Dock = DockStyle.Fill;
            Controls.Add(_back);

            _btnMin = MkB("—", 28, 24);
            _btnMin.Skew = 0; _btnMin.Radius = 0;
            _btnMin.BackNormal = Color.FromArgb(22, 34, 56);
            _btnMin.BackHover = Color.FromArgb(36, 54, 84);
            _btnMin.BackDown = Color.FromArgb(16, 26, 44);
            _btnMin.BorderColor = Color.FromArgb(64, 100, 140);
            _btnMin.TextColor = P3.Paper;
            _btnMin.CornerColor = Color.Transparent;
            _btnMin.Click += delegate(object s, EventArgs e) { WindowState = FormWindowState.Minimized; };
            _back.Controls.Add(_btnMin);

            _btnX = MkB("✕", 28, 24);
            _btnX.Skew = 0; _btnX.Radius = 0;
            _btnX.BackNormal = Color.FromArgb(22, 34, 56);
            _btnX.BackHover = P3.Danger;
            _btnX.BackDown = Color.FromArgb(180, 24, 52);
            _btnX.BorderColor = Color.FromArgb(64, 100, 140);
            _btnX.TextColor = P3.Paper;
            _btnX.CornerColor = Color.Transparent;
            _btnX.Click += delegate(object s, EventArgs e) { Close(); };
            _back.Controls.Add(_btnX);

            _card = new P5Paper();
            _back.Controls.Add(_card);

            // ---------------- 引导页 ----------------
            _pgIntro = new TransparentPanel();
            _pgIntro.BackColor = Color.Transparent;
            _card.Controls.Add(_pgIntro);

            _tIntro = new P5Title(); _tIntro.Num = "01"; _tIntro.Kicker = "INTRO / 这是干嘛的"; _tIntro.Cn = L.T("这个启动器是干什么的？");
            _pgIntro.Controls.Add(_tIntro);

            _intro = new ZIntroPanel();
            _pgIntro.Controls.Add(_intro);

            _lbIntroText = Mk(
                L.T("整合包＝游戏本体＋一堆模组＋一份「排序表」。\r\n") +
                L.T("排序表告诉游戏先加载哪个模组、后加载哪个；顺序不对就会报错、闪退、模组不生效。\r\n\r\n") +
                L.T("以前你得自己装模组管理器、设路径、找排序文件、导入、保存……步骤多，新手很容易卡住。\r\n") +
                L.T("这个启动器把这些全做完了：\r\n") +
                L.T("　① 帮你备份原来的游戏配置（出问题能还原）\r\n") +
                L.T("　② 把整合包的配置和排序写好\r\n") +
                L.T("　③ 点一下就把游戏启动了\r\n\r\n") +
                L.T("你要做的只有两件事：选一个排序，点【启动游戏】。"),
                P5Font.Body(9f), Color.FromArgb(58,70,86), ContentAlignment.TopLeft);
            _pgIntro.Controls.Add(_lbIntroText);

            _btnNext = MkB(L.T("下一步：填授权地址 →"), 540, 52);
            _btnNext.SetFont(P5Font.Display(13.5f));
            _btnNext.Click += delegate(object s, EventArgs e) { ShowPage(1); };
            Primary(_btnNext);
            _pgIntro.Controls.Add(_btnNext);

            // ---------------- 密钥页 ----------------
            _pgKey = new TransparentPanel();
            _pgKey.BackColor = Color.Transparent;
            _pgKey.Visible = false;
            _card.Controls.Add(_pgKey);

            _tKey = new P5Title(); _tKey.Num = "02"; _tKey.Kicker = "LICENSE / 授权"; _tKey.Cn = L.T("填写授权地址");
            _pgKey.Controls.Add(_tKey);

            _lbKeyInfo = Mk(
                L.T("这一步验证授权：点下面的按钮前往爱发电，复制爱发电首页链接即可完成激活。\r\n") +
                L.T("链接只在这台电脑上比对，不联网、不上传。"),
                P5Font.Body(9.5f), Color.FromArgb(58,70,86), ContentAlignment.TopLeft);
            _pgKey.Controls.Add(_lbKeyInfo);

            _fKey = new P5Field();
            _fKey.TextChanged2 += delegate(object s, EventArgs e) { if (_lbKeyStatus != null) _lbKeyStatus.Text = ""; };
            _pgKey.Controls.Add(_fKey);

            _btnGetKey = MkB(L.T("前往获取授权地址 →"), 540, 44);
            _btnGetKey.SetFont(P5Font.Display(12f));
            _btnGetKey.BorderColor = Color.FromArgb(0, 176, 224);
            _btnGetKey.TextColor = Color.FromArgb(0, 120, 168);
            _btnGetKey.CornerColor = P3.Paper;
            _btnGetKey.Click += delegate(object s, EventArgs e) { OpenLicensePage(); };
            _pgKey.Controls.Add(_btnGetKey);

            _btnVerify = MkB(L.T("验证并继续 →"), 540, 52);
            _btnVerify.SetFont(P5Font.Display(13.5f));
            _btnVerify.Click += delegate(object s, EventArgs e) { DoVerify(); };
            Primary(_btnVerify);
            _btnVerify.BorderWidth = 0;
            _pgKey.Controls.Add(_btnVerify);

            _lbKeyStatus = Mk("", P5Font.Body(9f), Color.FromArgb(58,70,86), ContentAlignment.MiddleLeft);
            _pgKey.Controls.Add(_lbKeyStatus);

            _lbKeyFoot = Mk(
                L.T("普通版 · 全程离线校验，不联网、不上传任何东西；换电脑重装要重新填一次地址。"),
                P5Font.Small(8f), Color.FromArgb(120,130,144), ContentAlignment.MiddleLeft);
            _pgKey.Controls.Add(_lbKeyFoot);

            _lbKeyNote = Mk(
                L.T("地址只在这台电脑上比对，不联网、不上传。装过一次会记住，重装不用再填。\r\n") +
                L.T("没在爱发电支持过也能装：私信作者要这串地址就行。"),
                P5Font.Small(8.5f), Color.FromArgb(120,130,144), ContentAlignment.TopLeft);
            _pgKey.Controls.Add(_lbKeyNote);

            _lbBili = Mk(
                L.T("没拿到地址？B站三连 + 关注 ZOGOS，私信发『典藏版』。"),
                P5Font.Display(9.5f), Color.FromArgb(14, 22, 34), ContentAlignment.MiddleLeft);
            _pgKey.Controls.Add(_lbBili);

            _lbAntiResale = Mk(
                L.T("最近有人倒卖本启动器项目。本启动器完全开源免费，注意识别；有能力请赞助开发者 ZOGOS。"),
                P5Font.Small(8f), Color.FromArgb(198, 76, 76), ContentAlignment.TopLeft);
            _pgKey.Controls.Add(_lbAntiResale);

            // ---------------- 选项页 ----------------
            _pgOpt = new TransparentPanel();
            _pgOpt.BackColor = Color.Transparent;
            _pgOpt.Visible = false;
            _card.Controls.Add(_pgOpt);

            _tOpt = new P5Title(); _tOpt.Num = "03"; _tOpt.Kicker = "INSTALL PATH / 装到哪"; _tOpt.Cn = L.T("选择安装位置");
            _pgOpt.Controls.Add(_tOpt);

            _lbDir = Mk(L.T("安装位置"), P5Font.Display(9f), Color.FromArgb(62,74,90), ContentAlignment.MiddleLeft);
            _pgOpt.Controls.Add(_lbDir);
            _tDir = new TextBox();
            _tDir.BorderStyle = BorderStyle.FixedSingle;
            _tDir.Font = Fonts.F(9f);
            _tDir.BackColor = Color.FromArgb(238,242,247);
            _tDir.ForeColor = Color.FromArgb(18,26,38);
            _pgOpt.Controls.Add(_tDir);
            _btnBrowse = MkB(L.T("浏览…"), 86, 26);
            _btnBrowse.BorderColor = Color.FromArgb(196, 212, 230);
            _btnBrowse.TextColor = Color.FromArgb(18,26,38);
            _btnBrowse.Click += delegate(object s, EventArgs e) { Browse(); };
            _pgOpt.Controls.Add(_btnBrowse);

            _btnToUser = MkB(L.T("用默认路径"), 120, 26);
            _btnToUser.Click += delegate(object s, EventArgs e) { _tDir.Text = DefaultDir(); };
            _pgOpt.Controls.Add(_btnToUser);

            _lbHint = Mk("", P5Font.Small(8f), Color.FromArgb(120,130,144), ContentAlignment.MiddleLeft);
            _pgOpt.Controls.Add(_lbHint);

            _cDesktop = MkCheck(L.T("创建桌面快捷方式"), true);
            _cStart = MkCheck(L.T("创建开始菜单快捷方式"), true);
            _cRimSort = MkCheck(L.T("一并安装 RimSort 模组管理器"), true);
            _cRun = MkCheck(L.T("装完立即运行启动器"), true);
            _pgOpt.Controls.Add(_cDesktop);
            _pgOpt.Controls.Add(_cStart);
            _pgOpt.Controls.Add(_cRimSort);
            _pgOpt.Controls.Add(_cRun);

            _lbStatus = Mk("", P5Font.Body(8.5f), Color.FromArgb(58,70,86), ContentAlignment.MiddleLeft);
            _pgOpt.Controls.Add(_lbStatus);

            _lbHowto = Mk(
                L.T("装完怎么用？\r\n") +
                L.T("　① 双击桌面上的「") + AppName + L.T("」\r\n") +
                L.T("　② 到【排序】页选一个排序（带「含 RJW」的就是成人向那套）\r\n") +
                L.T("　③ 回【主页】点最大的那颗【启动游戏】\r\n") +
                L.T("　④ 出问题就去【日志】页点【生成诊断报告】，把报告发给社区管理员\r\n") +
                L.T("它只动游戏的 Config 配置，不碰你的存档，每次替换前都会自动备份。"),
                P5Font.Body(8.5f), Color.FromArgb(58,70,86), ContentAlignment.TopLeft);
            _pgOpt.Controls.Add(_lbHowto);

            _btnManual = MkB(L.T("查看完整操作说明"), 200, 28);
            _btnManual.BorderColor = Color.FromArgb(196, 212, 230);
            _btnManual.TextColor = Color.FromArgb(18,26,38);
            _btnManual.Click += delegate(object s, EventArgs e) { ShowManual(); };
            _pgOpt.Controls.Add(_btnManual);

            _btnInstall = MkB(L.T("开始安装"), 540, 56);
            _btnInstall.SetFont(P5Font.Display(15.5f));
            _btnInstall.SubText = L.T("只复制几个文件，几秒钟就好");
            _btnInstall.SetSubFont(P5Font.Small(8.5f));
            _btnInstall.Click += delegate(object s, EventArgs e) { StartInstall(); };
            _pgOpt.Controls.Add(_btnInstall);

            _lbFoot = Mk(
                (Edition.Sponsor ? L.T("❤ 赞助版 · 感谢你的支持\r\n") : "") +
                L.T("装好后打开启动器，用【路径设置】把整合包目录指过去就能用。\r\n") +
                L.T("祝你玩得开心～喵~ (=^･ω･^=)"),
                P5Font.Small(8f), Color.FromArgb(120,130,144), ContentAlignment.TopLeft);
            _pgOpt.Controls.Add(_lbFoot);

            Primary(_btnInstall);
            Secondary(_btnBrowse);
            Secondary(_btnToUser);
            Secondary(_btnManual);
            _btnInstall.BorderWidth = 0;
            _btnNext.BorderWidth = 0;

            _tDir.Text = DefaultDir();
        }

        /// <summary>P5 次级按钮：纸白斜切板 + 墨色细边。</summary>
        private void Secondary(ZButton b)
        {
            b.Skew = -8; b.Radius = 0;
            b.BackNormal = P3.Paper;
            b.BackHover = Color.FromArgb(226, 232, 240);
            b.BackDown = Color.FromArgb(206, 214, 226);
            b.BorderColor = Color.FromArgb(120, 132, 150);
            b.TextColor = Color.FromArgb(18, 26, 38);
            b.CornerColor = P3.Paper;
        }

        /// <summary>P5 主行动按钮：红色斜切板 + 白字。</summary>
        private void Primary(ZButton b)
        {
            b.Skew = -10; b.Radius = 0;
            b.BackNormal = P3.Brand;
            b.BackHover = Color.FromArgb(255, 72, 104);
            b.BackDown = Color.FromArgb(196, 22, 54);
            b.BorderColor = P3.Brand;
            b.TextColor = Color.White;
            b.SubColor = Color.FromArgb(255, 226, 232);
            b.CornerColor = P3.Paper;
        }

        private void ShowPage(int which)
        {
            _pgIntro.Visible = (which == 0);
            _pgKey.Visible = (which == 1);
            _pgOpt.Visible = (which == 2);
            if (_back != null) { _back.Step = which; _back.Invalidate(); }
        }

        /// <summary>
        /// 打开爱发电授权页：用户到页面复制首页链接，粘回输入框即可激活。
        /// 打不开浏览器时把地址显示出来，让用户手动复制，别让人卡在这一步。
        /// </summary>
        private void OpenLicensePage()
        {
            const string url = "https://afdian.com/a/07210d00";
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                _lbKeyStatus.ForeColor = Color.FromArgb(0, 150, 136);
                _lbKeyStatus.Text = L.T("已打开授权页：复制爱发电首页链接即可完成激活。");
            }
            catch (Exception ex)
            {
                Log.Warn(L.T("打开授权页失败：") + ex.Message);
                _lbKeyStatus.ForeColor = P3.Danger;
                _lbKeyStatus.Text = L.T("没打开浏览器，请手动访问：") + url;
                try { Clipboard.SetText(url); } catch { }
            }
        }

        /// <summary>校验密钥：通过就记到本地并跳到安装位置页。</summary>
        private void DoVerify()
        {
            string key = _fKey.Value;
            if (key.Trim().Length == 0)
            {
                _lbKeyStatus.ForeColor = P3.Danger;
                _lbKeyStatus.Text = L.T("把爱发电主页地址粘进来再验证。");
                return;
            }
            if (!Gate.Verify(key))
            {
                _lbKeyStatus.ForeColor = P3.Danger;
                _lbKeyStatus.Text = L.T("地址对不上，检查一下是不是少打、多打了字符。");
                return;
            }
            _licensed = true;
            Gate.Save(key);
            _lbKeyStatus.ForeColor = Color.FromArgb(22, 128, 84);
            _lbKeyStatus.Text = L.T("验证通过，谢谢支持 ❤  正在打开安装位置…");
            try { _fKey.Value = Gate.MasterKey; } catch { }
            Application.DoEvents();
            System.Threading.Thread.Sleep(360);
            ShowPage(2);
        }

        public static string DefaultDir()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(local, L.T("ZOGOS创世神启动器"));
        }

        private void Browse()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.Description = L.T("选择安装位置（一般选整合包文件夹，或者随便找一个空文件夹）");
                try { if (Directory.Exists(_tDir.Text.Trim())) d.SelectedPath = _tDir.Text.Trim(); } catch { }
                if (d.ShowDialog(this) == DialogResult.OK) _tDir.Text = d.SelectedPath;
            }
        }

        private void UpdatePackUi()
        {
            // 现在只按「路径」安装：默认用户目录，想放哪就自己挑。
            _lbHint.Text = L.T("默认装到用户目录，要换位置点【浏览…】");
            try
            {
                if (_packRoot.Length > 0 && !PackLocator.HasRimSort(_packRoot))
                { _cRimSort.Checked = true; }
                else if (_packRoot.Length > 0)
                { _cRimSort.Checked = false; _cRimSort.Text = L.T("一并安装 RimSort（本机已有，跳过）"); }
            }
            catch { }
        }

        private void LayoutAll()
        {
            _card.Bounds = new Rectangle(P5SetupBack.RailW + 18, P5SetupBack.TopH + 12,
                ClientSize.Width - P5SetupBack.RailW - 34, ClientSize.Height - P5SetupBack.TopH - 30);
            if (_btnX != null) _btnX.Bounds = new Rectangle(ClientSize.Width - 42, 16, 28, 24);
            if (_btnMin != null) _btnMin.Bounds = new Rectangle(ClientSize.Width - 78, 16, 28, 24);

            int m = 24;
            int cw = _card.ClientSize.Width;
            int ch = _card.ClientSize.Height;
            Rectangle full = new Rectangle(0, 0, cw, ch);
            _pgIntro.Bounds = full;
            _pgKey.Bounds = full;
            _pgOpt.Bounds = full;

            // 引导页
            _tIntro.Bounds = new Rectangle(m, 8, cw - m * 2, 60);
            _intro.Bounds = new Rectangle(m, 86, cw - m * 2, 146);
            _lbIntroText.Bounds = new Rectangle(m, 242, cw - m * 2, 190);
            _btnNext.Bounds = new Rectangle(m, ch - 24 - 52, cw - m * 2, 52);

            // 密钥页
            _tKey.Bounds = new Rectangle(m, 8, cw - m * 2, 60);
            _lbKeyInfo.Bounds = new Rectangle(m, 74, cw - m * 2, 52);
            // 输入框与「前往获取授权地址」并排：不额外吃竖向空间，小卡片也摆得下
            int getW = 168;
            _fKey.Bounds = new Rectangle(m, 132, cw - m * 2 - getW - 10, 46);
            if (_btnGetKey != null) _btnGetKey.Bounds = new Rectangle(cw - m - getW, 132, getW, 46);
            _btnVerify.Bounds = new Rectangle(m, 190, cw - m * 2, 52);
            _lbKeyStatus.Bounds = new Rectangle(m, 248, cw - m * 2, 22);
            _lbBili.Bounds = new Rectangle(m, 280, cw - m * 2, 24);
            _lbKeyNote.Bounds = new Rectangle(m, 314, cw - m * 2, 46);
            if (_lbAntiResale != null) _lbAntiResale.Bounds = new Rectangle(m, 364, cw - m * 2, 38);
            _lbKeyFoot.Bounds = new Rectangle(m, ch - 24 - 34, cw - m * 2, 34);

            // 选项页
            _tOpt.Bounds = new Rectangle(m, 8, cw - m * 2, 60);
            _lbDir.Bounds = new Rectangle(m, 78, 72, 22);
            _tDir.Bounds = new Rectangle(m + 78, 76, cw - m * 2 - 78, 26);
            _btnToUser.Bounds = new Rectangle(m, 112, 112, 28);
            _btnBrowse.Bounds = new Rectangle(m + 120, 112, 84, 28);
            _lbHint.Bounds = new Rectangle(m + 212, 112, cw - m * 2 - 212, 28);
            _cDesktop.Bounds = new Rectangle(m, 152, 260, 24);
            _cStart.Bounds = new Rectangle(m + 290, 152, 260, 24);
            _cRimSort.Bounds = new Rectangle(m, 182, 300, 24);
            _cRun.Bounds = new Rectangle(m + 290, 182, 260, 24);
            _lbStatus.Bounds = new Rectangle(m, 212, cw - m * 2, 20);
            _lbHowto.Bounds = new Rectangle(m, 234, cw - m * 2, 126);
            _btnManual.Bounds = new Rectangle(m, 378, 200, 28);
            _btnInstall.Bounds = new Rectangle(m, 410, cw - m * 2, 56);
            _lbFoot.Bounds = new Rectangle(m, 472, cw - m * 2, 56);
        }

        private void SetStatus(string s)
        {
            try
            {
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke((MethodInvoker)delegate { _lbStatus.Text = s; });
            }
            catch { }
        }

        private void ShowManual()
        {
            string text = "";
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(PayloadReadme))
                {
                    if (s != null)
                    {
                        using (StreamReader sr = new StreamReader(s, Encoding.UTF8)) text = sr.ReadToEnd();
                    }
                }
            }
            catch { }
            if (text.Length == 0) text = L.T("（安装包里没有找到操作说明）");
            ManualForm mf = new ManualForm(text);
            mf.ShowDialog(this);
        }

        private void StartInstall()
        {
            if (_busy) return;
            if (!_licensed)
            {
                _lbKeyStatus.ForeColor = Color.FromArgb(58, 70, 86);
                _lbKeyStatus.Text = L.T("先填授权密钥才能装哦。");
                ShowPage(1);
                return;
            }
            string dir = _tDir.Text.Trim();
            if (dir.Length == 0)
            {
                MessageBox.Show(this, L.T("请先选择安装位置。"), L.T("提示"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _busy = true;
            _btnInstall.Enabled = false;
            _btnNext.Enabled = false;
            SetStatus(L.T("正在安装…"));

            bool copyRS = _cRimSort.Checked;
            string packRoot = _packRoot;
            ThreadPool.QueueUserWorkItem(delegate(object o)
            {
                string err = "";
                bool ok = false;
                try { ok = InstallFiles(dir, copyRS, packRoot, out err); }
                catch (Exception ex) { err = ex.Message; }
                try
                {
                    if (IsHandleCreated && !IsDisposed)
                        BeginInvoke((MethodInvoker)delegate { OnInstalled(ok, dir, err); });
                }
                catch { }
            });
        }

        private bool InstallFiles(string dir, bool copyRimSort, string packRoot, out string err)
        {
            err = "";
            try
            {
                SetStatus(L.T("正在创建目录…"));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string probe = Path.Combine(dir, ".zogos_write_test");
                File.WriteAllText(probe, "t");
                File.Delete(probe);

                SetStatus(L.T("正在释放启动器…"));
                if (!SetupPayload.Extract(PayloadExe, Path.Combine(dir, (AppName + ".exe")), out err)) return false;
                string e2;
                SetStatus(L.T("正在释放操作说明…"));
                SetupPayload.Extract(PayloadReadme, Path.Combine(dir, L.T("ZOGOS使用说明.txt")), out e2);
                SetupPayload.Extract(PayloadCli, Path.Combine(dir, "zogos-cli.exe"), out e2);
                // 视频背景靠 ffmpeg 抽帧，玩家机器上不会有，必须由安装包释放；失败要留痕，别再静默吞
                try
                {
                    string toolsDir = Path.Combine(dir, "tools");
                    if (!Directory.Exists(toolsDir)) Directory.CreateDirectory(toolsDir);
                    string e3;
                    if (!SetupPayload.Extract(PayloadFFmpeg, Path.Combine(toolsDir, "ffmpeg.exe"), out e3))
                        Log.Warn(L.T("视频背景组件释放失败：") + e3);
                }
                catch (Exception ex) { Log.Warn(L.T("视频背景组件释放失败：") + ex.Message); }
                InstallWorkshopTools(dir, SetStatus);
                SetupPayload.InstallRimCrow(dir, SetStatus);

                bool strict; List<string> notes; string pid;
                int sc = PackDetector.Score(dir, out strict, out notes, out pid);
                if (strict)
                {
                    string mErr;
                    if (PackMarker.Write(dir, pid, out mErr)) SetStatus(L.T("已写入识别令牌。"));
                }

                if (copyRimSort && !PackLocator.HasRimSort(dir))
                {
                    string src = PackLocator.FindRimSortSource(dir, packRoot);
                    if (src.Length > 0)
                    {
                        SetStatus(L.T("正在复制 RimSort（比较大，请稍等一下）…"));
                        string cErr;
                        SetupPayload.CopyTree(src, dir, delegate(string msg) { SetStatus(msg); }, out cErr);
                        if (cErr != null) SetStatus(L.T("RimSort 复制时有问题：") + cErr);
                    }
                    else SetStatus(L.T("没找到 RimSort 的来源，已跳过（不影响启动器使用）。"));
                }
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        /// <summary>
        /// 释放内置创意工坊组件（Steam++ + steamcmd）：
        ///   tools\steam\steamcmd.zip         757 KB，运行期第一次下载模组时解包
        ///   tools\steam\Steam++\Steam++.exe  143 MB，这里就解开，免得用户第一次干等
        ///   tools\steam\Steam++_portable.7z  保留原件，供启动器「重新解包组件」用
        /// 实现放在 SetupPayload 里，图形安装和静默安装共用。
        /// </summary>
        private static void InstallWorkshopTools(string dir, Action<string> status)
        {
            SetupPayload.InstallWorkshopTools(dir, status);
        }

        private void OnInstalled(bool ok, string dir, string err)
        {
            _busy = false;
            _btnInstall.Enabled = true;
            _btnNext.Enabled = true;
            if (!ok)
            {
                _lbStatus.Text = L.T("安装失败：") + err;
                MessageBox.Show(this, L.T("安装失败：\r\n\r\n") + err
                    + L.T("\r\n\r\n如果是权限问题，换一个位置（比如桌面或 D 盘）再试一次。\r\n还是不行的话，把这段错误发给社区管理员～喵~ (´･ω･`)"),
                    L.T("安装失败"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            string exe = Path.Combine(dir, (AppName + ".exe"));
            int made = 0;
            if (_cDesktop.Checked)
            {
                string dp = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (CreateShortcut(Path.Combine(dp, (AppName + ".lnk")), exe, dir)) made++;
            }
            if (_cStart.Checked)
            {
                string sp = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
                if (CreateShortcut(Path.Combine(sp, (AppName + ".lnk")), exe, dir)) made++;
            }

            _lbStatus.Text = L.T("安装完成：") + dir;
            MessageBox.Show(this, (Edition.Sponsor ? L.T("安装完成啦～谢谢你支持！❤  喵~ (๑•̀ㅂ•́)و✧\r\n\r\n安装位置：\r\n") : L.T("安装完成啦～喵~  (๑•̀ㅂ•́)و✧\r\n\r\n安装位置：\r\n")) + dir
                + "\r\n\r\n" + (made > 0 ? (L.T("已经帮你建好 ") + made + L.T(" 个快捷方式。\r\n")) : "")
                + (L.T("\r\n双击桌面上的「") + AppName + L.T("」就能用啦～\r\n祝你在边缘世界玩得开心！ (=^･ω･^=)")),
                L.T("安装完成"), MessageBoxButtons.OK, MessageBoxIcon.Information);

            if (_cRun.Checked)
            {
                try
                {
                    // 安装程序是管理员权限，直接启动会让启动器也变管理员，
                    // 之后点社区/赞助会被浏览器拦一下；交给 explorer 让它以普通权限跑。
                    ShellOpen.LaunchNormal(exe);
                }
                catch { }
            }
            Close();
        }

        public static bool CreateShortcut(string lnk, string target, string workDir)
        {
            try
            {
                Type t = Type.GetTypeFromProgID("WScript.Shell");
                if (t == null) return false;
                object shell = Activator.CreateInstance(t);
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { AppName });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, new object[] { });
                Marshal.ReleaseComObject(sc);
                Marshal.ReleaseComObject(shell);
                return true;
            }
            catch { return false; }
        }
    }
}

namespace Zogos
{
    /// <summary>安装包内部资源：释放与复制</summary>
    public static class SetupPayload
    {
        public static bool Extract(string resName, string dest, out string err)
        {
            err = null;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resName))
                {
                    if (s == null) { err = L.T("安装包内部缺少资源：") + resName; return false; }
                    using (FileStream fs = new FileStream(dest, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[131072];
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                    }
                }
                return true;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        /// <summary>
        /// 解 7z 包：先用 Windows 10 1803+ 自带的 tar.exe（bsdtar 能读 7z），再退回本机 7-Zip。
        /// 都不可用就返回 false，调用方保留压缩包、下次再试。
        /// </summary>
        public static bool Extract7z(string archive, string dest, out string err)
        {
            err = null;
            try
            {
                if (string.IsNullOrEmpty(archive) || !File.Exists(archive))
                {
                    err = L.T("找不到压缩包：") + archive;
                    return false;
                }
                if (!Directory.Exists(dest)) Directory.CreateDirectory(dest);
                string target = dest.TrimEnd('\\', '/');
                if (RunQuiet("tar.exe", "-xf \"" + archive + "\" -C \"" + target + "\"", 900000)) return true;

                string[] zips = new string[] {
                    Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "7-Zip"), "7z.exe"),
                    Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "7-Zip"), "7z.exe")
                };
                for (int i = 0; i < zips.Length; i++)
                {
                    if (!File.Exists(zips[i])) continue;
                    if (RunQuiet(zips[i], "x -y -o\"" + target + "\" \"" + archive + "\"", 900000)) return true;
                }
                err = L.T("没有可用的解压器（需要 Win10 1803 以上自带的 tar.exe，或装一个 7-Zip）");
                return false;
            }
            catch (Exception ex) { err = ex.Message; return false; }
        }

        private static bool RunQuiet(string exe, string args, int timeoutMs)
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
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return false; }
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }

        /// <summary>
        /// 把两个内置组件落到 安装目录\tools\steam\ ：
        ///   steamcmd.zip          原样落盘（757 KB，运行期第一次下载模组时再解）
        ///   Steam++_portable.7z   原样落盘 + 立刻解包成 Steam++\Steam++.exe
        /// 解不开也不报错让安装失败：压缩包已经在了，启动器首次运行会自己再解一次。
        /// </summary>
        public static void InstallWorkshopTools(string dir, Action<string> status)
        {
            try
            {
                string steamDir = Path.Combine(Path.Combine(dir, "tools"), "steam");
                if (!Directory.Exists(steamDir)) Directory.CreateDirectory(steamDir);

                if (status != null) status(L.T("正在释放内置 steamcmd…"));
                string e1;
                Extract(SetupForm.PayloadSteamCmd, Path.Combine(steamDir, "steamcmd.zip"), out e1);

                if (status != null) status(L.T("正在释放内置 Steam++（43 MB 压缩包，解开 143 MB，稍等）…"));
                string arc = Path.Combine(steamDir, "Steam++_portable.7z");
                string e2;
                if (!Extract(SetupForm.PayloadSteamPP, arc, out e2))
                {
                    Log.Warn(L.T("内置 Steam++ 释放失败（安装目录里没有这个资源？）：") + e2);
                    return;
                }

                string ppDir = Path.Combine(steamDir, "Steam++");
                string ez;
                if (Extract7z(arc, ppDir, out ez) && File.Exists(Path.Combine(ppDir, "Steam++.exe")))
                {
                    if (status != null) status(L.T("内置 Steam++ 已就位。"));
                    Log.Info(L.T("内置 Steam++ 已解包到：") + ppDir);
                }
                else
                {
                    Log.Warn(L.T("安装时解包 Steam++ 失败（首次启动会自动重试）：") + ez);
                    if (status != null) status(L.T("内置 Steam++ 压缩包已就位（首次启动时自动解包）。"));
                }
            }
            catch (Exception ex)
            {
                Log.Warn(L.T("安装内置创意工坊组件时出错（不影响启动器使用）：") + ex.Message);
            }
        }

        /// <summary>
        /// 把内置 RimCrow 模组管理器落到 安装目录\RimCrow\RimCrow.exe。
        /// 压缩包内层本来就是 RimCrow\ 目录，直接解到安装目录正好对上；
        /// 启动器按「安装目录\RimCrow\RimCrow.exe」这个约定路径查找并自动填好游戏路径。
        /// </summary>
        public static void InstallRimCrow(string dir, Action<string> status)
        {
            try
            {
                string exe = Path.Combine(Path.Combine(dir, "RimCrow"), "RimCrow.exe");
                if (File.Exists(exe))
                {
                    if (status != null) status(L.T("内置 RimCrow 已存在，跳过。"));
                    return;
                }

                if (status != null) status(L.T("正在释放内置 RimCrow 模组管理器（67 MB，稍等一下）…"));
                string tmp = Path.Combine(Path.GetTempPath(), "zogos_rimcrow_" + Guid.NewGuid().ToString("N") + ".zip");
                string e;
                if (!Extract(SetupForm.PayloadRimCrow, tmp, out e))
                {
                    Log.Warn(L.T("内置 RimCrow 释放失败（安装包里没有这个资源？）：") + e);
                    return;
                }
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(tmp, dir);
                    if (File.Exists(exe))
                    {
                        Log.Info(L.T("内置 RimCrow 已解包到：") + Path.GetDirectoryName(exe));
                        if (status != null) status(L.T("内置 RimCrow 已就位。"));
                    }
                    else Log.Warn(L.T("RimCrow 解包后没找到 RimCrow.exe。"));
                }
                catch (Exception ex) { Log.Warn(L.T("解包 RimCrow 失败：") + ex.Message); }
                finally { try { File.Delete(tmp); } catch { } }
            }
            catch (Exception ex)
            {
                Log.Warn(L.T("安装内置 RimCrow 时出错（不影响启动器使用）：") + ex.Message);
            }
        }

        public static int CopyTree(string srcDir, string dstDir, Action<string> status, out string err)
        {
            err = null;
            int n = 0;
            try
            {
                if (!Directory.Exists(dstDir)) Directory.CreateDirectory(dstDir);
                string[] files = Directory.GetFiles(srcDir);
                for (int i = 0; i < files.Length; i++)
                {
                    string name = Path.GetFileName(files[i]);
                    if (status != null && (i % 20 == 0)) status(L.T("正在复制 RimSort 相关文件…（") + n + L.T(" 个）"));
                    File.Copy(files[i], Path.Combine(dstDir, name), true);
                    n++;
                }
                string[] dirs = Directory.GetDirectories(srcDir);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string sub;
                    int got = CopyTree(dirs[i], Path.Combine(dstDir, Path.GetFileName(dirs[i])), status, out sub);
                    if (sub != null) err = sub;
                    n += got;
                }
            }
            catch (Exception ex) { err = ex.Message; }
            return n;
        }
    }

    /// <summary>找整合包 / 找 RimSort</summary>
    public static class PackLocator
    {
        public static string Here()
        {
            try { return Path.GetDirectoryName(Application.ExecutablePath); } catch { return ""; }
        }

        public static string Detect()
        {
            List<string> cands = new List<string>();
            string here = Here();
            if (!string.IsNullOrEmpty(here))
            {
                cands.Add(here);
                try
                {
                    string p1 = Path.GetDirectoryName(here.TrimEnd('\\'));
                    if (!string.IsNullOrEmpty(p1))
                    {
                        cands.Add(p1);
                        foreach (string d in Directory.GetDirectories(p1)) cands.Add(d);
                    }
                }
                catch { }
            }
            try
            {
                foreach (DriveInfo dr in DriveInfo.GetDrives())
                {
                    if (!dr.IsReady) continue;
                    string r = dr.RootDirectory.FullName;
                    string[] subs = new string[] { "steamapps\\common", "Steam\\steamapps\\common", "STeam\\steamapps\\common", "SteamLibrary\\steamapps\\common", "Games\\steamapps\\common" };
                    for (int i = 0; i < subs.Length; i++)
                    {
                        string sc = Path.Combine(r, subs[i]);
                        if (!Directory.Exists(sc)) continue;
                        cands.Add(sc);
                        try { foreach (string d in Directory.GetDirectories(sc)) cands.Add(d); } catch { }
                    }
                }
            }
            catch { }

            string best = null; int bestScore = 0;
            for (int i = 0; i < cands.Count; i++)
            {
                try
                {
                    bool strict; List<string> notes; string pid;
                    int sc = PackDetector.Score(cands[i], out strict, out notes, out pid);
                    if (strict && sc > bestScore) { bestScore = sc; best = cands[i]; }
                }
                catch { }
            }
            return best == null ? "" : best;
        }

        public static string FindRimSortExe(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return "";
                string[] f = Directory.GetFiles(dir, "*rimsort*.exe");
                return (f != null && f.Length > 0) ? f[0] : "";
            }
            catch { return ""; }
        }

        public static bool HasRimSort(string dir)
        {
            return FindRimSortExe(dir).Length > 0;
        }

        /// <summary>找 RimSort 的来源目录（安装包旁边 / RimSort工具 子目录 / 已检测到的整合包）</summary>
        public static string FindRimSortSource(string target, string packRoot)
        {
            List<string> cands = new List<string>();
            string here = Here();
            if (!string.IsNullOrEmpty(here))
            {
                cands.Add(here);
                cands.Add(Path.Combine(here, L.T("RimSort工具")));
                cands.Add(Path.Combine(here, "rimsort"));
                try
                {
                    string p1 = Path.GetDirectoryName(here.TrimEnd('\\'));
                    if (!string.IsNullOrEmpty(p1)) cands.Add(p1);
                }
                catch { }
            }
            if (!string.IsNullOrEmpty(packRoot)) cands.Add(packRoot);
            try
            {
                if (!string.IsNullOrEmpty(target))
                {
                    string tp = Path.GetDirectoryName(target.TrimEnd('\\'));
                    if (!string.IsNullOrEmpty(tp)) cands.Add(tp);
                }
            }
            catch { }

            for (int i = 0; i < cands.Count; i++)
            {
                string d = cands[i];
                if (string.IsNullOrEmpty(d)) continue;
                if (string.Equals(d, target, StringComparison.OrdinalIgnoreCase)) continue;
                if (HasRimSort(d)) return d;
            }
            return "";
        }
    }

    /// <summary>操作说明窗口</summary>
    public class ManualForm : Form
    {
        public ManualForm(string text)
        {
            Text = L.T("操作说明 - ") + SetupForm.AppName;
            ClientSize = new Size(700, 580);
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(420, 320);
            Font = Fonts.F(9f);
            BackColor = Pal.White;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            TextBox t = new TextBox();
            t.Multiline = true;
            t.ReadOnly = true;
            t.ScrollBars = ScrollBars.Both;
            t.WordWrap = true;
            t.BorderStyle = BorderStyle.None;
            t.Font = Fonts.F(9f);
            t.BackColor = Pal.White;
            t.ForeColor = Pal.TextMain;
            t.Dock = DockStyle.Fill;
            t.Text = text;
            Controls.Add(t);
        }
    }
}

namespace Zogos
{
    public static class SetupMain
    {
        [STAThread]
        public static void Main(string[] args)
        {
            string dir = null;
            bool silent = false;
            string key = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--dir" && i + 1 < args.Length) dir = args[++i];
                else if (args[i] == "--selftest" && i + 1 < args.Length) { SelfTest(args[++i]); return; }
                else if (args[i] == "--silent") silent = true;
                else if (args[i] == "--key" && i + 1 < args.Length) key = args[++i];
                else if (args[i] == "--page" && i + 1 < args.Length) { int pg; if (int.TryParse(args[i + 1], out pg)) SetupForm.StartPage = pg; i++; }
            }
            if (silent)
            {
                // 静默安装也要密钥：--key 或本机已激活的 license.dat
                if (key == null || !Gate.Verify(key)) key = Gate.Load();
                if (string.IsNullOrEmpty(key)) Environment.Exit(3);
                Gate.Save(key);
                Environment.Exit(SilentInstall(dir == null ? SetupForm.DefaultDir() : dir));
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }

        public static void SelfTest(string dir)
        {
            try { SelfTestCore(dir); }
            catch (Exception ex)
            {
                try { File.AppendAllText(Path.Combine(dir, "trace.txt"), "FATAL: " + ex.ToString() + Environment.NewLine); } catch { }
            }
        }

        private static void SelfTestCore(string dir)
        {
            try { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            SetupForm f = new SetupForm();
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(0, 0);
            f.Show();
            Application.DoEvents();
            System.Threading.Thread.Sleep(1200);
            Application.DoEvents();
            MethodInfo mi = typeof(SetupForm).GetMethod("ShowPage", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int p = 0; p < 3; p++)
            {
                try
                {
                    if (mi != null) mi.Invoke(f, new object[] { p });
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(600);
                    Application.DoEvents();
                    using (Bitmap b = new Bitmap(f.Width, f.Height))
                    {
                        f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                        b.Save(Path.Combine(dir, "setup_page" + p + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception ex) { File.AppendAllText(Path.Combine(dir, "trace.txt"), "page " + p + " : " + ex.Message + Environment.NewLine); }
            }
            // 密钥页：填一把有效密钥，再看一眼观感
            try
            {
                if (mi != null) mi.Invoke(f, new object[] { 1 });
                object fld = typeof(SetupForm).GetField("_fKey", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);
                fld.GetType().GetProperty("Value").SetValue(fld, Gate.MasterKey, null);
                Application.DoEvents();
                System.Threading.Thread.Sleep(500);
                Application.DoEvents();
                using (Bitmap b = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                    b.Save(Path.Combine(dir, "setup_page1_filled.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch (Exception ex) { try { File.AppendAllText(Path.Combine(dir, "trace.txt"), "filled: " + ex.Message + Environment.NewLine); } catch { } }
            // 再渲染一次引导页，用于验证动画是否在动
            try
            {
                if (mi != null) mi.Invoke(f, new object[] { 0 });
                System.Threading.Thread.Sleep(2200);
                Application.DoEvents();
                using (Bitmap b = new Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(b, new Rectangle(0, 0, f.Width, f.Height));
                    b.Save(Path.Combine(dir, "setup_page0_later.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
            }
            catch { }
            try { f.Close(); } catch { }
        }

        private static int SilentInstall(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string err;
                if (!SetupPayload.Extract(SetupForm.PayloadExe, Path.Combine(dir, SetupForm.AppName + ".exe"), out err)) return 1;
                SetupPayload.Extract(SetupForm.PayloadReadme, Path.Combine(dir, L.T("ZOGOS使用说明.txt")), out err);
                SetupPayload.Extract(SetupForm.PayloadCli, Path.Combine(dir, "zogos-cli.exe"), out err);
                {
                    string toolsDir = Path.Combine(dir, "tools");
                    if (!Directory.Exists(toolsDir)) Directory.CreateDirectory(toolsDir);
                    string ee;
                    if (!SetupPayload.Extract(SetupForm.PayloadFFmpeg, Path.Combine(toolsDir, "ffmpeg.exe"), out ee))
                        Log.Warn(L.T("视频背景组件释放失败：") + ee);
                }
                SetupPayload.InstallWorkshopTools(dir, null);
                bool strict; List<string> notes; string pid;
                PackDetector.Score(dir, out strict, out notes, out pid);
                if (strict) { string me; PackMarker.Write(dir, pid, out me); }
                return 0;
            }
            catch { return 2; }
        }
    }
}
