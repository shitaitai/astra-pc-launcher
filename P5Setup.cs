using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 安装程序的 P5 底纹：深蓝黑底 + 红色斜刀 + 半调网点，
    /// 左边一竖条写着 01/02 步骤，顶上是大标题。所有内容是后面盖上去的白纸板。
    /// </summary>
    public class P5SetupBack : Control
    {
        public const int RailW = 132;
        public const int TopH = 58;

        public string BigTitle = "SUGAR";
        public string SubTitle = "GENESYS PROTOCOL // SETUP";
        public string EditionTag = "";
        public int Step = 0;                 // 0 = 引导，1 = 选项
        public string[] StepNames = new string[] { "引导", "选项" };

        private float _phase;
        private readonly Timer _tm;

        public P5SetupBack()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(5, 9, 18);
            TabStop = false;
            _tm = new Timer();
            _tm.Interval = 40;
            _tm.Tick += delegate { _phase += 0.045f; if (_phase > 1000f) _phase -= 1000f; if (Visible && IsHandleCreated) Invalidate(new Rectangle(0, 0, RailW + 6, Height)); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { try { _tm.Stop(); _tm.Dispose(); } catch { } }
            base.Dispose(disposing);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            try { if (Visible) _tm.Start(); else _tm.Stop(); } catch { }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                Form f = FindForm();
                if (f != null) { Native.ReleaseCapture(); Native.SendMessage(f.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero); }
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int w = Width, h = Height;
                if (w < 60 || h < 60) return;
                Rectangle cr = new Rectangle(0, 0, w, h);

                // ── 底：深蓝渐变 ──
                using (LinearGradientBrush bg = new LinearGradientBrush(cr,
                    Color.FromArgb(4, 8, 16), Color.FromArgb(11, 26, 50), 58f))
                    g.FillRectangle(bg, cr);

                // ── 网点（只在左侧竖条里，干活不抢戏）──
                using (SolidBrush dot = new SolidBrush(Color.FromArgb(28, 255, 255, 255)))
                {
                    for (int y = 12; y < h; y += 14)
                        for (int x = 10; x < RailW - 6; x += 14)
                        {
                            float t = (float)x / RailW;
                            int r = (int)(1.1f + 1.5f * (1f - t));
                            g.FillEllipse(dot, x - r, y - r, r * 2, r * 2);
                        }
                }

                // ── 右侧红色斜刀（P5 标志物）──
                using (SolidBrush red = new SolidBrush(P3.Brand))
                {
                    PointF[] s1 = { new PointF(w * 0.52f, 0), new PointF(w * 0.78f, 0),
                                    new PointF(w * 0.62f, h * 0.30f), new PointF(w * 0.36f, h * 0.30f) };
                    g.FillPolygon(red, s1);
                    PointF[] s2 = { new PointF(w * 0.84f, 0), new PointF(w * 0.93f, 0),
                                    new PointF(w * 0.79f, h * 0.17f), new PointF(w * 0.70f, h * 0.17f) };
                    using (SolidBrush red2 = new SolidBrush(Color.FromArgb(120, P3.Brand)))
                        g.FillPolygon(red2, s2);
                }
                // 细白斜线穿过红刀
                using (Pen wp = new Pen(Color.FromArgb(210, 240, 248, 255), 2f))
                    g.DrawLine(wp, w * 0.585f, -4, w * 0.455f, h * 0.31f);

                // ── 左侧竖条压暗 + 红边线 ──
                using (SolidBrush rail = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                    g.FillRectangle(rail, 0, 0, RailW, h);
                using (SolidBrush edge = new SolidBrush(P3.Brand))
                    g.FillRectangle(edge, RailW - 5, 0, 5, h);

                // ── 标题 ──
                P3Paint.SolidText(g, BigTitle, P3.D(26f), new Rectangle(16, 12, RailW + 120, 38),
                    Color.FromArgb(190, 0, 0, 0), -8f, StringAlignment.Near, StringAlignment.Center);
                P3Paint.SolidText(g, BigTitle, P3.D(26f), new Rectangle(14, 10, RailW + 120, 38),
                    P3.Paper, -8f, StringAlignment.Near, StringAlignment.Center);
                P3Paint.SolidText(g, SubTitle, P3.C(6.5f, true), new Rectangle(18, 44, RailW + 180, 16),
                    Color.FromArgb(150, 190, 214, 238), -8f, StringAlignment.Near, StringAlignment.Center);

                // ── 步骤：按 StepNames 数量自适应（2 步 / 3 步都行）──
                int cnt = (StepNames == null || StepNames.Length == 0) ? 2 : StepNames.Length;
                int chipH = cnt >= 3 ? 58 : 74;
                int gap = cnt >= 3 ? 20 : 18;
                int pitch = chipH + gap;
                int sy = h / 2 - (cnt * pitch - gap) / 2;
                for (int i = 0; i < cnt; i++)
                {
                    Rectangle chip = new Rectangle(14, sy + i * pitch, RailW - 34, chipH);
                    bool act = (i == Step);
                    float numPt = cnt >= 3 ? 17f : 22f;
                    int nameY = chip.Y + chipH - 24;
                    if (act)
                    {
                        P3Paint.Plate(g, chip, -7f, Color.FromArgb(238, P3.Brand), Color.Transparent, 0f,
                            Color.FromArgb(90, 0, 0, 0), 6, 6);
                        P3Paint.SolidText(g, "0" + (i + 1), P3.D(numPt),
                            new Rectangle(chip.X + 12, chip.Y + 2, chip.Width - 20, chipH - 26), Color.White, -7f,
                            StringAlignment.Near, StringAlignment.Center);
                        P3Paint.SolidText(g, StepNames[i], P3.C(9f, true),
                            new Rectangle(chip.X + 12, nameY, chip.Width - 20, 21), Color.White, -7f,
                            StringAlignment.Near, StringAlignment.Center);
                    }
                    else
                    {
                        P3Paint.SolidText(g, "0" + (i + 1), P3.D(numPt),
                            new Rectangle(chip.X + 12, chip.Y + 2, chip.Width - 20, chipH - 26), Color.FromArgb(96, 200, 220, 240), -7f,
                            StringAlignment.Near, StringAlignment.Center);
                        P3Paint.SolidText(g, StepNames[i], P3.C(9f, false),
                            new Rectangle(chip.X + 12, nameY, chip.Width - 20, 21), Color.FromArgb(120, 190, 214, 238), -7f,
                            StringAlignment.Near, StringAlignment.Center);
                    }
                }

                // ── 左下角版本标签 ──
                if (!string.IsNullOrEmpty(EditionTag))
                    P3Paint.SolidText(g, EditionTag, P3.C(7f, false), new Rectangle(16, h - 32, RailW - 24, 18),
                        Color.FromArgb(150, 190, 214, 238), -6f, StringAlignment.Near, StringAlignment.Center);

                // ── 顶部细红进度线（呼吸）──
                int lw = (int)((RailW + 40) + (Math.Sin(_phase) * 0.5 + 0.5) * 90);
                using (SolidBrush lb = new SolidBrush(Color.FromArgb(200, P3.Brand)))
                    g.FillRectangle(lb, RailW + 4, TopH - 6, Math.Min(lw, w - RailW - 8), 3);
            }
            catch { }
        }
    }

    /// <summary>P5 的「纸白」内容板：切角 + 左侧红边，整块当页面容器。</summary>
    public class P5Paper : Control
    {
        public int Cut = 18;

        public P5Paper()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = P3.Paper;
        }

        private GraphicsPath Shape()
        {
            int w = Width, h = Height;
            GraphicsPath p = new GraphicsPath();
            if (w < 40 || h < 40) { p.AddRectangle(new Rectangle(0, 0, Math.Max(1, w), Math.Max(1, h))); return p; }
            int c = Math.Min(Cut, Math.Min(w, h) / 4);
            p.AddPolygon(new PointF[] {
                new PointF(c, 0), new PointF(w, 0), new PointF(w, h - c),
                new PointF(w - c, h), new PointF(0, h), new PointF(0, c)
            });
            return p;
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            try
            {
                using (GraphicsPath p = Shape())
                {
                    Region old = Region;
                    Region = new Region(p);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }

        // 透明子控件（各页的 TransparentPanel）要靠父级背景合成；这里把纸白直接铺进
        // OnPaintBackground，避免首次显示时透出窗体深色渐变、把深灰正文吃掉。
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Shape())
                using (SolidBrush b = new SolidBrush(P3.Paper)) e.Graphics.FillPath(b, p);
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (GraphicsPath p = Shape())
                {
                    using (SolidBrush b = new SolidBrush(P3.Paper)) g.FillPath(b, p);
                }
                // 左边一条红刀，压住整块板
                using (SolidBrush r = new SolidBrush(P3.Brand))
                    g.FillRectangle(r, 0, 0, 5, Math.Max(0, Height - Cut));
                // 右下角一道斜切阴影
                using (SolidBrush sh = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
                {
                    PointF[] tri = { new PointF(Width - Cut - 26, Height), new PointF(Width - Cut, Height),
                                     new PointF(Width - Cut, Height - 26) };
                    g.FillPolygon(sh, tri);
                }
            }
            catch { }
        }
    }
}

