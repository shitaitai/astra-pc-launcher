using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Zogos
{
    public static class CyberTheme
    {
        public static Color Alpha(Color c, int a)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B);
        }

        public static Color Lerp(Color a, Color b, float t)
        {
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        public static float Pulse(float phase, float speed, float min, float max)
        {
            float v = (float)((Math.Sin(phase * speed) + 1.0) * 0.5);
            return min + (max - min) * v;
        }

        /// <summary>P3 斜切底：左侧亮钴蓝斜板、右侧深钴蓝，交界处一条红白刀棱 + 速度线。</summary>
        public static void DrawBackdrop(Graphics g, Rectangle r, float phase, Color accent)
        {
            if (r.Width <= 0 || r.Height <= 0) return;

            using (LinearGradientBrush b = new LinearGradientBrush(r,
                Color.FromArgb(5, 20, 44), Color.FromArgb(2, 8, 18), 20f))
                g.FillRectangle(b, r);

            // 斜切亮区：从左上往右下切一刀，右侧压暗
            int splitTop = (int)(r.Width * 0.34);
            int splitBot = (int)(r.Width * 0.46);
            Point[] lit = new Point[] {
                new Point(0, 0), new Point(splitTop, 0),
                new Point(splitBot, r.Height), new Point(0, r.Height) };
            using (LinearGradientBrush lb = new LinearGradientBrush(r,
                Color.FromArgb(70, 12, 70, 140), Color.FromArgb(18, 6, 28, 62), 60f))
                g.FillPolygon(lb, lit);

            // 交界刀棱：纸白细线 + 品红粗线，带呼吸
            float a = Pulse(phase, 0.9f, 0.55f, 1f);
            using (Pen p = new Pen(Alpha(P3.Cyan, (int)(120 * a)), 2f))
                g.DrawLine(p, splitTop, 0, splitBot, r.Height);
            using (Pen p = new Pen(Alpha(P3.Brand, (int)(200 * a)), 5f))
                g.DrawLine(p, splitTop + 7, 0, splitBot + 7, r.Height);

            // 速度线
            using (Pen p = new Pen(Alpha(accent, 26), 1f))
            {
                for (int i = 0; i < 26; i++)
                {
                    int y = (int)((i * 47 + phase * 26) % (r.Height + 80)) - 40;
                    int x1 = (int)(splitTop + (splitBot - splitTop) * (y / (float)Math.Max(1, r.Height)));
                    int len = 40 + (i * 37) % 220;
                    g.DrawLine(p, x1 + 24, y, x1 + 24 + len, y - len / 3);
                }
            }

            // 右下西装网点
            try
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(26, P3.Cyan)))
                {
                    int x0 = (int)(r.Width * 0.62), y0 = (int)(r.Height * 0.55);
                    for (int yy = y0; yy < r.Height; yy += 11)
                        for (int xx = x0 + ((yy / 11) % 2) * 5; xx < r.Width; xx += 11)
                            g.FillEllipse(b, xx, yy, 2.2f, 2.2f);
                }
            }
            catch { }
        }

        public static void DrawGridOverlay(Graphics g, Rectangle r, float phase, Color accent)
        {
            int step = 42;
            using (Pen gp = new Pen(Color.FromArgb(18, accent), 1))
            {
                for (int x = (int)(phase * 12) % step; x < r.Width; x += step)
                    g.DrawLine(gp, x, 0, x, r.Height);
                for (int y = 0; y < r.Height; y += step)
                    g.DrawLine(gp, 0, y, r.Width, y);
            }
            int sy = (int)((phase * 46) % Math.Max(1, r.Height));
            using (LinearGradientBrush sb = new LinearGradientBrush(new Rectangle(0, sy - 26, r.Width, 52),
                Color.FromArgb(0, accent), Color.FromArgb(42, accent), 90f))
                g.FillRectangle(sb, 0, sy - 26, r.Width, 52);
        }

        public static void DrawHudCorners(Graphics g, Rectangle r, Color c, float phase, int len)
        {
            using (Pen p = new Pen(Alpha(c, (int)Pulse(phase, 1.4f, 90f, 210f)), 2f))
            {
                g.DrawLine(p, r.Left, r.Top, r.Left + len, r.Top);
                g.DrawLine(p, r.Left, r.Top, r.Left, r.Top + len);
                g.DrawLine(p, r.Right, r.Top, r.Right - len, r.Top);
                g.DrawLine(p, r.Right, r.Top, r.Right, r.Top + len);
                g.DrawLine(p, r.Left, r.Bottom, r.Left + len, r.Bottom);
                g.DrawLine(p, r.Left, r.Bottom, r.Left, r.Bottom - len);
                g.DrawLine(p, r.Right, r.Bottom, r.Right - len, r.Bottom);
                g.DrawLine(p, r.Right, r.Bottom, r.Right, r.Bottom - len);
            }
        }

        public static void DrawGlowEllipse(Graphics g, Rectangle r, Color c, float phase, int layers)
        {
            for (int i = layers; i >= 1; i--)
            {
                int a = (int)(10 + Pulse(phase, 1.7f, 10f, 40f)) * i / layers;
                using (Pen p = new Pen(Alpha(c, a), i * 3f))
                    g.DrawEllipse(p, r);
            }
        }
    }
}
