using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Zogos
{
    // =====================================================================
    //  新手引导（导游式浮窗）
    //  —— 分层窗口 + 逐像素透明：全屏压暗遮罩 + 目标镂空高亮 + 浮标箭头 +
    //     气泡（第 N / 共 M 步、标题、说明、「跳过教程」「下一步」）
    //  —— 引导期间整窗都是遮罩层：点别的地方全被拦住，只有下一步 / 跳过 / Esc。
    // =====================================================================

    public class TourStep
    {
        public string Title = "";
        public string Text = "";
        /// <summary>进入这一步前做（切换页面等）。</summary>
        public Action OnEnter;
        /// <summary>要框出来的区域（屏幕坐标）；返回空矩形 = 不框。</summary>
        public Func<Rectangle> Target;
    }

    public class TourOverlay : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE { public int W; public int H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION { public byte BlendOp; public byte BlendFlags; public byte SourceConstantAlpha; public byte AlphaFormat; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr hDC);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObj);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr hObj);

        private readonly Form _owner;
        private readonly List<TourStep> _steps;
        private int _idx;
        private Bitmap _bmp;
        private Rectangle _win;
        private Rectangle _rcNext, _rcSkip, _rcBubble;
        private bool _hotNext, _hotSkip;
        private float _phase;
        private Timer _timer;
        private bool _done;
        private int _dumpN;
        private int _dumpStep = -1;
        private static bool _ulwWarned;

        /// <summary>引导结束：true = 跳过，false = 走完。</summary>
        public event Action<bool> Finished;

        private static readonly Font FTitle = Fonts.B(12.5f);
        private static readonly Font FBody = Fonts.F(9.8f);
        private static readonly Font FBtn = Fonts.B(9.6f);
        private static readonly Font FBtnGhost = Fonts.F(9.2f);
        private static readonly Font FPill = Fonts.B(8.8f);
        private static readonly Font FBadge = Fonts.B(9f);

        private static readonly Color CGold = Color.FromArgb(244, 212, 140);
        private static readonly Color CCream = Color.FromArgb(240, 234, 220);

        public TourOverlay(Form owner, List<TourStep> steps)
        {
            _owner = owner;
            _steps = steps == null ? new List<TourStep>() : steps;
            Text = L.T("新手引导");
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            ControlBox = false;
            KeyPreview = true;
            try { Icon = null; } catch { }
            if (_owner != null)
            {
                _win = _owner.Bounds;
                Bounds = _win;
                _owner.Move += delegate(object s, EventArgs e) { SyncBounds(); };
                _owner.Resize += delegate(object s, EventArgs e) { SyncBounds(); };
                _owner.FormClosed += delegate(object s, FormClosedEventArgs e) { try { Close(); } catch { } };
            }
            _timer = new Timer();
            _timer.Interval = 50;
            _timer.Tick += delegate(object s, EventArgs e)
            {
                _phase += 0.16f;
                if (_phase > 1000f) _phase -= 1000f;
                try { Render(); }
                catch (Exception ex) { try { Log.Warn("[tour] Render 异常：" + ex.Message); } catch { } }
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80000;   // WS_EX_LAYERED
                return cp;
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }

        private void SyncBounds()
        {
            if (_owner == null || _owner.IsDisposed) return;
            _win = _owner.Bounds;
            try { Bounds = _win; } catch { }
            _staticStep = -1;
            Render();
        }

        public void Begin()
        {
            if (_steps.Count == 0) { Finish(true); return; }
            if (_owner != null && !_owner.IsDisposed) { _win = _owner.Bounds; Bounds = _win; }
            try
            {
                if (_owner != null) Show(_owner); else Show();
                Activate();
            }
            catch (Exception ex) { try { Log.Warn("[tour] show ex " + ex.Message); } catch { } }
            Go(0);
            _timer.Start();
        }

        private void Go(int i)
        {
            if (i < 0) i = 0;
            if (i >= _steps.Count) { Finish(false); return; }
            _idx = i;
            _hotNext = _hotSkip = false;
            TourStep st = _steps[_idx];
            try { if (st.OnEnter != null) st.OnEnter(); } catch { }
            _phase = 0f;
            try { Render(); }
            catch (Exception ex) { try { Log.Warn("[tour] Render 异常：" + ex.Message); } catch { } }
        }

        private void Next()
        {
            if (_done) return;
            if (_idx + 1 >= _steps.Count) Finish(false);
            else Go(_idx + 1);
        }

        private void Skip()
        {
            if (_done) return;
            Finish(true);
        }

        private void Finish(bool skipped)
        {
            if (_done) return;
            _done = true;
            try { _timer.Stop(); } catch { }
            try { if (_bmp != null) { _bmp.Dispose(); _bmp = null; } } catch { }
            try { if (_staticBmp != null) { _staticBmp.Dispose(); _staticBmp = null; } } catch { }
            try { Close(); } catch { }
            try { if (Finished != null) Finished(skipped); } catch { }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool hn = _rcNext.Width > 0 && _rcNext.Contains(e.Location);
            bool hs = _rcSkip.Width > 0 && _rcSkip.Contains(e.Location);
            if (hn != _hotNext || hs != _hotSkip)
            {
                _hotNext = hn; _hotSkip = hs;
                Cursor = (hn || hs) ? Cursors.Hand : Cursors.Default;
                Render();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            if (_rcNext.Width > 0 && _rcNext.Contains(e.Location)) { Next(); return; }
            if (_rcSkip.Width > 0 && _rcSkip.Contains(e.Location)) { Skip(); return; }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape) { Skip(); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Right || e.KeyCode == Keys.Space) { Next(); e.Handled = true; }
        }

        // ── 渲染一帧 ────────────────────────────────────────────
        private Bitmap _staticBmp;
        private int _staticStep = -1;
        private Size _staticSize;
        private bool _staticHotNext, _staticHotSkip;
        private Rectangle _shole, _sbubble;

        /// <summary>每帧只做：贴静态缓存 → 画呼吸圈 → 画浮标；静态层只在换步 / 悬停变化 / 改尺寸时重建。</summary>
        private void Render()
        {
            if (_done || IsDisposed) return;
            if (!IsHandleCreated) return;
            int w = _win.Width, h = _win.Height;
            if (w < 200 || h < 200) return;
            TourStep st = _steps.Count == 0 ? null : _steps[Math.Max(0, Math.Min(_idx, _steps.Count - 1))];
            if (st == null) return;

            if (_bmp == null || _bmp.Width != w || _bmp.Height != h)
            {
                if (_bmp != null) { try { _bmp.Dispose(); } catch { } }
                _bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            }
            if (_staticBmp == null || _staticStep != _idx || _staticSize.Width != w || _staticSize.Height != h
                || _staticHotNext != _hotNext || _staticHotSkip != _hotSkip)
                BuildStatic(w, h, st);

            using (Graphics g = Graphics.FromImage(_bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(0, 0, 0, 0));
                g.DrawImage(_staticBmp, 0, 0, w, h);

                if (_shole.Width > 0 && _shole.Height > 0)
                {
                    // 呼吸光圈（每帧在动的那一小圈）
                    float pulse = 0.5f + 0.5f * (float)Math.Sin(_phase);
                    using (GraphicsPath hp = Draw.Round(_shole, 12))
                    using (Pen glow = new Pen(Color.FromArgb((int)(70 + 80 * pulse), 255, 222, 140), 7f))
                        g.DrawPath(glow, hp);
                    // 浮标箭头：跟着气泡指向目标，上下轻轻弹
                    float bounce = (float)Math.Sin(_phase * 1.8f) * 5f;
                    DrawPointer(g, _sbubble, _shole, bounce);
                }
            }
            PushLayered();
            // 自检用：ZOGOS_TOUR_DUMP=1 时把每一步的分层位图落到临时目录，方便核对遮罩/镂空效果
            if (Environment.GetEnvironmentVariable("ZOGOS_TOUR_DUMP") == "1" && _dumpStep != _idx && _dumpN < 20)
            {
                _dumpStep = _idx; _dumpN++;
                try { _bmp.Save(Path.Combine(Path.GetTempPath(), "zogos_tour_step" + (_idx + 1) + ".png"), ImageFormat.Png); } catch { }
            }
        }

        private void BuildStatic(int w, int h, TourStep st)
        {
            int total = _steps.Count;
            if (_staticBmp != null) { try { _staticBmp.Dispose(); } catch { } }
            _staticBmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            _staticStep = _idx;
            _staticSize = new Size(w, h);
            _staticHotNext = _hotNext; _staticHotSkip = _hotSkip;

            Rectangle hole = Rectangle.Empty;
            if (st.Target != null)
            {
                try
                {
                    Rectangle sr = st.Target();
                    if (sr.Width > 0 && sr.Height > 0)
                    {
                        hole = new Rectangle(sr.X - _win.X - 6, sr.Y - _win.Y - 6, sr.Width + 12, sr.Height + 12);
                        hole.Intersect(new Rectangle(2, 2, w - 4, h - 4));
                    }
                }
                catch { hole = Rectangle.Empty; }
            }
            _shole = hole;

            using (Graphics g = Graphics.FromImage(_staticBmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.FromArgb(0, 0, 0, 0));

                // 1) 全屏遮罩，中间挖洞
                using (GraphicsPath full = new GraphicsPath())
                {
                    full.FillMode = FillMode.Alternate;
                    full.AddRectangle(new Rectangle(0, 0, w, h));
                    if (hole.Width > 0 && hole.Height > 0)
                    {
                        using (GraphicsPath hp = Draw.Round(hole, 12))
                            full.AddPath(hp, false);
                    }
                    using (SolidBrush mask = new SolidBrush(Color.FromArgb(160, 6, 10, 20)))
                        g.FillPath(mask, full);
                }

                // 2) 洞内几乎透明但 alpha=1：看得见、点不穿（防误触）
                if (hole.Width > 0 && hole.Height > 0)
                {
                    using (GraphicsPath hp = Draw.Round(hole, 12))
                    {
                        using (SolidBrush seam = new SolidBrush(Color.FromArgb(1, 255, 255, 255)))
                            g.FillPath(seam, hp);
                        using (Pen p2 = new Pen(Color.FromArgb(240, 255, 238, 186), 2.2f))
                            g.DrawPath(p2, hp);
                    }
                    string tag = L.T("第 ") + (_idx + 1) + L.T(" 步");
                    SizeF ts = g.MeasureString(tag, FBadge);
                    Rectangle br = new Rectangle(hole.X + 12, hole.Y + 12, (int)ts.Width + 18, 24);
                    using (GraphicsPath bp = Draw.Round(br, 8))
                    using (SolidBrush bgb = new SolidBrush(Color.FromArgb(240, 24, 18, 12)))
                        g.FillPath(bgb, bp);
                    using (GraphicsPath bp = Draw.Round(br, 8))
                    using (Pen pen = new Pen(Color.FromArgb(240, 244, 210, 132), 1.2f))
                        g.DrawPath(pen, bp);
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.Alignment = StringAlignment.Center;
                        sf.LineAlignment = StringAlignment.Center;
                        using (SolidBrush tb = new SolidBrush(CGold))
                            g.DrawString(tag, FBadge, tb, br, sf);
                    }
                }

                // 3) 气泡
                int bw = Math.Min(480, Math.Max(340, w - 80));
                string body = st.Text == null ? "" : st.Text;
                SizeF bs;
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.None;
                    bs = g.MeasureString(body, FBody, new SizeF(bw - 36, 4000), sf);
                }
                int bh = 14 + 26 + 8 + (int)Math.Ceiling(bs.Height) + 16 + 38 + 14;
                Rectangle bubble = ComputeBubble(bw, bh, hole, w, h);
                _sbubble = bubble;
                _rcBubble = bubble;

                using (GraphicsPath sp = Draw.Round(new Rectangle(bubble.X + 2, bubble.Y + 5, bubble.Width, bubble.Height), 14))
                using (SolidBrush shb = new SolidBrush(Color.FromArgb(130, 0, 0, 0)))
                    g.FillPath(shb, sp);
                using (GraphicsPath bp = Draw.Round(bubble, 14))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(bubble,
                        Color.FromArgb(250, 28, 22, 17), Color.FromArgb(250, 15, 12, 10), 90f))
                        g.FillPath(bg, bp);
                    using (Pen pen = new Pen(Color.FromArgb(245, 240, 206, 130), 1.8f))
                        g.DrawPath(pen, bp);
                }

                int bx = bubble.X + 18, by = bubble.Y + 14;
                string stepTag = L.T("第 ") + (_idx + 1) + L.T(" / ") + total + L.T(" 步");
                SizeF stw = g.MeasureString(stepTag, FPill);
                Rectangle pr = new Rectangle(bx, by, (int)stw.Width + 16, 22);
                using (GraphicsPath pp = Draw.Round(pr, 7))
                using (SolidBrush pbg = new SolidBrush(Color.FromArgb(255, 66, 48, 22)))
                    g.FillPath(pbg, pp);
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(255, 234, 190, 112)))
                        g.DrawString(stepTag, FPill, tb, pr, sf);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(253, 246, 230)))
                        g.DrawString(st.Title == null ? "" : st.Title, FTitle, tb, new RectangleF(bx + pr.Width + 10, by - 1, bubble.Width - 36 - pr.Width - 10, 28), sf);
                }

                float ty = by + 30;
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.None;
                    using (SolidBrush bb = new SolidBrush(Color.FromArgb(236, 230, 218)))
                        g.DrawString(body, FBody, bb, new RectangleF(bx, ty, bubble.Width - 36, bs.Height + 8), sf);
                }

                // 4) 底部按钮：跳过教程（左，幽灵钮） + 进度点 + 下一步（右，金钮）
                int btnY = bubble.Bottom - 14 - 34;
                Rectangle rSkip = new Rectangle(bx, btnY, 92, 34);
                Rectangle rNext = new Rectangle(bubble.Right - 18 - 116, btnY, 116, 34);
                _rcSkip = rSkip;
                _rcNext = rNext;
                bool last = _idx >= total - 1;

                using (GraphicsPath gp = Draw.Round(rSkip, 8))
                {
                    using (SolidBrush gb = new SolidBrush(_hotSkip ? Color.FromArgb(80, 240, 210, 150) : Color.FromArgb(26, 240, 210, 150)))
                        g.FillPath(gb, gp);
                    using (Pen pen = new Pen(Color.FromArgb(_hotSkip ? 255 : 170, 226, 198, 146), 1.1f))
                        g.DrawPath(pen, gp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(240, 226, 204)))
                        g.DrawString(L.T("跳过教程"), FBtnGhost, tb, rSkip, sf);
                }

                using (GraphicsPath gp = Draw.Round(rNext, 8))
                {
                    using (LinearGradientBrush gb = new LinearGradientBrush(rNext,
                        _hotNext ? Color.FromArgb(255, 232, 170) : CGold,
                        _hotNext ? Color.FromArgb(236, 194, 110) : Color.FromArgb(208, 162, 82), 90f))
                        g.FillPath(gb, gp);
                    using (Pen pen = new Pen(Color.FromArgb(245, 255, 242, 208), 1.3f))
                        g.DrawPath(pen, gp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(46, 30, 10)))
                        g.DrawString(last ? L.T("完 成 ✓") : L.T("下一步 ›"), FBtn, tb, rNext, sf);
                }

                // 进度点
                int dots = Math.Min(total, 12);
                int dx = rSkip.Right + 14;
                int dyCenter = btnY + 34 / 2;
                int maxDotsRight = rNext.Left - 10;
                for (int i = 0; i < dots; i++)
                {
                    if (dx + 8 > maxDotsRight) break;
                    using (SolidBrush db = new SolidBrush(i == _idx ? CGold : Color.FromArgb(110, 206, 188, 160)))
                        g.FillEllipse(db, dx, dyCenter - 3, 6, 6);
                    dx += 11;
                }
            }
        }

        private Rectangle ComputeBubble(int bw, int bh, Rectangle hole, int w, int h)
        {
            if (hole.Width <= 0 || hole.Height <= 0)
                return new Rectangle((w - bw) / 2, (h - bh) / 2, bw, bh);
            bool big = hole.Width > w * 0.58f || (hole.Height > h * 0.50f && hole.Width > w * 0.45f);
            if (big)
            {
                int bx = Math.Max(16, Math.Min(w - bw - 16, hole.Left + 16));
                int by = h - bh - 18;
                if (by < 16) by = 16;
                return new Rectangle(bx, by, bw, bh);
            }
            int bx2 = hole.Right + 24;
            if (bx2 + bw > w - 14)
            {
                bx2 = hole.Left - 24 - bw;
                if (bx2 < 14)
                    bx2 = Math.Max(14, Math.Min(w - bw - 14, hole.Left + hole.Width / 2 - bw / 2));
            }
            int by2 = hole.Top + hole.Height / 2 - bh / 2;
            if (by2 < 14) by2 = 14;
            if (by2 + bh > h - 14) by2 = h - bh - 14;
            return new Rectangle(bx2, by2, bw, bh);
        }

        private void DrawPointer(Graphics g, Rectangle bubble, Rectangle hole, float bounce)
        {
            if (bubble.Right <= hole.Left + 4)
            {
                // 气泡在洞左边 → 右指尖角
                PointF tip = new PointF(bubble.Right + 12 + bounce * 0.55f, bubble.Top + 34);
                DrawTri(g, tip, 1);
            }
            else if (bubble.Left >= hole.Right - 4)
            {
                // 气泡在洞右边 → 左指尖角
                PointF tip = new PointF(bubble.Left - 12 - bounce * 0.55f, bubble.Top + 34);
                DrawTri(g, tip, 0);
            }
            else if (bubble.Top >= hole.Bottom - 4)
            {
                float cx = Math.Max(hole.Left + 30, Math.Min(hole.Right - 30, bubble.Left + 48));
                PointF tip = new PointF(cx, bubble.Top - 12 - bounce * 0.6f);
                DrawTri(g, tip, 2);
            }
            else if (bubble.Bottom <= hole.Top + 4)
            {
                float cx = Math.Max(hole.Left + 30, Math.Min(hole.Right - 30, bubble.Left + 48));
                PointF tip = new PointF(cx, bubble.Bottom + 12 + bounce * 0.6f);
                DrawTri(g, tip, 3);
            }
        }

        private void DrawTri(Graphics g, PointF tip, int dir)
        {
            float s = 11f;
            PointF[] pts;
            if (dir == 0)
                pts = new PointF[] { new PointF(tip.X, tip.Y), new PointF(tip.X + s * 1.4f, tip.Y - s), new PointF(tip.X + s * 1.4f, tip.Y + s) };
            else if (dir == 1)
                pts = new PointF[] { new PointF(tip.X, tip.Y), new PointF(tip.X - s * 1.4f, tip.Y - s), new PointF(tip.X - s * 1.4f, tip.Y + s) };
            else if (dir == 2)
                pts = new PointF[] { new PointF(tip.X, tip.Y), new PointF(tip.X - s, tip.Y + s * 1.4f), new PointF(tip.X + s, tip.Y + s * 1.4f) };
            else
                pts = new PointF[] { new PointF(tip.X, tip.Y), new PointF(tip.X - s, tip.Y - s * 1.4f), new PointF(tip.X + s, tip.Y - s * 1.4f) };
            using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 244, 210, 132)))
                g.FillPolygon(b, pts);
            using (Pen p = new Pen(Color.FromArgb(255, 255, 244, 214), 1.2f))
                g.DrawPolygon(p, pts);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize; public int biWidth; public int biHeight; public short biPlanes; public short biBitCount;
            public int biCompression; public int biSizeImage; public int biXPelsPerMeter; public int biYPelsPerMeter;
            public int biClrUsed; public int biClrImportant;
        }
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        /// <summary>把 32 位预乘 ARGB 的 _bmp 交给分层窗口。
        /// 不能再用 Bitmap.GetHbitmap：它丢掉 alpha 通道（32bpp 位图转 HBITMAP 时透明信息没了），
        /// UpdateLayeredWindow 直接失败 → 引导层看不见却照样挡点击。这里改用 CreateDIBSection 自己拷像素。</summary>
        private void PushLayered()
        {
            if (_bmp == null) return;
            IntPtr screenDc = IntPtr.Zero, memDc = IntPtr.Zero, hBmp = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                int w = _bmp.Width, h = _bmp.Height;
                screenDc = GetDC(IntPtr.Zero);
                memDc = CreateCompatibleDC(screenDc);
                BITMAPINFOHEADER bi = new BITMAPINFOHEADER();
                bi.biSize = 40; bi.biWidth = w; bi.biHeight = -h; bi.biPlanes = 1; bi.biBitCount = 32; bi.biCompression = 0;
                IntPtr bits;
                hBmp = CreateDIBSection(memDc, ref bi, 0, out bits, IntPtr.Zero, 0);
                if (hBmp == IntPtr.Zero || bits == IntPtr.Zero) return;
                int rowBytes = w * 4;
                byte[] buf = new byte[rowBytes * h];
                BitmapData bd = _bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    if (bd.Stride == rowBytes) Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                    else for (int y = 0; y < h; y++) Marshal.Copy((IntPtr)((long)bd.Scan0 + (long)y * bd.Stride), buf, y * rowBytes, rowBytes);
                }
                finally { _bmp.UnlockBits(bd); }
                Marshal.Copy(buf, 0, bits, buf.Length);

                old = SelectObject(memDc, hBmp);
                POINT pDst = new POINT(); pDst.X = _win.X; pDst.Y = _win.Y;
                SIZE sz = new SIZE(); sz.W = w; sz.H = h;
                POINT pSrc = new POINT(); pSrc.X = 0; pSrc.Y = 0;
                BLENDFUNCTION bf = new BLENDFUNCTION();
                bf.BlendOp = 0; bf.BlendFlags = 0; bf.SourceConstantAlpha = 255; bf.AlphaFormat = 1;
                bool ok = UpdateLayeredWindow(this.Handle, screenDc, ref pDst, ref sz, memDc, ref pSrc, 0, ref bf, 2);
                if (!ok && !_ulwWarned) { _ulwWarned = true; try { Log.Warn("[tour] UpdateLayeredWindow 失败 err=" + Marshal.GetLastWin32Error()); } catch { } }
            }
            catch (Exception ex) { if (!_ulwWarned) { _ulwWarned = true; try { Log.Warn("[tour] PushLayered 异常：" + ex.Message); } catch { } } }
            finally
            {
                try
                {
                    if (hBmp != IntPtr.Zero) { SelectObject(memDc, old); DeleteObject(hBmp); }
                    if (memDc != IntPtr.Zero) DeleteDC(memDc);
                    if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
                }
                catch { }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_timer != null) { _timer.Stop(); _timer.Dispose(); _timer = null; } } catch { }
                try { if (_bmp != null) { _bmp.Dispose(); _bmp = null; } } catch { }
                try { if (_staticBmp != null) { _staticBmp.Dispose(); _staticBmp = null; } } catch { }
            }
            base.Dispose(disposing);
        }
    }
}