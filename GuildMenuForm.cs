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
    //  冒险者工会 · 整合包菜单（日漫 RPG 风格的菜单界面）
    //  —— 每个整合包 = 一"份"菜单项：左边图标，右边成列信息（名称 / 本体版本 /
    //     MOD 数 / 压缩包大小 / 简介），右侧「领取」按钮。
    //  —— 数据来自二源社区仓库 packs.json；点领取 = 下载极简包并交给主窗安装。
    // =====================================================================

    public class GuildPackRow : Control
    {
        public PackItem Item;
        public Image Cover;
        private bool _hover;

        private static readonly Font FName = Fonts.B(12.5f);
        private static readonly Font FInfo = Fonts.F(9f);
        private static readonly Font FDesc = Fonts.F(8.6f);
        private static readonly Font FIcon = Fonts.B(26f);
        private static readonly Font FBtn = Fonts.B(9.5f);
        private static readonly Font FTip = Fonts.F(7.8f);

        private static readonly Color CGold = Color.FromArgb(242, 212, 142);
        private static readonly Color CGoldDeep = Color.FromArgb(204, 168, 100);

        public event EventHandler Chosen;

        public GuildPackRow()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Height = 112;
            Cursor = Cursors.Hand;
            BackColor = Color.FromArgb(20, 15, 12);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Chosen != null) Chosen(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                int w = Width, h = Height;
                if (w < 120 || h < 40) return;

                Rectangle r = new Rectangle(1, 1, w - 2, h - 2);
                using (GraphicsPath p = Draw.Round(r, 12))
                {
                    using (LinearGradientBrush bg = new LinearGradientBrush(r,
                        _hover ? Color.FromArgb(36, 28, 21) : Color.FromArgb(26, 20, 15),
                        _hover ? Color.FromArgb(50, 38, 26) : Color.FromArgb(18, 13, 10), 60f))
                        g.FillPath(bg, p);
                    using (Pen pen = new Pen(Color.FromArgb(_hover ? 255 : 120, CGoldDeep), _hover ? 1.8f : 1.1f))
                        g.DrawPath(pen, p);
                }

                // 图标
                Rectangle ic = new Rectangle(14, (h - 84) / 2, 84, 84);
                using (GraphicsPath ip = Draw.Round(ic, 10))
                {
                    GraphicsState st = g.Save();
                    g.SetClip(ip, CombineMode.Intersect);
                    if (Cover != null)
                    {
                        float sc = Math.Max((float)ic.Width / Cover.Width, (float)ic.Height / Cover.Height);
                        int dw = Math.Max(1, (int)(Cover.Width * sc));
                        int dh = Math.Max(1, (int)(Cover.Height * sc));
                        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        g.DrawImage(Cover, new Rectangle(ic.X + (ic.Width - dw) / 2, ic.Y + (ic.Height - dh) / 2, dw, dh));
                    }
                    else
                    {
                        string nm = Item == null || Item.Name == null ? "" : Item.Name;
                        using (LinearGradientBrush ph = new LinearGradientBrush(ic,
                            Color.FromArgb(86, 62, 40), Color.FromArgb(34, 24, 16), 60f))
                            g.FillRectangle(ph, ic);
                        string ini = nm.Length == 0 ? "?" : nm.Substring(0, Math.Min(1, nm.Length));
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.Alignment = StringAlignment.Center;
                            sf.LineAlignment = StringAlignment.Center;
                            using (SolidBrush tb = new SolidBrush(Color.FromArgb(150, 238, 212, 160)))
                                g.DrawString(ini, FIcon, tb, ic, sf);
                        }
                    }
                    g.Restore(st);
                }
                using (Pen ip2 = new Pen(Color.FromArgb(210, CGoldDeep), 1.3f))
                using (GraphicsPath ip3 = Draw.Round(ic, 10))
                    g.DrawPath(ip2, ip3);

                // 文字区
                int tx = ic.Right + 16;
                int rw = Math.Max(60, w - tx - 136 - 14);
                string name = Item == null ? "" : Item.Name;
                using (StringFormat sf = new StringFormat())
                {
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags = StringFormatFlags.NoWrap;
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(252, 245, 228)))
                        g.DrawString(name, FName, b, new RectangleF(tx, 10, rw, 26), sf);

                    string ver = Item == null || string.IsNullOrEmpty(Item.GameVersion) ? L.T("未知") : Item.GameVersion;
                    string mods = Item == null || string.IsNullOrEmpty(Item.ModCount) ? "—" : Item.ModCount;
                    string zs = Item == null || string.IsNullOrEmpty(Item.ZipSize) ? "—" : Item.ZipSize;
                    string info = L.T("本体版本 ") + ver + L.T("　·　MOD ") + mods + L.T("　·　压缩包 ") + zs;
                    if (Item != null && !Item.HasMiniPack) info += L.T("　·　暂无直链");
                    using (SolidBrush b2 = new SolidBrush(Color.FromArgb(226, 196, 132)))
                        g.DrawString(info, FInfo, b2, new RectangleF(tx, 38, rw, 22), sf);

                    string desc = Item == null || string.IsNullOrEmpty(Item.Description) ? L.T("暂无简介") : Item.Description.Replace("\r", " ").Replace("\n", " ");
                    using (SolidBrush b3 = new SolidBrush(Color.FromArgb(170, 166, 158)))
                        g.DrawString(desc, FDesc, b3, new RectangleF(tx, 62, rw, 22), sf);

                    using (SolidBrush b4 = new SolidBrush(Color.FromArgb(120, 206, 176, 120)))
                        g.DrawString(L.T("二源通道 · 极简包"), FTip, b4, new RectangleF(tx, h - 26, rw, 18), sf);
                }

                // 右侧「领取」按钮
                Rectangle btn = new Rectangle(w - 118, (h - 38) / 2, 102, 38);
                bool ok = Item != null && Item.HasMiniPack;
                using (GraphicsPath bp = Draw.Round(btn, 8))
                {
                    using (LinearGradientBrush gb = new LinearGradientBrush(btn,
                        ok ? (_hover ? Color.FromArgb(255, 226, 160) : CGold) : Color.FromArgb(110, 96, 76),
                        ok ? (_hover ? Color.FromArgb(230, 190, 112) : Color.FromArgb(204, 162, 86)) : Color.FromArgb(78, 68, 54), 90f))
                        g.FillPath(gb, bp);
                    using (Pen pen = new Pen(Color.FromArgb(240, 255, 244, 210), 1.2f)) g.DrawPath(pen, bp);
                }
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    using (SolidBrush tb = new SolidBrush(ok ? Color.FromArgb(44, 28, 10) : Color.FromArgb(210, 200, 180)))
                        g.DrawString(ok ? L.T("领 取 ›") : L.T("维护中"), FBtn, tb, btn, sf);
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Cover != null) { try { Cover.Dispose(); } catch { } Cover = null; }
            base.Dispose(disposing);
        }
    }

    public class GuildMenuForm : Form
    {
        private Settings _st;
        private PackContext _ctx;
        private Image _bg;
        private Bitmap _bgCache;
        private Size _bgSize;

        private Label _lbTitle, _lbSub, _lbStatus, _lbHint;
        private ZButton _btnRefresh;
        private Panel _list;
        private LoadingOverlay _overlay;
        private readonly List<GuildPackRow> _rows = new List<GuildPackRow>();
        private List<PackItem> _items = new List<PackItem>();
        private bool _busy;
        private string _updatedAt = "";

        /// <summary>极简包下完：交给 GateForm → 主窗走安装流程。</summary>
        public event EventHandler ZipReady;
        public string ReadyZipPath = "";
        /// <summary>菜单载入完成（整合包个数）。</summary>
        public event Action<int> CountChanged;

        public GuildMenuForm(Settings st, PackContext ctx)
        {
            _st = st; _ctx = ctx;
            Text = L.T("整合包菜单 · 冒险者工会");
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(1100, 720);
            MinimumSize = new Size(880, 560);
            BackColor = Color.FromArgb(12, 9, 7);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Zogos.GuildMenuBg.png");
                if (s != null)
                {
                    using (s)
                    using (Image tmp = Image.FromStream(s))
                        _bg = new Bitmap(tmp);
                }
            }
            catch { }

            _lbTitle = new Label();
            _lbTitle.Text = L.T("◈ 整 合 包 菜 单");
            _lbTitle.Font = Fonts.B(16f);
            _lbTitle.ForeColor = Color.FromArgb(244, 214, 146);
            _lbTitle.BackColor = Color.Transparent;
            _lbTitle.AutoSize = false;
            Controls.Add(_lbTitle);

            _lbSub = new Label();
            _lbSub.Text = L.T("冒险者工会 · 二源通道　｜　点一份整合包即可领取（极简包不含本体：要先备好本体，或导入对应版本的整合包）");
            _lbSub.Font = Fonts.F(8.8f);
            _lbSub.ForeColor = Color.FromArgb(224, 206, 172);
            _lbSub.BackColor = Color.Transparent;
            _lbSub.AutoEllipsis = true;
            Controls.Add(_lbSub);

            _lbStatus = new Label();
            _lbStatus.Font = Fonts.F(8.6f);
            _lbStatus.ForeColor = Color.FromArgb(190, 226, 198);
            _lbStatus.BackColor = Color.Transparent;
            _lbStatus.AutoEllipsis = true;
            Controls.Add(_lbStatus);

            _lbHint = new Label();
            _lbHint.Text = L.T("※ 菜单由 A1酱 整理上架；还没列出的整合包，请到「定制窗口」提交委托，等 A1酱 完成委托并上架到菜单后再回这里领取。鼠标滚轮上下翻。");
            _lbHint.Font = Fonts.F(8.4f);
            _lbHint.ForeColor = Color.FromArgb(198, 186, 164);
            _lbHint.BackColor = Color.Transparent;
            _lbHint.AutoEllipsis = true;
            Controls.Add(_lbHint);

            _btnRefresh = new ZButton();
            _btnRefresh.Text = L.T("刷新菜单");
            _btnRefresh.SetFont(Fonts.B(9f));
            _btnRefresh.BackNormal = Color.FromArgb(52, 38, 24);
            _btnRefresh.BackHover = Color.FromArgb(74, 54, 34);
            _btnRefresh.BackDown = Color.FromArgb(38, 28, 18);
            _btnRefresh.TextColor = Color.FromArgb(246, 222, 170);
            _btnRefresh.BorderColor = Color.FromArgb(196, 160, 92);
            _btnRefresh.Size = new Size(120, 34);
            _btnRefresh.Click += delegate(object s, EventArgs e) { Reload(true); };
            Controls.Add(_btnRefresh);

            _list = new Panel();
            _list.AutoScroll = true;
            _list.BackColor = Color.FromArgb(16, 12, 10);
            _list.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(170, 196, 160, 92), 1.4f))
                    e.Graphics.DrawRectangle(p, 0, 0, _list.Width - 1, _list.Height - 1);
            };
            _list.ClientSizeChanged += delegate(object s, EventArgs e) { LayoutRows(); };
            Controls.Add(_list);

            _overlay = new LoadingOverlay();
            _overlay.Bounds = ClientRectangle;
            Controls.Add(_overlay);

            Resize += delegate(object s, EventArgs e) { LayoutControls(); };
            LayoutControls();

            Load += delegate(object s, EventArgs e) { Reload(true); };
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try
            {
                int w = ClientSize.Width, h = ClientSize.Height;
                if (w <= 0 || h <= 0) return;
                if (_bgCache == null || _bgSize.Width != w || _bgSize.Height != h)
                {
                    if (_bgCache != null) { try { _bgCache.Dispose(); } catch { } _bgCache = null; }
                    _bgCache = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (Graphics g = Graphics.FromImage(_bgCache))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.Clear(Color.FromArgb(12, 9, 7));
                        if (_bg != null) DrawCover(g, _bg, new Rectangle(0, 0, w, h));
                        using (SolidBrush dim = new SolidBrush(Color.FromArgb(118, 8, 6, 5)))
                            g.FillRectangle(dim, 0, 0, w, h);
                        using (LinearGradientBrush tg = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(2, w), 136),
                            Color.FromArgb(210, 4, 3, 3), Color.FromArgb(0, 4, 3, 3), 90f))
                            g.FillRectangle(tg, 0, 0, w, 136);
                    }
                    _bgSize = new Size(w, h);
                }
                e.Graphics.DrawImage(_bgCache, 0, 0);
            }
            catch { base.OnPaintBackground(e); }
        }

        private static void DrawCover(Graphics g, Image img, Rectangle r)
        {
            if (img == null || img.Width <= 0) return;
            float sc = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
            int dw = Math.Max(1, (int)(img.Width * sc));
            int dh = Math.Max(1, (int)(img.Height * sc));
            g.DrawImage(img, new Rectangle(r.X + (r.Width - dw) / 2, r.Y + (r.Height - dh) / 2, dw, dh));
        }

        private void LayoutControls()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            _lbTitle.Bounds = new Rectangle(28, 16, Math.Max(200, w - 220), 34);
            _lbSub.Bounds = new Rectangle(30, 52, Math.Max(200, w - 220), 20);
            _btnRefresh.Bounds = new Rectangle(w - 28 - 120, 22, 120, 34);
            _lbStatus.Bounds = new Rectangle(30, 72, Math.Max(200, w - 60), 20);
            int top = 100;
            int bottom = h - 46;
            _list.Bounds = new Rectangle(24, top, Math.Max(200, w - 48), Math.Max(120, bottom - top));
            _lbHint.Bounds = new Rectangle(28, h - 38, Math.Max(200, w - 56), 22);
            if (_overlay != null) _overlay.Bounds = ClientRectangle;
            LayoutRows();
        }

        private void LayoutRows()
        {
            if (_list == null) return;
            int w = Math.Max(200, _list.ClientSize.Width - 20);
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i] == null || _rows[i].IsDisposed) continue;
                _rows[i].Bounds = new Rectangle(6, 8 + i * 116, w, 112);
            }
        }

        private void SetBusy(bool busy, string text)
        {
            _busy = busy;
            if (_btnRefresh != null) _btnRefresh.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (_overlay != null)
            {
                if (busy) _overlay.ShowOverlay(string.IsNullOrEmpty(text) ? L.T("正在打开整合包菜单…") : text, "");
                else _overlay.HideOverlay();
            }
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

        // ── 取数 ────────────────────────────────────────────────
        private void Reload(bool tryOnline)
        {
            string url = GuildData.SecondUrl(_st);
            if (string.IsNullOrEmpty(url))
            {
                SetBusy(false, null);
                _items.Clear();
                BuildRows();
                SetStatus(L.T("二源通道地址还没配置。"), true);
                return;
            }
            SetBusy(true, L.T("正在从二源仓库翻菜单…"));
            SetStatus(L.T("正在从二源仓库翻菜单…"), false);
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
            try { bw.RunWorkerAsync(); } catch { SetBusy(false, null); }
        }

        private void ApplyReload(object[] arr)
        {
            if (IsDisposed || Disposing) return;
            SetBusy(false, null);
            List<PackItem> items = arr == null ? null : arr[0] as List<PackItem>;
            string err = arr == null ? "" : Convert.ToString(arr[1]);
            string at = arr == null ? "" : Convert.ToString(arr[2]);
            bool fromCache = arr != null && Convert.ToBoolean(arr[3]);
            _updatedAt = at;
            _items = items == null ? new List<PackItem>() : items;
            BuildRows();
            if (CountChanged != null) { try { CountChanged(_items.Count); } catch { } }

            if (_items.Count == 0)
            {
                SetStatus(L.T("菜单还是空的。") + (string.IsNullOrEmpty(err) ? "" : L.T("（") + err + L.T("）")) + L.T("  点右上角「刷新菜单」再试。"), true);
            }
            else if (fromCache)
            {
                SetStatus(L.T("共 ") + _items.Count + L.T(" 个整合包 · 离线缓存（更新于 ") + (string.IsNullOrEmpty(at) ? L.T("未知") : at) + L.T("）")
                    + (string.IsNullOrEmpty(err) ? "" : L.T(" · 在线失败：") + err), true);
            }
            else
            {
                SetStatus(L.T("共 ") + _items.Count + L.T(" 个整合包 · 已更新 ") + at, false);
            }
        }

        private void SetStatus(string s, bool warn)
        {
            if (_lbStatus == null) return;
            _lbStatus.Text = s == null ? "" : s;
            _lbStatus.ForeColor = warn ? Color.FromArgb(255, 204, 130) : Color.FromArgb(190, 226, 198);
        }

        private void BuildRows()
        {
            if (_list == null) return;
            _list.SuspendLayout();
            try
            {
                for (int i = _list.Controls.Count - 1; i >= 0; i--)
                {
                    Control c = _list.Controls[i];
                    _list.Controls.RemoveAt(i);
                    try { c.Dispose(); } catch { }
                }
                _rows.Clear();
                int w = Math.Max(200, _list.ClientSize.Width - 20);
                for (int i = 0; i < _items.Count; i++)
                {
                    PackItem it = _items[i];
                    GuildPackRow row = new GuildPackRow();
                    row.Item = it;
                    row.Bounds = new Rectangle(6, 8 + i * 116, w, 112);
                    row.Chosen += delegate(object s, EventArgs e) { OnRowChosen(it); };
                    _list.Controls.Add(row);
                    _rows.Add(row);
                    LoadCoverAsync(row, it);
                }
            }
            finally { _list.ResumeLayout(); }
        }

        private void LoadCoverAsync(GuildPackRow row, PackItem item)
        {
            if (row == null || item == null || !PackFeed.LooksLikeUrl(item.Cover)) return;
            string url = item.Cover;
            BackgroundWorker bw = new BackgroundWorker();
            bw.DoWork += delegate(object s, DoWorkEventArgs e) { e.Result = PackFeed.DownloadCover(url); };
            bw.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                string p = e.Result as string;
                if (string.IsNullOrEmpty(p)) return;
                UiPost(delegate
                {
                    if (IsDisposed || Disposing || row.IsDisposed) return;
                    try
                    {
                        using (FileStream fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (Image tmp = Image.FromStream(fs))
                            row.Cover = new Bitmap(tmp);
                        row.Invalidate();
                    }
                    catch { }
                });
            };
            try { bw.RunWorkerAsync(); } catch { }
        }

        // ── 领取（下载极简包） ─────────────────────────────────
        private void OnRowChosen(PackItem item)
        {
            if (item == null || _busy) return;
            if (!item.HasMiniPack)
            {
                MessageBox.Show(this, L.T("这一份暂时没有极简包直链，换一份或稍后再来。"), L.T("整合包菜单"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string tip = L.T("领取「") + item.Name + L.T("」？\n\n")
                + L.T("会下载极简包（") + (string.IsNullOrEmpty(item.ZipSize) ? L.T("十几 KB") : item.ZipSize) + L.T("），下完自动开始安装。\n\n")
                + L.T("提醒：极简包不含游戏本体，只有模组清单 + 排序文件。\n请确认你已经备好 RimWorld 本体，或已导入一个对应版本的整合包，否则装不起来。");
            if (MessageBox.Show(this, tip, L.T("整合包菜单"), MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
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
                try { if (_bgCache != null) { _bgCache.Dispose(); _bgCache = null; } } catch { }
                try { if (_bg != null) { _bg.Dispose(); _bg = null; } } catch { }
            }
            base.Dispose(disposing);
        }
    }
}