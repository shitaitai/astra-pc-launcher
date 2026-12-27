using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 安装程序的引导条（P5 版）：三块斜切板轮流点亮，
    /// 点亮的那块是红刀 + 白字，没点亮的是纸白 + 墨字。
    /// </summary>
    public class ZIntroPanel : Control
    {
        private int _step;
        private Timer _tm;

        private static readonly string[] Titles = new string[] { L.T("整合包"), L.T("选排序"), L.T("点启动") };
        private static readonly string[] Caps = new string[] {
            L.T("整合包就是「游戏本体 + 一堆模组 + 一份排序表」。"),
            L.T("不同的排序 = 不同的玩法（比如带不带 RJW），启动器帮你挑。"),
            L.T("点一下【启动游戏】：备份原配置 → 写入整合包配置 → 写好排序 → 开玩。")
        };

        public ZIntroPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            TabStop = false;
            _tm = new Timer();
            _tm.Interval = 1800;
            _tm.Tick += delegate
            {
                _step = (_step + 1) % 3;
                Invalidate();
            };
            _tm.Start();
        }

        protected override void Dispose(bool disposing)
        {
            try { if (_tm != null) { _tm.Stop(); _tm.Dispose(); _tm = null; } } catch { }
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Rectangle cr = ClientRectangle;
                if (cr.Width < 160 || cr.Height < 90) return;

                int gap = 12;
                int capH = 30;
                int cardH = cr.Height - capH - 10;
                if (cardH < 60) cardH = 60;
                int cardW = (cr.Width - gap * 2) / 3;

                for (int i = 0; i < 3; i++)
                {
                    Rectangle r = new Rectangle(i * (cardW + gap), 0, cardW, cardH);
                    bool act = (i == _step);

                    if (act)
                    {
                        P3Paint.Plate(g, r, -7f, P3.Brand, Color.Transparent, 0f,
                            Color.FromArgb(70, 0, 0, 0), 7, 7);
                        // 红板右下角补一块白斜条（P5 惯用的对撞）
                        using (SolidBrush wb = new SolidBrush(Color.FromArgb(235, 245, 250)))
                        {
                            PointF[] wp = { new PointF(r.Right - 34, r.Bottom - 8), new PointF(r.Right - 16, r.Bottom - 8),
                                            new PointF(r.Right - 6, r.Bottom - 22), new PointF(r.Right - 24, r.Bottom - 22) };
                            g.FillPolygon(wb, wp);
                        }
                    }
                    else
                    {
                        P3Paint.Plate(g, r, -7f, Color.White, Color.FromArgb(60, 120, 132, 150), 1.2f,
                            Color.FromArgb(18, 0, 0, 0), 4, 4);
                    }

                    Color fg = act ? Color.White : Color.FromArgb(18, 26, 38);
                    Color sub = act ? Color.FromArgb(255, 226, 232) : Color.FromArgb(110, 122, 138);

                    // 编号
                    P3Paint.SolidText(g, "0" + (i + 1), P3.D(21f),
                        new Rectangle(r.X + 16, r.Y + 6, r.Width - 28, 34), fg, -7f,
                        StringAlignment.Near, StringAlignment.Center);

                    // 图标（右侧小图形）
                    Rectangle ic = new Rectangle(r.Right - 58, r.Y + 12, 36, 30);
                    DrawIcon(g, i, ic, fg);

                    // 标题
                    P3Paint.SolidText(g, Titles[i], P3.C(9.5f, true),
                        new Rectangle(r.X + 16, r.Y + 40, r.Width - 28, 22), fg, -7f,
                        StringAlignment.Near, StringAlignment.Center);

                    // 底部细条：亮的用白，暗的用灰
                    using (SolidBrush bar = new SolidBrush(sub))
                        g.FillRectangle(bar, r.X + 16, r.Bottom - 12, Math.Max(12, r.Width - 34), 3);
                }

                // 说明 + 三个短斜条指示
                Rectangle cap = new Rectangle(2, cardH + 8, cr.Width - 70, capH);
                P3Paint.SolidText(g, Caps[_step], P3.C(8.5f, false), cap,
                    Color.FromArgb(62, 74, 90), -6f, StringAlignment.Near, StringAlignment.Center);

                for (int i = 0; i < 3; i++)
                {
                    Rectangle d = new Rectangle(cr.Width - 60 + i * 20, cardH + 12, 16, 6);
                    using (SolidBrush b = new SolidBrush(i == _step ? P3.Brand : Color.FromArgb(190, 198, 210)))
                        g.FillRectangle(b, d);
                }
            }
            catch { }
        }

        private void DrawIcon(Graphics g, int kind, Rectangle r, Color c)
        {
            if (kind == 0)
            {
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillRectangle(b, new Rectangle(r.X + 4, r.Y + 8, r.Width - 8, r.Height - 10));
                    g.FillRectangle(b, new Rectangle(r.X + 9, r.Y + 3, 15, 8));
                }
            }
            else if (kind == 1)
            {
                using (SolidBrush b = new SolidBrush(c))
                {
                    for (int i = 0; i < 3; i++)
                        g.FillRectangle(b, new Rectangle(r.X + 4 + i * 3, r.Y + 4 + i * 8, r.Width - 8, 4));
                }
            }
            else
            {
                using (Pen p = new Pen(c, 2.6f)) g.DrawEllipse(p, r.X + 4, r.Y + 2, r.Height - 6, r.Height - 6);
                PointF[] tri = { new PointF(r.X + 16, r.Y + 7), new PointF(r.X + 16, r.Y + r.Height - 9),
                                 new PointF(r.X + r.Height - 10, r.Y + (r.Height - 2) / 2) };
                using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, tri);
            }
        }
    }
}
