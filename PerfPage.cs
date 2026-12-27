using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  运行监测页（HUD 版）
    //  —— 游戏启动后自动切过来：雷达环看 CPU/GPU、分段格条看内存/显存、
    //     全高曲线看走势，底部直接给判读结论。崩了保留最后一屏并可导出 CSV。
    // =====================================================================
    public class PerfPage : Control
    {
        public PerfSampler Sampler;
        public string GameName = "";
        public int GamePid;
        public DateTime GameStart = DateTime.MinValue;
        public DateTime GameEnd = DateTime.MinValue;
        public bool GameExited;
        public int ExitCode = -1;
        public bool SuspectedCrash;
        public string ExportDir = "";

        private Timer _tm;
        private float _phase;
        private float _scan;
        private Rectangle _btnExport, _btnClear;
        private bool _hotExport, _hotClear;
        private string _toast = "";
        private DateTime _toastAt = DateTime.MinValue;

        private List<PerfSample> _hist = new List<PerfSample>();
        private DateTime _histAt = DateTime.MinValue;

        public PerfPage()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw
                | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            _tm = new Timer();
            _tm.Interval = 80;
            _tm.Tick += delegate
            {
                _phase += 0.055f;
                if (_phase > 1000f) _phase -= 1000f;
                _scan += 0.006f;
                if (_scan > 1f) _scan -= 1f;
                Invalidate();
            };
            _tm.Start();
        }

        protected override void Dispose(bool disposing)
        {
            try { if (_tm != null) { _tm.Stop(); _tm.Dispose(); _tm = null; } } catch { }
            base.Dispose(disposing);
        }

        // ── 字型：数字走等宽，像仪表盘 ────────────────────────
        private static Font Mono(float pt, bool bold)
        {
            try { return new Font("Consolas", pt, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point); }
            catch { return bold ? Fonts.B(pt) : Fonts.F(pt); }
        }

        private static string Spaced(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 2) return s;
            System.Text.StringBuilder sb = new System.Text.StringBuilder(s.Length * 2);
            for (int i = 0; i < s.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        // 等宽数字用 Typographic 度量，去掉默认的左右留白，数字与 % 才贴得紧
        private static readonly StringFormat Tight = StringFormat.GenericTypographic;

        private static SizeF Measure(Graphics g, string t, Font f)
        {
            return g.MeasureString(t, f, PointF.Empty, Tight);
        }

        private static void Text(Graphics g, string t, Font f, Brush b, float x, float y)
        {
            g.DrawString(t, f, b, x, y, Tight);
        }

        private string RunText()
        {
            DateTime end = GameExited ? GameEnd : DateTime.Now;
            if (GameStart == DateTime.MinValue) return "";
            TimeSpan ts = end - GameStart;
            if (ts.TotalSeconds < 0) ts = TimeSpan.Zero;
            return ts.Hours > 0
                ? ts.Hours + L.T(" 时 ") + ts.Minutes + L.T(" 分")
                : ts.Minutes + L.T(" 分 ") + ts.Seconds + L.T(" 秒");
        }

        // =================================================================
        //  总绘制
        // =================================================================
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            int W = Width, H = Height;
            if (W < 420 || H < 300) return;

            PerfSample s = Sampler == null ? null : Sampler.Last;
            bool live = !GameExited && GamePid > 0;

            DrawBackdrop(g, W, H);

            int pad = 22;
            int headY = 10, headH = 64;
            int footH = 118;
            int bodyY = headY + headH + 4;
            int bodyH = H - bodyY - footH - pad - 8;
            if (bodyH < 200) bodyH = 200;

            int gap = 12;
            int colA = Math.Max(190, Math.Min(238, (int)(W * 0.19)));
            int colB = Math.Max(240, Math.Min(320, (int)(W * 0.265)));
            int colC = W - pad * 2 - colA - colB - gap * 2;
            if (colC < 240) colC = 240;

            Rectangle rA = new Rectangle(pad, bodyY, colA, bodyH);
            Rectangle rB = new Rectangle(rA.Right + gap, bodyY, colB, bodyH);
            Rectangle rC = new Rectangle(rB.Right + gap, bodyY, W - pad - (rB.Right + gap), bodyH);

            DrawHeader(g, W, headY, headH, s, live);

            // ── 左：两个雷达环 ──
            int half = (bodyH - gap) / 2;
            Rectangle rCpu = new Rectangle(rA.X, rA.Y, colA, half);
            Rectangle rGpu = new Rectangle(rA.X, rA.Y + half + gap, colA, bodyH - half - gap);
            DrawRadar(g, rCpu, "CPU", L.T("处理器"),
                s == null ? 0 : s.Cpu, Pal.Danger, s == null ? "0" : s.Cpu.ToString("0"),
                SenderCores());
            float gpct = (s != null && s.HasGpu) ? s.Gpu : 0;
            DrawRadar(g, rGpu, "GPU", L.T("显卡"),
                gpct, Pal.Accent, (s == null || !s.HasGpu) ? "--" : gpct.ToString("0"),
                (s != null && s.HasGpu) ? L.T("3D 引擎") : L.T("不支持采集"));

            // ── 中：四条分段格条 ──
            int m = (bodyH - gap * 3) / 4;
            int y = rB.Y;
            DrawMeterCard(g, new Rectangle(rB.X, y, colB, m), L.T("系统内存"),
                s == null ? 0 : s.MemPct, Pal.WarnBorder,
                s == null ? "—" : PerfSample.MB(s.MemUsed),
                s == null ? "—" : PerfSample.MB(s.MemTotal),
                s == null ? "—" : L.T("进程 ") + PerfSample.MB(s.GameMem));
            y += m + gap;
            float vp = 0;
            bool vok = s != null && s.HasVram && s.VramTotal > 0;
            if (vok) vp = (float)(s.VramUsed * 100.0 / s.VramTotal);
            DrawMeterCard(g, new Rectangle(rB.X, y, colB, m), L.T("显卡显存"),
                vp, Pal.AccentDeep,
                !vok ? "—" : PerfSample.MB(s.VramUsed),
                !vok ? "—" : PerfSample.MB(s.VramTotal),
                !vok ? L.T("不支持采集") : ((s.HasGameVram ? L.T("进程 ") + PerfSample.MB(s.GameVram) : L.T("进程 —"))));
            y += m + gap;
            float gmc = 0;
            if (s != null && s.MemTotal > 0) gmc = (float)(s.GameMem * 100.0 / s.MemTotal);
            DrawMeterCard(g, new Rectangle(rB.X, y, colB, m), L.T("游戏内存"),
                gmc * 4f, Pal.OkGreen,
                s == null ? "—" : PerfSample.MB(s.GameMem),
                s == null ? "—" : PerfSample.MB(s.MemTotal),
                s == null ? "—" : L.T("占系统 ") + gmc.ToString("0.0") + "%");
            y += m + gap;
            float gvc = (s != null && s.VramTotal > 0) ? (float)(s.GameVram * 100.0 / s.VramTotal) : 0;
            DrawMeterCard(g, new Rectangle(rB.X, y, colB, bodyH - (y - rB.Y)), L.T("游戏显存"),
                gvc * 4f, Pal.Accent,
                (!vok || !s.HasGameVram) ? "—" : PerfSample.MB(s.GameVram),
                !vok ? "—" : PerfSample.MB(s.VramTotal),
                (!vok || !s.HasGameVram) ? L.T("按进程采集") : L.T("占显卡 ") + gvc.ToString("0.0") + "%");

            // ── 右：全高曲线 ──
            DrawChart(g, rC);

            // ── 底部判读 ──
            Rectangle rFoot = new Rectangle(pad, bodyY + bodyH + 8, W - pad * 2, H - (bodyY + bodyH + 8) - pad);
            DrawVerdict(g, rFoot, s, live);

            // 待机遮罩
            if (!live && !GameExited)
            {
                int cx = rC.X + rC.Width / 2, cy = rC.Y + rC.Height / 2;
                float a = (float)((Math.Sin(_phase * 0.9) + 1) / 2);
                using (Font f = Fonts.B(11.5f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(80 + 110 * a), Pal.TextSub)))
                {
                    string t = L.T("待命中　—　RimWorld 一跑起来就自动记录，从哪启动都算");
                    SizeF sz = g.MeasureString(t, f);
                    g.DrawString(t, f, b, cx - sz.Width / 2, cy - sz.Height / 2);
                }
            }

            // 顶部扫描线（整屏缓慢下移）
            int sy = (int)(_scan * (H + 120)) - 60;
            if (sy > -60 && sy < H)
            {
                Rectangle band = new Rectangle(0, sy, W, 62);
                using (LinearGradientBrush lb = new LinearGradientBrush(band,
                    Color.FromArgb(0, Pal.Accent), Color.FromArgb(16, Pal.Accent), LinearGradientMode.Vertical))
                    g.FillRectangle(lb, band);
                using (Pen pen = new Pen(Color.FromArgb(40, Pal.Accent), 1f))
                    g.DrawLine(pen, 0, sy + 61, W, sy + 61);
            }

            // toast
            if (_toast.Length > 0 && (DateTime.Now - _toastAt).TotalSeconds < 4)
            {
                using (Font f = Fonts.F(9f))
                using (SolidBrush b = new SolidBrush(Pal.OkGreen))
                {
                    SizeF sz = g.MeasureString(_toast, f);
                    g.DrawString(_toast, f, b, (W - sz.Width) / 2, H - 22);
                }
            }
        }

        private static string SenderCores()
        {
            try { return Environment.ProcessorCount + " " + L.T("核"); } catch { return ""; }
        }

        // =================================================================
        //  背景：竖向渐变 + 透视地面网格 + 四角框
        // =================================================================
        private void DrawBackdrop(Graphics g, int W, int H)
        {
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, 0, W, H),
                Color.FromArgb(6, 12, 26), Color.FromArgb(2, 6, 14), LinearGradientMode.Vertical))
                g.FillRectangle(lb, new Rectangle(0, 0, W, H));

            int hz = (int)(H * 0.58);
            // 远处一条地平线光
            using (LinearGradientBrush lb = new LinearGradientBrush(new Rectangle(0, hz - 1, W, 3),
                Color.FromArgb(0, Pal.Accent), Color.FromArgb(46, Pal.Accent), LinearGradientMode.Horizontal))
                g.FillRectangle(lb, new Rectangle(0, hz, W, 1));

            // 纵向辐线（向灭点收敛）
            using (Pen pen = new Pen(Color.FromArgb(15, Pal.Accent), 1f))
            {
                for (int i = -14; i <= 14; i++)
                {
                    float x0 = W / 2f + i * 42f;
                    float x1 = W / 2f + i * 300f;
                    g.DrawLine(pen, x0, hz, x1, H);
                }
            }
            // 横向线（间距按平方加速）
            using (Pen pen = new Pen(Color.FromArgb(13, Pal.Accent), 1f))
            {
                for (int i = 1; i <= 12; i++)
                {
                    float t = (float)i / 12f;
                    int yy = hz + (int)((H - hz) * t * t);
                    g.DrawLine(pen, 0, yy, W, yy);
                }
            }
            // 斜纹底噪
            using (Pen pen = new Pen(Color.FromArgb(7, Color.White), 1f))
            {
                for (int x = -H; x < W; x += 9)
                    g.DrawLine(pen, x, H, x + H, 0);
            }
        }

        private void DrawCorners(Graphics g, Rectangle r, Color c, int len)
        {
            using (Pen pen = new Pen(Color.FromArgb(150, c), 1.4f))
            {
                g.DrawLine(pen, r.X, r.Y, r.X + len, r.Y);
                g.DrawLine(pen, r.X, r.Y, r.X, r.Y + len);
                g.DrawLine(pen, r.Right, r.Y, r.Right - len, r.Y);
                g.DrawLine(pen, r.Right, r.Y, r.Right, r.Y + len);
                g.DrawLine(pen, r.X, r.Bottom, r.X + len, r.Bottom);
                g.DrawLine(pen, r.X, r.Bottom, r.X, r.Bottom - len);
                g.DrawLine(pen, r.Right, r.Bottom, r.Right - len, r.Bottom);
                g.DrawLine(pen, r.Right, r.Bottom, r.Right, r.Bottom - len);
            }
        }

        /// <summary>卡片底：斜切左上角 + 半透明填充 + 细边。</summary>
        private void DrawCard(Graphics g, Rectangle r, Color edge, bool corners)
        {
            using (GraphicsPath p = Draw.Round(r, 6))
            {
                using (LinearGradientBrush lb = new LinearGradientBrush(r,
                    Color.FromArgb(150, 9, 20, 36), Color.FromArgb(110, 5, 12, 24), LinearGradientMode.Vertical))
                    g.FillPath(lb, p);
                using (Pen pen = new Pen(Color.FromArgb(70, edge), 1f)) g.DrawPath(pen, p);
            }
            // 左上斜切角标 + 右下斜切，和主界面的卡片语言一致
            using (Pen pen = new Pen(Color.FromArgb(170, edge), 1.6f))
            {
                int l = 16;
                g.DrawLine(pen, r.X + 1, r.Y + l + 1, r.X + l + 1, r.Y + 1);
                g.DrawLine(pen, r.X + l + 1, r.Y + 1, r.X + l + 12, r.Y + 1);
                g.DrawLine(pen, r.Right - 1, r.Bottom - l - 1, r.Right - l - 1, r.Bottom - 1);
                g.DrawLine(pen, r.Right - l - 1, r.Bottom - 1, r.Right - l - 12, r.Bottom - 1);
            }
            // 卡片内极淡底纹
            using (Pen pen = new Pen(Color.FromArgb(7, Color.White), 1f))
            {
                for (int x = r.X + 4; x < r.Right; x += 7)
                    g.DrawLine(pen, x, r.Bottom - 2, Math.Min(r.Right, x + r.Height), Math.Max(r.Y + 2, r.Bottom - r.Height));
            }
            if (corners) DrawCorners(g, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 2), edge, 9);
        }

        // =================================================================
        //  顶部标题区
        // =================================================================
        private void DrawHeader(Graphics g, int W, int headY, int headH, PerfSample s, bool live)
        {
            int x = 24;

            // 左侧标记块
            using (SolidBrush b = new SolidBrush(Pal.Accent))
                g.FillRectangle(b, x, headY + 6, 3, 36);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, Pal.Accent)))
                g.FillRectangle(b, x + 6, headY + 6, 1, 36);

            using (Font f = Mono(7.5f, true))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                Text(g, Spaced("RUNTIME MONITOR"), f, b, x + 15, headY + 2);

            float titleW;
            using (Font ft = Fonts.B(20f))
            using (SolidBrush b = new SolidBrush(Pal.TextMain))
            {
                string title = L.T("运行监测");
                Text(g, title, ft, b, x + 13, headY + 13);
                titleW = Measure(g, title, ft).Width;
            }

            // 实例名 / PID / 运行时长（跟在标题右边，按实测宽度排，不压字）
            string sub = (string.IsNullOrEmpty(GameName) ? L.T("当前实例") : GameName)
                + (GamePid > 0 ? "   ·   PID " + GamePid : "")
                + (GameStart != DateTime.MinValue ? "   ·   " + RunText() : "");
            using (Font f = Fonts.F(8.5f))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                Text(g, sub, f, b, x + 13 + titleW + 14, headY + 27);

            // 右上按钮（先算位置）
            _btnClear = new Rectangle(W - 46, headY + 10, 24, 24);
            _btnExport = new Rectangle(W - 168, headY + 10, 112, 24);

            // 状态胶囊
            string st; Color sc;
            if (live) { st = L.T("运行中"); sc = Pal.OkGreen; }
            else if (GameExited && SuspectedCrash) { st = L.T("疑似崩溃退出"); sc = Pal.Danger; }
            else if (GameExited) { st = L.T("已退出"); sc = Pal.TextSub; }
            else { st = L.T("待机"); sc = Pal.TextFaint; }
            Rectangle pill = new Rectangle(_btnExport.X - 132, headY + 10, 122, 24);
            DrawPill(g, pill, st, sc, live);

            DrawMiniBtn(g, _btnExport, L.T("导出诊断"), _hotExport, Pal.Accent);
            DrawMiniBtn(g, _btnClear, "×", _hotClear, Pal.TextSub);

            // 标题下分隔：斜切小刻度尺
            int lineY = headY + headH - 4;
            using (Pen pen = new Pen(Color.FromArgb(44, Pal.Accent), 1f))
                g.DrawLine(pen, 22, lineY, W - 22, lineY);
            using (Pen pen = new Pen(Color.FromArgb(120, Pal.Accent), 1f))
            {
                for (int i = 0; i < 46; i++)
                {
                    int tx = 22 + i * 14;
                    if (tx > W - 24) break;
                    int h = (i % 5 == 0) ? 6 : 3;
                    g.DrawLine(pen, tx, lineY, tx, lineY - h);
                }
            }
            using (Font f = Mono(7.5f, false))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(120, Pal.Accent)))
                g.DrawString("SYS·MON // " + (live ? "LIVE" : "IDLE"), f, b, W - 118, lineY - 18);
        }

        private void DrawPill(Graphics g, Rectangle r, string text, Color c, bool pulse)
        {
            using (GraphicsPath p = Draw.Round(r, 12))
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(40, c))) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(160, c), 1f)) g.DrawPath(pen, p);
            }
            float a = pulse ? (float)(0.45 + 0.55 * ((Math.Sin(_phase * 1.6) + 1) / 2)) : 1f;
            if (pulse)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(60 * a), c)))
                    g.FillEllipse(b, r.X + 8, r.Y + r.Height / 2 - 5, 10, 10);
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb((int)(255 * a), c)))
                g.FillEllipse(b, r.X + 11, r.Y + r.Height / 2 - 2, 4, 4);
            using (Font f = Fonts.B(8.5f))
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(text, f, b, r.X + 22, r.Y + 5);
        }

        private void DrawMiniBtn(Graphics g, Rectangle r, string text, bool hot, Color c)
        {
            using (GraphicsPath p = Draw.Round(r, 4))
            {
                using (SolidBrush b = new SolidBrush(hot ? Color.FromArgb(70, c) : Color.FromArgb(16, c))) g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(hot ? 230 : 110, c), 1f)) g.DrawPath(pen, p);
            }
            using (Font f = Fonts.F(8.5f))
            using (SolidBrush b = new SolidBrush(c))
            {
                SizeF sz = g.MeasureString(text, f);
                g.DrawString(text, f, b, r.X + (r.Width - sz.Width) / 2, r.Y + (r.Height - sz.Height) / 2);
            }
        }

        // =================================================================
        //  雷达环
        // =================================================================
        private void DrawRadar(Graphics g, Rectangle r, string tag, string label, float pct, Color c, string val, string foot)
        {
            DrawCard(g, r, c, true);

            using (Font f = Mono(7.5f, true))
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(Spaced(tag), f, b, r.X + 14, r.Y + 10);
            using (Font f = Fonts.F(8f))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                g.DrawString(label, f, b, r.X + 58, r.Y + 10);

            int d = Math.Min(r.Width - 62, r.Height - 76);
            if (d < 60) d = 60;
            Rectangle ring = new Rectangle(r.X + (r.Width - d) / 2, r.Y + 32, d, d);
            float sw = Math.Max(7f, d * 0.085f);

            // 外刻度 24 段
            using (Pen pen = new Pen(Color.FromArgb(80, c), 1f))
            {
                double cr = ring.Width / 2.0 + sw * 0.9;
                for (int i = 0; i <= 24; i++)
                {
                    double ang = (-215 + 250.0 * i / 24) * Math.PI / 180.0;
                    int len = (i % 6 == 0) ? 6 : 3;
                    float x1 = (float)(ring.X + ring.Width / 2.0 + Math.Cos(ang) * cr);
                    float y1 = (float)(ring.Y + ring.Height / 2.0 + Math.Sin(ang) * cr);
                    float x2 = (float)(ring.X + ring.Width / 2.0 + Math.Cos(ang) * (cr + len));
                    float y2 = (float)(ring.Y + ring.Height / 2.0 + Math.Sin(ang) * (cr + len));
                    g.DrawLine(pen, x1, y1, x2, y2);
                }
            }

            // 底环
            using (Pen back = new Pen(Color.FromArgb(52, c), sw))
            {
                back.StartCap = LineCap.Round; back.EndCap = LineCap.Round;
                g.DrawArc(back, ring, -215, 250);
            }

            // 雷达扫描扇形
            float spin = -215f + (float)((_phase * 34) % 250);
            using (GraphicsPath sp = new GraphicsPath())
            {
                sp.AddPie(ring, spin, 30);
                try
                {
                    using (PathGradientBrush pb = new PathGradientBrush(sp))
                    {
                        pb.CenterColor = Color.FromArgb(80, c);
                        pb.SurroundColors = new Color[] { Color.FromArgb(0, c) };
                        g.FillPath(pb, sp);
                    }
                }
                catch { }
            }

            // 进度弧
            float sweep = 250f * Math.Max(0f, Math.Min(100f, pct)) / 100f;
            if (sweep > 0.5f)
            {
                using (LinearGradientBrush lb = new LinearGradientBrush(ring, c, Color.White, LinearGradientMode.Vertical))
                using (Pen pen = new Pen(lb, sw))
                {
                    pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, ring, -215, sweep);
                }
                double ang2 = (-215 + sweep) * Math.PI / 180.0;
                float cx = ring.X + ring.Width / 2f + (float)(Math.Cos(ang2) * (ring.Width / 2f - sw / 2f));
                float cy = ring.Y + ring.Height / 2f + (float)(Math.Sin(ang2) * (ring.Height / 2f - sw / 2f));
                float pr = sw * (0.24f + 0.08f * (float)((Math.Sin(_phase * 2.2) + 1) / 2));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, Color.White)))
                    g.FillEllipse(b, cx - pr * 1.6f, cy - pr * 1.6f, pr * 3.2f, pr * 3.2f);
                using (SolidBrush b = new SolidBrush(Color.White))
                    g.FillEllipse(b, cx - pr, cy - pr, pr * 2, pr * 2);
            }

            // 中心数值：数字与单位作为一个整体居中
            using (Font fv = Mono(Math.Max(15f, d * 0.17f), true))
            using (Font fu = Mono(Math.Max(7.5f, d * 0.072f), false))
            using (SolidBrush b = new SolidBrush(Pal.TextMain))
            using (SolidBrush bu = new SolidBrush(Color.FromArgb(195, c)))
            {
                SizeF sz = Measure(g, val, fv);
                SizeF su = Measure(g, "%", fu);
                float tw = sz.Width + su.Width + 2;
                float tx = ring.X + (ring.Width - tw) / 2f;
                float ty = ring.Y + (ring.Height - sz.Height) / 2f;
                Text(g, val, fv, b, tx, ty);
                Text(g, "%", fu, bu, tx + sz.Width + 2, ty + sz.Height - su.Height - 1);
            }

            // 底部说明
            if (!string.IsNullOrEmpty(foot))
            {
                using (Font f = Fonts.F(7.8f))
                using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                {
                    SizeF sz = g.MeasureString(foot, f);
                    g.DrawString(foot, f, b, r.X + (r.Width - sz.Width) / 2, r.Bottom - 20);
                }
            }
        }

        // =================================================================
        //  分段格条卡
        // =================================================================
        private void DrawMeterCard(Graphics g, Rectangle r, string label, float pct, Color c,
            string cur, string total, string foot)
        {
            DrawCard(g, r, c, false);
            pct = Math.Max(0f, Math.Min(100f, pct));

            using (Font f = Fonts.F(8.2f))
            using (SolidBrush b = new SolidBrush(Pal.TextSub))
                g.DrawString(label, f, b, r.X + 14, r.Y + 9);

            // 右侧百分比
            using (Font fv = Mono(13f, true))
            using (Font fp = Mono(7.5f, false))
            using (SolidBrush b = new SolidBrush(c))
            {
                string t = pct.ToString("0");
                SizeF sz = Measure(g, t, fv);
                float px = r.Right - sz.Width - 20;
                Text(g, t, fv, b, px, r.Y + 4);
                Text(g, "%", fp, b, r.Right - 17, r.Y + 12);
            }

            // 分段格条
            int segs = 26;
            int barY = r.Y + 32;
            int barH = 11;
            int bx = r.X + 14;
            int bw = r.Width - 28;
            int gapPx = 2;
            float segW = (bw - gapPx * (segs - 1)) / (float)segs;
            float filled = segs * pct / 100f;
            int lit = (int)Math.Floor(filled);
            float tail = filled - lit;

            for (int i = 0; i < segs; i++)
            {
                float x = bx + i * (segW + gapPx);
                Rectangle seg = new Rectangle((int)Math.Round(x), barY, (int)Math.Round(segW), barH);
                float k = 0f;
                if (i < lit) k = 1f;
                else if (i == lit) k = tail;
                if (k <= 0.02f)
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(26, c))) g.FillRectangle(b, seg);
                }
                else
                {
                    int al = (int)(90 + 165 * k);
                    // 扫光：随相位沿格条流动
                    float shine = (float)(((_phase * 0.55 + i * 0.09) % 3.0) / 3.0);
                    int boost = (int)(70 * Math.Max(0, 1 - Math.Abs(shine - 0.5f) * 4));
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(Math.Min(255, al), c))) g.FillRectangle(b, seg);
                    if (boost > 8)
                    {
                        using (SolidBrush b = new SolidBrush(Color.FromArgb(boost, Color.White)))
                            g.FillRectangle(b, seg);
                    }
                }
            }

            // 数值行
            using (Font f = Mono(9.5f, false))
            using (Font fs = Fonts.F(7.6f))
            using (SolidBrush bm = new SolidBrush(Pal.TextMain))
            using (SolidBrush bs = new SolidBrush(Pal.TextFaint))
            {
                g.DrawString(cur, f, bm, r.X + 14, barY + barH + 6);
                if (!string.IsNullOrEmpty(foot))
                {
                    SizeF sz = g.MeasureString(foot, fs);
                    g.DrawString(foot, fs, bs, r.Right - sz.Width - 14, barY + barH + 10);
                }
                if (r.Height > 92 && !string.IsNullOrEmpty(total))
                {
                    g.DrawString(L.T("总量 ") + total, fs, bs, r.X + 14, r.Bottom - 20);
                }
                else if (!string.IsNullOrEmpty(total))
                {
                    SizeF su = g.MeasureString(cur, f);
                    g.DrawString(" / " + total, fs, bs, r.X + 16 + su.Width, barY + barH + 12);
                }
            }
        }

        // =================================================================
        //  曲线
        // =================================================================
        private void DrawChart(Graphics g, Rectangle r)
        {
            DrawCard(g, r, Pal.Accent, true);

            // 缓存历史，别每帧复制几千点
            if ((DateTime.Now - _histAt).TotalMilliseconds > 400)
            {
                _histAt = DateTime.Now;
                _hist = Sampler == null ? new List<PerfSample>() : Sampler.History;
            }
            List<PerfSample> h = _hist;
            PerfSample last = h.Count > 0 ? h[h.Count - 1] : null;

            using (Font f = Mono(7.5f, true))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                g.DrawString(Spaced("TREND") + "  ·  " + L.T("最近 2 分钟"), f, b, r.X + 14, r.Y + 10);

            // 图例
            int lx = r.Right - 236;
            DrawLegend(g, lx, r.Y + 12, Pal.Danger, "CPU", last == null ? "--" : last.Cpu.ToString("0") + "%");
            DrawLegend(g, lx + 76, r.Y + 12, Pal.Accent, "GPU", (last == null || !last.HasGpu) ? "--" : last.Gpu.ToString("0") + "%");
            DrawLegend(g, lx + 152, r.Y + 12, Pal.WarnBorder, L.T("内存"), last == null ? "--" : last.MemPct.ToString("0") + "%");

            Rectangle plot = new Rectangle(r.X + 42, r.Y + 40, r.Width - 58, r.Height - 62);
            if (plot.Width < 60 || plot.Height < 40) return;

            // 90% 警戒线：一条红虚线，越过它就说明快顶不住了
            int wy = plot.Bottom - (int)(plot.Height * 0.9f);
            using (Pen warn = new Pen(Color.FromArgb(90, Pal.Danger), 1f))
            {
                warn.DashStyle = DashStyle.Dash;
                warn.DashPattern = new float[] { 4f, 4f };
                g.DrawLine(warn, plot.X, wy, plot.Right, wy);
            }
            using (Font f = Mono(6.8f, false))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(130, Pal.Danger)))
                Text(g, "90", f, b, plot.Right - 14, wy - 9);

            // 网格
            using (Pen gp = new Pen(Color.FromArgb(24, Pal.Accent), 1f))
            {
                for (int i = 0; i <= 4; i++)
                {
                    int yy = plot.Y + plot.Height * i / 4;
                    g.DrawLine(gp, plot.X, yy, plot.Right, yy);
                }
                gp.DashStyle = DashStyle.Dot;
                for (int i = 0; i <= 6; i++)
                {
                    int xx = plot.X + plot.Width * i / 6;
                    g.DrawLine(gp, xx, plot.Y, xx, plot.Bottom);
                }
            }
            using (Font f = Mono(7f, false))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
            {
                g.DrawString("100", f, b, r.X + 8, plot.Y - 5);
                g.DrawString("50", f, b, r.X + 13, plot.Y + plot.Height / 2 - 7);
                g.DrawString("0", f, b, r.X + 21, plot.Bottom - 8);
                g.DrawString(L.T("2 分钟前"), f, b, plot.X, plot.Bottom + 6);
                g.DrawString(L.T("现在"), f, b, plot.Right - 26, plot.Bottom + 6);
            }

            if (h.Count < 2) return;
            int n = Math.Min(150, h.Count);
            int start = h.Count - n;

            DrawSeries(g, plot, h, start, n, delegate(PerfSample s) { return s.MemPct; }, Pal.WarnBorder, false);
            DrawSeries(g, plot, h, start, n, delegate(PerfSample s) { return s.Gpu; }, Pal.Accent, false);
            DrawSeries(g, plot, h, start, n, delegate(PerfSample s) { return s.Cpu; }, Pal.Danger, true);
        }

        private void DrawLegend(Graphics g, int x, int y, Color c, string t, string v)
        {
            using (SolidBrush b = new SolidBrush(c)) g.FillRectangle(b, x, y + 5, 8, 3);
            using (Font f = Fonts.F(7.8f))
            using (SolidBrush b = new SolidBrush(Pal.TextSub))
                g.DrawString(t, f, b, x + 11, y);
            using (Font f = Mono(8.2f, true))
            using (SolidBrush b = new SolidBrush(c))
                g.DrawString(v, f, b, x + 11 + (t.Length > 2 ? 34 : 24), y - 0.5f);
        }

        private delegate float ValueOf(PerfSample s);

        private void DrawSeries(Graphics g, Rectangle plot, List<PerfSample> h, int start, int n, ValueOf pick, Color c, bool front)
        {
            PointF[] pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float v = Math.Max(0f, Math.Min(100f, pick(h[start + i])));
                pts[i] = new PointF(plot.X + (float)plot.Width * i / (n - 1), plot.Bottom - plot.Height * v / 100f);
            }
            // 面积
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddLines(pts);
                area.AddLine(pts[n - 1].X, plot.Bottom, pts[0].X, plot.Bottom);
                area.CloseFigure();
                using (LinearGradientBrush lb = new LinearGradientBrush(plot,
                    Color.FromArgb(front ? 54 : 34, c), Color.FromArgb(0, c), LinearGradientMode.Vertical))
                    g.FillPath(lb, area);
            }
            // 发光（粗线半透明）+ 主线
            using (Pen glow = new Pen(Color.FromArgb(46, c), 5.5f))
            {
                glow.LineJoin = LineJoin.Round;
                g.DrawLines(glow, pts);
            }
            using (Pen pen = new Pen(c, front ? 1.9f : 1.4f))
            {
                pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, pts);
            }
            // 末端光点 + 当前值
            float px = pts[n - 1].X, py = pts[n - 1].Y;
            float pr = 2.4f + 1.6f * (float)((Math.Sin(_phase * 2.4) + 1) / 2);
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, c))) g.FillEllipse(b, px - pr - 2, py - pr - 2, (pr + 2) * 2, (pr + 2) * 2);
            using (SolidBrush b = new SolidBrush(Color.White)) g.FillEllipse(b, px - 2.2f, py - 2.2f, 4.4f, 4.4f);
        }

        // =================================================================
        //  底部判读
        // =================================================================
        private void DrawVerdict(Graphics g, Rectangle r, PerfSample s, bool live)
        {
            DrawCard(g, r, SuspectedCrash ? Pal.Danger : Pal.Accent, false);

            // 峰值小卡（四个）
            float maxCpu = 0, maxGpu = 0, maxMem = 0, maxVram = 0;
            long peakGameMem = 0;
            int cnt = 0;
            for (int i = 0; i < _hist.Count; i++)
            {
                PerfSample x = _hist[i];
                if (x.Cpu > maxCpu) maxCpu = x.Cpu;
                if (x.Gpu > maxGpu) maxGpu = x.Gpu;
                if (x.MemPct > maxMem) maxMem = x.MemPct;
                if (x.VramTotal > 0) { float vp = (float)(x.VramUsed * 100.0 / x.VramTotal); if (vp > maxVram) maxVram = vp; }
                if (x.GameMem > peakGameMem) peakGameMem = x.GameMem;
                cnt++;
            }

            int bW = 112, bGap = 10;
            int bx = r.X + 16, by = r.Y + 26;
            DrawPeak(g, new Rectangle(bx, by, bW, r.Height - 42), L.T("峰值 CPU"), cnt == 0 ? "--" : maxCpu.ToString("0"), "%", Pal.Danger);
            DrawPeak(g, new Rectangle(bx + (bW + bGap), by, bW, r.Height - 42), L.T("峰值 GPU"), cnt == 0 ? "--" : maxGpu.ToString("0"), "%", Pal.Accent);
            DrawPeak(g, new Rectangle(bx + (bW + bGap) * 2, by, bW, r.Height - 42), L.T("峰值内存"), cnt == 0 ? "--" : maxMem.ToString("0"), "%", Pal.WarnBorder);
            DrawPeak(g, new Rectangle(bx + (bW + bGap) * 3, by, bW, r.Height - 42), L.T("游戏内存"), cnt == 0 ? "--" : PerfSample.MB(peakGameMem), "", Pal.OkGreen);

            // 结论
            string title, detail; Color cc;
            Judge(maxCpu, maxGpu, maxMem, maxVram, out title, out detail, out cc);
            int jx = bx + (bW + bGap) * 4 + 8;
            Rectangle jr = new Rectangle(jx, by, r.Right - jx - 16, r.Height - 42);
            if (jr.Width > 120)
            {
                using (GraphicsPath p = Draw.Round(jr, 6))
                {
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(30, cc))) g.FillPath(b, p);
                    using (Pen pen = new Pen(Color.FromArgb(130, cc), 1f)) g.DrawPath(pen, p);
                }
                using (SolidBrush b = new SolidBrush(cc)) g.FillRectangle(b, jr.X + 1, jr.Y + 6, 3, jr.Height - 12);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(60, cc)))
                {
                    Point[] tri = new Point[] {
                        new Point(jr.Right - 2, jr.Y + 2),
                        new Point(jr.Right - 22, jr.Y + 2),
                        new Point(jr.Right - 2, jr.Y + 22)
                    };
                    g.FillPolygon(b, tri);
                }
                using (Font f = Fonts.B(11f))
                using (SolidBrush b = new SolidBrush(cc))
                    g.DrawString(title, f, b, jr.X + 14, jr.Y + 8);
                using (Font f = Fonts.F(8f))
                using (SolidBrush b = new SolidBrush(Pal.TextSub))
                    g.DrawString(detail, f, b, new RectangleF(jr.X + 14, jr.Y + 30, jr.Width - 26, jr.Height - 36));
            }

            // 左上角说明
            using (Font f = Mono(7.5f, true))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                g.DrawString(Spaced("VERDICT") + "  ·  " + L.T("采样 ") + cnt + L.T(" 点 · 每秒一次 · 保留最近一小时")
                    + (GameExited && ExitCode >= 0 ? "  ·  " + L.T("退出码 ") + ExitCode : ""), f, b, r.X + 16, r.Y + 8);
        }

        private void DrawPeak(Graphics g, Rectangle r, string label, string val, string unit, Color c)
        {
            using (Pen pen = new Pen(Color.FromArgb(70, c), 1f))
            {
                g.DrawLine(pen, r.X, r.Y + 1, r.X, r.Bottom - 1);
                g.DrawLine(pen, r.X, r.Y + 1, r.X + 5, r.Y + 1);
            }
            using (Font f = Fonts.F(7.8f))
            using (SolidBrush b = new SolidBrush(Pal.TextFaint))
                Text(g, label, f, b, r.X + 12, r.Y + 1);
            using (Font fv = Mono(15f, true))
            using (Font fu = Mono(7.5f, false))
            using (SolidBrush b = new SolidBrush(c))
            using (SolidBrush bu = new SolidBrush(Color.FromArgb(170, c)))
            {
                Text(g, val, fv, b, r.X + 12, r.Y + 20);
                if (unit.Length > 0)
                {
                    SizeF sz = Measure(g, val, fv);
                    Text(g, unit, fu, bu, r.X + 14 + sz.Width, r.Y + 31);
                }
            }
            using (SolidBrush b = new SolidBrush(Color.FromArgb(70, c)))
                g.FillRectangle(b, r.X + 12, r.Bottom - 6, r.Width - 24, 2);
        }

        private void Judge(float maxCpu, float maxGpu, float maxMem, float maxVram,
            out string title, out string detail, out Color c)
        {
            if (_hist.Count == 0)
            {
                title = L.T("等待采样");
                detail = L.T("游戏一跑起来就自动记录，每秒一个点，不必从主页启动。");
                c = Pal.TextSub;
                return;
            }
            // 瞬时尖峰不算瓶颈：看「超过 95% 的点」占总采样数的比例
            int n = _hist.Count, nCpuHigh = 0, nGpuHigh = 0;
            for (int i = 0; i < n; i++)
            {
                if (_hist[i].Cpu > 95f) nCpuHigh++;
                if (_hist[i].Gpu > 95f) nGpuHigh++;
            }
            float cpuHigh = nCpuHigh * 100f / n;
            float gpuHigh = nGpuHigh * 100f / n;

            if (maxVram > 92f)
            {
                title = L.T("显存快满了");
                detail = L.T("峰值已到 ") + maxVram.ToString("0") + L.T("%。先降贴图分辨率、关掉高清材质与远景美化，再减模组。");
                c = Pal.Danger; return;
            }
            if (maxMem > 92f)
            {
                title = L.T("内存快满了");
                detail = L.T("峰值已到 ") + maxMem.ToString("0") + L.T("%。关掉后台、加虚拟内存，或减大型模组。");
                c = Pal.Danger; return;
            }
            if (gpuHigh > 20f)
            {
                title = L.T("GPU 长时间满载");
                detail = L.T("有 ") + gpuHigh.ToString("0") + L.T("% 的时间在 95% 以上。降低画质与阴影，或限制帧率。");
                c = Pal.WarnBorder; return;
            }
            if (cpuHigh > 20f)
            {
                title = L.T("CPU 长时间满载");
                detail = L.T("有 ") + cpuHigh.ToString("0") + L.T("% 的时间在 95% 以上。环世界吃单核，减少同步与大型 AI 模组。");
                c = Pal.WarnBorder; return;
            }
            if (SuspectedCrash)
            {
                title = L.T("不太像性能问题");
                detail = L.T("崩溃前占用都还有余量。重点查模组冲突、日志报错与版本不匹配。");
                c = Pal.Accent; return;
            }
            title = L.T("运行平稳");
            detail = L.T("各项占用都在安全余量内，暂时不用担心硬件顶不住。");
            c = Pal.OkGreen;
        }

        // ── 交互 ───────────────────────────────────────────────
        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool a = _btnExport.Contains(e.Location), b = _btnClear.Contains(e.Location);
            if (a != _hotExport || b != _hotClear)
            {
                _hotExport = a; _hotClear = b;
                Cursor = (a || b) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hotExport = _hotClear = false;
            Cursor = Cursors.Default;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_btnExport.Contains(e.Location)) DoExport();
                else if (_btnClear.Contains(e.Location))
                {
                    if (Sampler != null) Sampler.ClearHistory();
                    _hist = new List<PerfSample>();
                    _histAt = DateTime.MinValue;
                    Invalidate();
                }
            }
            base.OnMouseDown(e);
        }

        private void DoExport()
        {
            if (Sampler == null || Sampler.Count == 0)
            {
                _toast = L.T("还没有采样数据，先启动一次游戏。");
                _toastAt = DateTime.Now;
                Invalidate();
                return;
            }
            try
            {
                string dir = string.IsNullOrEmpty(ExportDir)
                    ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ZOGOS运行监测")
                    : ExportDir;
                string summary;
                string csv = Sampler.ExportCsv(dir, GameExited ? "exit" : "live", out summary);
                _toast = L.T("已导出到 ") + (csv == null ? dir : Path.GetDirectoryName(csv));
            }
            catch (Exception ex)
            {
                _toast = L.T("导出失败：") + ex.Message;
            }
            _toastAt = DateTime.Now;
            Invalidate();
        }
    }
}
