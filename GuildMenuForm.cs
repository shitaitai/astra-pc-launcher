using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  冒险者工会 · 今日菜单（点菜菜单风格）
    //  —— 一张摆在酒馆桌上的羊皮纸菜单："今日菜单" + 每份整合包 = 一道菜：
    //     左边小印章图标，菜名 + 点线（……） + 价格（压缩包大小）+ 红「点单」章，
    //     下面一行小字写本体版本 / MOD 数 / 简介。
    //  —— 打开时"拿起菜单"过渡：从桌面斜躺、缩小、半透明 → 缓动抬起到正位。
    //  —— 数据来自二源社区仓库 packs.json；点「点单」= 下极简包交给主窗安装。
    // =====================================================================

    public class GuildMenuForm : Form
    {
        private Settings _st;
        private PackContext _ctx;

        // 背景（酒馆桌面）
        private Image _bg;
        private Bitmap _bgCache;
        private Size _bgSize;

        // 数据
        private List<PackItem> _items = new List<PackItem>();
        private List<Image> _covers = new List<Image>();
        private bool _busy;
        private string _statusText = "";
        private bool _statusWarn;
        private string _updatedAt = "";

        // 版式
        private int _sheetX, _sheetY, _sheetW, _sheetH;
        private int _listTop, _listH, _listX, _listW;
        private Rectangle _refreshRect;
        private int _scroll, _maxScroll;
        private const int RowH = 88;

        // 交互
        private int _hotRow = -1;
        private bool _hotRefresh;

        // 菜单纸缓存
        private Bitmap _sheetBmp;
        private bool _sheetDirty = true;

        // "拿起菜单"过渡
        private float _introT = 1f;
        private bool _intro;
        private Timer _anim;

        private static readonly Color Ink = Color.FromArgb(58, 42, 24);
        private static readonly Color InkSub = Color.FromArgb(126, 102, 70);
        private static readonly Color InkFaint = Color.FromArgb(158, 136, 104);
        private static readonly Color Paper1 = Color.FromArgb(250, 243, 226);
        private static readonly Color Paper2 = Color.FromArgb(238, 224, 194);
        private static readonly Color LineBrown = Color.FromArgb(126, 98, 58);
        private static readonly Color StampRed = Color.FromArgb(158, 54, 42);
        private static readonly Color StampRedHot = Color.FromArgb(190, 72, 52);
        private static readonly Color CreamTx = Color.FromArgb(246, 236, 214);

        private static readonly Font FName = Fonts.B(12.8f);
        private static readonly Font FInfo = Fonts.F(8.4f);
        private static readonly Font FDesc = Fonts.F(8.7f);
        private static readonly Font FPrice = Fonts.B(11.8f);
        private static readonly Font FTiny = Fonts.F(7.8f);
        private static readonly Font FRole = Fonts.F(8.8f);
        private static readonly Font FSub = Fonts.F(8.8f);
        private static readonly Font FNotice = Fonts.F(8.2f);
        private static readonly Font FBtn = Fonts.B(9.4f);
        private static readonly Font FStatus = Fonts.F(8.6f);
        private static readonly Font FEmpty = Fonts.B(11f);
        private static readonly Font FHead = Fonts.B(9.4f);
        private static string _brushFamily;
        private static Font _fTitle;

        private static Font BrushTitle()
        {
            if (_fTitle == null)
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
                _fTitle = new Font(_brushFamily, 25f, FontStyle.Regular, GraphicsUnit.Point);
            }
            return _fTitle;
        }

        /// <summary>极简包下完：交给 GateForm → 主窗走安装流程。</summary>
        public event EventHandler ZipReady;
        public string ReadyZipPath = "";
        /// <summary>菜单载入完成（整合包个数）。</summary>
        public event Action<int> CountChanged;
        /// <summary>点某一行：翻开这道菜的专属详情页（完整简介）。</summary>
        public event Action<PackItem, Image> DetailRequested;
        /// <summary>从详情页发起点单。</summary>
        public void OrderItem(PackItem item) { OnRowChosen(item); }
        /// <summary>当前列表里的第 i 项（详情页切上/下一道用）。</summary>
        public List<PackItem> Items { get { return _items; } }
        public Image CoverOf(int i) { return (i >= 0 && i < _covers.Count) ? _covers[i] : null; }

        public GuildMenuForm(Settings st, PackContext ctx)
        {
            _st = st; _ctx = ctx;
            Text = L.T("今日菜单 · 星环委托所");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1100, 720);
            MinimumSize = new Size(880, 560);
            BackColor = Color.FromArgb(12, 9, 7);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            _bg = GuildData.LoadResImage("Zogos.MenuStar.png");

            Resize += delegate(object s, EventArgs e) { _sheetDirty = true; Invalidate(); };
            Shown += delegate(object s, EventArgs e) { StartIntro(); };
            Load += delegate(object s, EventArgs e) { LayoutSheet(); Reload(true); };
        }

        // ── "拿起菜单"过渡 ──────────────────────────────────────
        private void StartIntro()
        {
            _introT = 0f;
            _intro = true;
            if (_anim == null)
            {
                _anim = new Timer();
                _anim.Interval = 16;
                _anim.Tick += delegate(object s, EventArgs e)
                {
                    _introT += 16f / 460f;
                    if (_introT >= 1f)
                    {
                        _introT = 1f;
                        _intro = false;
                        try { _anim.Stop(); } catch { }
                    }
                    Invalidate();
                };
            }
            try { _anim.Start(); } catch { }
        }

        private static float EaseOutCubic(float t)
        {
            if (t <= 0f) return 0f;
            if (t >= 1f) return 1f;
            float u = 1f - t;
            return 1f - u * u * u;
        }

        protected override void OnPaintBackground(PaintEventArgs e) { /* 全在 OnPaint 里画 */ }

        // ── 尺寸/版式 ───────────────────────────────────────────
        private void LayoutSheet()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 300 || h < 260) return;
            _sheetW = Math.Min(w - 72, 900);
            if (_sheetW < 300) _sheetW = Math.Max(200, w - 32);
            _sheetX = (w - _sheetW) / 2;
            _sheetY = 24;
            _sheetH = h - 24 - 60;
            if (_sheetH < 200) _sheetH = Math.Max(120, h - 40);
            int padX = 46;
            _listX = _sheetX + padX - 6;
            _listW = _sheetW - (padX - 6) * 2;
            _listTop = _sheetY + 106;
            _listH = Math.Max(60, _sheetY + _sheetH - 66 - _listTop);
            _refreshRect = new Rectangle(_sheetX + _sheetW - padX - 64, _sheetY + 18, 64, 24);
            int total = _items.Count * RowH;
            _maxScroll = Math.Max(0, total - _listH);
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            if (_scroll < 0) _scroll = 0;
            _sheetDirty = true;
        }

        private void EnsureBg(int w, int h)
        {
            if (_bgCache != null && _bgSize.Width == w && _bgSize.Height == h) return;
            if (_bgCache != null) { try { _bgCache.Dispose(); } catch { } _bgCache = null; }
            _bgCache = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(_bgCache))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(12, 9, 7));
                if (_bg != null)
                {
                    float sc = Math.Max((float)w / _bg.Width, (float)h / _bg.Height);
                    int dw = Math.Max(1, (int)(_bg.Width * sc));
                    int dh = Math.Max(1, (int)(_bg.Height * sc));
                    g.DrawImage(_bg, new Rectangle((w - dw) / 2, (h - dh) / 2, dw, dh));
                }
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(150, 8, 6, 5)))
                    g.FillRectangle(dim, 0, 0, w, h);
                using (LinearGradientBrush tg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), 140),
                    Color.FromArgb(120, 4, 3, 3), Color.FromArgb(0, 4, 3, 3), 90f))
                    g.FillRectangle(tg, 0, 0, w, 140);
            }
            _bgSize = new Size(w, h);
        }

        // ── 鼠标 ───────────────────────────────────────────────
        /// <summary>第 i 行「点单」红章的客户区矩形（sheet 位图坐标 → 窗口坐标）。</summary>
        private Rectangle OrderBtnClientRect(int i)
        {
            int ry = 16 + _listTop - _sheetY + i * RowH - _scroll;
            int right = ROW_RIGHT();
            Rectangle btn = new Rectangle(right - 62, ry + 28, 62, 30);
            return new Rectangle(btn.X - 16 + _sheetX, btn.Y - 16 + _sheetY, btn.Width, btn.Height);
        }

        private int HitRow(Point p)
        {
            if (p.X < _listX || p.X > _listX + _listW) return -1;
            if (p.Y < _listTop || p.Y > _listTop + _listH) return -1;
            int y = p.Y - _listTop + _scroll;
            int i = y / RowH;
            if (i < 0 || i >= _items.Count) return -1;
            return i;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hr = HitRow(e.Location);
            bool hf = _refreshRect.Contains(e.Location);
            if (hr != _hotRow || hf != _hotRefresh)
            {
                _hotRow = hr; _hotRefresh = hf;
                _sheetDirty = true;
                Cursor = (hr >= 0 || hf) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hotRow != -1 || _hotRefresh)
            {
                _hotRow = -1; _hotRefresh = false; _sheetDirty = true;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            try { Focus(); } catch { }
            if (e.Button != MouseButtons.Left) return;
            if (_refreshRect.Contains(e.Location))
            {
                if (!_busy) Reload(true);
                return;
            }
            int hr = HitRow(e.Location);
            if (hr >= 0 && hr < _items.Count)
            {
                if (OrderBtnClientRect(hr).Contains(e.Location)) OnRowChosen(_items[hr]);
                else if (DetailRequested != null) DetailRequested(_items[hr], hr < _covers.Count ? _covers[hr] : null);
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0) return;
            int step = e.Delta > 0 ? 66 : -66;
            int ns = _scroll - step;
            if (ns < 0) ns = 0;
            if (ns > _maxScroll) ns = _maxScroll;
            if (ns != _scroll) { _scroll = ns; _sheetDirty = true; Invalidate(); }
        }

        // ── 绘制主帧 ───────────────────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                int w = ClientSize.Width, h = ClientSize.Height;
                if (w < 300 || h < 260) return;
                if (_sheetW <= 0) LayoutSheet();
                EnsureBg(w, h);
                Graphics g = e.Graphics;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(_bgCache, 0, 0, w, h);

                if (_sheetBmp == null || _sheetDirty) BuildSheet();
                if (_sheetBmp == null) return;

                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.AntiAlias;

                if (_intro && _introT < 1f)
                {
                    // "拿起菜单"：从桌面上斜躺、缩小、半透明 → 缓动抬起摆正
                    float e2 = EaseOutCubic(_introT);
                    GraphicsState st = g.Save();
                    float cx = _sheetX + _sheetW / 2f, cy = _sheetY + _sheetH / 2f;
                    g.TranslateTransform(cx, cy + (1f - e2) * 96f);
                    g.RotateTransform((1f - e2) * 7.5f);
                    float sc = 0.84f + 0.16f * e2;
                    g.ScaleTransform(sc, sc);
                    g.TranslateTransform(-cx, -cy);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ColorMatrix cm = new ColorMatrix();
                        cm.Matrix33 = 0.25f + 0.75f * e2;
                        ia.SetColorMatrix(cm);
                        g.DrawImage(_sheetBmp, new Rectangle(_sheetX - 16, _sheetY - 16, _sheetW + 32, _sheetH + 32),
                            0, 0, _sheetBmp.Width, _sheetBmp.Height, GraphicsUnit.Pixel, ia);
                    }
                    g.Restore(st);
                }
                else
                {
                    g.DrawImage(_sheetBmp, _sheetX - 16, _sheetY - 16);
                }

                // 状态 / 提示（画在菜单纸下面那条暗边上）
                PaintStatus(g, w, h);
            }
            catch { }
        }

        private void PaintStatus(Graphics g, int w, int h)
        {
            if (string.IsNullOrEmpty(_statusText)) return;
            Color c = _statusWarn ? Color.FromArgb(255, 204, 130) : Color.FromArgb(220, 208, 182);
            TextRenderer.DrawText(g, _statusText, FStatus, new Rectangle(_sheetX + 4, _sheetY + _sheetH + 18, Math.Max(120, _sheetW - 140), 22),
                c, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // ── 菜单纸位图 ─────────────────────────────────────────
        private void BuildSheet()
        {
            _sheetDirty = false;
            if (_sheetW < 100 || _sheetH < 100) return;
            int bw = _sheetW + 32, bh = _sheetH + 32;
            Bitmap bmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                Rectangle paper = new Rectangle(16, 16, _sheetW, _sheetH);
                // 投影 + 纸
                using (GraphicsPath sp = Draw.Round(new Rectangle(paper.X + 3, paper.Y + 6, paper.Width, paper.Height), 10))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                    g.FillPath(sb, sp);
                using (GraphicsPath pp = Draw.Round(paper, 10))
                using (LinearGradientBrush pb = new LinearGradientBrush(paper, Paper1, Paper2, 90f))
                    g.FillPath(pb, pp);
                using (GraphicsPath pp = Draw.Round(paper, 10))
                using (Pen pen = new Pen(Color.FromArgb(255, 112, 86, 48), 2.2f))
                    g.DrawPath(pen, pp);
                Rectangle inner = Rectangle.Inflate(paper, -7, -7);
                using (GraphicsPath ip = Draw.Round(inner, 7))
                using (Pen pen2 = new Pen(Color.FromArgb(150, 178, 146, 98), 1.1f))
                    g.DrawPath(pen2, ip);

                int padX = 46;
                // 左上角小字 + 右上角「刷新」小钮
                using (SolidBrush b = new SolidBrush(InkSub))
                    g.DrawString(L.T("星 环 委 托 所"), FHead, b, new RectangleF(paper.X + padX, paper.Y + 22, 200, 20));
                {
                    Rectangle rb = new Rectangle(_refreshRect.X - _sheetX + 16, _refreshRect.Y - _sheetY + 16, _refreshRect.Width, _refreshRect.Height);
                    using (GraphicsPath rp = Draw.Round(rb, 6))
                    using (SolidBrush rbg = new SolidBrush(_hotRefresh ? Color.FromArgb(190, 110, 84, 48) : Color.FromArgb(20, 110, 84, 48)))
                        g.FillPath(rbg, rp);
                    using (GraphicsPath rp = Draw.Round(rb, 6))
                    using (Pen rpn = new Pen(Color.FromArgb(200, 110, 84, 48), 1.1f))
                        g.DrawPath(rpn, rp);
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush rbTx = new SolidBrush(_hotRefresh ? CreamTx : Ink))
                            g.DrawString(L.T("刷 新"), FSub, rbTx, rb, sf);
                    }
                }
                // 标题
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush b = new SolidBrush(Ink))
                        g.DrawString(L.T("今 日 菜 单"), BrushTitle(), b, new RectangleF(paper.X, paper.Y + 14, paper.Width, 46), sf);
                }
                // 副标题
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    string sub = _busy ? L.T("· 正在翻菜单… ·")
                        : (_items.Count == 0 ? L.T("· 今日还没有上新 ·") : (L.T("· 今日供应 ") + _items.Count + L.T(" 道 · A1酱 已上架 ·")));
                    using (SolidBrush b = new SolidBrush(InkSub))
                        g.DrawString(sub, FSub, b, new RectangleF(paper.X, paper.Y + 60, paper.Width, 20), sf);
                }
                // 分隔线 + 中央菱形
                int dy = paper.Y + 88;       // 对应窗口坐标 _sheetY + 88
                int lx1 = paper.X + padX, lx2 = paper.Right - padX;
                using (Pen pen = new Pen(Color.FromArgb(170, 110, 84, 48), 1.2f))
                {
                    g.DrawLine(pen, lx1, dy, lx2 - 16, dy);
                    g.DrawLine(pen, lx2 - 8, dy, lx2, dy);
                    g.DrawLine(pen, lx1, dy, lx1 + 8, dy);
                }
                int cx = paper.X + paper.Width / 2;
                PointF[] dm = new PointF[] { new PointF(cx, dy - 5), new PointF(cx + 6, dy), new PointF(cx, dy + 5), new PointF(cx - 6, dy) };
                using (SolidBrush db = new SolidBrush(StampRed)) g.FillPolygon(db, dm);

                // 列表区裁剪
                Rectangle listClip = new Rectangle(16 + _listX - _sheetX, 16 + _listTop - _sheetY, _listW, _listH);
                g.SetClip(listClip, CombineMode.Intersect);
                if (_busy)
                {
                    using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush b = new SolidBrush(InkSub)) g.DrawString(L.T("正 在 翻 菜 单 …"), FEmpty, b, listClip, sf); }
                }
                else if (_items.Count == 0)
                {
                    using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush b = new SolidBrush(InkSub)) g.DrawString(L.T("菜单还是空的：点右上角「刷新」再翻翻"), FEmpty, b, listClip, sf); }
                }
                else
                {
                    for (int i = 0; i < _items.Count; i++)
                    {
                        int ry = 16 + _listTop - _sheetY + i * RowH - _scroll;
                        PaintRow(g, _items[i], i, 16 + _listX - _sheetX, listClip.Left, ry, ROW_RIGHT());
                    }
                }
                g.ResetClip();

                // 滚动条
                if (_maxScroll > 0)
                {
                    int total = _items.Count * RowH;
                    int trackX = 16 + _sheetX - _sheetX + _sheetW - 22;
                    int trackY = 16 + _listTop - _sheetY;
                    int trackH = _listH;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(40, 110, 84, 48))) g.FillRectangle(tb, trackX, trackY, 4, trackH);
                    int thumbH = Math.Max(24, trackH * _listH / Math.Max(1, total));
                    int thumbY = trackY + (int)((trackH - thumbH) * (_scroll / (double)Math.Max(1, _maxScroll)));
                    using (SolidBrush thb = new SolidBrush(Color.FromArgb(170, 110, 84, 48))) g.FillRectangle(thb, trackX - 1, thumbY, 6, thumbH);
                }

                // 页脚须知
                int fy = paper.Y + _sheetH - 60;
                using (Pen pen = new Pen(Color.FromArgb(120, 150, 120, 80), 1f))
                    g.DrawLine(pen, paper.X + padX, fy, paper.Right - padX, fy);
                using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center; sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush b = new SolidBrush(InkSub))
                    {
                        g.DrawString(L.T("— 点单须知：极简包不含游戏本体，请先备好本体、或先导入对应版本的整合包 —"), FNotice, b,
                            new RectangleF(paper.X + padX, fy + 4, paper.Width - padX * 2, 20), sf);
                        g.DrawString(L.T("— 菜单由 A1酱 上架；定制委托提交后，请等 A1酱 完成委托并上架到菜单，再来这里点单 —"), FNotice, b,
                            new RectangleF(paper.X + padX, fy + 22, paper.Width - padX * 2, 19), sf);
                        g.DrawString(L.T("— 点一行即可翻开详情页看完整简介；点右侧红章「点单」才领取极简包 —"), FNotice, b,
                            new RectangleF(paper.X + padX, fy + 40, paper.Width - padX * 2, 19), sf);
                    }
                }
            }
            if (_sheetBmp != null) { try { _sheetBmp.Dispose(); } catch { } }
            _sheetBmp = bmp;
        }

        private int ROW_RIGHT()
        {
            // 返回该行在 sheet 位图坐标下的右边界（16 边距 + 纸宽 - padX）
            return 16 + _sheetW - 46;
        }

        /// <summary>画一道菜（一行）。x0 = 行左边界（sheet 位图坐标）；ry = 行顶部（sheet 位图坐标）。</summary>
        private void PaintRow(Graphics g, PackItem it, int i, int x0, int clipLeft, int ry, int right)
        {
            bool hot = (_hotRow == i) && !_busy;
            Rectangle rowR = new Rectangle(x0, ry + 2, right - x0 + 10, RowH - 6);
            if (hot)
            {
                using (GraphicsPath hp = Draw.Round(rowR, 8))
                using (SolidBrush hb = new SolidBrush(Color.FromArgb(34, 148, 104, 44)))
                    g.FillPath(hb, hp);
                using (SolidBrush hb2 = new SolidBrush(Color.FromArgb(200, StampRed))) g.FillRectangle(hb2, x0 + 2, ry + 14, 3, RowH - 32);
            }

            // 图标（小印章）
            int isz = 60;
            Rectangle ic = new Rectangle(x0 + 10, ry + 13, isz, isz);
            Image cover = i < _covers.Count ? _covers[i] : null;
            using (GraphicsPath ip = Draw.Round(ic, 6))
            {
                GraphicsState st = g.Save();
                g.SetClip(ip, CombineMode.Intersect);
                if (cover != null)
                {
                    float sc = Math.Max((float)ic.Width / cover.Width, (float)ic.Height / cover.Height);
                    int dw = Math.Max(1, (int)(cover.Width * sc)), dh = Math.Max(1, (int)(cover.Height * sc));
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(cover, new Rectangle(ic.X + (ic.Width - dw) / 2, ic.Y + (ic.Height - dh) / 2, dw, dh));
                }
                else
                {
                    using (LinearGradientBrush ph = new LinearGradientBrush(ic, Color.FromArgb(140, 106, 64), Color.FromArgb(74, 54, 32), 60f))
                        g.FillRectangle(ph, ic);
                    string nm = it == null || it.Name == null ? "" : it.Name;
                    string ini = nm.Length == 0 ? "?" : nm.Substring(0, Math.Min(1, nm.Length));
                    using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(210, 248, 226, 178))) g.DrawString(ini, Fonts.B(20f), tb, ic, sf); }
                }
                g.Restore(st);
            }
            using (GraphicsPath ip2 = Draw.Round(ic, 6))
            using (Pen ipn = new Pen(Color.FromArgb(230, 96, 70, 40), 1.4f))
                g.DrawPath(ipn, ip2);

            int tx = ic.Right + 14;
            int btnW = 62, btnH = 30;
            Rectangle btn = new Rectangle(right - btnW, ry + 28, btnW, btnH);
            int priceRight = btn.Left - 12;

            string name = it == null ? "" : it.Name;
            string zs = it == null || string.IsNullOrEmpty(it.ZipSize) ? L.T("未知") : it.ZipSize;
            // 菜名 + 点线 + 价格
            float nameW;
            using (StringFormat nsf = new StringFormat()) { nsf.Trimming = StringTrimming.EllipsisCharacter; nsf.FormatFlags = StringFormatFlags.NoWrap;
                SizeF ns = g.MeasureString(name, FName, new SizeF(Math.Max(80, priceRight - tx - 110), 24), nsf);
                nameW = Math.Min(ns.Width, Math.Max(80, priceRight - tx - 110));
                using (SolidBrush nb = new SolidBrush(Ink))
                    g.DrawString(name, FName, nb, new RectangleF(tx, ry + 8, Math.Max(80, priceRight - tx - 110), 24), nsf);
            }
            using (StringFormat psf = new StringFormat()) { psf.Alignment = StringAlignment.Far; psf.LineAlignment = StringAlignment.Center; psf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush pb = new SolidBrush(Ink))
                    g.DrawString(zs, FPrice, pb, new RectangleF(priceRight - 110, ry + 8, 110, 22), psf);
            }
            int dotFrom = tx + (int)nameW + 8;
            int dotTo = priceRight - 106;
            if (dotTo > dotFrom + 6)
            {
                using (SolidBrush db = new SolidBrush(Color.FromArgb(150, 130, 104, 70)))
                    for (int dx = dotFrom; dx < dotTo; dx += 6) g.FillEllipse(db, dx, ry + 18, 2, 2);
            }

            // 第二行：本体版本 / MOD 数
            string ver = it == null || string.IsNullOrEmpty(it.GameVersion) ? L.T("未知") : it.GameVersion;
            string mods = it == null || string.IsNullOrEmpty(it.ModCount) ? "—" : it.ModCount;
            using (StringFormat sf = new StringFormat()) { sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush b2 = new SolidBrush(InkSub))
                    g.DrawString(L.T("本体版本 ") + ver + L.T("　·　MOD ") + mods + L.T(" 个"), FInfo, b2,
                        new RectangleF(tx, ry + 34, Math.Max(100, right - tx - 80), 18), sf);
                string desc = it == null || string.IsNullOrEmpty(it.Description) ? L.T("暂无简介") : it.Description.Replace("\r", " ").Replace("\n", " ");
                using (SolidBrush b3 = new SolidBrush(InkFaint))
                    g.DrawString(desc, FDesc, b3, new RectangleF(tx, ry + 52, Math.Max(100, right - tx - 80), 18), sf);
            }

            // 小章「极简包」
            using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Far; sf.LineAlignment = StringAlignment.Center; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush b4 = new SolidBrush(Color.FromArgb(170, 148, 116, 78)))
                    g.DrawString(L.T("极简包"), FTiny, b4, new RectangleF(btn.Left - 10, ry + 42, btnW + 10, 15), sf);
            }
            // 点整行 → 翻开详情页
            using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Far; sf.LineAlignment = StringAlignment.Center; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush b5 = new SolidBrush(hot ? StampRed : Color.FromArgb(190, 150, 110, 70)))
                    g.DrawString(L.T("查看详情 ›"), FTiny, b5, new RectangleF(btn.Left - 10, ry + 58, btnW + 10, 16), sf);
            }

            // 「点单」红章
            bool ok = it != null && it.HasMiniPack;
            using (GraphicsPath bp = Draw.Round(btn, 6))
            {
                using (SolidBrush bb = new SolidBrush(ok ? (hot ? StampRedHot : StampRed) : Color.FromArgb(150, 132, 112, 92)))
                    g.FillPath(bb, bp);
                using (Pen bpen = new Pen(Color.FromArgb(ok ? 230 : 120, 250, 226, 186), 1.2f))
                    g.DrawPath(bpen, bp);
            }
            using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(ok ? CreamTx : Color.FromArgb(220, 210, 190)))
                    g.DrawString(ok ? L.T("点 单") : L.T("维护中"), ok ? FBtn : FTiny, tb, btn, sf);
            }

            // 行底点线
            int sepY = ry + RowH - 4;
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(70, 130, 104, 70)))
                for (int dx = x0 + 8; dx < right; dx += 7) g.FillEllipse(sb, dx, sepY, 2, 2);
        }

        // ── 取数 ──────────────────────────────────────────────
        private void Reload(bool tryOnline)
        {
            string url = GuildData.SecondUrl(_st);
            if (string.IsNullOrEmpty(url))
            {
                _busy = false;
                _items.Clear();
                SetStatus(L.T("二源通道地址还没配置。"), true);
                _sheetDirty = true;
                Invalidate();
                return;
            }
            _busy = true;
            SetStatus(L.T("正在从二源仓库翻菜单…"), false);
            _sheetDirty = true;
            Invalidate();
            BackgroundWorker bw = new BackgroundWorker();
            bw.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string err = null, used = null;
                List<PackItem> items = null;
                if (tryOnline) items = GuildData.FetchSecond(url, out err, out used);
                string at = "";
                bool cache = false;
                if (items == null || items.Count == 0)
                {
                    List<PackItem> c = PackFeed.LoadCache(out at);
                    cache = true; items = c;
                }
                else
                {
                    try { PackFeed.SaveCache(items, url); } catch { }
                    at = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                }
                e.Result = new object[] { items, err, at, cache, used };
            };
            bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                object[] arr = e.Result as object[];
                UiPost(delegate { ApplyReload(arr); });
            };
            try { bw.RunWorkerAsync(); } catch { _busy = false; }
        }

        private void ApplyReload(object[] arr)
        {
            if (IsDisposed || Disposing) return;
            _busy = false;
            List<PackItem> items = arr == null ? null : arr[0] as List<PackItem>;
            string err = arr == null ? "" : Convert.ToString(arr[1]);
            string at = arr == null ? "" : Convert.ToString(arr[2]);
            bool fromCache = arr != null && Convert.ToBoolean(arr[3]);
            _updatedAt = at;
            _items = items == null ? new List<PackItem>() : items;
            for (int i = 0; i < _covers.Count; i++) { try { if (_covers[i] != null) _covers[i].Dispose(); } catch { } }
            _covers.Clear();
            for (int i = 0; i < _items.Count; i++) _covers.Add(null);
            _scroll = 0;
            LayoutSheet();
            _sheetDirty = true;
            if (CountChanged != null) { try { CountChanged(_items.Count); } catch { } }

            if (_items.Count == 0)
                SetStatus(L.T("菜单还是空的。") + (string.IsNullOrEmpty(err) ? "" : L.T("（") + err + L.T("）")) + L.T("  点右上角「刷新」再试。"), true);
            else if (fromCache)
                SetStatus(L.T("共 ") + _items.Count + L.T(" 道供应 · 离线缓存（更新于 ") + (string.IsNullOrEmpty(at) ? L.T("未知") : at) + L.T("）") + (string.IsNullOrEmpty(err) ? "" : L.T(" · 在线失败：") + err), true);
            else
                SetStatus(L.T("共 ") + _items.Count + L.T(" 道供应 · 已更新 ") + at, false);

            for (int i = 0; i < _items.Count; i++) LoadCoverAsync(i, _items[i]);
            Invalidate();
        }

        private void LoadCoverAsync(int idx, PackItem item)
        {
            if (item == null || !PackFeed.LooksLikeUrl(item.Cover)) return;
            string url = item.Cover;
            BackgroundWorker bw = new BackgroundWorker();
            bw.DoWork += delegate(object s, DoWorkEventArgs e) { e.Result = PackFeed.DownloadCover(url); };
            bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                string p = e.Result as string;
                if (string.IsNullOrEmpty(p)) return;
                UiPost(delegate
                {
                    if (IsDisposed || Disposing || idx < 0 || idx >= _covers.Count) return;
                    try
                    {
                        using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (Image tmp = Image.FromStream(fs))
                            _covers[idx] = new Bitmap(tmp);
                        _sheetDirty = true;
                        Invalidate();
                    }
                    catch { }
                });
            };
            try { bw.RunWorkerAsync(); } catch { }
        }

        private void SetStatus(string s, bool warn)
        {
            _statusText = s == null ? "" : s;
            _statusWarn = warn;
        }

        private void UiPost(MethodInvoker a)
        {
            if (a == null || IsDisposed || Disposing) return;
            try
            {
                if (InvokeRequired) BeginInvoke(a);
                else a();
            }
            catch { }
        }

        // ── 点单（下载极简包）──────────────────────────────────
        private void OnRowChosen(PackItem item)
        {
            if (item == null || _busy) return;
            if (!item.HasMiniPack)
            {
                MessageBox.Show(this, L.T("这道菜暂时没备好料（没有极简包直链），换一道或稍后再来。"), L.T("今日菜单"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string tip = L.T("点单「") + item.Name + L.T("」？\n\n")
                + L.T("会下载极简包（") + (string.IsNullOrEmpty(item.ZipSize) ? L.T("十几 KB") : item.ZipSize) + L.T("），下完自动开始安装。\n\n")
                + L.T("提醒：极简包不含游戏本体，只有模组清单 + 排序文件。\n请确认你已经备好 RimWorld 本体，或已导入一个对应版本的整合包，否则装不起来。");
            if (MessageBox.Show(this, tip, L.T("今日菜单"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            DownloadMiniZip(item);
        }

        private void DownloadMiniZip(PackItem item)
        {
            string url = item.ZipUrl;
            string name = item.Name;
            string dir = Path.Combine(Path.GetTempPath(), "ZOGOS_packs");

            ProgressForm pf = new ProgressForm(L.T("领取极简包 · ") + name);
            pf.Show(this);
            PackProgress pp = pf.Progress;
            pp.Set(L.T("连接发布台"), url, 0, -1, "");
            pf.Log(L.T("直链：") + url);

            BackgroundWorker bw = new BackgroundWorker();
            bw.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string err;
                string path = PackFeed.DownloadZip(url, dir, delegate(long got, long total)
                {
                    double pct = total > 0 ? got * 100.0 / total : -1;
                    pp.Set(L.T("下载极简包"), PerfSample.MB(got) + " / " + (total > 0 ? PerfSample.MB(total) : "?"), pct);
                }, out err);
                e.Result = new object[] { path, err };
            };
            bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                object[] r = e.Result as object[];
                string path = (r != null && r[0] != null) ? Convert.ToString(r[0]) : null;
                string err = (r != null && r[1] != null) ? Convert.ToString(r[1]) : null;
                if (string.IsNullOrEmpty(path))
                {
                    pp.Fail(err == null ? L.T("下载失败") : err);
                    pf.Log(L.T("失败：") + err);
                    return;
                }
                pp.Done(L.T("下载完成，准备安装"));
                pf.Log(L.T("已保存：") + path);
                ReadyZipPath = path;
                System.Windows.Forms.Timer tc = new System.Windows.Forms.Timer();
                tc.Interval = 900;
                tc.Tick += delegate
                {
                    tc.Stop(); tc.Dispose();
                    try { pf.Close(); } catch { }
                    if (ZipReady != null) ZipReady(this, EventArgs.Empty);
                };
                tc.Start();
            };
            bw.RunWorkerAsync();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_anim != null) { _anim.Stop(); _anim.Dispose(); _anim = null; } } catch { }
                try { if (_sheetBmp != null) { _sheetBmp.Dispose(); _sheetBmp = null; } } catch { }
                try { for (int i = 0; i < _covers.Count; i++) if (_covers[i] != null) _covers[i].Dispose(); } catch { }
                try { if (_bgCache != null) { _bgCache.Dispose(); _bgCache = null; } } catch { }
                try { if (_bg != null) { _bg.Dispose(); _bg = null; } } catch { }
            }
            base.Dispose(disposing);
        }
    }
}
