using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

// 生成 P5 / P3R 风格的应用图标：深蓝黑底 + 红斜刀 + 纸白斜切 A + 红色短线
// 用法: makelogo.exe <输出目录>
class MakeLogo
{
    static readonly Color NavyDeep = Color.FromArgb(2, 6, 15);
    static readonly Color Navy = Color.FromArgb(8, 22, 44);
    static readonly Color Red = Color.FromArgb(243, 38, 74);
    static readonly Color RedDark = Color.FromArgb(150, 16, 40);
    static readonly Color Paper = Color.FromArgb(246, 248, 251);

    static GraphicsPath Round(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = rad * 2f;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static FontFamily Pick(params string[] names)
    {
        foreach (string n in names)
        {
            try { FontFamily f = new FontFamily(n); return f; }
            catch { }
        }
        return FontFamily.GenericSansSerif;
    }

    static Bitmap Draw(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float S = size;
            RectangleF full = new RectangleF(0, 0, S, S);

            // 圆角底板
            using (GraphicsPath plate = Round(full, S * 0.19f))
            {
                g.SetClip(plate);
                using (LinearGradientBrush bg = new LinearGradientBrush(full, Color.FromArgb(16, 36, 66), NavyDeep, 62f))
                    g.FillRectangle(bg, full);

                // 右上角一点冷光
                using (GraphicsPath glow = new GraphicsPath())
                {
                    glow.AddEllipse(S * 0.45f, -S * 0.30f, S * 0.95f, S * 0.95f);
                    using (PathGradientBrush pb = new PathGradientBrush(glow))
                    {
                        pb.CenterColor = Color.FromArgb(46, 40, 90, 160);
                        pb.SurroundColors = new Color[] { Color.FromArgb(0, 0, 0, 0) };
                        g.FillPath(pb, glow);
                    }
                }

                // 红色斜刀（暗底 + 亮面，P5 的双刀）
                PointF[] knife = {
                    new PointF(-S * 0.10f, S * 0.92f),
                    new PointF(-S * 0.10f, S * 0.60f),
                    new PointF(S * 1.02f, S * 0.06f),
                    new PointF(S * 1.02f, S * 0.38f)
                };
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, RedDark)))
                    g.FillPolygon(b, knife);

                PointF[] knife2 = {
                    new PointF(-S * 0.10f, S * 0.70f),
                    new PointF(-S * 0.10f, S * 0.545f),
                    new PointF(S * 1.02f, -S * 0.045f),
                    new PointF(S * 1.02f, S * 0.11f)
                };
                using (SolidBrush b = new SolidBrush(Red))
                    g.FillPolygon(b, knife2);



                // ---- 主体字母 A ----
                FontFamily fam = Pick("Noto Sans SC Black", "Source Han Sans SC Heavy", "Arial Black", "Impact");
                float em = S * 0.77f;
                GraphicsPath glyph = new GraphicsPath();
                try
                {
                    glyph.AddString("A", fam, (int)FontStyle.Bold, em, new PointF(0, 0), StringFormat.GenericTypographic);
                }
                catch
                {
                    glyph.AddString("A", FontFamily.GenericSansSerif, (int)FontStyle.Bold, em, new PointF(0, 0), StringFormat.GenericTypographic);
                }
                glyph.FillMode = FillMode.Winding;

                RectangleF gb = glyph.GetBounds();
                float tx = (S - gb.Width) / 2f - gb.X + S * 0.008f;
                float ty = (S - gb.Height) / 2f - gb.Y - S * 0.035f;
                using (Matrix m = new Matrix()) { m.Translate(tx, ty); glyph.Transform(m); }

                // 斜切（与界面上的 -10° 一致）
                float tan = (float)Math.Tan(-10f * Math.PI / 180.0);
                float cy = S * 0.50f;
                using (Matrix sh = new Matrix(1, 0, tan, 1, -tan * cy, 0))
                    glyph.Transform(sh);

                // 轮廓：把字形往 8 个方向各填一遍深色，形成一圈细描边（比 Pen 描边干净，
                // 不会把「A」中间的三角孔糊住）
                float r = Math.Max(1f, S * 0.016f);
                using (SolidBrush haloB = new SolidBrush(NavyDeep))
                {
                    for (int i = 0; i < 8; i++)
                    {
                        double ang = i * Math.PI / 4.0;
                        using (Matrix om = new Matrix())
                        {
                            om.Translate((float)Math.Cos(ang) * r, (float)Math.Sin(ang) * r);
                            using (GraphicsPath gp = (GraphicsPath)glyph.Clone())
                            {
                                gp.Transform(om);
                                g.FillPath(haloB, gp);
                            }
                        }
                    }
                    g.FillPath(haloB, glyph);
                }
                using (SolidBrush wb = new SolidBrush(Paper))
                    g.FillPath(wb, glyph);

                // 字母下面那条红色短线（P5 标志性元素）
                float barW = S * 0.32f;
                float barH = Math.Max(1.8f, S * 0.036f);
                float barX = S * 0.355f;
                float barY = S * 0.828f;
                float rise = barW * (float)Math.Tan(10f * Math.PI / 180.0);
                PointF[] bar = {
                    new PointF(barX, barY - rise),
                    new PointF(barX + barW, barY),
                    new PointF(barX + barW, barY + barH),
                    new PointF(barX, barY - rise + barH)
                };
                using (SolidBrush bb = new SolidBrush(Red))
                    g.FillPolygon(bb, bar);

                glyph.Dispose();
                g.ResetClip();

                // 外描边
                using (Pen pen = new Pen(Color.FromArgb(70, 120, 170, 215), Math.Max(1f, S * 0.004f)))
                    g.DrawPath(pen, Round(new RectangleF(pen.Width / 2f, pen.Width / 2f, S - pen.Width, S - pen.Width), S * 0.19f));
            }
        }
        return bmp;
    }

    static int Main(string[] args)
    {
        string dir = args.Length > 0 ? args[0] : ".";
        if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

        Save(dir, "app.png", 1024);
        Save(dir, "logo.png", 256);
        Save(dir, "topicon.png", 128);
        Console.WriteLine("已生成 app.png(1024) / logo.png(256) / topicon.png(128) 于 " + Path.GetFullPath(dir));
        return 0;
    }

    static void Save(string dir, string name, int size)
    {
        using (Bitmap b = Draw(size))
            b.Save(Path.Combine(dir, name), ImageFormat.Png);
        Console.WriteLine("  " + name + " " + size + "x" + size);
    }
}
