using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    public class ModDetailForm : Form
    {
        private ModGraphNode _node;
        private ModGraphData _data;
        private Settings _st;
        private Action<bool> _onToggle;
        private Label _lbTitle, _lbMeta, _lbStatus;
        private TextBox _txtDesc;
        private ZButton _btnTranslate, _btnToggle, _btnClose;
        private BackgroundWorker _worker;

        public ModDetailForm(ModGraphNode node, ModGraphData data, Settings st, Action<bool> onToggle)
        {
            _node = node; _data = data; _st = st; _onToggle = onToggle;
            Text = L.T("模组详情 · ") + (node == null ? "" : node.Name);
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(820, 680);
            MinimumSize = new Size(620, 500);
            BackColor = Color.FromArgb(4, 7, 16);
            Font = Fonts.F(9f);
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _lbTitle = MkLabel("", Fonts.B(15f), Pal.Accent, ContentAlignment.MiddleLeft);
            Controls.Add(_lbTitle);
            _lbMeta = MkLabel("", Fonts.F(9f), Pal.TextSub, ContentAlignment.TopLeft);
            Controls.Add(_lbMeta);
            _txtDesc = new TextBox();
            _txtDesc.Multiline = true;
            _txtDesc.ReadOnly = true;
            _txtDesc.ScrollBars = ScrollBars.Vertical;
            _txtDesc.BorderStyle = BorderStyle.FixedSingle;
            _txtDesc.BackColor = Color.FromArgb(7, 13, 27);
            _txtDesc.ForeColor = Pal.TextMain;
            _txtDesc.Font = Fonts.F(9.5f);
            Controls.Add(_txtDesc);
            _lbStatus = MkLabel("", Fonts.F(8.5f), Pal.TextSub, ContentAlignment.MiddleLeft);
            Controls.Add(_lbStatus);

            _btnTranslate = MkBtn(L.T("AI 翻译为中文"), 170, 34);
            _btnTranslate.Click += delegate(object s, EventArgs e) { Translate(); };
            Controls.Add(_btnTranslate);
            _btnToggle = MkBtn("", 170, 34);
            _btnToggle.Click += delegate(object s, EventArgs e) { ToggleNode(); };
            Controls.Add(_btnToggle);
            _btnClose = MkBtn(L.T("关闭"), 100, 34);
            _btnClose.Click += delegate(object s, EventArgs e) { Close(); };
            Controls.Add(_btnClose);

            Resize += delegate(object s, EventArgs e) { LayoutControls(); };
            Load += delegate(object s, EventArgs e)
            {
                FillInfo();
                if (HasEnglishDescription(_txtDesc.Text)) Translate();
            };
            LayoutControls();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            try { CyberTheme.DrawBackdrop(e.Graphics, ClientRectangle, Environment.TickCount / 240f, Pal.Accent); }
            catch { base.OnPaintBackground(e); }
        }

        private Label MkLabel(string text, Font f, Color c, ContentAlignment a)
        {
            Label l = new Label();
            l.Text = text; l.Font = f; l.ForeColor = c;
            l.AutoSize = false; l.BackColor = Color.Transparent; l.TextAlign = a;
            return l;
        }

        private ZButton MkBtn(string text, int w, int h)
        {
            ZButton b = new ZButton();
            b.Text = text; b.SetFont(Fonts.B(9f));
            b.BackNormal = Color.FromArgb(10, 18, 32);
            b.BackHover = Color.FromArgb(18, 48, 74);
            b.BackDown = Color.FromArgb(8, 36, 60);
            b.BorderColor = Pal.Accent; b.TextColor = Pal.TextMain;
            b.CornerColor = Color.FromArgb(4, 7, 16);
            b.Size = new Size(w, h);
            return b;
        }

        private void LayoutControls()
        {
            int w = ClientSize.Width, h = ClientSize.Height;
            _lbTitle.Bounds = new Rectangle(22, 18, w - 44, 30);
            _lbMeta.Bounds = new Rectangle(22, 52, w - 44, 112);
            _txtDesc.Bounds = new Rectangle(22, 170, w - 44, h - 280);
            _lbStatus.Bounds = new Rectangle(22, h - 104, w - 44, 22);
            _btnTranslate.Bounds = new Rectangle(w - 490, h - 60, 170, 34);
            _btnToggle.Bounds = new Rectangle(w - 306, h - 60, 170, 34);
            _btnClose.Bounds = new Rectangle(w - 122, h - 60, 100, 34);
        }

        private void FillInfo()
        {
            if (_node == null) return;
            InstalledMod m = _node.Mod;
            _lbTitle.Text = _node.Name + "  ·  " + _node.Category;
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("packageId：" + _node.Id);
            sb.AppendLine(L.T("作者：") + (m == null || string.IsNullOrEmpty(m.Author) ? "-" : m.Author));
            sb.AppendLine(L.T("状态：") + (_node.Enabled ? L.T("已启用") : L.T("已关闭")) + "    " + (_node.Warning ? L.T("⚠ 前置依赖缺失/被关闭") : L.T("依赖正常")));
            sb.AppendLine(L.T("路径：") + (m == null || string.IsNullOrEmpty(m.RootDir) ? "-" : m.RootDir));
            sb.AppendLine(L.T("支持版本：") + (m == null || m.SupportedVersions.Count == 0 ? L.T("未标注") : string.Join(", ", m.SupportedVersions.ToArray())));
            sb.AppendLine(L.T("依赖：") + (m == null || m.Dependencies.Count == 0 ? L.T("无") : string.Join(", ", m.Dependencies.ToArray())));
            if (m != null) sb.AppendLine(L.T("内容：Defs=") + (m.HasDefs ? L.T("有") : L.T("无")) + "  Assemblies=" + (m.HasAssemblies ? L.T("有") : L.T("无")) + "  Patches=" + (m.HasPatches ? L.T("有") : L.T("无")));
            _lbMeta.Text = sb.ToString();
            string desc = (m == null || string.IsNullOrEmpty(m.Description)) ? L.T("（这个模组没有写说明）") : m.Description;
            _txtDesc.Text = L.T("【原文 / Original】\r\n") + desc;
            _btnToggle.Text = _node.Enabled ? L.T("关闭此模组") : L.T("启用此模组");
            _btnToggle.BorderColor = _node.Enabled ? Color.FromArgb(255, 90, 110) : Pal.OkGreen;
            _btnToggle.TextColor = _node.Enabled ? Color.FromArgb(255, 120, 140) : Pal.OkGreen;
            _btnToggle.Invalidate();
        }

        private bool HasEnglishDescription(string text)
        {
            int ascii = 0, cjk = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) ascii++;
                if (c >= 0x4E00 && c <= 0x9FFF) cjk++;
            }
            return ascii > 30 && ascii > cjk * 2;
        }

        private void Translate()
        {
            if (_worker != null && _worker.IsBusy) return;
            string original = _txtDesc.Text;
            if (original.IndexOf(L.T("【中文翻译】"), StringComparison.Ordinal) >= 0) return;
            _btnTranslate.Enabled = false;
            _lbStatus.Text = L.T("AI 正在翻译模组说明…");
            _worker = new BackgroundWorker();
            _worker.DoWork += delegate(object s, DoWorkEventArgs e)
            {
                string err;
                string tr = ModClassifier.TranslateDescription(_st, original.Replace(L.T("【原文 / Original】"), ""), out err);
                e.Result = new object[] { tr, err };
            };
            _worker.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                if (IsDisposed || Disposing) return;
                _btnTranslate.Enabled = true;
                object[] arr = e.Result as object[];
                string tr = arr == null ? null : Convert.ToString(arr[0]);
                string err = arr == null ? "" : Convert.ToString(arr[1]);
                if (!string.IsNullOrEmpty(tr))
                {
                    _txtDesc.Text = original + L.T("\r\n\r\n【中文翻译 / Translation】\r\n") + tr;
                    _lbStatus.Text = L.T("已生成双语对照。");
                }
                else
                {
                    _lbStatus.Text = L.T("自动翻译失败：") + (string.IsNullOrEmpty(err) ? L.T("请先配置 AI 接口") : err);
                }
            };
            _worker.RunWorkerAsync();
        }

        private void ToggleNode()
        {
            if (_node == null) return;
            _node.Enabled = !_node.Enabled;
            ModGraphBuilder.RecomputeWarnings(_data);
            if (_onToggle != null) _onToggle(_node.Enabled);
            FillInfo();
        }
    }
}
