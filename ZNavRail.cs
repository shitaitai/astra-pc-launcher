using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 左侧竖排导航（P3 风格）：斜切渐变字 + 选中项白板红棱。
    /// 保留 ZTabBar 的事件契约，MainForm 里直接替换。
    /// </summary>
    public class ZNavRail : Control
    {
        public string[] Tabs = new string[] { L.T("主页") };
        public int Selected;
        public event EventHandler TabChanged;
        public event EventHandler MinimizeClicked;
        public event EventHandler CloseClicked;
        public string Title = L.T("SUGAR // 糖水限定装「Astra典藏版」缘神启动器");
        public string SubTitle = L.T("Astra典藏版 · 缘神启动器");
        public string Stamp = "";
        public float Phase;

        private int _hover = -1;
        private int _press = -999;
        private float[] _ease = new float[24];
        private float[] _hoverEase = new float[24];
        private Rectangle[] _rects = new Rectangle[0];
        private Rectangle _minRect, _closeRect;
        private FastClock _anim;
        private bool _animating;
        // 字形路径缓存：每帧只重算颜色，不重算 AddString（这是 60 帧的关键）
        private Dictionary<string, GraphicsPath> _paths = new Dictionary<string, GraphicsPath>();

        private static readonly int[] Indent = new int[] { 0, 12, 4, 16, 8, 18, 6, 14 };
        private const int ItemH = 54;
        private const int TopY = 148;

        public ZNavRail()
        {
            // 关键性能点：导航条必须是「不透明」控件。
            // 若 BackColor=Transparent，每帧重画都会回溯 Form.OnPaintBackground（还带一长串
            // 透明子控件链），实测直接把 60fps 拖到 13fps、CPU 打满。改成自己贴一张
            // 由 MainForm 预合成的窄条背景（Backdrop），60fps 就成立了。
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = P3.NavyDeep;
            TabStop = false;
            _anim = new FastClock(this, 16);   // 60fps，见 FastClock 注释
            _anim.Tick += delegate(object s, EventArgs e) { Animate(); };
            _anim.Start();   // 常驻：导航条要一直"活着"（扫光呼吸），不能等鼠标才动
        }

        /// <summary>由 MainForm 每帧/每次尺寸变化喂进来的左侧窄条合成图（视频裁剪 + 遮罩）。</summary>
        public Bitmap Backdrop;

        private void Animate()
        {
            if (_probe)
            {
                long nowTs = System.Diagnostics.Stopwatch.GetTimestamp();
                if (_lastTs != 0) { _gapMs += (nowTs - _lastTs) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; _gapN++; }
                _lastTs = nowTs;
                _probeFrames++;
                if (_probeClock.ElapsedMilliseconds >= 2000)
                {
                    Log.Info("导航动画≈" + (_probeFrames * 1000.0 / _probeClock.ElapsedMilliseconds).ToString("0.0") + " fps"
                        + " / 绘制 " + _paintCount + " 次 均 " + (_paintCount > 0 ? (_paintMs / _paintCount).ToString("0.0") : "-") + "ms"
                        + " / 节拍间隔均 " + (_gapN > 0 ? (_gapMs / _gapN).ToString("0.0") : "-") + "ms");
                    _probeFrames = 0;
                    _paintMs = 0;
                    _paintCount = 0;
                    _gapMs = 0; _gapN = 0;
                    _probeClock.Restart();
                }
            }
            bool more = false;
            for (int i = 0; i < Tabs.Length && i < _ease.Length; i++)
            {
                float target = (i == Selected) ? 1f : 0f;
                float d = target - _ease[i];
                if (Math.Abs(d) > 0.02f) { _ease[i] += d * 0.28f; more = true; }
                else _ease[i] = target;

                float ht = (i == _hover) ? 1f : 0f;
                float dh = ht - _hoverEase[i];
                if (Math.Abs(dh) > 0.02f) { _hoverEase[i] += dh * 0.3f; more = true; }
                else _hoverEase[i] = ht;
            }
            // 只重画真正变了的区域：扫光那一条 + 正在缓动的条目。
            // 整条导航每帧全刷会把 60fps 吃掉一半，局部刷才能稳。
            Rectangle dirty = new Rectangle(0, 96, Width, 46);
            for (int i = 0; i < _rects.Length && i < _ease.Length; i++)
            {
                if (_ease[i] > 0.001f || _ease[i] < 0.999f || _hoverEase[i] > 0.001f)
                {
                    Rectangle r = _rects[i];
                    Rectangle rr = new Rectangle(0, r.Y - 6, Width, r.Height + 12);
                    dirty = Rectangle.Union(dirty, rr);
                }
            }
            Invalidate(dirty);
        }

        private void Kick()
        {
            if (!_animating) { _animating = true; _anim.Start(); }
            Invalidate();   // 状态切换时整条刷一次（白板的硬阴影要跟着走）
        }

        private void Compute()
        {
            int w = Width;
            if (_rects.Length != Tabs.Length || _cacheW != w || _cacheH != Height) { DisposePaths(); _cacheW = w; _cacheH = Height; }
            _minRect = new Rectangle(18, Height - 52, 34, 30);
            _closeRect = new Rectangle(58, Height - 52, 34, 30);
            _rects = new Rectangle[Tabs.Length];
            for (int i = 0; i < Tabs.Length; i++)
            {
                int ind = Indent[i % Indent.Length];
                _rects[i] = new Rectangle(22 + ind, TopY + i * ItemH, Math.Min(w - 34 - ind, 214), ItemH - 8);
            }
        }

        private int _cacheW = -1, _cacheH = -1;
        private readonly bool _probe = Environment.GetEnvironmentVariable("ZOGOS_FPS") == "1";
        private int _probeFrames;
        private double _gapMs;
        private int _gapN;
        private long _lastTs;
        private double _paintMs;
        private int _paintCount;
        private readonly System.Diagnostics.Stopwatch _probeClock = System.Diagnostics.Stopwatch.StartNew();

        private void DisposePaths()
        {
            foreach (KeyValuePair<string, GraphicsPath> kv in _paths) { try { kv.Value.Dispose(); } catch { } }
            _paths.Clear();
        }

        /// <summary>取（或首次生成）某个字串的字形路径。</summary>
        private GraphicsPath PathOf(Graphics g, string key, string text, Font f, Rectangle box,
            float skew, StringAlignment ha, StringAlignment va)
        {
            GraphicsPath p;
            if (_paths.TryGetValue(key, out p) && p != null) return p;
            p = P3Paint.TextPath(g, text, f, box, skew, ha, va);
            if (p != null) _paths[key] = p;
            return p;
        }

        private int Hit(int x, int y)
        {
            if (_closeRect.Contains(x, y)) return -2;
            if (_minRect.Contains(x, y)) return -3;
            for (int i = 0; i < _rects.Length; i++) if (_rects[i].Contains(x, y)) return i;
            return -1;
        }

        protected override void OnResize(EventArgs e) { Compute(); base.OnResize(e); }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Compute();
            int h = Hit(e.X, e.Y);
            if (h != _hover) { _hover = h; Kick(); Cursor = (h >= 0) ? Cursors.Hand : Cursors.Default; }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Kick(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Compute();
            _press = Hit(e.X, e.Y);
            if (_press == -1)
            {
                Form f = FindForm();
                if (f != null)
                {
                    Native.ReleaseCapture();
                    Native.SendMessage(f.Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            Compute();
            int up = Hit(e.X, e.Y);
            if (up == _press)
            {
                if (up == -2) { if (CloseClicked != null) CloseClicked(this, EventArgs.Empty); }
                else if (up == -3) { if (MinimizeClicked != null) MinimizeClicked(this, EventArgs.Empty); }
                else if (up >= 0 && up != Selected)
                {
                    Selected = up;
                    Kick();
                    if (TabChanged != null) TabChanged(this, EventArgs.Empty);
                }
            }
            _press = -999;
            base.OnMouseUp(e);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try
            {
                Rectangle clip = e.ClipRectangle;
                if (clip.Width <= 0 || clip.Height <= 0) clip = ClientRectangle;
                if (Backdrop != null)
                {
                    // 只贴脏区，别为了 30px 的扫光条去 blit 整条 252×768
                    e.Graphics.DrawImage(Backdrop, clip, clip, GraphicsUnit.Pixel);
                    return;
                }
                using (SolidBrush b = new SolidBrush(P3.NavyDeep)) e.Graphics.FillRectangle(b, clip);
            }
            catch { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            long __t0 = _probe ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            try
            {
                Compute();
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                Rectangle cr = ClientRectangle;
                if (cr.Width <= 2 || cr.Height <= 2) return;

                // ---------- 顶部标识 ----------
                Rectangle logo = new Rectangle(22, 28, 40, 40);
                Image lg = AppLogo.Top();
                if (lg != null)
                {
                    using (GraphicsPath lp = P3Paint.SkewPath(new Rectangle(logo.X, logo.Y, logo.Width, logo.Height), -10f))
                    {
                        GraphicsState gs = g.Save();
                        g.SetClip(lp);
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(lg, logo);
                        g.Restore(gs);
                    }
                }
                else
                {
                    P3Paint.Plate(g, logo, -10f, P3.Paper, Color.Transparent, 0f, P3.Brand, 5, 5);
                    P3Paint.SolidText(g, "Z", P3.D(15f), logo, P3.Ink, -10f, StringAlignment.Center, StringAlignment.Center);
                }

                P3Paint.GradientText(g, "SUGAR", P3.D(17f), new Rectangle(72, 26, 160, 30),
                    Color.White, P3.Cyan, -10f, StringAlignment.Near, StringAlignment.Center, Color.Transparent, 0f);
                P3Paint.SolidText(g, SubTitle, P3.C(7.5f, true), new Rectangle(72, 52, 170, 18),
                    P3.TextDim, -10f, StringAlignment.Near, StringAlignment.Center);

                using (Pen pen = new Pen(P3.A(P3.Cyan, 120), 1.4f))
                    g.DrawLine(pen, 20, 96, cr.Width - 26, 86);
                using (Pen pen = new Pen(P3.Brand, 5f))
                    g.DrawLine(pen, 20, 104, 84, 101);

                // 扫光：一条细青线随 Phase 呼吸移动（常驻 60fps 的"活体感"）
                {
                    float sw = (float)((Math.Sin(Phase * 0.9f) + 1f) * 0.5f);
                    int sy = 112 + (int)(sw * 14);
                    Rectangle sr = new Rectangle(20, sy, Math.Max(2, cr.Width - 46), 2);
                    using (LinearGradientBrush sb = new LinearGradientBrush(sr, Color.FromArgb(0, P3.Cyan), P3.A(P3.Cyan, 170), 0f))
                        g.FillRectangle(sb, sr);
                    using (SolidBrush b = new SolidBrush(P3.A(P3.Magenta, 200)))
                        g.FillRectangle(b, sr.Right - 26, sy - 1, 8, 4);
                }

                for (int i = 0; i < Tabs.Length; i++)
                {
                    if (i >= _rects.Length) break;
                    Rectangle r = _rects[i];
                    float sel = _ease[i];
                    float hov = _hoverEase[i];
                    int dx = (int)(sel * 6 + hov * 3);

                    Rectangle rr = new Rectangle(r.X + dx, r.Y, r.Width, r.Height);
                    // 脏区外的条目直接跳过（60fps 只画真正动了的那一条）
                    if (!rr.IntersectsWith(Rectangle.Inflate(e.ClipRectangle, 40, 40))) continue;

                    // 选中：白板 + 红棱
                    if (sel > 0.01f)
                    {
                        int alpha = (int)(255 * Math.Min(1f, sel * 1.4f));
                        Rectangle plate = new Rectangle(rr.X - 10, rr.Y + 2, rr.Width + 26, rr.Height - 4);
                        P3Paint.Plate(g, plate, -10f, P3.A(P3.Paper, alpha), Color.Transparent, 0f,
                            P3.A(P3.Brand, alpha), 9, 9);
                    }

                    // 序号（缓存路径）
                    Rectangle nb = new Rectangle(r.X + 2, r.Y, 26, r.Height);
                    GraphicsPath np = PathOf(g, "n" + i, (i + 1).ToString("00"), P3.D(8f), nb, -10f,
                        StringAlignment.Near, StringAlignment.Center);
                    Color numC = sel > 0.5f ? P3.Ink : P3.A(P3.Cyan, 170);
                    if (np != null)
                    {
                        GraphicsState gs0 = g.Save();
                        g.TranslateTransform(dx, 0);
                        P3Paint.FillTextPath(g, np, numC, numC, Color.Transparent, 0f);
                        g.Restore(gs0);
                    }

                    // 主文字（缓存路径，只有颜色随状态渐变）
                    Rectangle tb = new Rectangle(r.X + 30, r.Y - 2, r.Width, r.Height);
                    GraphicsPath tp = PathOf(g, "t" + i, Tabs[i], P3.C(15.5f, true), tb, -10f,
                        StringAlignment.Near, StringAlignment.Center);
                    if (tp != null)
                    {
                        Color c1, c2;
                        if (sel > 0.5f) { c1 = P3.Ink; c2 = P3.Ink; }
                        else
                        {
                            c1 = P3.Mix(Color.FromArgb(170, 226, 248), Color.White, hov);
                            c2 = P3.Mix(P3.CyanDeep, P3.Cyan, hov);
                        }
                        GraphicsState gs = g.Save();
                        g.TranslateTransform(dx, 0);
                        P3Paint.FillTextPath(g, tp, c1, c2, Color.Transparent, 0f);
                        g.Restore(gs);
                        if (sel <= 0.5f && hov > 0.05f)
                        {
                            using (Pen p = new Pen(P3.A(P3.Magenta, (int)(220 * hov)), 3f))
                                g.DrawLine(p, rr.X + 30, rr.Bottom - 8, rr.X + 30 + (int)(r.Width * hov * 0.5f), rr.Bottom - 8);
                        }
                    }
                }

                // ---------- 底部 ----------
                string st = Stamp;
                if (!string.IsNullOrEmpty(st))
                    P3Paint.SolidText(g, st, P3.C(7f, false), new Rectangle(18, Height - 84, cr.Width - 30, 16),
                        P3.A(P3.TextDim, 170), 0f, StringAlignment.Near, StringAlignment.Center);

                DrawKeyCap(g, _minRect, _hover == -3, false);
                DrawKeyCap(g, _closeRect, _hover == -2, true);
            }
            catch { }
            if (_probe && __t0 != 0)
            {
                _paintMs += (System.Diagnostics.Stopwatch.GetTimestamp() - __t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _paintCount++;
            }
        }

        private void DrawKeyCap(Graphics g, Rectangle r, bool hot, bool close)
        {
            Color fill = hot ? (close ? P3.Danger : P3.Cyan) : P3.A(P3.Paper, 40);
            Color ink = hot ? P3.Ink : P3.A(P3.Paper, 210);
            P3Paint.Plate(g, r, -10f, fill, P3.A(P3.Paper, 90), 1f, Color.Transparent, 0, 0);
            if (close)
            {
                using (Pen p = new Pen(ink, 1.8f))
                    g.DrawLine(p, r.X + 12, r.Y + 12, r.Right - 12, r.Bottom - 12);
                using (Pen p = new Pen(ink, 1.8f))
                    g.DrawLine(p, r.Right - 12, r.Y + 12, r.X + 12, r.Bottom - 12);
            }
            else
            {
                using (Pen p = new Pen(ink, 1.8f))
                    g.DrawLine(p, r.X + 11, r.Y + r.Height / 2, r.Right - 11, r.Y + r.Height / 2);
            }
        }
    }
}
