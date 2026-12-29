using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  二源通道 · 星环委托所 —— 菜品详情页（专属菜单界面）
    //  —— 从今日菜单点某一行进来：大图 + 完整简介（可滚动）+ 版本/模组数等
    //  —— 底部直接「点单领取」，或「返回菜单」
    //  —— 背景：豆包星夜菜单桌（Zogos.MenuStar.png）；纸面：豆包羊皮纸档案（Zogos.DetailPaper.png）
    // =====================================================================
    public class GuildDetailForm : Form
    {
        private PackItem _it;
        private Image _cover;
        private Image _bg, _paper;
        private Bitmap _bgCache;
        private Size _bgSize;

        private Rectangle _sheet, _rcBackTop, _rcOrder, _rcBack, _rcCover, _rcDesc, _rcTitle;
        private int _scroll, _maxScroll;
        private float _t = 1f;
        private Timer _anim;
        private int _hot = -1;      // 0 = 点单，1 = 返回
        private bool _busy;

        private static readonly Color Ink = Color.FromArgb(58, 42, 24);
        private static readonly Color InkSub = Color.FromArgb(120, 96, 64);
        private static readonly Color InkFaint = Color.FromArgb(152, 128, 96);
        private static readonly Color Paper1 = Color.FromArgb(250, 243, 226);
        private static readonly Color Paper2 = Color.FromArgb(238, 224, 194);
        private static readonly Color StampRed = Color.FromArgb(158, 54, 42);
        private static readonly Color StampRedHot = Color.FromArgb(190, 72, 52);
        private static readonly Color CreamTx = Color.FromArgb(246, 236, 214);

        private static readonly Font FHead = Fonts.B(9.4f);
        private static readonly Font FName = Fonts.B(17f);
        private static readonly Font FMetaK = Fonts.F(9f);
        private static readonly Font FMetaV = Fonts.B(9.2f);
        private static readonly Font FDesc = Fonts.F(10.6f);
        private static readonly Font FSec = Fonts.B(10.2f);
        private static readonly Font FBtn = Fonts.B(10f);
        private static readonly Font FHin = Fonts.F(8.4f);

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
                _fTitle = new Font(_brushFamily, 23f, FontStyle.Regular, GraphicsUnit.Point);
            }
            return _fTitle;
        }

        /// <summary>返回菜单。</summary>
        public event Action BackRequested;
        /// <summary>点单领取（交给菜单窗体走统一下载流程）。</summary>
        public event Action<PackItem> OrderRequested;

        public GuildDetailForm(PackItem item, Image cover)
        {
            _it = item ?? new PackItem();
            _cover = cover;
            Text = L.T("菜品详情 · 星环委托所");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1100, 720);
            MinimumSize = new Size(880, 560);
            BackColor = Color.FromArgb(8, 6, 5);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            _bg = GuildData.LoadResImage("Zogos.MenuStar.png");
            _paper = GuildData.LoadResImage("Zogos.DetailPaper.png");

            Resize += delegate(object s, EventArgs e) { _bgCache = null; Invalidate(); };
            Shown += delegate(object s, EventArgs e) { StartIntro(); };
            Load += delegate(object s, EventArgs e) { LayoutSheet(); };
        }

        private void StartIntro()
        {
            _t = 0f;
            if (_anim == null)
            {
                _anim = new Timer();
                _anim.Interval = 16;
                _anim.Tick += delegate(object s, EventArgs e)
                {
                    _t += 16f / 280f;
                    if (_t >= 1f) { _t = 1f; try { _anim.Stop(); } catch { } }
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

        protected override void OnPaintBackground(PaintEventArgs e) { /* 全部在 OnPaint 里画 */ }

        private void LayoutSheet()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            if (w < 300 || h < 260) return;
            int sw = Math.Min(w - 72, 900);
            if (sw < 300) sw = Math.Max(200, w - 32);
            int sh = h - 24 - 60;
            if (sh < 200) sh = Math.Max(120, h - 40);
            _sheet = new Rectangle((w - sw) / 2, 24, sw, sh);
            int padX = 40;
            _rcBackTop = new Rectangle(_sheet.Right - padX - 78, _sheet.Y + 20, 78, 26);
            _rcTitle = new Rectangle(_sheet.X, _sheet.Y + 14, _sheet.Width, 46);

            int cy = _sheet.Y + 84;
            int cov = Math.Max(120, Math.Min(190, (int)(_sheet.Height * 0.30f)));
            _rcCover = new Rectangle(_sheet.X + padX, cy, cov, cov);

            int btnH = 40, btnW1 = 136, btnW2 = 118;
            _rcOrder = new Rectangle(_sheet.Right - padX - btnW1, _sheet.Bottom - 20 - btnH, btnW1, btnH);
            _rcBack = new Rectangle(_rcOrder.Left - 14 - btnW2, _rcOrder.Top, btnW2, btnH);

            int dx = _rcCover.Right + 26;
            int dw = _sheet.Right - padX - dx;
            int dtop = cy + 24;
            int dbot = _rcOrder.Top - 16;
            _rcDesc = new Rectangle(dx, dtop, Math.Max(120, dw), Math.Max(60, dbot - dtop));
            UpdateScroll(dw);
        }

        private void UpdateScroll(int width)
        {
            try
            {
                string desc = DescText();
                using (Graphics g = CreateGraphics())
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.None;
                    SizeF sz = g.MeasureString(desc, FDesc, new SizeF(width, 20000f), sf);
                    int total = (int)Math.Ceiling(sz.Height) + 4;
                    _maxScroll = Math.Max(0, total - _rcDesc.Height + 6);
                }
            }
            catch { _maxScroll = 0; }
            if (_scroll > _maxScroll) _scroll = _maxScroll;
            if (_scroll < 0) _scroll = 0;
        }

        private string DescText()
        {
            string d = _it == null || string.IsNullOrEmpty(_it.Description) ? L.T("暂无简介") : _it.Description;
            return d.Replace("\r\n", "\n").Replace("\r", "\n");
        }

        // ── 鼠标 ─────────────────────────────────────────────
        private int Hit(Point p)
        {
            if (_rcOrder.Width > 0 && _rcOrder.Contains(p)) return 0;
            if (_rcBack.Width > 0 && _rcBack.Contains(p)) return 1;
            if (_rcBackTop.Width > 0 && _rcBackTop.Contains(p)) return 1;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = Hit(e.Location);
            if (h != _hot)
            {
                _hot = h;
                Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hot != -1) { _hot = -1; Cursor = Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            try { Focus(); } catch { }
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h == 0)
            {
                if (!_it.HasMiniPack)
                {
                    MessageBox.Show(this, L.T("这道菜暂时没备好料（没有极简包直链），换一道或稍后再来。"), L.T("今日菜单"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (OrderRequested != null) OrderRequested(_it);
            }
            else if (h == 1)
            {
                if (BackRequested != null) BackRequested();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_maxScroll <= 0) return;
            int step = e.Delta > 0 ? 84 : -84;
            int ns = _scroll - step;
            if (ns < 0) ns = 0;
            if (ns > _maxScroll) ns = _maxScroll;
            if (ns != _scroll) { _scroll = ns; Invalidate(); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                if (BackRequested != null) BackRequested();
                return true;
            }
            if (keyData == Keys.Down || keyData == Keys.PageDown)
            {
                int ns = Math.Min(_maxScroll, _scroll + 90);
                if (ns != _scroll) { _scroll = ns; Invalidate(); }
                return true;
            }
            if (keyData == Keys.Up || keyData == Keys.PageUp)
            {
                int ns = Math.Max(0, _scroll - 90);
                if (ns != _scroll) { _scroll = ns; Invalidate(); }
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ── 背景 ─────────────────────────────────────────────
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
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(160, 8, 6, 5)))
                    g.FillRectangle(dim, 0, 0, w, h);
                using (LinearGradientBrush tg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), 140),
                    Color.FromArgb(120, 4, 3, 3), Color.FromArgb(0, 4, 3, 3), 90f))
                    g.FillRectangle(tg, 0, 0, w, 140);
            }
            _bgSize = new Size(w, h);
        }

        // ── 绘制 ─────────────────────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                int w = ClientSize.Width, h = ClientSize.Height;
                if (w < 300 || h < 260) return;
                if (_sheet.Width <= 0) LayoutSheet();
                EnsureBg(w, h);
                Graphics g = e.Graphics;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.DrawImage(_bgCache, 0, 0, w, h);

                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                float e2 = EaseOutCubic(_t);
                if (_t < 1f)
                {
                    // 入场：从略小、略低、半透明 → 摆正
                    GraphicsState st = g.Save();
                    float cx = _sheet.X + _sheet.Width / 2f, cy = _sheet.Y + _sheet.Height / 2f;
                    g.TranslateTransform(cx, cy + (1f - e2) * 42f);
                    float sc = 0.94f + 0.06f * e2;
                    g.ScaleTransform(sc, sc);
                    g.TranslateTransform(-cx, -cy);
                    PaintSheet(g);
                    g.Restore(st);
                }
                else
                {
                    PaintSheet(g);
                }
            }
            catch { }
        }

        private void PaintSheet(Graphics g)
        {
            Rectangle paper = _sheet;
            // 投影
            using (GraphicsPath sp = Draw.Round(new Rectangle(paper.X + 3, paper.Y + 8, paper.Width, paper.Height), 10))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
                g.FillPath(sb, sp);
            // 纸
            GraphicsState stPaper = g.Save();
            using (GraphicsPath pp = Draw.Round(paper, 10))
            {
                g.SetClip(pp, CombineMode.Intersect);
                using (LinearGradientBrush pb = new LinearGradientBrush(paper, Paper1, Paper2, 90f))
                    g.FillRectangle(pb, paper);
                if (_paper != null)
                {
                    // 取豆包羊皮纸中间那块（没有边角花纹的部分）拉满整张纸，当作纸面纹理
                    RectangleF src = new RectangleF(_paper.Width * 0.14f, _paper.Height * 0.12f,
                        _paper.Width * 0.72f, _paper.Height * 0.74f);
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        ColorMatrix cm = new ColorMatrix();
                        cm.Matrix33 = 0.82f;
                        ia.SetColorMatrix(cm);
                        g.DrawImage(_paper, paper, src.X, src.Y, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                    }
                }
                g.ResetClip();
            }
            g.Restore(stPaper);

            using (GraphicsPath pp = Draw.Round(paper, 10))
            using (Pen pen = new Pen(Color.FromArgb(255, 112, 86, 48), 2.2f))
                g.DrawPath(pen, pp);
            Rectangle inner = Rectangle.Inflate(paper, -7, -7);
            using (GraphicsPath ip = Draw.Round(inner, 7))
            using (Pen pen2 = new Pen(Color.FromArgb(150, 178, 146, 98), 1.1f))
                g.DrawPath(pen2, ip);

            int padX = 40;
            // 顶部小字 + 返回小钮
            using (SolidBrush b = new SolidBrush(InkSub))
                g.DrawString(L.T("星 环 委 托 所 · 菜 品 档 案"), FHead, b, new RectangleF(paper.X + padX, paper.Y + 22, 320, 20));
            using (GraphicsPath rp = Draw.Round(_rcBackTop, 6))
            using (SolidBrush rbg = new SolidBrush(_hot == 1 ? Color.FromArgb(190, 110, 84, 48) : Color.FromArgb(20, 110, 84, 48)))
                g.FillPath(rbg, rp);
            using (GraphicsPath rp = Draw.Round(_rcBackTop, 6))
            using (Pen rpn = new Pen(Color.FromArgb(200, 110, 84, 48), 1.1f))
                g.DrawPath(rpn, rp);
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush rbTx = new SolidBrush(_hot == 1 ? CreamTx : Ink))
                    g.DrawString(L.T("‹ 返回"), FHead, rbTx, _rcBackTop, sf);
            }

            // 标题
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush b = new SolidBrush(Ink))
                    g.DrawString(L.T("菜 品 详 情"), BrushTitle(), b, _rcTitle, sf);
            }
            // 分隔线 + 菱形
            int dy = paper.Y + 66;
            int lx1 = paper.X + padX, lx2 = paper.Right - padX;
            using (Pen pen = new Pen(Color.FromArgb(170, 110, 84, 48), 1.2f))
            {
                g.DrawLine(pen, lx1, dy, lx2 - 8, dy);
            }
            int cx = paper.X + paper.Width / 2;
            PointF[] dm = new PointF[] { new PointF(cx, dy - 5), new PointF(cx + 6, dy), new PointF(cx, dy + 5), new PointF(cx - 6, dy) };
            using (SolidBrush db = new SolidBrush(StampRed)) g.FillPolygon(db, dm);

            // 左侧：大图
            RectDrawCover(g, _rcCover, _cover, 8);
            using (GraphicsPath ip2 = Draw.Round(_rcCover, 8))
            using (Pen ipn = new Pen(Color.FromArgb(230, 96, 70, 40), 1.6f))
                g.DrawPath(ipn, ip2);

            // 左侧：名字 + 元信息
            int mx = _rcCover.X;
            int my = _rcCover.Bottom + 18;
            using (StringFormat sf = new StringFormat()) { sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush nb = new SolidBrush(Ink))
                    g.DrawString(NameOf(), FName, nb, new RectangleF(mx, my, _rcCover.Width + 30, 30), sf);
            }
            my += 34;
            LabelRow(g, mx, ref my, L.T("本体版本"), VerOf());
            LabelRow(g, mx, ref my, L.T("模组数量"), ModsOf());
            LabelRow(g, mx, ref my, L.T("极简包"), SizeOf());
            LabelRow(g, mx, ref my, L.T("状态"), _it.HasMiniPack ? L.T("可点单领取（极简包）") : L.T("维护中 / 暂未备料"));
            string[] chips = Chips();
            if (chips.Length > 0)
            {
                my += 6;
                int cxp = mx;
                for (int i = 0; i < chips.Length; i++)
                {
                    SizeF cs = g.MeasureString(chips[i], FHin);
                    Rectangle cr = new Rectangle(cxp, my, (int)cs.Width + 16, 22);
                    if (cr.Right > _rcCover.Right + 40) break;
                    using (GraphicsPath cp = Draw.Round(cr, 11))
                    using (SolidBrush cb = new SolidBrush(Color.FromArgb(34, 110, 84, 48)))
                        g.FillPath(cb, cp);
                    using (StringFormat sf2 = new StringFormat()) { sf2.Alignment = StringAlignment.Center; sf2.LineAlignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(InkSub))
                            g.DrawString(chips[i], FHin, tb, cr, sf2);
                    }
                    cxp = cr.Right + 6;
                }
            }

            // 右侧：简介
            using (SolidBrush sb = new SolidBrush(Ink))
                g.DrawString(L.T("◆ 简 介"), FSec, sb, new RectangleF(_rcDesc.X, _rcDesc.Y - 22, 200, 20));

            GraphicsState st = g.Save();
            g.SetClip(_rcDesc, CombineMode.Intersect);
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.None;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(236, Ink)))
                    g.DrawString(DescText(), FDesc, tb, new RectangleF(_rcDesc.X, _rcDesc.Y - _scroll, _rcDesc.Width, 20000f), sf);
            }
            g.Restore(st);

            // 简介滚动条
            if (_maxScroll > 0)
            {
                int tx = _rcDesc.Right + 8;
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(40, 110, 84, 48))) g.FillRectangle(tb, tx, _rcDesc.Y, 4, _rcDesc.Height);
                int thumbH = Math.Max(24, _rcDesc.Height * _rcDesc.Height / (_rcDesc.Height + _maxScroll));
                int thumbY = _rcDesc.Y + (int)((_rcDesc.Height - thumbH) * (_scroll / (double)Math.Max(1, _maxScroll)));
                using (SolidBrush thb = new SolidBrush(Color.FromArgb(170, 110, 84, 48))) g.FillRectangle(thb, tx - 1, thumbY, 6, thumbH);
            }
            else
            {
                using (SolidBrush tb = new SolidBrush(Color.FromArgb(40, 110, 84, 48))) g.FillRectangle(tb, _rcDesc.Right + 8, _rcDesc.Y, 4, _rcDesc.Height);
            }

            // 底部按钮
            bool ok = _it.HasMiniPack;
            using (GraphicsPath bp = Draw.Round(_rcOrder, 8))
            {
                using (SolidBrush bb = new SolidBrush(ok ? (_hot == 0 ? StampRedHot : StampRed) : Color.FromArgb(150, 132, 112, 92)))
                    g.FillPath(bb, bp);
                using (Pen bpen = new Pen(Color.FromArgb(ok ? 230 : 120, 250, 226, 186), 1.3f))
                    g.DrawPath(bpen, bp);
            }
            using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(ok ? CreamTx : Color.FromArgb(220, 210, 190)))
                    g.DrawString(ok ? L.T("点 单 领 取") : L.T("维 护 中"), FBtn, tb, _rcOrder, sf);
            }
            using (GraphicsPath bp = Draw.Round(_rcBack, 8))
            {
                using (SolidBrush bb = new SolidBrush(_hot == 1 ? Color.FromArgb(70, 110, 84, 48) : Color.FromArgb(16, 110, 84, 48)))
                    g.FillPath(bb, bp);
                using (Pen bpen = new Pen(Color.FromArgb(200, 110, 84, 48), 1.3f))
                    g.DrawPath(bpen, bp);
            }
            using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                using (SolidBrush tb = new SolidBrush(Ink))
                    g.DrawString(L.T("‹ 返 回 菜 单"), FBtn, tb, _rcBack, sf);
            }

            // 左下角提示
            using (SolidBrush hb = new SolidBrush(InkFaint))
                g.DrawString(L.T("滚轮 / ↑↓ 查看完整简介 · Esc 返回菜单 · 极简包不含游戏本体，请先备好本体或导入对应版本的整合包"), FHin, hb,
                    new RectangleF(paper.X + padX, _rcOrder.Top + 12, Math.Max(100, _rcBack.Left - paper.X - padX - 16), 20));
        }

        private void LabelRow(Graphics g, int x, ref int y, string k, string v)
        {
            using (SolidBrush kb = new SolidBrush(InkSub))
                g.DrawString(k, FMetaK, kb, x, y);
            using (StringFormat sf = new StringFormat()) { sf.Trimming = StringTrimming.EllipsisCharacter; sf.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush vb = new SolidBrush(Ink))
                    g.DrawString(v, FMetaV, vb, new RectangleF(x + 64, y - 1, Math.Max(60, _rcCover.Width + 40 - 64), 20), sf);
            }
            y += 22;
        }

        private string NameOf() { return string.IsNullOrEmpty(_it.Name) ? L.T("未命名整合包") : _it.Name; }
        private string VerOf() { return string.IsNullOrEmpty(_it.GameVersion) ? L.T("未知") : _it.GameVersion; }
        private string ModsOf() { return string.IsNullOrEmpty(_it.ModCount) ? "—" : (_it.ModCount + L.T(" 个")); }
        private string SizeOf() { return string.IsNullOrEmpty(_it.ZipSize) ? L.T("未知") : _it.ZipSize; }

        private string[] Chips()
        {
            List<string> l = new List<string>();
            if (!string.IsNullOrEmpty(_it.Storytellers)) l.Add(L.T("故事讲述者 ") + _it.Storytellers);
            if (!string.IsNullOrEmpty(_it.LoadTime)) l.Add(L.T("加载 ") + _it.LoadTime);
            if (!string.IsNullOrEmpty(_it.MaxFps)) l.Add(L.T("最高帧率 ") + _it.MaxFps);
            if (!string.IsNullOrEmpty(_it.UnzippedSize)) l.Add(L.T("解压后 ") + _it.UnzippedSize);
            return l.ToArray();
        }

        private static void RectDrawCover(Graphics g, Rectangle r, Image img, int radius)
        {
            using (GraphicsPath ip = Draw.Round(r, radius))
            {
                GraphicsState st = g.Save();
                g.SetClip(ip, CombineMode.Intersect);
                if (img != null && img.Width > 0)
                {
                    float sc = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
                    int dw = Math.Max(1, (int)(img.Width * sc)), dh = Math.Max(1, (int)(img.Height * sc));
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(img, new Rectangle(r.X + (r.Width - dw) / 2, r.Y + (r.Height - dh) / 2, dw, dh));
                }
                else
                {
                    using (LinearGradientBrush ph = new LinearGradientBrush(r, Color.FromArgb(140, 106, 64), Color.FromArgb(74, 54, 32), 60f))
                        g.FillRectangle(ph, r);
                    string nm = "";
                    string ini = string.IsNullOrEmpty(nm) ? "?" : nm.Substring(0, 1);
                    using (StringFormat sf = new StringFormat()) { sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(Color.FromArgb(210, 248, 226, 178))) g.DrawString(ini, Fonts.B(34f), tb, r, sf); }
                }
                g.Restore(st);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_anim != null) { _anim.Stop(); _anim.Dispose(); _anim = null; } } catch { }
                try { if (_bgCache != null) { _bgCache.Dispose(); _bgCache = null; } } catch { }
                try { if (_bg != null) { _bg.Dispose(); _bg = null; } } catch { }
                try { if (_paper != null) { _paper.Dispose(); _paper = null; } } catch { }
                // _cover 是菜单窗的图片，不在这里 Dispose
            }
            base.Dispose(disposing);
        }
    }
}