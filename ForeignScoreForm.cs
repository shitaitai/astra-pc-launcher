using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 野包体检卡：导入前先给「第三方整合包」打一遍完整性分，
    /// 分项列清楚哪块行、哪块不行，问题直接写给玩家看。
    /// 完全认不出结构时同一张卡切成「无法兼容」态，主按钮换成「发布到服务器」。
    /// </summary>
    public class ForeignScoreForm : Form
    {
        private readonly ForeignLayout _lay;
        private readonly ForeignScore _score;
        private readonly bool _canImport;

        private Rectangle _btnMain, _btnCancel, _btnDir;
        private bool _hotMain, _hotCancel, _hotDir;
        private int _hoverItem = -1;
        private readonly List<Rectangle> _issueRects = new List<Rectangle>();

        /// <summary>结果：OK=继续导入 / Yes=发布到服务器 / Cancel=算了。</summary>
        public static DialogResult Ask(IWin32Window owner, ForeignLayout lay, ForeignScore score, bool canImport)
        {
            using (ForeignScoreForm f = new ForeignScoreForm(lay, score, canImport))
            {
                return f.ShowDialog(owner);
            }
        }

        public ForeignScoreForm(ForeignLayout lay, ForeignScore score, bool canImport)
        {
            _lay = lay;
            _score = score == null ? new ForeignScore() : score;
            _canImport = canImport;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 596);
            BackColor = Pal.PageBack;
            DoubleBuffered = true;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Fonts.F(9f);
            KeyPreview = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); }
            else if (e.KeyCode == Keys.Enter) { Main(); }
            base.OnKeyDown(e);
        }

        private void Main()
        {
            if (_canImport) { DialogResult = DialogResult.OK; Close(); }
            else if (_lay != null) { DialogResult = DialogResult.Yes; Close(); }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h1 = _btnMain.Contains(e.Location), h2 = _btnCancel.Contains(e.Location), h3 = _btnDir.Contains(e.Location);
            int hi = -1;
            for (int i = 0; i < _issueRects.Count; i++) if (_issueRects[i].Contains(e.Location)) { hi = i; break; }
            if (h1 != _hotMain || h2 != _hotCancel || h3 != _hotDir || hi != _hoverItem)
            {
                _hotMain = h1; _hotCancel = h2; _hotDir = h3; _hoverItem = hi;
                Cursor = (h1 || h2 || h3) ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (_btnMain.Contains(e.Location)) { Main(); return; }
            if (_btnCancel.Contains(e.Location)) { DialogResult = DialogResult.Cancel; Close(); return; }
            if (_btnDir.Contains(e.Location) && _lay != null)
            {
                try
                {
                    string dir = ForeignPack.ReportDir();
                    System.Diagnostics.Process.Start("explorer.exe", "\"" + dir + "\"");
                }
                catch { }
                return;
            }
            // 空白处拖动窗口
            if (e.Button == MouseButtons.Left)
            {
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)0x2, IntPtr.Zero);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int w = ClientSize.Width, h = ClientSize.Height;

            // 底：暗空渐变 + 细网格
            using (LinearGradientBrush bg = new LinearGradientBrush(new Rectangle(0, 0, w, h),
                Color.FromArgb(6, 12, 24), Color.FromArgb(2, 6, 14), 60f))
                g.FillRectangle(bg, 0, 0, w, h);
            using (Pen grid = new Pen(Color.FromArgb(14, 90, 160, 220), 1f))
            {
                for (int x = 0; x < w; x += 40) g.DrawLine(grid, x, 0, x, h);
                for (int y = 0; y < h; y += 40) g.DrawLine(grid, 0, y, w, y);
            }
            using (Pen edge = new Pen(Color.FromArgb(120, Pal.Accent), 1f)) g.DrawRectangle(edge, 0, 0, w - 1, h - 1);

            // 标题条
            using (SolidBrush tt = new SolidBrush(Color.FromArgb(70, 120, 240, 255)))
                g.FillRectangle(tt, 0, 0, w, 56);
            using (Pen line = new Pen(Color.FromArgb(160, Pal.Accent), 1f)) g.DrawLine(line, 0, 56, w, 56);
            Draw(g, _canImport ? L.T("野包体检") : L.T("野包无法兼容"), Fonts.B(15f), Pal.TextMain, 24, 16);
            string sub = _lay == null ? "" : (_lay.Name + "   " + _lay.SizeText() + "   " + _lay.Entries + L.T(" 条"));
            DrawRight(g, sub, Fonts.F(9f), Pal.TextSub, w - 24, 24);

            if (_canImport) PaintScore(g, w);
            else PaintBlocked(g, w);

            PaintButtons(g, w, h);
        }

        private void PaintScore(Graphics g, int w)
        {
            int cy = 130;
            // 环形分数
            Rectangle ring = new Rectangle(48, cy - 44, 176, 176);
            using (Pen track = new Pen(Color.FromArgb(60, 120, 200, 255), 12f)) g.DrawArc(track, ring, -90, 360);
            float pct = Math.Max(0f, Math.Min(1f, _score.Total / 100f));
            int arc = (int)Math.Round(360 * pct);
            Color hot = GradeColor(_score.Grade);
            if (arc > 0)
            {
                using (Pen done = new Pen(hot, 12f))
                {
                    done.StartCap = LineCap.Round;
                    done.EndCap = LineCap.Round;
                    g.DrawArc(done, ring, -90, arc);
                }
            }
            string num = _score.Total.ToString();
            using (Font fb = Fonts.B(34f))
            {
                SizeF sz = g.MeasureString(num, fb);
                Draw(g, num, fb, hot, ring.X + (ring.Width - sz.Width) / 2f, ring.Y + 46);
            }
            using (Font fs = Fonts.F(9f))
            {
                SizeF sz2 = g.MeasureString(L.T("分 / 100"), fs);
                Draw(g, L.T("分 / 100"), fs, Pal.TextSub, ring.X + (ring.Width - sz2.Width) / 2f, ring.Y + 100);
            }
            using (Font fg = Fonts.B(13f))
            {
                SizeF sz3 = g.MeasureString(_score.Grade, fg);
                Draw(g, _score.Grade, fg, hot, ring.X + (ring.Width - sz3.Width) / 2f, ring.Y + 122);
            }

            // 分项条
            int bx = 272, by = 116, bw = w - bx - 40, bh = 16;
            for (int i = 0; i < _score.Items.Count; i++)
            {
                ForeignScoreItem it = _score.Items[i];
                Draw(g, it.Name, Fonts.F(9.5f), Pal.TextMain, bx, by - 22);
                string right = it.Got + " / " + it.Max;
                DrawRight(g, right, Fonts.F(9.5f), it.Got * 2 >= it.Max ? Pal.TextMain : Pal.WarnText, bx + bw, by - 22);
                using (SolidBrush b0 = new SolidBrush(Color.FromArgb(38, 120, 190, 240)))
                    g.FillRectangle(b0, bx, by, bw, bh);
                float p = it.Max <= 0 ? 0 : (float)it.Got / it.Max;
                using (SolidBrush b1 = new SolidBrush(p >= 0.7f ? Pal.AccentDeep : (p >= 0.35f ? Color.FromArgb(214, 158, 40) : Pal.Danger)))
                    g.FillRectangle(b1, bx, by, (int)(bw * p), bh);
                if (it.Note.Length > 0) Draw(g, it.Note, Fonts.F(8.5f), Pal.TextFaint, bx, by + bh + 4);
                by += 66;
            }

            // 亮点
            int iy = 356;
            if (_score.Goods.Count > 0)
            {
                Draw(g, L.T("这个包不错的地方"), Fonts.B(10f), Pal.OkGreen, 32, iy - 22);
                for (int i = 0; i < _score.Goods.Count && i < 3; i++)
                    Draw(g, "· " + _score.Goods[i], Fonts.F(9f), Pal.TextSub, 34, iy + i * 19);
                iy += Math.Min(3, _score.Goods.Count) * 19 + 22;
            }
            PaintIssues(g, w, iy);
        }

        private void PaintBlocked(Graphics g, int w)
        {
            string reason = _lay == null ? L.T("读不出结构") : _lay.Reason;
            int y = 100;
            using (SolidBrush box = new SolidBrush(Color.FromArgb(40, 243, 38, 74)))
                g.FillRectangle(box, 32, y, w - 64, 72);
            using (Pen bd = new Pen(Color.FromArgb(180, Pal.Danger), 1f)) g.DrawRectangle(bd, 32, y, w - 64, 72);
            Draw(g, L.T("这个包的目录结构里找不到能装的模组"), Fonts.B(11f), Pal.TextMain, 48, y + 12);
            Draw(g, L.T("原因：") + reason, Fonts.F(9f), Pal.TextSub, 48, y + 38);

            y += 96;
            Draw(g, L.T("接下来怎么办"), Fonts.B(10f), Pal.Accent, 32, y);
            y += 24;
            string[] tips = new string[]
            {
                L.T("· 点下面「发布到服务器」，把这个包的目录清单交给后台留档，之后就能针对它补兼容"),
                L.T("· 报告只含目录和文件名，不含任何文件内容、账号或密钥"),
                L.T("· 也可以先自己解压，把里面的 Mods 文件夹拖进来，走普通「导入整合包」"),
            };
            for (int i = 0; i < tips.Length; i++) Draw(g, tips[i], Fonts.F(9f), Pal.TextSub, 34, y + i * 23);

            y += tips.Length * 23 + 16;
            Draw(g, L.T("包的概况"), Fonts.B(10f), Pal.Accent, 32, y);
            y += 24;
            string[] kv = new string[]
            {
                L.T("压缩包：") + (_lay == null ? "-" : _lay.Name),
                L.T("大小 / 条目：") + (_lay == null ? "-" : _lay.SizeText() + " / " + _lay.Entries + L.T(" 条")),
                L.T("顶层目录：") + (_lay == null ? "-" : string.Join("、", _lay.TopDirs.GetRange(0, Math.Min(4, _lay.TopDirs.Count)).ToArray())),
                L.T("有没有 Mods：") + (_lay == null || string.IsNullOrEmpty(_lay.ModsPrefix) ? L.T("没有") : _lay.ModsPrefix),
            };
            for (int i = 0; i < kv.Length; i++) Draw(g, kv[i], Fonts.F(9f), Pal.TextFaint, 34, y + i * 22);

            PaintFlow(g, w, 454);
        }

        /// <summary>「发布到服务器之后会怎样」三步流程图。</summary>
        private void PaintFlow(Graphics g, int w, int top)
        {
            Draw(g, L.T("发布之后会发生什么"), Fonts.B(10f), Pal.Accent, 32, top - 22);
            string[] head = new string[] { L.T("① 抓结构清单"), L.T("② 后台比样本"), L.T("③ 补兼容规则") };
            string[] note = new string[] { L.T("只传目录名与文件名"), L.T("归档去重，累计出现次数"), L.T("下次拖进来直接能装") };
            int gap = 26, bw = (w - 64 - gap * (head.Length - 1)) / head.Length, bh = 56;
            for (int i = 0; i < head.Length; i++)
            {
                int x = 32 + i * (bw + gap);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(26, 60, 120, 190))) g.FillRectangle(b, x, top, bw, bh);
                using (Pen p = new Pen(Color.FromArgb(110, Pal.Accent), 1f)) g.DrawRectangle(p, x, top, bw - 1, bh - 1);
                Draw(g, head[i], Fonts.B(9.5f), Pal.TextMain, x + 12, top + 10);
                Draw(g, note[i], Fonts.F(8.5f), Pal.TextFaint, x + 12, top + 32);
                if (i < head.Length - 1)
                    Draw(g, "›", Fonts.B(13f), Color.FromArgb(160, Pal.Accent), x + bw + 8, top + 16);
            }
        }

        private void PaintIssues(Graphics g, int w, int top)
        {
            _issueRects.Clear();
            Draw(g, _score.Issues.Count == 0 ? L.T("没发现问题") : (L.T("要注意的地方（") + _score.Issues.Count + L.T("）")),
                Fonts.B(10f), _score.Issues.Count == 0 ? Pal.OkGreen : Pal.WarnText, 32, top);
            int y = top + 24;
            int max = 3;
            for (int i = 0; i < _score.Issues.Count && i < max; i++)
            {
                Rectangle r = new Rectangle(32, y - 2, w - 64, 20);
                _issueRects.Add(r);
                if (_hoverItem == i)
                {
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb(26, 255, 186, 48))) g.FillRectangle(hb, r);
                }
                using (SolidBrush dot = new SolidBrush(Pal.WarnBorder)) g.FillEllipse(dot, 36, y + 6, 5, 5);
                Draw(g, Clip(g, _score.Issues[i], Fonts.F(9f), w - 90), Fonts.F(9f), Pal.TextSub, 50, y);
                y += 21;
            }
            if (_score.Issues.Count > max)
                Draw(g, L.T("…还有 ") + (_score.Issues.Count - max) + L.T(" 条，导入完成后会一起列出来"), Fonts.F(8.5f), Pal.TextFaint, 50, y);
        }

        /// <summary>超宽单行文本按像素宽度截断并加省略号。</summary>
        private static string Clip(Graphics g, string s, Font f, int maxWidth)
        {
            if (string.IsNullOrEmpty(s)) return s;
            if (g.MeasureString(s, f).Width <= maxWidth) return s;
            for (int n = s.Length - 1; n > 4; n--)
                if (g.MeasureString(s.Substring(0, n) + "…", f).Width <= maxWidth) return s.Substring(0, n) + "…";
            return s;
        }

        private void PaintButtons(Graphics g, int w, int h)
        {
            int bh = 42, by = h - 58;
            _btnMain = new Rectangle(w - 300, by, 268, bh);
            _btnCancel = new Rectangle(w - 300 - 108, by, 96, bh);
            _btnDir = _canImport ? Rectangle.Empty : new Rectangle(32, by, 150, bh);

            string mainText = _canImport ? L.T("继续导入") : L.T("发布到服务器");
            DrawButton(g, _btnMain, mainText, _hotMain, true);
            DrawButton(g, _btnCancel, L.T("算了"), _hotCancel, false);
            if (!_canImport) DrawButton(g, _btnDir, L.T("打开报告目录"), _hotDir, false);

            if (_canImport)
            {
                string foot = L.T("评分只是参考，装完还会再核对一遍实例");
                Draw(g, foot, Fonts.F(8.5f), Pal.TextFaint, 34, by + bh / 2 - 8);
            }
        }

        private void DrawButton(Graphics g, Rectangle r, string text, bool hot, bool primary)
        {
            Color fill = primary
                ? (hot ? Pal.Accent : Pal.AccentDeep)
                : (hot ? Color.FromArgb(40, 120, 190, 240) : Color.FromArgb(20, 60, 110));
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, r);
            using (Pen p = new Pen(Color.FromArgb(primary ? 220 : 120, Pal.Accent), 1f)) g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
            Color tc = primary ? Color.FromArgb(4, 14, 30) : Pal.TextMain;
            using (Font f = Fonts.B(10.5f))
            {
                SizeF sz = g.MeasureString(text, f);
                Draw(g, text, f, tc, r.X + (r.Width - sz.Width) / 2f, r.Y + (r.Height - sz.Height) / 2f + 1);
            }
        }

        private static Color GradeColor(string grade)
        {
            if (grade == L.T("优秀") || grade == L.T("良好")) return Pal.OkGreen;
            if (grade == L.T("可用")) return Pal.Accent;
            if (grade == L.T("勉强")) return Pal.WarnBorder;
            return Pal.Danger;
        }

        private static void Draw(Graphics g, string s, Font f, Color c, float x, float y)
        {
            if (string.IsNullOrEmpty(s)) return;
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
        }

        private void DrawRight(Graphics g, string s, Font f, Color c, int right, int y)
        {
            if (string.IsNullOrEmpty(s)) return;
            SizeF sz = g.MeasureString(s, f);
            Draw(g, s, f, c, right - sz.Width, y);
        }
    }
}
