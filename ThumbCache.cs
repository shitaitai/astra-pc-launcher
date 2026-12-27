using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Zogos
{
    /// <summary>
    /// 创意工坊缩略图缓存：工坊条目的 preview_url 在 images.steamusercontent.com 上，
    /// 这个域名本机可以直连（实测 200/404 都算通），所以模组图片不需要加速就能显示。
    /// 下载后按目标尺寸做等比裁切(crop-cover)，存到 %LOCALAPPDATA%\ZOGOS\工坊缩略图。
    /// </summary>
    public static class ThumbCache
    {
        private static string _dir;
        private static readonly object _lk = new object();

        public static string CacheDir
        {
            get
            {
                if (_dir == null)
                {
                    lock (_lk)
                    {
                        if (_dir == null)
                        {
                            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                "ZOGOS", "工坊缩略图");
                            try { Directory.CreateDirectory(d); } catch { }
                            _dir = d;
                        }
                    }
                }
                return _dir;
            }
        }

        public static Image Get(string url, int w, int h)
        {
            if (string.IsNullOrEmpty(url) || w <= 0 || h <= 0) return null;
            string file = null;
            try { file = Path.Combine(CacheDir, Hash(url) + "_" + w + "x" + h + ".png"); } catch { }

            // 1. 磁盘缓存
            if (file != null && File.Exists(file))
            {
                try
                {
                    byte[] cb = File.ReadAllBytes(file);
                    using (MemoryStream ms = new MemoryStream(cb))
                    using (Image tmp = Image.FromStream(ms))
                        return new Bitmap(tmp);
                }
                catch { }
            }

            // 2. 下载
            byte[] data = Download(url, 9000);
            if (data == null || data.Length < 64) return null;

            // 3. 裁切 + 落盘
            try
            {
                using (MemoryStream ms = new MemoryStream(data))
                using (Image src = Image.FromStream(ms))
                {
                    Bitmap outp = Cover(src, w, h);
                    if (file != null)
                    {
                        try { outp.Save(file, System.Drawing.Imaging.ImageFormat.Png); } catch { }
                    }
                    return outp;
                }
            }
            catch { return null; }
        }

        /// <summary>等比铺满再居中裁切，避免图片被拉伸变形。</summary>
        public static Bitmap Cover(Image src, int w, int h)
        {
            Bitmap b = new Bitmap(w, h);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.SmoothingMode = SmoothingMode.HighQuality;
                float sw = src.Width, sh = src.Height;
                float scale = Math.Max(w / sw, h / sh);
                float dw = sw * scale, dh = sh * scale;
                g.DrawImage(src, new RectangleF((w - dw) / 2f, (h - dh) / 2f, dw, dh));
            }
            return b;
        }

        private static byte[] Download(string url, int timeoutMs)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "GET";
                req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0 Safari/537.36";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;
                req.AllowAutoRedirect = true;
                req.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (Stream s = resp.GetResponseStream())
                {
                    if (s == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] buf = new byte[16384];
                        int n;
                        while ((n = s.Read(buf, 0, buf.Length)) > 0) ms.Write(buf, 0, n);
                        return ms.ToArray();
                    }
                }
            }
            catch (Exception ex)
            {
                try { Log.Warn("缩略图下载失败：" + url + " → " + ex.Message); } catch { }
                return null;
            }
        }

        private static string Hash(string s)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] d = md5.ComputeHash(Encoding.UTF8.GetBytes(s));
                StringBuilder sb = new StringBuilder(d.Length * 2);
                for (int i = 0; i < d.Length; i++) sb.Append(d[i].ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
