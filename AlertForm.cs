using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    public enum AlertKind { Error, Warn, Info }

    // =====================================================================
    //  自绘告警窗：和进度窗、更新窗同一套皮（深色 + 网格 + 斜切 + 渐变顶条）。
    //  文字只留三块：一行结论、一行高亮关键值、三条短建议。
    // =====================================================================
    public class AlertForm : Form
    {
        public AlertKind Kind = AlertKind.Error;
        public string Headline = "";
        public string SubLine = "";
        public string BigValue = "";
        public string BigUnit = "";
        public string BigNote = "";
        public string Body = "";
        public List<string> Steps = new List<string>();
        public string FootNote = "";
        public string PrimaryText = "";
        public string SecondText = "";
        public Action OnPrimary;
        public Action OnSecond;

        private Rectangle _rPrimary, _rSecond, _rClose;
        private bool _hP, _hS, _hC;
        private bool _drag;
        private Point _dragPt;
        private string _toast = "";
        private DateTime _toastAt = DateTime.MinValue;

        public AlertForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 434);
            ShowInTaskbar = false;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(4, 8, 16);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            KeyPreview = true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            base.OnKeyDown(e);
        }

        // ── 主题 ───────────────────────────────────────────────
        private Color Main()
        {
            switch (Kind)
            {
                case AlertKind.Warn: return Pal.WarnBorder;
                case AlertKind.Info: return Pal.Accent;
                default: return Pal.Danger;
            }
        }

        // ── 从旧的大段文字里提炼成简报 ─────────────────────────
        public static AlertForm FromMessage(string msg, string headline, AlertKind kind)
        {
            AlertForm a = new AlertForm();
            a.Kind = kind;
            a.Headline = headline;
            StringBuilder body = new StringBuilder();
            bool inSteps = false;

            string[] lines = (msg == null ? "" : msg).Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0) continue;

                if (t.StartsWith(L.T("退出代码")))
                {
                    string rest = t;
                    int p = t.IndexOf('：');
                    if (p < 0) p = t.IndexOf(':');
                    if (p >= 0) rest = t.Substring(p + 1);
                    rest = rest.Trim();
                    int b1 = rest.IndexOf('（');
                    int b2 = rest.IndexOf('(');
                    int cut = b1 >= 0 ? b1 : b2;
                    if (cut > 0)
                    {
                        a.BigValue = rest.Substring(0, cut).Trim();
                        string unit = rest.Substring(cut).Trim().Trim('（', '）', '(', ')');
                        a.BigUnit = unit;
                    }
                    else a.BigValue = rest;
                    continue;
                }
                if (t.StartsWith(L.T("含义")))
                {
                    int p = t.IndexOf('：');
                    if (p < 0) p = t.IndexOf(':');
                    if (p >= 0) a.BigNote = t.Substring(p + 1).Trim();
                    continue;
                }
                if (t.IndexOf(L.T("建议按这个顺序")) >= 0 || t.IndexOf(L.T("建议按")) == 0)
                {
                    inSteps = true;
                    continue;
                }
                if (inSteps && (t[0] == '①' || t[0] == '②' || t[0] == '③' || t[0] == '·' || t[0] == '-'))
                {
                    string s = t.Substring(1).Trim();
                    if (s.StartsWith("：")) s = s.Substring(1).Trim();
                    if (s.Length > 0) a.Steps.Add(s);
                    continue;
                }
                if (body.Length < 140)
                {
                    // 标题已经说过"没启动/崩了"，这类复述句不再占地方
                    bool repeat = t.IndexOf(L.T("崩了")) >= 0 || t.IndexOf(L.T("失败")) >= 0
                        || t.IndexOf(L.T("没能")) >= 0;
                    if (!repeat) body.AppendLine(t);
                }
            }

            a.Body = body.ToString().Trim();
            if (a.Steps.Count > 3) a.Steps.RemoveRange(3, a.Steps.Count - 3);
            a.FitHeight();
            return a;
        }

        /// <summary>按实际内容算高度，别留一大片空。</summary>
        public void FitHeight()
        {
            int h = 96;                                                   // 标题区
            if (!string.IsNullOrEmpty(BigValue)) h += 92 + 18;            // 高亮块
            if (!string.IsNullOrEmpty(Body)) h += 46;                     // 正文
            if (Steps.Count > 0) h += 24 + Steps.Count * 25;              // 建议
            h += 56 + 22;                                                 // 按钮区 + 收尾留白
            ClientSize = new Size(720, Math.Max(300, h));
        }

        // ── 绘制 ───────────────────────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int W = Width, H = Height;
            Color c = Main();

            // 底：渐变 + 透视网格 + 斜纹
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(9, 16, 30), Color.FromArgb(2, 6, 14), LinearGradientMode.Vertical))
                g.FillRectangle(b, new Rectangle(0, 0, W, H));
            int hz = (int)(H * 0.70);
            using (Pen pen = new Pen(Color.FromArgb(12, c), 1f))
            {
                for (int i = -10; i <= 10; i++)
                    g.DrawLine(pen, W / 2f + i * 40f, hz, W / 2f + i * 260f, H);
                for (int i = 1; i <= 8; i++)
                {
                    float t = (float)i / 8f;
                    int yy = hz + (int)((H - hz) * t * t);
                    g.DrawLine(pen, 0, yy, W, yy);
                }
            }
            using (Pen pen = new Pen(Color.FromArgb(6, Color.White), 1f))
                for (int x = -H; x < W; x += 10) g.DrawLine(pen, x, H, x + H, 0);

            // 顶条
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, W, 4),
                c, Pal.Accent, LinearGradientMode.Horizontal))
                g.FillRectangle(b, 0, 0, W, 3);
            using (SolidBrush b = new SolidBrush(c))
            {
                Point[] tri = new Point[] { new Point(0, 0), new Point(96, 0), new Point(78, 8) };
                g.FillPolygon(b, tri);
            }

            // 外框 + 四角
            using (Pen p = new Pen(Color.FromArgb(60, c), 1f)) g.DrawRectangle(p, 0, 0, W - 1, H - 1);
            using (Pen p = new Pen(Color.FromArgb(170, c), 1.5f))
            {
                int l = 14;
                g.DrawLine(p, 3, 3, 3 + l, 3); g.DrawLine(p, 3, 3, 3, 3 + l);
                g.DrawLine(p, W - 4, 3, W - 4 - l, 3); g.DrawLine(p, W - 4, 3, W - 4, 3 + l);
                g.DrawLine(p, 3, H - 4, 3 + l, H - 4); g.DrawLine(p, 3, H - 4, 3, H - 4 - l);
                g.DrawLine(p, W - 4, H - 4, W - 4 - l, H - 4); g.DrawLine(p, W - 4, H - 4, W - 4, H - 4 - l);
            }

            // 图标
            int ix = 40, iy = 34, ir = 15;
            using (SolidBrush b = new SolidBrush(Color.FromArgb(40, c))) g.FillEllipse(b, ix, iy, ir * 2, ir * 2);
            using (Pen p = new Pen(c, 1.8f)) g.DrawEllipse(p, ix, iy, ir * 2, ir * 2);
            using (Pen p = new Pen(c, 2.2f))
            {
                if (Kind == AlertKind.Info)
                {
                    g.DrawLine(p, ix + ir, iy + ir - 2, ix + ir, iy + ir + 7);
                    using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, ix + ir - 1.5f, iy + ir - 8, 3, 3);
                }
                else
                {
                    g.DrawLine(p, ix + ir, iy + 7, ix + ir, iy + ir + 4);
                    using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, ix + ir - 1.5f, iy + ir + 8, 3, 3);
                }
            }

            // 标题
            using (Font f = Fonts.B(16f))
            using (SolidBrush b = new SolidBrush(Pal.TextMain))
                g.DrawString(Headline, f, b, 40 + ir * 2 + 16, 28);
            if (!string.IsNullOrEmpty(SubLine))
            {
                using (Font f = Fonts.F(8.5f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                    g.DrawString(SubLine, f, b, 40 + ir * 2 + 17, 58);
            }

            // 高亮关键值块：左边大字，右边一句话，互不压
            int y = 92;
            if (!string.IsNullOrEmpty(BigValue))
            {
                Rectangle r = new Rectangle(40, y, W - 80, 92);
                using (GraphicsPath p = Draw.Round(r, 6))
                {
                    using (LinearGradientBrush lb = new LinearGradientBrush(r,
                        Color.FromArgb(52, c), Color.FromArgb(14, c), LinearGradientMode.Horizontal))
                        g.FillPath(lb, p);
                    using (Pen pen = new Pen(Color.FromArgb(150, c), 1f)) g.DrawPath(pen, p);
                }
                using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, r.X + 1, r.Y + 8, 3, r.Height - 16);

                // 数字列（固定 210 宽，居中）
                Rectangle numR = new Rectangle(r.X + 16, r.Y + 6, 200, r.Height - 12);
                float valW;
                using (Font f = new Font("Consolas", 30f, FontStyle.Bold, GraphicsUnit.Point))
                using (SolidBrush b = new SolidBrush(c))
                {
                    SizeF sz = g.MeasureString(BigValue, f, PointF.Empty, StringFormat.GenericTypographic);
                    valW = sz.Width;
                    float nx = numR.X + (numR.Width - sz.Width) / 2f - (string.IsNullOrEmpty(BigUnit) ? 0 : 10);
                    float ny = numR.Y + (numR.Height - sz.Height) / 2f - 8;
                    g.DrawString(BigValue, f, b, nx, ny, StringFormat.GenericTypographic);
                    if (!string.IsNullOrEmpty(BigUnit))
                    {
                        using (Font fu = new Font("Consolas", 8.5f, FontStyle.Regular, GraphicsUnit.Point))
                        {
                            SizeF su = g.MeasureString(BigUnit, fu, PointF.Empty, StringFormat.GenericTypographic);
                            float ux = nx + sz.Width + 5;
                            float uy = ny + su.Height * 0.55f;
                            if (ux + su.Width > numR.Right + 10) { ux = nx; uy = ny - su.Height - 1; }
                            using (SolidBrush bu = new SolidBrush(Color.FromArgb(175, c)))
                                g.DrawString(BigUnit, fu, bu, ux, uy, StringFormat.GenericTypographic);
                        }
                    }
                }
                using (Font f = Fonts.F(8f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                {
                    SizeF sz = g.MeasureString(L.T("退出代码"), f);
                    g.DrawString(L.T("退出代码"), f, b, numR.X + (numR.Width - sz.Width) / 2f, numR.Bottom - sz.Height);
                }

                // 竖分隔
                using (Pen pen = new Pen(Color.FromArgb(60, c), 1f))
                    g.DrawLine(pen, r.X + 228, r.Y + 18, r.X + 228, r.Bottom - 18);

                // 右：一句话含义（竖直居中，最多两行）
                if (!string.IsNullOrEmpty(BigNote))
                {
                    RectangleF nr = new RectangleF(r.X + 244, r.Y + 14, r.Width - 262, r.Height - 20);
                    using (Font f = Fonts.B(10.5f))
                    using (SolidBrush b = new SolidBrush(Pal.TextMain))
                    {
                        StringFormat sf = new StringFormat();
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        g.DrawString(BigNote, f, b, nr, sf);
                        sf.Dispose();
                    }
                }
                y = r.Bottom + 18;
            }

            // 正文（最多两行，压短）
            if (!string.IsNullOrEmpty(Body))
            {
                using (Font f = Fonts.F(9f))
                using (SolidBrush b = new SolidBrush(Pal.TextSub))
                {
                    RectangleF br = new RectangleF(40, y, W - 80, 42);
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    g.DrawString(Body, f, b, br, sf);
                    sf.Dispose();
                }
                y += 46;
            }

            // 三条建议
            if (Steps.Count > 0)
            {
                using (Font f = Fonts.F(8f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                    g.DrawString(L.T("按这个顺序试"), f, b, 40, y);
                y += 22;
                for (int i = 0; i < Steps.Count; i++)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(26, c)))
                        g.FillEllipse(b, 40, y + 2, 16, 16);
                    using (Font f = Fonts.B(8.5f))
                    using (SolidBrush b = new SolidBrush(c))
                    {
                        SizeF sz = g.MeasureString((i + 1).ToString(), f);
                        g.DrawString((i + 1).ToString(), f, b, 40 + (16 - sz.Width) / 2, y + 2 + (16 - sz.Height) / 2);
                    }
                    using (Font f = Fonts.F(9.5f))
                    using (SolidBrush b = new SolidBrush(Pal.TextMain))
                        g.DrawString(Steps[i], f, b, 64, y + 1);
                    y += 24;
                }
            }

            // 底部：脚注 + 按钮
            int by = H - 50;
            using (Pen p = new Pen(Color.FromArgb(36, c), 1f)) g.DrawLine(p, 40, by - 16, W - 40, by - 16);
            if (!string.IsNullOrEmpty(FootNote))
            {
                using (Font f = Fonts.F(8f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                {
                    RectangleF fr = new RectangleF(40, by - 13, W - 80, 15);
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisPath;
                    g.DrawString(FootNote, f, b, fr, sf);
                    sf.Dispose();
                }
            }

            _rClose = new Rectangle(W - 40 - 88, by, 88, 32);
            DrawBtn(g, _rClose, L.T("关闭"), _hC, Palette(false));

            if (!string.IsNullOrEmpty(SecondText))
            {
                _rSecond = new Rectangle(_rClose.X - 8 - 132, by, 132, 32);
                DrawBtn(g, _rSecond, SecondText, _hS, Pal.TextSub);
            }
            else _rSecond = Rectangle.Empty;

            if (!string.IsNullOrEmpty(PrimaryText))
            {
                int px = _rSecond.IsEmpty ? _rClose.X - 8 - 156 : _rSecond.X - 8 - 156;
                _rPrimary = new Rectangle(px, by, 156, 32);
                DrawBtn(g, _rPrimary, PrimaryText, _hP, c);
            }
            else _rPrimary = Rectangle.Empty;

            // toast
            if (_toast.Length > 0 && (DateTime.Now - _toastAt).TotalSeconds < 2.4)
            {
                using (Font f = Fonts.F(8.5f))
                using (SolidBrush b = new SolidBrush(Pal.OkGreen))
                {
                    SizeF sz = g.MeasureString(_toast, f);
                    g.DrawString(_toast, f, b, (W - sz.Width) / 2, H - 24);
                }
            }
        }

        private Color Palette(bool hot) { return Pal.TextSub; }

        private void DrawBtn(Graphics g, Rectangle r, string text, bool hot, Color c)
        {
            using (GraphicsPath p = Draw.Round(r, 4))
            {
                using (SolidBrush b = new SolidBrush(hot ? Color.FromArgb(76, c) : Color.FromArgb(16, c))) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(hot ? 235 : 120, c), 1f)) g.DrawPath(pen, p);
            }
            using (Font f = Fonts.B(9f))
            using (SolidBrush b = new SolidBrush(c))
            {
                SizeF sz = g.MeasureString(text, f);
                g.DrawString(text, f, b, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
            }
        }

        // ── 交互 ───────────────────────────────────────────────
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool p = !_rPrimary.IsEmpty && _rPrimary.Contains(e.Location);
            bool s = !_rSecond.IsEmpty && _rSecond.Contains(e.Location);
            bool cl = _rClose.Contains(e.Location);
            if (_drag)
            {
                Left += e.X - _dragPt.X;
                Top += e.Y - _dragPt.Y;
            }
            if (p != _hP || s != _hS || cl != _hC)
            {
                _hP = p; _hS = s; _hC = cl;
                Cursor = (p || s || cl) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hP = _hS = _hC = false;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (!_rPrimary.IsEmpty && _rPrimary.Contains(e.Location))
                {
                    if (OnPrimary != null) OnPrimary();
                    DialogResult = DialogResult.OK;
                    Close();
                    return;
                }
                if (!_rSecond.IsEmpty && _rSecond.Contains(e.Location))
                {
                    if (OnSecond != null) OnSecond();
                    _toast = L.T("已复制到剪贴板");
                    _toastAt = DateTime.Now;
                    Invalidate();
                    return;
                }
                if (_rClose.Contains(e.Location)) { DialogResult = DialogResult.Cancel; Close(); return; }
                _drag = true; _dragPt = e.Location;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _drag = false;
            base.OnMouseUp(e);
        }
    }
}
