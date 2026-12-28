using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  二源通道 · 整合包定制铺（二级界面）
    //  视觉：深空当铺 —— 星野背景 + 木质招牌 + 黄铜柜台 + 纸质订单
    //  头像挂在柜台右侧，署名「社区开发者·A1酱」
    // =====================================================================

    public class CustomOrderForm : Form
    {
        public const string OwnerMail = "modulus001@163.com";
        public const int CostUses = 4;

        private Settings _st;
        private PackContext _ctx;

        private Panel _paper;          // 订单纸
        private Rectangle _avatarRect;  // A1酱头像相框（同样直接画在主窗体上）
        private Rectangle _bubbleRect;  // A1酱气泡（直接画在主窗体上，避免透明控件闪烁）
        private string[] _tips;
        private int _tipIdx;
        private int _tipHold;
        private float _tipAlpha = 1f;
        private bool _tipFading;
        private Timer _tipTimer;
        private List<Image> _avFrames = new List<Image>();
        private List<int> _avDelay = new List<int>();
        private int _avFrame;
        private Timer _avTimer;
        private Timer _swipeTimer;
        private float _swipeT;
        private int _swipeUses;
        private Panel _swipe;
        private ZVideoWall _swipeWall;        // 刷卡动画视频（Zogos.Swipe.mp4）；没有就退回老的 GDI 动画
        private bool _swipeUseVideo;
        private System.Diagnostics.Stopwatch _swipeWatch;
        private const float SwipeVideoMs = 4070f;   // 视频时长 4.07 秒
        private Image _cardImg;
        private Label _lbPaperTitle, _lbPaperSub, _lbAvatarName, _lbUses, _lbStatus, _lbNotice;
        private TextBox _tTheme, _tKeep, _tAvoid, _tLang, _tScale, _tPre, _tOther;
        private ZButton _btnPublish, _btnBack;

        private static readonly Color Paper = Color.FromArgb(242, 231, 206);
        private static readonly Color Ink = Color.FromArgb(58, 44, 28);
        private static readonly Color InkSub = Color.FromArgb(118, 96, 66);
        private static readonly Color Brass = Color.FromArgb(206, 168, 92);
        private static readonly Color Wood1 = Color.FromArgb(58, 36, 22);
        private static readonly Color Wood2 = Color.FromArgb(34, 20, 12);
        private static readonly Color Neon = Color.FromArgb(96, 214, 226);
        private static readonly Color PinkInk = Color.FromArgb(216, 62, 132);
        private static readonly Color PinkDeep = Color.FromArgb(176, 40, 104);
        private static string _brushFamily;

        // 毛笔字：优先行楷，退到隶书 / 新魏 / 楷体，最后雅黑
        private static Font Brush(float size)
        {
            if (_brushFamily == null)
            {
                string[] cand = new string[] { "华文行楷", "STXingkai", "方正行楷简体", "隶书", "LiSu",
                    "华文新魏", "STXinwei", "楷体", "KaiTi", "Microsoft YaHei" };
                List<string> have = new List<string>();
                try
                {
                    using (InstalledFontCollection ifc = new InstalledFontCollection())
                        foreach (FontFamily ff in ifc.Families) have.Add(ff.Name);
                }
                catch { }
                _brushFamily = "Microsoft YaHei";
                for (int i = 0; i < cand.Length; i++)
                    if (have.Contains(cand[i])) { _brushFamily = cand[i]; break; }
            }
            return new Font(_brushFamily, size, FontStyle.Regular, GraphicsUnit.Point);
        }

        private List<PointF> _stars = new List<PointF>();
        private List<float> _starSize = new List<float>();

        public bool Embedded;

        public CustomOrderForm(Settings st, PackContext ctx)
        {
            _st = st; _ctx = ctx;
            Text = L.T("整合包定制服务");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1080, 760);
            MinimumSize = new Size(940, 660);
            BackColor = Color.FromArgb(4, 6, 14);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Zogos.A1Avatar.jpg");
                if (s != null) LoadAvatarFrames(s);
            }
            catch { }
            MakeStars();

            // ── 订单纸 ──
            _paper = new Panel();
            _paper.AutoScroll = true;
            _paper.BackColor = Paper;
            _paper.Paint += PaintPaper;
            Controls.Add(_paper);

            _lbPaperTitle = new Label();
            _lbPaperTitle.Text = L.T("整 合 包 定 制 委 托 单");
            _lbPaperTitle.Font = Fonts.B(13f);
            _lbPaperTitle.ForeColor = Ink;
            _paper.Controls.Add(_lbPaperTitle);

            _lbPaperSub = new Label();
            _lbPaperSub.Text = L.T("【想要什么 · 填完发回给我】");
            _lbPaperSub.Font = Fonts.F(9.5f);
            _lbPaperSub.ForeColor = Color.FromArgb(150, 42, 42);
            _paper.Controls.Add(_lbPaperSub);

            int y = 74;
            AddFixed(_paper, ref y, L.T("1) 游戏版本"), L.T("固定 1.7"));
            _tTheme = AddField(_paper, ref y, L.T("2) 想玩什么主题"), L.T("机械军团 / 种族 / 载具与飞船 / 工业 / 恐怖 Anomaly / 种田 / 其他："), 28);
            _tKeep = AddField(_paper, ref y, L.T("3) 必留（写玩法、物品或模组名都行，我来找）"), L.T("例如：RimHUD、某把枪、某种玩法循环"), 44);
            _tAvoid = AddField(_paper, ref y, L.T("4) 绝对不要的类型"), L.T("如：二次元种族 / CE（战斗扩展）/ 性能优化 / 其他："), 44);
            _tLang = AddField(_paper, ref y, L.T("5) 语言"), L.T("中文优先 / 英文可接受"), 28);
            _tScale = AddField(_paper, ref y, L.T("6) 规模"), L.T("小（≤100）/ 中（200-300）/ 大（400+）"), 28);
            _tPre = AddField(_paper, ref y, L.T("7) 能不能接受额外前置（Harmony / HugsLib / VE 框架）"), L.T("能 / 只限必要的"), 28);
            _tOther = AddField(_paper, ref y, L.T("8) 其他要求"), L.T("随便写，看不懂我会来问你"), 44);

            _lbNotice = new Label();
            _lbNotice.Font = Fonts.F(8.5f);
            _lbNotice.ForeColor = InkSub;
            _lbNotice.Text = L.T("—— 说明 ——\r\n")
                + L.T("· 第 4 条我直接按类别剔除；第 3 条强制保留；第 2、6 条决定我按哪一批模组给你组。\r\n")
                + L.T("· 不清楚某个类型包含什么，直接问我，我发该类别的示例清单。");
            _paper.Controls.Add(_lbNotice);
            _noticeY = y + 6;

            // ── 头像（挂在柜台右侧，直接画在主窗体上随 GIF 逐帧刷新） ──
            _lbAvatarName = new Label();
            _lbAvatarName.Text = L.T("社区开发者·A1酱");
            _lbAvatarName.Font = Fonts.B(10f);
            _lbAvatarName.ForeColor = Brass;
            _lbAvatarName.TextAlign = ContentAlignment.MiddleCenter;
            _lbAvatarName.BackColor = Color.FromArgb(12, 10, 8);
            Controls.Add(_lbAvatarName);

            // 气泡：A1酱的招呼语，轮着说（画在主窗体上，不做成透明控件，避免高频重绘闪烁）
            _tips = new string[] {
                L.T("欢迎光临\n二源整合包\n定制窗口～"),
                L.T("填不准也没事，\n第 8 条随便写\n两句就行，\n我读得懂人话。"),
                L.T("开一单 4 点耐久，\n签到满 7 天\n返一张仿制卡。"),
                L.T("第 4 条写了\n「绝对不要」的，\n我一个都不塞。"),
                L.T("小包（≤100）\n调得很稳；\n大包（400+）\n多熬两晚。"),
                L.T("第 3 条写模组名、\n写玩法都行，\n找不到我来问你。"),
                L.T("盖章发出后，\n我会顺着邮件\n找你确认细节。"),
                L.T("委托我接了！\n能不能做好……\n另说，期待吧～")
            };
            _tipTimer = new Timer();
            _tipTimer.Interval = 40;
            _tipTimer.Tick += delegate(object s, EventArgs e) { TipTick(); };
            _tipTimer.Start();

            // 头像动图播放器
            _avTimer = new Timer();
            _avTimer.Interval = 100;
            _avTimer.Tick += delegate(object s, EventArgs e) { NextAvatarFrame(); };
            if (_avFrames.Count > 1)
            {
                _avTimer.Interval = Math.Max(40, _avDelay[0]);
                _avTimer.Start();
            }

            // 刷卡动画层（默隐）
            try
            {
                Stream cs2 = Assembly.GetExecutingAssembly().GetManifestResourceStream("Zogos.GateCard.png");
                if (cs2 != null) _cardImg = Image.FromStream(cs2);
            }
            catch { }
            _swipe = new Panel();
            _swipe.BackColor = Color.FromArgb(6, 8, 18);
            _swipe.Visible = false;
            _swipe.Paint += PaintSwipe;
            Controls.Add(_swipe);
            _swipeTimer = new Timer();
            _swipeTimer.Interval = 30;
            _swipeTimer.Tick += delegate(object s, EventArgs e) { SwipeTick(); };

            _lbUses = new Label();
            _lbUses.Font = Fonts.B(9f);
            _lbUses.ForeColor = Color.FromArgb(226, 196, 132);
            _lbUses.BackColor = Color.Transparent;
            Controls.Add(_lbUses);

            _btnPublish = new ZButton();
            _btnPublish.Text = L.T("盖 章 发 出 · 消耗 ") + CostUses + L.T(" 耐久");
            _btnPublish.SetFont(Fonts.B(10f));
            _btnPublish.BackNormal = Color.FromArgb(122, 34, 34);
            _btnPublish.BackHover = Color.FromArgb(148, 46, 46);
            _btnPublish.BackDown = Color.FromArgb(96, 24, 24);
            _btnPublish.TextColor = Color.FromArgb(246, 222, 170);
            _btnPublish.BorderColor = Brass;
            _btnPublish.Click += delegate(object s, EventArgs e) { Publish(); };
            Controls.Add(_btnPublish);

            _btnBack = new ZButton();
            _btnBack.Text = L.T("‹ 返回门厅");
            _btnBack.SetFont(Fonts.B(9f));
            _btnBack.BackNormal = Color.FromArgb(42, 30, 20);
            _btnBack.BackHover = Color.FromArgb(60, 44, 30);
            _btnBack.BackDown = Color.FromArgb(32, 22, 14);
            _btnBack.TextColor = Color.FromArgb(226, 196, 132);
            _btnBack.BorderColor = Color.FromArgb(96, 74, 44);
            Controls.Add(_btnBack);

            _lbStatus = new Label();
            _lbStatus.Font = Fonts.B(9f);
            _lbStatus.ForeColor = Color.FromArgb(250, 238, 214);
            _lbStatus.BackColor = Color.Transparent;
            _lbStatus.AutoEllipsis = true;
            Controls.Add(_lbStatus);

            Resize += delegate(object s, EventArgs e) { LayoutAll(); };
            Shown += delegate(object s, EventArgs e)
            {
                LayoutAll();
                RefreshUses();
                // 仅用于截图自检：ZOGOS_SWIPE=1 演示刷卡动画；=hold 停在中段定格
                string sw = Environment.GetEnvironmentVariable("ZOGOS_SWIPE");
                if (sw == "1")
                {
                    _swipeDemo = true;
                    StartSwipe(CostUses);
                }
                else if (sw == "hold")
                {
                    _swipeUses = CostUses;
                    _swipeT = 0.60f;
                    _swipe.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
                    _swipe.Visible = true;
                    _swipe.BringToFront();
                    _swipe.Invalidate();
                }
            };
        }

        private Panel _dummyUnused;   // 保留字段占位，避免误删
        private int _noticeY;

        // 头像：把 GIF 的所有帧解出来，自己按帧延时播放（GDI+ 不会自动播动画）
        private void LoadAvatarFrames(Stream s)
        {
            Image img = Image.FromStream(s);
            FrameDimension fd = null;
            int n = 1;
            try
            {
                if (img.FrameDimensionsList != null && img.FrameDimensionsList.Length > 0)
                {
                    fd = new FrameDimension(img.FrameDimensionsList[0]);
                    n = img.GetFrameCount(fd);
                }
            }
            catch { n = 1; }

            try
            {
                for (int i = 0; i < n; i++)
                {
                    if (fd != null) img.SelectActiveFrame(fd, i);
                    Bitmap bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppArgb);
                    using (Graphics gg = Graphics.FromImage(bmp)) gg.DrawImageUnscaled(img, 0, 0);
                    _avFrames.Add(bmp);
                }
                PropertyItem delay = null;
                foreach (PropertyItem pi in img.PropertyItems)
                    if (pi.Id == 0x5100) { delay = pi; break; }
                for (int i = 0; i < _avFrames.Count; i++)
                {
                    int d = 8;
                    if (delay != null && delay.Len >= (i + 1) * 4)
                    {
                        d = BitConverter.ToInt32(delay.Value, i * 4);
                        if (d <= 0) d = 8;
                    }
                    _avDelay.Add(d * 10);
                }
            }
            catch { }
            if (_avFrames.Count == 0) { _avFrames.Add(img); _avDelay.Add(100); }
        }

        private void NextAvatarFrame()
        {
            if (_avFrames.Count <= 1) { _avTimer.Stop(); return; }
            _avFrame = (_avFrame + 1) % _avFrames.Count;
            _avTimer.Interval = Math.Max(40, _avDelay[_avFrame]);
            if (_avatarRect.Width > 0) Invalidate(_avatarRect);
        }

        private void MakeStars()
        {
            Random r = new Random(20261223);
            for (int i = 0; i < 160; i++)
            {
                _stars.Add(new PointF((float)(r.NextDouble() * 1600), (float)(r.NextDouble() * 1000)));
                _starSize.Add((float)(0.6 + r.NextDouble() * 1.6));
            }
        }

        // ── 背景：星野 + 货架 + 柜台 ────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = ClientSize.Width, h = ClientSize.Height;

            // 深空底
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                Color.FromArgb(10, 12, 30), Color.FromArgb(3, 4, 10), 90f))
                g.FillRectangle(bg, 0, 0, w, h);

            // 星点
            for (int i = 0; i < _stars.Count; i++)
            {
                float x = _stars[i].X % w, y = _stars[i].Y % h;
                int a = 60 + (i * 37) % 120;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(a, 220, 232, 255)))
                    g.FillEllipse(b, x, y, _starSize[i], _starSize[i]);
            }

            // 远处的货架剪影（当铺货架）
            int shelfTop = 150;
            for (int s = 0; s < 3; s++)
            {
                int sy = shelfTop + s * 120;
                using (Pen p = new Pen(Color.FromArgb(46, 92, 74, 48), 3f))
                    g.DrawLine(p, 0, sy, w, sy);
                for (int j = 0; j < 26; j++)
                {
                    int jx = (j * 61 + s * 17) % w;
                    int jh = 26 + (j * 13 + s * 7) % 34;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(30, 120, 96, 58)))
                        g.FillRectangle(b, jx, sy - jh, 18, jh);
                    using (SolidBrush b2 = new SolidBrush(Color.FromArgb(18, 120, 214, 226)))
                        g.FillRectangle(b2, jx + 3, sy - jh + 6, 12, 4);
                }
            }

            // 柜台：桌面板 + 前脸 + 黄铜条
            int counterTop = h - 104;
            Rectangle top = new Rectangle(0, counterTop, w, 14);
            using (LinearGradientBrush tb = new LinearGradientBrush(top, Color.FromArgb(92, 62, 38), Color.FromArgb(52, 32, 18), 90f))
                g.FillRectangle(tb, top);
            Rectangle front = new Rectangle(0, counterTop + 14, w, h - counterTop - 14);
            using (LinearGradientBrush fb = new LinearGradientBrush(front, Wood1, Wood2, 90f))
                g.FillRectangle(fb, front);
            using (Pen p = new Pen(Color.FromArgb(150, Brass), 2f))
                g.DrawLine(p, 0, counterTop + 13, w, counterTop + 13);
            // 木纹
            for (int i = 0; i < 7; i++)
            {
                int yy = front.Top + 18 + i * 12;
                using (Pen p = new Pen(Color.FromArgb(26, 0, 0, 0), 1f))
                    g.DrawLine(p, 0, yy, w, yy);
            }
            // 铆钉
            for (int i = 0; i < 12; i++)
            {
                int rx = 30 + i * (w - 60) / 11;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(170, Brass)))
                    g.FillEllipse(b, rx, counterTop + 18, 5, 5);
            }

            // 招牌：木质横匾，两根链条吊着
            int signW = Math.Min(520, w - 320), signH = 58;
            int signX = (w - signW) / 2, signY = 12;
            for (int c = 0; c < 2; c++)
            {
                int cx = signX + (c == 0 ? 44 : signW - 44);
                using (Pen p = new Pen(Color.FromArgb(140, Brass), 1.6f))
                    g.DrawLine(p, cx, 0, cx, signY);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(170, Brass)))
                    g.FillEllipse(b, cx - 3, signY - 4, 6, 6);
            }
            Rectangle sr = new Rectangle(signX, signY, signW, signH);
            using (LinearGradientBrush sb = new LinearGradientBrush(sr, Color.FromArgb(78, 50, 30), Color.FromArgb(38, 22, 14), 90f))
                g.FillRectangle(sb, sr);
            using (Pen p = new Pen(Color.FromArgb(190, Brass), 2f)) g.DrawRectangle(p, sr);
            using (Pen p = new Pen(Color.FromArgb(90, Brass), 1f)) g.DrawRectangle(p, sr.X + 4, sr.Y + 4, sr.Width - 9, sr.Height - 9);
            using (Font f = Fonts.B(16f))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.DrawString(L.T("整合包定制服务"), f, new SolidBrush(Color.FromArgb(246, 222, 170)), sr, sf);
            }
            using (Font f = Fonts.F(7.5f))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                g.DrawString("DEEP SPACE PAWN · 二源通道", f, new SolidBrush(Color.FromArgb(170, 200, 176, 120)),
                    new RectangleF(sr.X, sr.Bottom - 18, sr.Width, 14), sf);
            }

            // A1酱的气泡画在这里（不用透明控件，避免每帧重绘闪烁）
            if (_avatarRect.Width > 0) PaintAvatar(g, _avatarRect);
            if (_bubbleRect.Width > 0) PaintBubble(g, _bubbleRect);
        }

        private void PaintPaper(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _paper.Width, h = _paper.Height;

            // 纸张纹理：淡淡的横线 + 边缘做旧
            using (Pen p = new Pen(Color.FromArgb(26, 120, 96, 66), 1f))
                for (int y = 70; y < h; y += 26) g.DrawLine(p, 10, y, w - 10, y);

            // 顶部撕口
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, 120, 96, 66)))
                for (int x = 0; x < w; x += 16)
                    g.FillEllipse(b, x, -8, 9, 14);

            // 右上角红印章（盖章感，不压住填写区）
            Rectangle seal = new Rectangle(w - 122, 16, 88, 88);
            if (seal.Width > 40)
            {
                using (Pen p = new Pen(Color.FromArgb(120, 158, 46, 46), 3f))
                {
                    g.DrawEllipse(p, seal);
                    g.DrawEllipse(p, seal.X + 7, seal.Y + 7, seal.Width - 14, seal.Height - 14);
                }
                using (Font f = Fonts.B(15f))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(L.T("A1"), f, new SolidBrush(Color.FromArgb(150, 158, 46, 46)), seal, sf);
                }
            }

            // 分隔线
            using (Pen p = new Pen(Color.FromArgb(120, 120, 96, 66), 1.2f))
            {
                g.DrawLine(p, 20, 66, w - 20, 66);
                g.DrawLine(p, 20, _noticeY - 8, w - 20, _noticeY - 8);
            }
        }

        private void PaintAvatar(Graphics g, Rectangle r)
        {
            int w = r.Width, h = r.Height;
            GraphicsState gs = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 吊绳 + 挂钩
            using (Pen p = new Pen(Color.FromArgb(150, Brass), 1.6f))
            {
                g.DrawLine(p, w / 2, 0, w / 2, 18);
                g.DrawEllipse(p, w / 2 - 4, 2, 8, 8);
            }

            // 光晕
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(2, 14, w - 4, h - 18);
                using (PathGradientBrush pb = new PathGradientBrush(gp))
                {
                    pb.CenterColor = Color.FromArgb(46, Neon);
                    pb.SurroundColors = new Color[] { Color.FromArgb(0, Neon) };
                    g.FillPath(pb, gp);
                }
            }

            Rectangle img = new Rectangle(10, 22, w - 20, h - 32);
            // 相框内先铺暗底，再按原比例居中放入（不拉伸）
            using (SolidBrush b = new SolidBrush(Color.FromArgb(18, 16, 22))) g.FillRectangle(b, img);
            if (_avFrames.Count > 0)
            {
                Image cur = _avFrames[_avFrame % _avFrames.Count];
                float sw = cur.Width, sh = cur.Height;
                float sc = Math.Min((float)img.Width / sw, (float)img.Height / sh);
                int dw = Math.Max(1, (int)(sw * sc)), dh = Math.Max(1, (int)(sh * sc));
                Rectangle dest = new Rectangle(img.X + (img.Width - dw) / 2, img.Y + (img.Height - dh) / 2, dw, dh);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(cur, dest);
            }
            using (Pen p = new Pen(Brass, 3f)) g.DrawRectangle(p, img);
            using (Pen p = new Pen(Color.FromArgb(120, 0, 0, 0), 1f))
                g.DrawRectangle(p, img.X + 4, img.Y + 4, img.Width - 9, img.Height - 9);
            g.Restore(gs);
        }

        private void TipTick()
        {
            _tipHold++;
            if (!_tipFading)
            {
                // 停留约 5 秒后开始淡出
                if (_tipHold > 125 && _tipAlpha > 0.15f) _tipAlpha -= 0.12f;
                else if (_tipHold > 125) { _tipFading = true; _tipIdx = (_tipIdx + 1) % _tips.Length; }
            }
            else
            {
                _tipAlpha += 0.09f;
                if (_tipAlpha >= 1f) { _tipAlpha = 1f; _tipFading = false; _tipHold = 0; }
            }
            if (_bubbleRect.Width > 0) Invalidate(_bubbleRect);
        }

        private void PaintBubble(Graphics g, Rectangle r)
        {
            int w = r.Width, h = r.Height;
            if (w < 40 || h < 30) return;
            GraphicsState gs = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            int a = (int)(232 * _tipAlpha);
            Color fill = Color.FromArgb(a, 250, 244, 228);
            Color edge = Color.FromArgb((int)(200 * _tipAlpha), Brass);

            Rectangle box = new Rectangle(0, 16, w - 1, h - 17);
            int rad = 12;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(box.X, box.Y, rad * 2, rad * 2, 180, 90);
                path.AddArc(box.Right - rad * 2, box.Y, rad * 2, rad * 2, 270, 90);
                path.AddArc(box.Right - rad * 2, box.Bottom - rad * 2, rad * 2, rad * 2, 0, 90);
                path.AddArc(box.X, box.Bottom - rad * 2, rad * 2, rad * 2, 90, 90);
                path.CloseFigure();
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen p = new Pen(edge, 1.4f)) g.DrawPath(p, path);
            }
            // 朝上的小尾巴（指着上面的 A1酱）
            Point[] tail = new Point[] {
                new Point(w / 2 - 9, box.Y + 1),
                new Point(w / 2, 1),
                new Point(w / 2 + 9, box.Y + 1) };
            using (SolidBrush b = new SolidBrush(fill)) g.FillPolygon(b, tail);
            using (Pen p = new Pen(edge, 1.4f))
            {
                g.DrawLine(p, tail[0].X, tail[0].Y + 2, tail[1].X, tail[1].Y);
                g.DrawLine(p, tail[1].X, tail[1].Y, tail[2].X, tail[2].Y + 2);
            }
            // 尾巴根部的缺口补两笔，避免出现横线
            using (SolidBrush b = new SolidBrush(fill))
                g.FillRectangle(b, w / 2 - 8, box.Y - 1, 16, 3);

            // 抬头 + 正文（毛笔字 · 粉色）
            using (Font fc = Brush(9.5f))
            {
                using (SolidBrush bc = new SolidBrush(Color.FromArgb((int)(220 * _tipAlpha), PinkDeep)))
                    g.DrawString(L.T("A1酱"), fc, bc, new RectangleF(15, 22, w - 30, 22));
            }
            using (Font f = Brush(14f))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Near;
                sf.LineAlignment = StringAlignment.Near;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb((int)(246 * _tipAlpha), PinkInk)))
                    g.DrawString(_tips[_tipIdx], f, tb,
                        new RectangleF(15, 46, w - 28, box.Bottom - 52), sf);
            }
            g.Restore(gs);
        }

        private void AddFixed(Panel box, ref int y, string label, string value)
        {
            Label l = new Label();
            l.Text = label;
            l.Font = Fonts.B(9f);
            l.ForeColor = Ink;
            l.BackColor = Paper;
            l.Bounds = new Rectangle(22, y, box.Width - 44, 20);
            box.Controls.Add(l);

            Label v = new Label();
            v.Text = value;
            v.Font = Fonts.F(9f);
            v.ForeColor = Color.FromArgb(150, 42, 42);
            v.BackColor = Paper;
            v.Bounds = new Rectangle(22, y + 19, box.Width - 44, 22);
            box.Controls.Add(v);
            y += 44;
        }

        private TextBox AddField(Panel box, ref int y, string label, string hint, int hh)
        {
            Label l = new Label();
            l.Text = label;
            l.Font = Fonts.B(9f);
            l.ForeColor = Ink;
            l.BackColor = Paper;
            l.Bounds = new Rectangle(22, y, box.Width - 44, 20);
            box.Controls.Add(l);

            TextBox t = new TextBox();
            t.Font = Fonts.F(9f);
            t.BorderStyle = BorderStyle.FixedSingle;
            t.BackColor = Color.FromArgb(250, 244, 228);
            t.ForeColor = Ink;
            t.Multiline = hh > 32;
            t.Bounds = new Rectangle(22, y + 21, box.Width - 44, hh);
            box.Controls.Add(t);
            y += 21 + hh + 12;
            Placeholder(t, hint);
            return t;
        }

        private void Placeholder(TextBox t, string hint)
        {
            t.ForeColor = InkSub;
            t.Text = hint;
            t.Tag = hint;
            t.GotFocus += delegate(object s, EventArgs e)
            {
                if (t.Tag != null && Convert.ToString(t.Tag) == t.Text) { t.Text = ""; t.ForeColor = Ink; }
            };
            t.LostFocus += delegate(object s, EventArgs e)
            {
                if (t.Text.Trim().Length == 0) { t.Text = hint; t.ForeColor = InkSub; }
            };
        }

        private string Val(TextBox t)
        {
            if (t == null) return "";
            string v = t.Text == null ? "" : t.Text.Trim();
            if (t.Tag != null && Convert.ToString(t.Tag) == v) return "";
            return v;
        }

        private void LayoutAll()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            int counterTop = h - 104;

            int rightCol = 270;
            int paperX = 30, paperW = w - paperX - rightCol - 26;
            int paperY = 82, paperH = counterTop - paperY - 14;
            _paper.Bounds = new Rectangle(paperX, paperY, paperW, paperH);
            _paper.AutoScrollMinSize = new Size(paperW - 20, _noticeY + 150);

            int inner = _paper.ClientSize.Width;
            _lbPaperTitle.Bounds = new Rectangle(22, 16, inner - 44, 30);
            _lbPaperSub.Bounds = new Rectangle(22, 44, inner - 44, 20);
            _lbNotice.Bounds = new Rectangle(22, _noticeY, inner - 44, 66);

            _avatarRect = new Rectangle(w - rightCol, paperY, rightCol - 34, 210);
            _lbAvatarName.Bounds = new Rectangle(w - rightCol, paperY + 214, rightCol - 34, 24);
            // 气泡挂在头像下方，尾巴朝上指向 A1酱（直接画在主窗体上）
            int bubbleH = Math.Min(142, counterTop - (paperY + 330) - 8);
            if (bubbleH < 120) bubbleH = 120;
            _bubbleRect = new Rectangle(w - rightCol - 10, paperY + 250, rightCol - 24, bubbleH);
            if (_swipe != null) _swipe.Bounds = new Rectangle(0, 0, w, h);

            _lbUses.Bounds = new Rectangle(30, counterTop + 26, 420, 24);
            _btnPublish.Bounds = new Rectangle(30, counterTop + 54, 330, 40);
            _lbStatus.Bounds = new Rectangle(374, counterTop + 60, w - 640, 26);
            _btnBack.Bounds = new Rectangle(w - 140, counterTop + 58, 110, 30);

            // 纸内控件宽度跟随
            foreach (Control c in _paper.Controls)
            {
                if (c == _lbPaperTitle || c == _lbPaperSub || c == _lbNotice) continue;
                if (c is TextBox || c is Label) c.Width = inner - 44;
            }
        }

        private void RefreshUses()
        {
            _lbUses.Text = SecondGate.CardLabel() + L.T("　·　") + SecondGate.UsesLabel()
                + L.T("　·　开一单 ") + CostUses + L.T(" 点");
        }

        private static GraphicsPath Round(Rectangle r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        private static GraphicsPath RoundF(RectangleF r, int rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = rad * 2f;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ── 刷卡动画 ────────────────────────────────────────
        private string _pendingMail, _pendingBody, _pendingSubject;
        private bool _swipeDemo;

        /// <summary>把内嵌的刷卡动画视频（Zogos.Swipe.mp4）落到缓存目录，返回文件路径；没有资源返回 null。</summary>
        private string MaterializeSwipeVideo()
        {
            try
            {
                string path = Path.Combine(ZVideoWall.CacheRoot, "swipe.mp4");
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Zogos.Swipe.mp4"))
                {
                    if (s == null) return null;
                    long need = s.Length;
                    if (File.Exists(path) && new FileInfo(path).Length == need) return path;
                    using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                    }
                }
                return path;
            }
            catch { return null; }
        }

        private void StartSwipe(int uses)
        {
            _swipeUses = uses;
            _swipeT = 0f;
            _swipe.Bounds = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            _swipe.Visible = true;
            _swipe.BringToFront();

            // 有内嵌的刷卡动画视频就播视频；没有（或没 ffmpeg）就退回老的 GDI 逐帧动画
            _swipeUseVideo = false;
            try
            {
                if (_swipeWall != null) { try { _swipeWall.Dispose(); } catch { } _swipeWall = null; }
                string mp4 = MaterializeSwipeVideo();
                if (mp4 != null)
                {
                    ZVideoWall wall = new ZVideoWall(mp4, Path.Combine(ZVideoWall.CacheRoot, "swipecache"));
                    wall.Host = _swipe;
                    wall.SetFrameSize(_swipe.Width, _swipe.Height);
                    wall.Advanced += delegate(object s, EventArgs e) { try { if (_swipe.Visible) _swipe.Invalidate(); } catch { } };
                    wall.Start();
                    _swipeWall = wall;
                    _swipeUseVideo = true;
                }
            }
            catch { _swipeUseVideo = false; }

            _swipeWatch = System.Diagnostics.Stopwatch.StartNew();
            _swipeTimer.Start();
        }

        private void SwipeTick()
        {
            if (_swipeUseVideo)
            {
                // 视频版：进度按真实时间走（片子 4.07 秒）
                double ms = _swipeWatch == null ? 0 : _swipeWatch.Elapsed.TotalMilliseconds;
                _swipeT = (float)(ms / SwipeVideoMs);
                if (_swipeT > 1f) _swipeT = 1f;
            }
            else
            {
                _swipeT += 0.019f;
            }
            if (_swipeT < 1f) { _swipe.Invalidate(); return; }

            _swipeT = 1f;
            _swipeTimer.Stop();
            _swipe.Visible = false;
            try { if (_swipeWall != null) { _swipeWall.Dispose(); _swipeWall = null; } } catch { }
            _swipeUseVideo = false;
            RefreshUses();
            _lbStatus.Text = L.T("委托单已盖章送出。");
            if (_swipeDemo) { _swipeDemo = false; return; }

            // ── 直发：编译时带上了发信凭据就走 SMTP（成功才扣耐久） ──
            if (OrderMail.Configured)
            {
                string sendErr = null;
                Cursor prevCursor = null;
                try { prevCursor = Cursor; Cursor = Cursors.WaitCursor; } catch { }
                bool ok = OrderMail.Send(_pendingSubject, _pendingBody, out sendErr);
                try { Cursor = prevCursor; } catch { }
                if (ok)
                {
                    string ce;
                    SecondGate.TryConsumeN(CostUses, out ce);
                    RefreshUses();
                    try { Log.Info(L.T("定制订单已直发到 A1 邮箱，消耗 ") + CostUses + L.T(" 点耐久")); } catch { }
                    MessageBox.Show(this, L.T("A1酱已经收到您的委托单了！\r\n\r\n")
                        + L.T("当然，能不能做好就是另外一回事了，期待吧！\r\n")
                        + L.T("或许……应该能办到吧（A1酱有空就会开工，耐心等啦～）\r\n\r\n")
                        + L.T("订单已经直接发到 A1 的邮箱（") + OwnerMail + L.T("），不用你再动手。"),
                        L.T("整合包定制服务"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try { Log.Warn(L.T("定制订单直发失败（未扣耐久）：") + sendErr); } catch { }
                MessageBox.Show(this, L.T("订单没发出去：") + sendErr
                    + L.T("\r\n\r\n这次没有扣钥匙卡耐久。\r\n下面这份内容可以手动复制发到 ") + OwnerMail + L.T("：\r\n\r\n") + _pendingBody,
                    L.T("整合包定制服务"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // ── 没带发信凭据的构建：走系统邮件客户端（mailto）兜底 ──
            string fail = null;
            try { ShellOpen.Url(_pendingMail); }
            catch (Exception ex) { fail = ex.Message; }

            if (fail != null)
            {
                MessageBox.Show(this, L.T("打不开邮箱客户端：") + fail
                    + L.T("\r\n\r\n这次没有扣钥匙卡耐久。\r\n下面这份内容你可以手动复制发到 ") + OwnerMail + L.T("：\r\n\r\n") + _pendingBody,
                    L.T("整合包定制服务"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            string ce2;
            SecondGate.TryConsumeN(CostUses, out ce2);
            RefreshUses();
            MessageBox.Show(this, L.T("A1酱已经承接您的委托了！\r\n\r\n")
                + L.T("当然，能不能做好就是另外一回事了，期待吧！\r\n")
                + L.T("或许……应该能办到吧（A1酱有空就会开工，耐心等啦～）\r\n\r\n")
                + L.T("提醒一句：邮件已经在你的邮箱客户端里打开了，记得点一下「发送」。"),
                L.T("整合包定制服务"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void PaintSwipe(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int w = _swipe.Width, h = _swipe.Height;
            if (w < 80 || h < 80) return;
            float p = _swipeT;

            bool video = _swipeUseVideo && _swipeWall != null;
            bool hasFrame = video && _swipeWall.Current != null;
            if (hasFrame)
            {
                // 整屏铺视频帧（等比铺满裁切）；文字、进度条仍由 GDI 叠在上面
                try { _swipeWall.Draw(g, new Rectangle(0, 0, w, h), 1f, 255); } catch { }
                using (LinearGradientBrush tb = new LinearGradientBrush(new Rectangle(0, 0, w, 118),
                    Color.FromArgb(165, 4, 8, 16), Color.FromArgb(0, 4, 8, 16), 90f))
                    g.FillRectangle(tb, 0, 0, w, 118);
                using (LinearGradientBrush bb = new LinearGradientBrush(new Rectangle(0, h - 150, w, 150),
                    Color.FromArgb(0, 4, 8, 16), Color.FromArgb(205, 4, 8, 16), 90f))
                    g.FillRectangle(bb, 0, h - 150, w, 150);
            }
            else
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                    Color.FromArgb(12, 16, 30), Color.FromArgb(3, 4, 9), 90f))
                    g.FillRectangle(bg, 0, 0, w, h);

                for (int i = 0; i < _stars.Count; i++)
                {
                    int px = (int)(_stars[i].X * w / 1600f), py = (int)(_stars[i].Y * h / 1000f);
                    int al = 40 + (int)(_starSize[i] * 55);
                    using (SolidBrush sb = new SolidBrush(Color.FromArgb(Math.Min(190, al), 150, 205, 235)))
                        g.FillEllipse(sb, px, py, _starSize[i], _starSize[i]);
                }
            }

            using (Font ft = Brush(19f))
            using (StringFormat ct = new StringFormat())
            {
                ct.Alignment = StringAlignment.Center;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(206, 168, 92)))
                    g.DrawString(L.T("二 源 通 道 · 钥 匙 卡"), ft, b, new RectangleF(0, hasFrame ? 30 : h / 2 - 172, w, 40), ct);
            }

            // 版面锚点（视频模式与 GDI 模式共用）
            int slotW = Math.Min(560, w - 160);
            int slotH = 168;
            int sx = (w - slotW) / 2, sy = h / 2 - 56;
            float cw = 150f, ch = 238f;
            float holdX = sx + (slotW - cw) / 2f;
            float cy = sy + slotH / 2f - ch / 2f;

            if (!video)
            {
            // 读卡槽
            Rectangle slot = new Rectangle(sx, sy, slotW, slotH);
            using (GraphicsPath sp = Round(slot, 20))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(slot,
                    Color.FromArgb(34, 26, 18), Color.FromArgb(11, 9, 7), 90f)) g.FillPath(b, sp);
                using (Pen pen = new Pen(Color.FromArgb(198, 160, 88), 2f)) g.DrawPath(pen, sp);
            }
            // 内腔（卡从这里穿过）
            int cavY = sy + slotH / 2 - 4;
            Rectangle cav = new Rectangle(sx + 22, cavY, slotW - 44, 10);
            using (GraphicsPath cp = Round(cav, 5))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(3, 4, 8))) g.FillPath(b, cp);
                using (Pen pen = new Pen(Color.FromArgb(70, 198, 160, 88), 1f)) g.DrawPath(pen, cp);
            }
            // 槽上的指示灯
            for (int i = 0; i < 5; i++)
            {
                int lx = sx + 30 + i * 14;
                bool on = ((int)(p * 18f) + i) % 5 < 2;
                using (SolidBrush b = new SolidBrush(on ? Color.FromArgb(235, 120, 220, 235) : Color.FromArgb(50, 90, 130, 140)))
                    g.FillEllipse(b, lx, sy + 18, 6, 6);
            }

            // 卡片位置
            float startX = sx - cw - 40f;
            float outX = sx + slotW + 50f;
            float cx;
            if (p < 0.42f) cx = startX + (holdX - startX) * (p / 0.42f);
            else if (p < 0.74f) cx = holdX;
            else cx = holdX + (outX - holdX) * ((p - 0.74f) / 0.26f);

            RectangleF card = new RectangleF(cx, cy, cw, ch);
            if (p >= 0.42f && p < 0.80f)
            {
                using (SolidBrush gl = new SolidBrush(Color.FromArgb(50, 232, 96, 176)))
                    g.FillEllipse(gl, card.X - 34, card.Y - 20, cw + 68, ch + 40);
            }
            using (GraphicsPath cp2 = RoundF(card, 14))
            {
                g.SetClip(cp2);
                if (_cardImg != null) g.DrawImage(_cardImg, card);
                else
                {
                    using (LinearGradientBrush b = new LinearGradientBrush(card,
                        Color.FromArgb(24, 20, 44), Color.FromArgb(8, 8, 18), 55f)) g.FillRectangle(b, card);
                }
                // 玻璃反光
                using (LinearGradientBrush gl2 = new LinearGradientBrush(card,
                    Color.FromArgb(60, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 30f))
                    g.FillRectangle(gl2, card);
                g.ResetClip();
                using (Pen pen = new Pen(Color.FromArgb(220, 246, 128, 196), 1.8f)) g.DrawPath(pen, cp2);
            }

            // 扫描光带
            if (p >= 0.42f && p < 0.74f)
            {
                float q = (p - 0.42f) / 0.32f;
                float bx = card.X + cw * q;
                using (LinearGradientBrush sb = new LinearGradientBrush(
                    new Rectangle((int)bx - 12, (int)card.Y, 24, (int)ch),
                    Color.FromArgb(0, 120, 240, 255), Color.FromArgb(215, 120, 240, 255), 0f))
                {
                    sb.SetBlendTriangularShape(0f, 1f);
                    g.FillRectangle(sb, bx - 12, card.Y, 24, ch);
                }
            }
            }   // end if (!video)：视频模式不再画读卡槽/卡片/扫描光带

            // 阶段文案
            string tip;
            if (p < 0.42f) tip = L.T("请将钥匙卡贴近读卡区…");
            else if (p < 0.74f) tip = L.T("读取中… 校验耐久");
            else if (p < 0.88f) tip = L.T("读卡成功 · 扣 ") + _swipeUses + L.T(" 点耐久");
            else tip = L.T("委托单已盖章，正在交给 A1酱…");
            using (Font ft = Brush(15f))
            using (StringFormat ct = new StringFormat())
            {
                ct.Alignment = StringAlignment.Center;
                Color tc = p >= 0.74f ? PinkInk : Color.FromArgb(238, 228, 206);
                using (SolidBrush b = new SolidBrush(tc))
                    g.DrawString(tip, ft, b, new RectangleF(0, sy + slotH + 40, w, 34), ct);
            }

            // 耐久浮动字
            if (p >= 0.74f)
            {
                float q = Math.Min(1f, (p - 0.74f) / 0.26f);
                int al = (int)(240 * (1f - q * q));
                using (Font ft = Brush(20f))
                using (StringFormat ct = new StringFormat())
                {
                    ct.Alignment = StringAlignment.Center;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(al, PinkInk)))
                        g.DrawString(L.T("-") + _swipeUses + L.T(" 耐久"), ft, b,
                            new RectangleF(holdX - 120, cy - 62 - q * 26, cw + 240, 40), ct);
                }
            }

            // 进度条
            int barW = Math.Min(420, w - 200);
            Rectangle bar = new Rectangle((w - barW) / 2, sy + slotH + 96, barW, 6);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(46, 60, 52, 40))) g.FillRectangle(b, bar);
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(bar.X, bar.Y, Math.Max(2, (int)(barW * p)), bar.Height),
                Color.FromArgb(232, 96, 176), Color.FromArgb(120, 232, 240), 0f))
                g.FillRectangle(b, bar.X, bar.Y, Math.Max(2, (int)(barW * p)), bar.Height);
        }

        private void Publish()
        {
            string theme = Val(_tTheme);
            if (theme.Length == 0)
            {
                MessageBox.Show(this, L.T("第 2 条「想玩什么主题」至少写一个方向，我才有得下手。"), L.T("还差一点"),
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                _tTheme.Focus();
                return;
            }
            string keep = Val(_tKeep), avoid = Val(_tAvoid), lang = Val(_tLang);
            string scale = Val(_tScale), pre = Val(_tPre), other = Val(_tOther);

            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.T("【整合包定制需求】"));
            sb.AppendLine(L.T("1) 游戏版本：固定 1.7"));
            sb.AppendLine(L.T("2) 想玩什么主题：") + theme);
            sb.AppendLine(L.T("3) 必留：") + (keep.Length == 0 ? L.T("（未填）") : keep));
            sb.AppendLine(L.T("4) 绝对不要的类型：") + (avoid.Length == 0 ? L.T("（未填）") : avoid));
            sb.AppendLine(L.T("5) 语言：") + (lang.Length == 0 ? L.T("中文优先") : lang));
            sb.AppendLine(L.T("6) 规模：") + (scale.Length == 0 ? L.T("（未填）") : scale));
            sb.AppendLine(L.T("7) 能不能接受额外前置：") + (pre.Length == 0 ? L.T("（未填）") : pre));
            sb.AppendLine(L.T("8) 其他要求：") + (other.Length == 0 ? L.T("（未填）") : other));
            sb.AppendLine();
            sb.AppendLine(L.T("—— 来自启动器 · 二源通道定制铺"));
            string body = sb.ToString();

            if (MessageBox.Show(this, L.T("盖章后会把这份委托单发到 ") + OwnerMail
                + L.T("，并消耗 ") + CostUses + L.T(" 点钥匙卡耐久。\r\n\r\n继续吗？"),
                L.T("整合包定制服务"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;

            string err;
            if (!SecondGate.State.IsPermanent && SecondGate.State.Uses < CostUses)
            {
                SecondGate.TryConsumeN(CostUses, out err);
                MessageBox.Show(this, err, L.T("钥匙卡"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            // 耐久在发出去的瞬间才扣（见 SwipeTick）——发送失败不扣
            RefreshUses();
            _lbStatus.Text = L.T("刷卡中…");

            string subject = L.T("整合包定制需求 · ") + theme;
            _pendingMail = "mailto:" + OwnerMail
                + "?subject=" + Uri.EscapeDataString(subject)
                + "&body=" + Uri.EscapeDataString(body);
            _pendingSubject = subject;
            _pendingBody = body;
            StartSwipe(CostUses);
        }
    }
}
