using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>密钥落盘 + 校验入口。密钥 = 爱发电主页地址 https://afdian.com/a/07210d00。</summary>
    internal static class Gate
    {
        public const string MasterKey = "https://afdian.com/a/07210d00";

        /// <summary>把用户输的东西揉成可比较的形状：大小写、空白、协议头、www、末尾斜杠、全角符号都吃掉。</summary>
        public static string LinkNorm(string s)
        {
            if (s == null) return "";
            string r = s.ToLowerInvariant();
            StringBuilder sb = new StringBuilder(r.Length);
            foreach (char c in r)
            {
                char x = c;
                if (x == ' ' || x == '\t' || x == '\r' || x == '\n' || x == '\u3000') continue;
                if (x == '：') x = ':';
                if (x == '／') x = '/';
                if (x == '．') x = '.';
                sb.Append(x);
            }
            r = sb.ToString();
            r = r.Replace("https://", "").Replace("http://", "");
            r = r.TrimStart('/');
            if (r.StartsWith("www.")) r = r.Substring(4);
            r = r.TrimEnd('/');
            return r;
        }

        public static bool IsMasterKey(string input)
        {
            return LinkNorm(input) == LinkNorm(MasterKey);
        }

        public static bool Verify(string input)
        {
            // 主密钥就是爱发电地址；顺手也兼容批量发放的 ZOGOS-XXXX 兑换码
            return IsMasterKey(input) || KeyAlgo.Verify(input);
        }

        public static string LicensePath
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ZOGOS");
                return Path.Combine(d, "license.dat");
            }
        }

        public static void Save(string key)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LicensePath));
                string v = IsMasterKey(key) ? MasterKey : KeyAlgo.Normalize(key);
                File.WriteAllText(LicensePath, v, Encoding.ASCII);
            }
            catch { }
        }

        /// <summary>读回已激活的密钥，失效返回空串。</summary>
        public static string Load()
        {
            try
            {
                if (!File.Exists(LicensePath)) return "";
                string s = File.ReadAllText(LicensePath, Encoding.ASCII).Trim();
                if (!Verify(s)) return "";
                return IsMasterKey(s) ? MasterKey : KeyAlgo.Format(s);
            }
            catch { return ""; }
        }
    }

    /// <summary>P5 输入框外壳：纸白底板 + 底部红条，里面挂一个无边框 TextBox。</summary>
    public class P5Field : Control
    {
        public TextBox Box;
        private bool _focus;

        public event EventHandler TextChanged2;

        public P5Field()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Box = new TextBox();
            Box.BorderStyle = BorderStyle.None;
            Box.Font = P5Font.Body(11.5f);
            Box.ForeColor = Color.FromArgb(14, 22, 34);
            Box.BackColor = Color.FromArgb(250, 251, 253);
            Box.GotFocus += delegate { _focus = true; Invalidate(); };
            Box.LostFocus += delegate { _focus = false; Invalidate(); };
            Box.TextChanged += delegate { if (TextChanged2 != null) TextChanged2(this, EventArgs.Empty); };
            Controls.Add(Box);
            Height = 46;
        }

        public string Value
        {
            get { return Box.Text; }
            set { Box.Text = value; }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Box == null) return;
            Box.SetBounds(16, Math.Max(6, (Height - Box.PreferredHeight) / 2), Math.Max(20, Width - 32), Box.PreferredHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
                using (SolidBrush b = new SolidBrush(Color.FromArgb(250, 251, 253))) g.FillRectangle(b, r);
                using (Pen p = new Pen(_focus ? Color.FromArgb(210, 40, 66) : Color.FromArgb(196, 208, 222), _focus ? 2f : 1f))
                    g.DrawRectangle(p, r);
                using (Pen lb = new Pen(P3.Brand, 4f))
                    g.DrawLine(lb, 1, Height - 2, Width - 2, Height - 2);
            }
            catch { }
        }
    }
}
