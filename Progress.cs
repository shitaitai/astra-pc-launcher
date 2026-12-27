using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  统一下载/安装进度
    //  —— 二源整合包下载、极简包安装、模组自动补齐，全都往这一个模型上报。
    //     算法：总分 = 阶段权重之和；阶段内 = 已完成条目占比 + 当前条目子进度。
    // =====================================================================
    public class PackProgress
    {
        private readonly object _lk = new object();

        private string _stage = "";
        private string _detail = "";
        private string _extra = "";
        private double _pct;
        private double _sub = -1;
        private bool _done;
        private bool _failed;
        private string _error = "";
        private DateTime _start = DateTime.Now;
        private double _lastPct;
        private DateTime _lastTick = DateTime.Now;
        private double _speed;          // 百分比/秒，用来估剩余时间

        public PackProgress() { }

        public PackProgress(string stage) { _stage = stage; _start = DateTime.Now; }

        public void Reset(string stage)
        {
            lock (_lk)
            {
                _stage = stage; _detail = ""; _extra = ""; _pct = 0; _sub = -1;
                _done = false; _failed = false; _error = "";
                _start = DateTime.Now; _lastPct = 0; _lastTick = DateTime.Now; _speed = 0;
            }
        }

        /// <summary>pct 0~100；sub 0~100，传 -1 表示没有子进度。</summary>
        public void Set(string stage, string detail, double pct, double sub, string extra)
        {
            lock (_lk)
            {
                if (!string.IsNullOrEmpty(stage)) _stage = stage;
                if (detail != null) _detail = detail;
                _pct = pct < 0 ? 0 : (pct > 100 ? 100 : pct);
                _sub = sub;

                DateTime now = DateTime.Now;
                double dt = (now - _lastTick).TotalSeconds;
                if (dt >= 0.4)
                {
                    double dp = _pct - _lastPct;
                    double inst = dp / dt;
                    // 指数平滑，别让数字乱跳
                    _speed = _speed <= 0 ? inst : _speed * 0.7 + inst * 0.3;
                    _lastPct = _pct;
                    _lastTick = now;
                }

                if (!string.IsNullOrEmpty(extra)) _extra = extra;
                else if (_speed > 0.05 && _pct < 99.9)
                {
                    double left = (100 - _pct) / _speed;
                    _extra = left >= 1
                        ? (left < 90 ? L.T("约剩 ") + ((int)Math.Ceiling(left)) + " 秒" : L.T("约剩 ") + ((int)Math.Round(left / 60.0)) + " 分钟")
                        : "";
                }
            }
        }

        public void Set(string stage, string detail, double pct) { Set(stage, detail, pct, -1, null); }

        public void Sub(double sub) { lock (_lk) { _sub = sub; } }

        public void Done(string detail)
        {
            lock (_lk)
            {
                _pct = 100; _sub = -1; _done = true; _failed = false;
                if (!string.IsNullOrEmpty(detail)) _detail = detail;
                _extra = "";
            }
        }

        public void Fail(string err)
        {
            lock (_lk) { _failed = true; _done = false; _error = err == null ? "" : err; }
        }

        public bool IsDone { get { lock (_lk) return _done; } }
        public bool IsFailed { get { lock (_lk) return _failed; } }

        public void Snapshot(out string stage, out string detail, out double pct, out double sub,
            out string extra, out bool done, out bool failed, out string err)
        {
            lock (_lk)
            {
                stage = _stage; detail = _detail; pct = _pct; sub = _sub; extra = _extra;
                done = _done; failed = _failed; err = _error;
            }
        }
    }

    // =====================================================================
    //  进度条控件（P3 风格自绘）
    //  —— 斜切外框 + 渐变填充 + 流动斜纹 + 头部扫描光 + 百分比滚动。
    //     高度建议 92~110：上面标题行、中间进度条、下面明细行。
    // =====================================================================
    public class ProgressStrip : Control
    {
        public PackProgress Model;
        private Timer _tm;
        private float _phase;
        private double _shownPct;     // 平滑追赶的显示值
        private bool _blink;

        public Color Bar1 = Color.Empty;   // 空则跟随主题
        public Color Bar2 = Color.Empty;
        public bool ShowHeadline = true;
        public bool ShowTicks = true;      // 轨道下的 10 格刻度

        public ProgressStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Height = 104;
            _tm = new Timer();
            _tm.Interval = 33;
            _tm.Tick += delegate
            {
                _phase += 0.055f;
                if (_phase > 1000f) _phase -= 1000f;
                double target = 0;
                if (Model != null)
                {
                    string s, d, e, err; double p, sub; bool done, failed;
                    Model.Snapshot(out s, out d, out p, out sub, out e, out done, out failed, out err);
                    target = p;
                }
                // 显示值追上去，进度不会一帧跳一格
                double diff = target - _shownPct;
                if (Math.Abs(diff) < 0.15) _shownPct = target;
                else _shownPct += diff * 0.18;
                if (Model == null || target < 0) _blink = !_blink;
                Invalidate();
            };
            _tm.Start();
        }

        protected override void Dispose(bool disposing)
        {
            try { if (_tm != null) { _tm.Stop(); _tm.Dispose(); _tm = null; } } catch { }
            base.Dispose(disposing);
        }

        private static GraphicsPath Slant(Rectangle r, int s)
        {
            GraphicsPath p = new GraphicsPath();
            if (r.Width <= s * 2 || r.Height <= 2) { p.AddRectangle(r); return p; }
            p.AddPolygon(new Point[] {
                new Point(r.X + s, r.Y),
                new Point(r.Right, r.Y),
                new Point(r.Right - s, r.Bottom),
                new Point(r.X, r.Bottom)
            });
            return p;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            string stage = "", detail = "", extra = "", err = "";
            double pct = 0, sub = -1;
            bool done = false, failed = false;
            if (Model != null) Model.Snapshot(out stage, out detail, out pct, out sub, out extra, out done, out failed, out err);

            Color c1 = Bar1 == Color.Empty ? Pal.Danger : Bar1;
            Color c2 = Bar2 == Color.Empty ? Pal.Accent : Bar2;
            if (done) { c1 = Pal.OkGreen; c2 = Color.FromArgb(160, 255, 226); }
            if (failed) { c1 = Pal.Danger; c2 = Color.FromArgb(255, 130, 150); }

            int y = 0;
            // ── 标题行 ───────────────────────────────────────
            if (ShowHeadline)
            {
                using (Font fb = Fonts.B(9.5f))
                using (SolidBrush b = new SolidBrush(done ? Pal.OkGreen : Pal.TextSub))
                    g.DrawString(stage, fb, b, 2, y);

                // 右侧百分比
                string ptxt = failed ? L.T("失败") : (_shownPct < 0 ? "--" : ((int)Math.Round(_shownPct)) + "%");
                using (Font fp = Fonts.B(failed ? 11f : 17f))
                {
                    SizeF sz = g.MeasureString(ptxt, fp);
                    float px = Width - sz.Width - 2;
                    using (LinearGradientBrush lb = new LinearGradientBrush(
                        new RectangleF(px, y, sz.Width + 1, sz.Height), c1, c2, LinearGradientMode.Horizontal))
                        g.DrawString(ptxt, fp, lb, px, y - 4 + (failed ? 6 : 0));
                }
                y += 30;
            }

            // ── 进度条 ───────────────────────────────────────
            int barH = Math.Max(14, Math.Min(24, Height - y - 30));
            Rectangle bar = new Rectangle(2, y, Width - 6, barH);

            // 底色
            using (GraphicsPath bgp = Slant(bar, 10))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 4, 12, 24))) g.FillPath(b, bgp);
                using (Pen p = new Pen(Color.FromArgb(70, Pal.Accent), 1f)) g.DrawPath(p, bgp);
            }

            double shown = _shownPct;
            if (Model == null && pct == 0) shown = -1;   // 还没开始 → 扫描态

            int pad = 3;
            Rectangle track = new Rectangle(bar.X + pad, bar.Y + pad, Math.Max(1, bar.Width - pad * 2), Math.Max(1, bar.Height - pad * 2));
            RectangleF fillR;

            if (shown < 0)
            {
                // 不确定态：一块光带左右来回扫
                float t = (float)((Math.Sin(_phase * 0.9) + 1) / 2);
                float w = track.Width * 0.26f;
                float x = track.X + (track.Width - w) * t;
                fillR = new RectangleF(x, track.Y, w, track.Height);
                using (GraphicsPath fp = Slant(new Rectangle((int)fillR.X, (int)fillR.Y, (int)fillR.Width, (int)fillR.Height), 8))
                using (LinearGradientBrush lb = new LinearGradientBrush(
                    new RectangleF(fillR.X, fillR.Y, Math.Max(2, fillR.Width), Math.Max(2, fillR.Height)),
                    Color.FromArgb(40, c1), Color.FromArgb(220, c2), LinearGradientMode.Horizontal))
                    g.FillPath(lb, fp);
            }
            else
            {
                float w = (float)(track.Width * (shown / 100.0));
                if (w < 1 && shown > 0) w = 1;
                fillR = new RectangleF(track.X, track.Y, w, track.Height);

                if (fillR.Width > 1)
                {
                    using (GraphicsPath fp = Slant(new Rectangle((int)fillR.X, (int)fillR.Y,
                        Math.Max(2, (int)fillR.Width), (int)fillR.Height), 8))
                    {
                        using (LinearGradientBrush lb = new LinearGradientBrush(
                            new RectangleF(fillR.X, fillR.Y, Math.Max(2, fillR.Width), Math.Max(2, fillR.Height)),
                            c1, c2, LinearGradientMode.Horizontal))
                            g.FillPath(lb, fp);

                        // 流动斜纹（裁在填充区内，才不会糊到轨道外）
                        Region old = g.Clip;
                        g.SetClip(fp, CombineMode.Intersect);
                        float off = (_phase * 26f) % 18f;
                        using (Pen sp = new Pen(Color.FromArgb(38, Color.White), 6f))
                        {
                            for (float x = fillR.X - 40 + off; x < fillR.Right + 40; x += 18f)
                                g.DrawLine(sp, x, fillR.Bottom + 10, x + 20, fillR.Y - 10);
                        }
                        g.Clip = old;

                        // 头部高光
                        if (!done && fillR.Width > 20)
                        {
                            RectangleF head = new RectangleF(fillR.Right - 26, fillR.Y, 26, fillR.Height);
                            using (LinearGradientBrush hb = new LinearGradientBrush(
                                head, Color.FromArgb(0, Color.White), Color.FromArgb(190, Color.White), LinearGradientMode.Horizontal))
                            using (GraphicsPath hp = Slant(new Rectangle((int)head.X, (int)head.Y, (int)head.Width, (int)head.Height), 8))
                                g.FillPath(hb, hp);
                        }
                    }
                }
            }

            // 轨道内刻度：每 10% 一格（跨过当前进度的变亮）
            if (ShowTicks && bar.Width > 120)
            {
                float sp = (float)_shownPct;
                using (Pen dim = new Pen(Color.FromArgb(46, Pal.Accent), 1f))
                using (Pen lit = new Pen(Color.FromArgb(170, 255, 255, 255), 1f))
                {
                    for (int i = 1; i < 10; i++)
                    {
                        int tx = bar.X + (int)(bar.Width * i / 10.0);
                        int len = (i % 5 == 0) ? 7 : 4;
                        g.DrawLine(sp >= i * 10 ? lit : dim, tx, bar.Bottom - 2, tx, bar.Bottom - 2 - len);
                    }
                }
            }

            // 子进度：贴在进度条底部的一条细线
            if (sub >= 0 && sub <= 100 && !done && !failed)
            {
                int sh = 4;
                RectangleF sr = new RectangleF(track.X, bar.Bottom - sh - 2, (float)(track.Width * (sub / 100.0)), sh);
                if (sr.Width > 1)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(200, Color.White)))
                        g.FillRectangle(b, sr);
                }
            }

            // ── 明细行 ───────────────────────────────────────
            int by = bar.Bottom + 6;
            using (Font fd = Fonts.F(8.5f))
            using (SolidBrush b = new SolidBrush(Pal.TextMain))
            {
                string dtxt = failed ? (L.T("失败：") + err) : detail;
                if (dtxt != null && dtxt.Length > 0)
                {
                    float ew = 0;
                    if (!string.IsNullOrEmpty(extra))
                        using (Font fe = Fonts.F(8.5f))
                            ew = g.MeasureString(extra, fe).Width + 12;
                    RectangleF r = new RectangleF(2, by, Math.Max(10, Width - ew - 4), 20);
                    StringFormat sf = new StringFormat();
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    g.DrawString(dtxt, fd, b, r, sf);
                    sf.Dispose();
                }
                else if (!string.IsNullOrEmpty(extra)) { }
            }
            if (!string.IsNullOrEmpty(extra) && !failed)
            {
                using (Font fe = Fonts.F(8.5f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                {
                    SizeF sz = g.MeasureString(extra, fe);
                    g.DrawString(extra, fe, b, Width - sz.Width - 2, by);
                }
            }

            // 完成：右下角一个小对勾；失败：一个小叉
            if (done || failed)
            {
                using (Pen p = new Pen(failed ? Pal.Danger : Pal.OkGreen, 2.4f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round;
                    float x = Width - 20, yy = bar.Y + bar.Height / 2f;
                    if (failed)
                    {
                        g.DrawLine(p, x - 6, yy - 6, x + 5, yy + 5);
                        g.DrawLine(p, x - 6, yy + 5, x + 5, yy - 6);
                    }
                    else
                    {
                        g.DrawLine(p, x - 7, yy, x - 2, yy + 5);
                        g.DrawLine(p, x - 2, yy + 5, x + 5, yy - 6);
                    }
                }
            }
        }
    }

    // =====================================================================
    //  安装/下载进度窗口：成套的背景、标题、进度条、日志尾巴
    // =====================================================================
    public class ProgressForm : Form
    {
        public PackProgress Progress;
        private ProgressStrip _strip;
        private TextBox _tail;
        private Label _hint;
        private Timer _tick;
        private string _title;
        private bool _finished;

        public bool Finished { get { return _finished; } }

        public ProgressForm(string title)
        {
            _title = title;
            Progress = new PackProgress(title);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 348);
            BackColor = Color.FromArgb(4, 8, 16);
            ShowInTaskbar = false;
            DoubleBuffered = true;

            _strip = new ProgressStrip();
            _strip.Model = Progress;
            _strip.ShowTicks = true;
            _strip.Bounds = new Rectangle(34, 70, 652, 104);
            Controls.Add(_strip);

            _hint = new Label();
            _hint.AutoSize = false;
            _hint.Bounds = new Rectangle(34, 30, 560, 26);
            _hint.Font = Fonts.B(12f);
            _hint.ForeColor = Pal.TextMain;
            _hint.BackColor = Color.Transparent;
            _hint.Text = title;
            Controls.Add(_hint);

            _tail = new TextBox();
            _tail.Multiline = true;
            _tail.ReadOnly = true;
            _tail.ScrollBars = ScrollBars.None;    // 自绘外框，不要那根灰滚动条
            _tail.BorderStyle = BorderStyle.None;
            _tail.BackColor = Color.FromArgb(3, 8, 16);
            _tail.ForeColor = Pal.TextFaint;
            _tail.Font = Fonts.F(8.5f);
            _tail.Bounds = new Rectangle(40, 196, 640, 108);
            Controls.Add(_tail);

            _tick = new Timer();
            _tick.Interval = 200;
            _tick.Tick += delegate { Pump(); };
            _tick.Start();
        }

        public void Log(string line)
        {
            try
            {
                if (_tail.Lines.Length > 200)
                {
                    string[] keep = new string[120];
                    Array.Copy(_tail.Lines, _tail.Lines.Length - 120, keep, 0, 120);
                    _tail.Lines = keep;
                }
                _tail.AppendText(DateTime.Now.ToString("HH:mm:ss ") + line + "\r\n");
                _tail.SelectionStart = _tail.Text.Length;
                _tail.ScrollToCaret();
            }
            catch { }
        }

        private void Pump()
        {
            if (Progress == null) return;
            string s, d, e, err; double p, sub; bool done, failed;
            Progress.Snapshot(out s, out d, out p, out sub, out e, out done, out failed, out err);
            if (done || failed)
            {
                _finished = true;
                try { _tick.Stop(); } catch { }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int W = Width, H = Height;

            // 底：竖向渐变
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(8, 16, 32), Color.FromArgb(2, 6, 14), LinearGradientMode.Vertical))
                g.FillRectangle(b, new Rectangle(0, 0, W, H));

            // 透视网格
            int hz = (int)(H * 0.72);
            using (Pen pen = new Pen(Color.FromArgb(12, Pal.Accent), 1f))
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
            // 斜纹
            using (Pen pen = new Pen(Color.FromArgb(6, Color.White), 1f))
                for (int x = -H; x < W; x += 10) g.DrawLine(pen, x, H, x + H, 0);

            // 顶栏：品红→青斜切色带
            using (LinearGradientBrush b = new LinearGradientBrush(
                new Rectangle(0, 0, W, 4), Pal.Danger, Pal.Accent, LinearGradientMode.Horizontal))
                g.FillRectangle(b, 0, 0, W, 3);
            using (SolidBrush b = new SolidBrush(Pal.Accent))
            {
                Point[] tri = new Point[] { new Point(0, 0), new Point(96, 0), new Point(78, 8) };
                g.FillPolygon(b, tri);
            }

            // 外框 + 四角
            using (Pen p = new Pen(Color.FromArgb(56, Pal.Accent), 1f))
                g.DrawRectangle(p, 0, 0, W - 1, H - 1);
            using (Pen p = new Pen(Color.FromArgb(160, Pal.Accent), 1.5f))
            {
                int l = 14;
                g.DrawLine(p, 3, 3, 3 + l, 3); g.DrawLine(p, 3, 3, 3, 3 + l);
                g.DrawLine(p, W - 4, 3, W - 4 - l, 3); g.DrawLine(p, W - 4, 3, W - 4, 3 + l);
                g.DrawLine(p, 3, H - 4, 3 + l, H - 4); g.DrawLine(p, 3, H - 4, 3, H - 4 - l);
                g.DrawLine(p, W - 4, H - 4, W - 4 - l, H - 4); g.DrawLine(p, W - 4, H - 4, W - 4, H - 4 - l);
            }

            // 标题左侧标记
            using (SolidBrush b = new SolidBrush(Pal.Accent)) g.FillRectangle(b, 34, 31, 3, 24);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, Pal.Accent))) g.FillRectangle(b, 40, 31, 1, 24);

            // 右上角流水标记
            using (Font f = Fonts.F(7.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, Pal.Accent)))
                g.DrawString("ZOGOS // PACK PIPELINE", f, b, W - 176, 34);

            // 日志窗自绘外框（TextBox 本身没边框）
            Rectangle logBox = new Rectangle(34, 190, 652, 120);
            using (GraphicsPath bp = Draw.Round(logBox, 4))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, 2, 7, 14))) g.FillPath(b, bp);
                using (Pen p = new Pen(Color.FromArgb(46, Pal.Accent), 1f)) g.DrawPath(p, bp);
            }
            using (Pen p = new Pen(Color.FromArgb(120, Pal.Accent), 1.5f))
            {
                g.DrawLine(p, logBox.X + 1, logBox.Y + 12, logBox.X + 12, logBox.Y + 1);
                g.DrawLine(p, logBox.X + 12, logBox.Y + 1, logBox.X + 26, logBox.Y + 1);
            }
            using (Font f = Fonts.F(7.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(110, Pal.Accent)))
                g.DrawString("LOG", f, b, logBox.X + 32, logBox.Y + 4);

            using (Font f = Fonts.F(8f))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                g.DrawString(L.T("关掉这个窗口不会中断任务"), f, b, 34, H - 24);
            using (Font f = Fonts.F(7.5f))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(90, Pal.TextFaint)))
            {
                string tip = L.T("安装进度实时写入日志，结束后自动关闭");
                SizeF sz = g.MeasureString(tip, f);
                g.DrawString(tip, f, b, W - sz.Width - 34, H - 23);
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            // 只关窗，不杀线程
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            try { if (_tick != null) { _tick.Stop(); _tick.Dispose(); } } catch { }
            base.Dispose(disposing);
        }
    }
}
