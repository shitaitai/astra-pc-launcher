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
    //  二源通道 · 星环委托所（大厅）
    //  —— 背景：豆包生成的星环委托所大厅图（Zogos.HallStar.png）
    //  —— 入口图标：豆包生成的菜单册 / 委托卷轴图标（Zogos.StarMenu.png / Zogos.StarOrder.png）
    //  —— 两个入口：整合包菜单（GuildMenuForm）/ 定制窗口（CustomOrderForm）
    //  —— 须知写清：极简包不含游戏本体；想下二源要先下本体或对应版本的
    //     整合包并导入；委托提交后要等 A1酱 完成委托并上架到菜单
    // =====================================================================

    /// <summary>二源仓库（社区 packs.json）取数：直连失败时自动走 ghproxy 镜像。</summary>
    public static class GuildData
    {
        public static string SecondUrl(Settings st)
        {
            string url = st == null || st.SecondSourceUrl == null ? "" : st.SecondSourceUrl.Trim();
            if (url.Length == 0) url = PackFeed.SecondSource == null ? "" : PackFeed.SecondSource.Trim();
            return url;
        }

        /// <summary>取二源整合包表：先直连，挂了自动走 ghproxy 镜像。</summary>
        public static List<PackItem> FetchSecond(string url, out string err, out string usedUrl)
        {
            err = null; usedUrl = null;
            if (string.IsNullOrEmpty(url)) { err = L.T("二源通道地址还没配置。"); return null; }
            List<string> chain = new List<string>();
            chain.Add(url);
            if (url.StartsWith("https://raw.githubusercontent.com/", StringComparison.OrdinalIgnoreCase))
                chain.Add("https://ghproxy.net/" + url);
            string lastErr = null;
            for (int i = 0; i < chain.Count; i++)
            {
                string e;
                List<PackItem> items = PackFeed.TryFetch(chain[i], out e);
                if (items != null && items.Count > 0) { usedUrl = chain[i]; return items; }
                if (lastErr == null || (e != null && e.Length > 0)) lastErr = e;
            }
            err = lastErr == null ? L.T("没拉到数据") : lastErr;
            return null;
        }

        /// <summary>从程序集里读一张内嵌图片（读不到返回 null）。</summary>
        public static Image LoadResImage(string name)
        {
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
                if (s == null) return null;
                using (s)
                using (Image tmp = Image.FromStream(s))
                    return new Bitmap(tmp);
            }
            catch { return null; }
        }
    }

    public class GuildForm : Form
    {
        private Settings _st;
        private PackContext _ctx;
        private Image _bg;
        private Image _icMenu, _icOrder, _emblem;
        private Bitmap _cache;
        private Size _cacheSize;
        private Rectangle _rcBoard, _rcMenu, _rcShop;
        private int _hot = -1;
        private Timer _anim;
        private float _phase;
        private int _count = -1;
        private bool _countTried;

        private static readonly Color Gold = Color.FromArgb(242, 212, 142);
        private static readonly Color GoldDeep = Color.FromArgb(196, 160, 92);
        private static readonly Color Cream = Color.FromArgb(238, 230, 212);
        private static readonly Color CreamDim = Color.FromArgb(186, 176, 158);
        private static readonly Color AccMenu = Color.FromArgb(214, 172, 92);
        private static readonly Color AccShop = Color.FromArgb(140, 176, 244);

        private static readonly Font FBig = Fonts.B(21f);
        private static readonly Font FBigShadow = Fonts.B(21f);
        private static readonly Font FSubTitle = Fonts.F(9.5f);
        private static readonly Font FBoardHead = Fonts.B(11f);
        private static readonly Font FBlockTitle = Fonts.B(9.6f);
        private static readonly Font FBlockBody = Fonts.F(9.2f);
        private static readonly Font FEntryTitle = Fonts.B(14.5f);
        private static readonly Font FEntrySub = Fonts.F(8.8f);
        private static readonly Font FGo = Fonts.B(10f);
        private static readonly Font FPill = Fonts.F(8.8f);

        /// <summary>点「整合包菜单」入口。</summary>
        public event Action MenuRequested;
        /// <summary>点「定制窗口」入口。</summary>
        public event Action ShopRequested;

        public GuildForm(Settings st, PackContext ctx)
        {
            _st = st; _ctx = ctx;
            Text = L.T("星环委托所 · 二源通道");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1100, 720);
            MinimumSize = new Size(880, 560);
            BackColor = Color.FromArgb(6, 8, 14);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            _bg = GuildData.LoadResImage("Zogos.HallStar.png");
            _icMenu = GuildData.LoadResImage("Zogos.StarMenu.png");
            _icOrder = GuildData.LoadResImage("Zogos.StarOrder.png");
            _emblem = GuildData.LoadResImage("Zogos.StarEmblem.png");

            Resize += delegate(object s, EventArgs e) { _cache = null; Invalidate(); };
            Shown += delegate(object s, EventArgs e) { StartFetchCount(); };

            _anim = new Timer();
            _anim.Interval = 50;
            _anim.Tick += delegate(object s, EventArgs e)
            {
                _phase += 0.10f;
                if (_phase > 1000f) _phase -= 1000f;
                if (Visible && IsHandleCreated && !IsDisposed) Invalidate();
            };
            _anim.Start();
        }

        protected override void OnPaintBackground(PaintEventArgs e) { /* 全部在 OnPaint 里画 */ }

        // ── 尺寸/布局 ────────────────────────────────────────────
        private void CalcRects(int w, int h)
        {
            int pad = 34;
            int top = 106;
            int bottomPad = 34;
            int boardW = Math.Max(380, Math.Min(560, (int)(w * 0.47f)));
            int avail = Math.Max(200, h - top - bottomPad);
            _rcBoard = new Rectangle(pad, top, boardW, avail);
            int ex = pad + boardW + 24;
            int ew = Math.Max(200, w - ex - pad);
            int eh = Math.Max(120, Math.Min(196, (avail - 22) / 2));
            int ey = top + Math.Max(0, (avail - (eh * 2 + 22)) / 2);
            _rcMenu = new Rectangle(ex, ey, ew, eh);
            _rcShop = new Rectangle(ex, ey + eh + 22, ew, eh);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            CalcRects(ClientSize.Width, ClientSize.Height);
        }

        private int Hit(Point p)
        {
            if (_rcMenu.Width > 0 && _rcMenu.Contains(p)) return 0;
            if (_rcShop.Width > 0 && _rcShop.Contains(p)) return 1;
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
            if (e.Button != MouseButtons.Left) return;
            int h = Hit(e.Location);
            if (h == 0) { if (MenuRequested != null) MenuRequested(); }
            else if (h == 1) { if (ShopRequested != null) ShopRequested(); }
        }

        public void SetCount(int n) { _count = n; try { Invalidate(); } catch { } }

        private void StartFetchCount()
        {
            if (_countTried) return;
            _countTried = true;
            string url;
            try { url = GuildData.SecondUrl(_st); } catch { url = ""; }
            if (string.IsNullOrEmpty(url)) return;
            BackgroundWorker bw = new BackgroundWorker();
            bw.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string err, used;
                e.Result = GuildData.FetchSecond(url, out err, out used);
            };
            bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                List<PackItem> items = e.Result as List<PackItem>;
                if (items != null) { _count = items.Count; try { Invalidate(); } catch { } }
            };
            try { bw.RunWorkerAsync(); } catch { }
        }

        // ── 光栅缓存（背景 + 压暗，只画一次） ───────────────────
        private void EnsureCache(int w, int h)
        {
            if (_cache != null && _cacheSize.Width == w && _cacheSize.Height == h) return;
            if (_cache != null) { try { _cache.Dispose(); } catch { } _cache = null; }
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.FromArgb(8, 10, 16));
                if (_bg != null) DrawCover(g, _bg, new Rectangle(0, 0, w, h));
                using (SolidBrush dim = new SolidBrush(Color.FromArgb(66, 6, 8, 14)))
                    g.FillRectangle(dim, 0, 0, w, h);
                // 左暗右亮，让须知文字更清楚，右侧入口区保留背景的星光
                using (LinearGradientBrush lg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), Math.Max(2, h)),
                    Color.FromArgb(150, 4, 6, 12), Color.FromArgb(8, 4, 6, 12), 0f))
                    g.FillRectangle(lg, 0, 0, w, h);
                using (LinearGradientBrush tg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), 130),
                    Color.FromArgb(190, 3, 4, 8), Color.FromArgb(0, 3, 4, 8), 90f))
                    g.FillRectangle(tg, 0, 0, w, 130);
            }
            _cache = bmp;
            _cacheSize = new Size(w, h);
        }

        private static void DrawCover(Graphics g, Image img, Rectangle r)
        {
            if (img == null || img.Width <= 0) return;
            float sc = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
            int dw = Math.Max(1, (int)(img.Width * sc));
            int dh = Math.Max(1, (int)(img.Height * sc));
            g.DrawImage(img, new Rectangle(r.X + (r.Width - dw) / 2, r.Y + (r.Height - dh) / 2, dw, dh));
        }

        // ── 绘制 ────────────────────────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                int w = ClientSize.Width, h = ClientSize.Height;
                if (w < 300 || h < 260) return;
                EnsureCache(w, h);
                CalcRects(w, h);
                if (_cache != null) g.DrawImage(_cache, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;

                PaintHeader(g, w, h);
                PaintBoard(g, _rcBoard);
                PaintEntry(g, _rcMenu, _hot == 0, _icMenu, L.T("整 合 包 菜 单"),
                    TMenuSub(), L.T("点此进入菜单  ›"), AccMenu);
                PaintEntry(g, _rcShop, _hot == 1, _icOrder, L.T("定 制 窗 口"),
                    L.T("找 A1酱 提交二源定制委托；提交后等 A1酱 完成委托并上架到菜单，回菜单领取"), L.T("点此进入定制窗口  ›"), AccShop);
            }
            catch { }
        }

        private string TMenuSub()
        {
            string head = _count >= 0 ? (L.T("已上架 ") + _count + L.T(" 个整合包 · ")) : "";
            return head + L.T("看图标与说明，点任意一道菜可翻开详情页看完整简介，像翻 RPG 菜单一样点一份领取（极简包）");
        }

        private void PaintHeader(Graphics g, int w, int h)
        {
            float tx = 36f;
            // 徽记
            if (_emblem != null)
            {
                Rectangle er = new Rectangle(34, 18, 56, 56);
                g.DrawImage(_emblem, er);
                tx = er.Right + 12f;
            }
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(170, 0, 0, 0)))
                g.DrawString(L.T("星 环 委 托 所"), FBigShadow, sh, tx + 2f, 23f + 2f);
            using (SolidBrush br = new SolidBrush(Gold))
                g.DrawString(L.T("星 环 委 托 所"), FBig, br, tx, 23f);
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(214, 222, 236)))
                g.DrawString(L.T("二源通道 · 委托受理与整合包领取处"), FSubTitle, sb, tx + 4f, 64f);

            // 右上角：钥匙卡状态
            try
            {
                string keyText = SecondGate.CardLabel() + L.T("　·　") + SecondGate.UsesLabel()
                    + L.T("　·　积分 ") + SecondGate.State.Points;
                SizeF ks = g.MeasureString(keyText, FPill);
                Rectangle pill = new Rectangle(w - 30 - (int)ks.Width - 26, 28, (int)ks.Width + 26, 28);
                using (GraphicsPath pp = Draw.Round(pill, 8))
                {
                    using (SolidBrush fb = new SolidBrush(Color.FromArgb(165, 14, 18, 32))) g.FillPath(fb, pp);
                    using (Pen pen = new Pen(Color.FromArgb(190, 160, 186, 232), 1.1f)) g.DrawPath(pen, pp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(226, 234, 248)))
                        g.DrawString(keyText, FPill, tb, pill, sf);
                }
            }
            catch { }
        }

        private string[][] BoardBlocks()
        {
            return new string[][] {
                new string[] { L.T("这里是什么"),
                    L.T("二源通道 · 星环委托所：社区自建仓库，由社区开发者 A1酱 整理上架；下载与定制委托都要用到二源钥匙卡。") },
                new string[] { L.T("注意：菜单里领的是「极简包」，不含游戏本体"),
                    L.T("极简包只有模组清单和排序文件，既不包含游戏本体，也不包含模组文件。") },
                new string[] { L.T("想下二源，请先备好本体"),
                    L.T("需要先下载一个游戏本体（把本体 zip 放进启动器目录的「游戏本体」文件夹），或先下载一个对应版本的整合包并导入启动器；两样都没有时，极简包装不起来。") },
                new string[] { L.T("委托流程：提交后要等 A1酱 上架到菜单"),
                    L.T("在「定制窗口」提交委托 → 等 A1酱 完成委托，并把整合包上架到「整合包菜单」→ 再回菜单里领取。菜单里还没出现，就说明还在做，请耐心等待。") },
                new string[] { L.T("怎么看完整简介"),
                    L.T("在「整合包菜单」里点任意一道菜，会翻开专属的详情页：完整简介、本体版本、模组数量都能看全，详情页里也能直接点单。") },
                new string[] { L.T("模组怎么来"),
                    L.T("启动器会用内置的 steamcmd，按清单里的工坊 ID 现场下载模组（网络需能连上 Steam 创意工坊）。") }
            };
        }

        private void PaintBoard(Graphics g, Rectangle r)
        {
            if (r.Width < 120 || r.Height < 100) return;
            using (GraphicsPath p = Draw.Round(r, 12))
            {
                using (LinearGradientBrush b = new LinearGradientBrush(r,
                    Color.FromArgb(224, 14, 18, 32), Color.FromArgb(224, 8, 10, 20), 90f))
                    g.FillPath(b, p);
                using (Pen pen = new Pen(Color.FromArgb(190, 150, 176, 224), 1.5f))
                    g.DrawPath(pen, p);
            }
            // 顶栏：委托所须知
            Rectangle hr = new Rectangle(r.X + 22, r.Y + 16, r.Width - 44, 26);
            using (SolidBrush tb = new SolidBrush(Gold))
                g.DrawString(L.T("◆ 委 托 所 须 知"), FBoardHead, tb, hr.X, hr.Y);
            using (Pen lp = new Pen(Color.FromArgb(140, 150, 176, 224), 1f))
                g.DrawLine(lp, r.X + 22, r.Y + 46, r.Right - 22, r.Y + 46);

            float y = r.Y + 58;
            float bottom = r.Bottom - 14;
            float width = r.Width - 44;
            string[][] blocks = BoardBlocks();
            using (StringFormat sf = new StringFormat())
            {
                sf.Trimming = StringTrimming.None;
                for (int i = 0; i < blocks.Length; i++)
                {
                    if (y + 26 > bottom) break;
                    using (SolidBrush tb = new SolidBrush(Color.FromArgb(250, 214, 148)))
                        g.DrawString("▸ " + blocks[i][0], FBlockTitle, tb, new RectangleF(r.X + 22, y, width, 24));
                    y += 22f;
                    SizeF sz = g.MeasureString(blocks[i][1], FBlockBody, new SizeF(width, 2000f), sf);
                    if (y + sz.Height > bottom) sz = new SizeF(sz.Width, Math.Max(0, bottom - y));
                    using (SolidBrush bb = new SolidBrush(Cream))
                        g.DrawString(blocks[i][1], FBlockBody, bb, new RectangleF(r.X + 22, y, width, sz.Height + 4), sf);
                    y += sz.Height + 9f;
                }
            }
        }

        private void PaintEntry(Graphics g, Rectangle r, bool hot, Image icon, string title, string sub, string go, Color accent)
        {
            if (r.Width < 100 || r.Height < 60) return;
            float pulse = 0.5f + 0.5f * (float)Math.Sin(_phase * 1.6f);

            using (GraphicsPath p = Draw.Round(r, 15))
            {
                int aTop = hot ? 246 : 216;
                using (LinearGradientBrush bg = new LinearGradientBrush(r,
                    Color.FromArgb(aTop, 20, 26, 46), Color.FromArgb(aTop, 10, 13, 24), 60f))
                    g.FillPath(bg, p);
                int ba = hot ? 255 : (int)(150 + 40 * pulse);
                using (Pen pen = new Pen(Color.FromArgb(ba, accent), hot ? 2.4f : 1.5f))
                    g.DrawPath(pen, p);
                if (hot)
                {
                    Rectangle inner = Rectangle.Inflate(r, -4, -4);
                    using (GraphicsPath p2 = Draw.Round(inner, 12))
                    using (Pen pen2 = new Pen(Color.FromArgb(90, 255, 244, 214), 1f))
                        g.DrawPath(pen2, p2);
                }
            }

            // 左侧：豆包绘制的入口图标
            int bd = Math.Min(92, Math.Max(56, r.Height - 40));
            Rectangle br = new Rectangle(r.X + 20, r.Y + (r.Height - bd) / 2, bd, bd);
            // 图标背后的柔光
            int glowA = hot ? 120 : 70;
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(Rectangle.Inflate(br, 10, 10));
                using (PathGradientBrush pgb = new PathGradientBrush(gp))
                {
                    pgb.CenterColor = Color.FromArgb(glowA, accent);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(0, accent) };
                    g.FillPath(pgb, gp);
                }
            }
            if (icon != null)
            {
                g.DrawImage(icon, br);
            }
            else
            {
                using (LinearGradientBrush gb = new LinearGradientBrush(br, accent, Mix(accent, Color.Black, 0.5f), 90f))
                    g.FillEllipse(gb, br);
            }

            int tx = br.Right + 18;
            int tw = Math.Max(80, r.Right - tx - 54);
            using (SolidBrush tb = new SolidBrush(Color.FromArgb(253, 246, 228)))
                g.DrawString(title, FEntryTitle, tb, new RectangleF(tx, r.Y + 16, tw, 32));
            using (StringFormat sf2 = new StringFormat())
            {
                sf2.Trimming = StringTrimming.EllipsisCharacter;
                using (SolidBrush sb = new SolidBrush(CreamDim))
                    g.DrawString(sub, FEntrySub, sb, new RectangleF(tx, r.Y + 54, tw, r.Height - 68), sf2);
            }
            using (StringFormat sfr = new StringFormat())
            {
                sfr.Alignment = StringAlignment.Far;
                sfr.LineAlignment = StringAlignment.Center;
                using (SolidBrush gb3 = new SolidBrush(Color.FromArgb(240, accent)))
                    g.DrawString(go, FGo, gb3, new RectangleF(r.X + 12, r.Y, r.Width - 34, r.Height), sfr);
            }
        }

        private static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                try { if (_anim != null) { _anim.Stop(); _anim.Dispose(); } } catch { }
                try { if (_cache != null) { _cache.Dispose(); _cache = null; } } catch { }
                try { if (_bg != null) { _bg.Dispose(); _bg = null; } } catch { }
                try { if (_icMenu != null) { _icMenu.Dispose(); _icMenu = null; } } catch { }
                try { if (_icOrder != null) { _icOrder.Dispose(); _icOrder = null; } } catch { }
                try { if (_emblem != null) { _emblem.Dispose(); _emblem = null; } } catch { }
            }
            base.Dispose(disposing);
        }
    }
}