namespace Zogos
{
    /// <summary>安装程序用的字体（跟启动器同一套：思源黑体 Black 做标题，Light/Regular 做正文）。</summary>
    public static class P5Font
    {
        private static readonly System.Collections.Generic.Dictionary<string, Font> _c =
            new System.Collections.Generic.Dictionary<string, Font>();

        private static Font Pick(string family, float pt, FontStyle style)
        {
            string key = family + "|" + pt + "|" + (int)style;
            if (_c.ContainsKey(key)) return _c[key];
            Font f;
            try { f = new Font(family, pt, style, GraphicsUnit.Point); }
            catch
            {
                try { f = new Font("Microsoft YaHei UI", pt, style, GraphicsUnit.Point); }
                catch { f = SystemFonts.DefaultFont; }
            }
            _c[key] = f;
            return f;
        }

        /// <summary>标题/大字：思源黑体 Black。</summary>
        public static Font Display(float pt) { return Pick("Noto Sans SC Black", pt, FontStyle.Regular); }
        /// <summary>正文：思源黑体常规。</summary>
        public static Font Body(float pt) { return Pick("Noto Sans SC", pt, FontStyle.Regular); }
        /// <summary>小字/提示：思源黑体 DemiLight。</summary>
        public static Font Small(float pt) { return Pick("Noto Sans SC DemiLight", pt, FontStyle.Regular); }
        /// <summary>数字（01 / 02）：Arial Black。</summary>
        public static Font Num(float pt) { return Pick("Arial Black", pt, FontStyle.Regular); }
    }

    /// <summary>P5 标题块：红斜条 + 编号 + 英文小标 + 中文大标题 + 红短线。</summary>
    public class P5Title : Control
    {
        public string Num = "01";
        public string Kicker = "INTRO";
        public string Cn = "";

        public P5Title()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int w = Width, h = Height;
                if (w < 80 || h < 24) return;

                // 红斜条
                PointF[] sl = { new PointF(0, 4), new PointF(9, 4), new PointF(5, 22), new PointF(-4, 22) };
                using (SolidBrush b = new SolidBrush(P3.Brand)) g.FillPolygon(b, sl);

                // 编号 + 英文小标
                P3Paint.SolidText(g, Num, P5Font.Num(9.5f), new Rectangle(12, 2, 40, 22),
                    Color.FromArgb(18, 26, 38), 0f, StringAlignment.Near, StringAlignment.Center);
                P3Paint.SolidText(g, Kicker, P5Font.Body(7.5f), new Rectangle(38, 2, w - 48, 22),
                    Color.FromArgb(130, 140, 154), 0f, StringAlignment.Near, StringAlignment.Center);

                // 中文大标题
                P3Paint.SolidText(g, Cn, P5Font.Display(17f), new Rectangle(2, 15, w - 8, 34),
                    Color.FromArgb(14, 22, 34), 0f, StringAlignment.Near, StringAlignment.Center);

                // 底部红短线
                using (SolidBrush lb = new SolidBrush(P3.Brand))
                    g.FillRectangle(lb, 2, h - 6, 56, 4);
            }
            catch { }
        }
    }

    /// <summary>P5 复选框：斜切红框 + 白勾 + 思源黑体文字。</summary>
    public class P5Check : Control
    {
        private bool _checked;
        private bool _hover;

        public event EventHandler Changed;

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); if (Changed != null) Changed(this, EventArgs.Empty); } }
        }

        public P5Check()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            TabStop = false;
            Font = P5Font.Body(9f);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                int bs = 17;
                Rectangle box = new Rectangle(0, (Height - bs) / 2, bs, bs);
                PointF[] shape = { new PointF(box.Left + 3, box.Top), new PointF(box.Right, box.Top),
                                   new PointF(box.Right - 3, box.Bottom), new PointF(box.Left, box.Bottom) };
                if (_checked)
                {
                    using (SolidBrush b = new SolidBrush(P3.Brand)) g.FillPolygon(b, shape);
                    using (Pen p = new Pen(Color.White, 2.2f))
                    {
                        g.DrawLine(p, box.Left + 5, box.Top + 9, box.Left + 8, box.Top + 12);
                        g.DrawLine(p, box.Left + 8, box.Top + 12, box.Right - 5, box.Top + 5);
                    }
                }
                else
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 252, 255))) g.FillPolygon(b, shape);
                    using (Pen p = new Pen(Color.FromArgb(_hover ? 210 : 150, 96, 108, 124), 1.4f)) g.DrawPolygon(p, shape);
                }

                Color fg = _hover ? Color.FromArgb(10, 16, 26) : Color.FromArgb(40, 52, 68);
                TextRenderer.DrawText(g, Text, Font, new Rectangle(bs + 10, 0, Width - bs - 10, Height), fg,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    | TextFormatFlags.EndEllipsis);
            }
            catch { }
        }
    }
}