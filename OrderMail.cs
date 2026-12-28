using System;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Zogos
{
    // =====================================================================
    //  二源通道 · 定制订单直发邮件
    //  —— 163 SMTP over SSL（smtp.163.com:465），SslStream 手写会话；
    //     .NET 4.0 的 SmtpClient 只支持 STARTTLS（25 端口国内常见被封），所以自己连 465。
    //  —— 发信账号 + 授权码走内嵌资源 Zogos.OrderSmtp.txt（一行：账号|授权码），
    //     该文件不进公开仓库（见 .gitignore）；没这个资源时 Configured=false，
    //     调用方回退到原来的 mailto 方式。
    // =====================================================================
    public static class OrderMail
    {
        /// <summary>订单收件人：A1 的邮箱。</summary>
        public const string To = "modulus001@163.com";

        private const string Host = "smtp.163.com";
        private const int Port = 465;

        private static bool _loaded;
        private static string _user = "", _auth = "";

        private static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream("Zogos.OrderSmtp.txt"))
                {
                    if (s == null) return;
                    using (StreamReader sr = new StreamReader(s, Encoding.UTF8))
                    {
                        string all = sr.ReadToEnd();
                        string[] lines = all.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                        for (int i = 0; i < lines.Length; i++)
                        {
                            string ln = lines[i].Trim();
                            if (ln.Length == 0 || ln[0] == '#') continue;
                            int p = ln.IndexOf('|');
                            if (p <= 0) continue;
                            _user = ln.Substring(0, p).Trim();
                            _auth = ln.Substring(p + 1).Trim();
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        /// <summary>编译时有没有带发信凭据。</summary>
        public static bool Configured
        {
            get { Load(); return _user.Length > 0 && _auth.Length > 0; }
        }

        /// <summary>直发一封纯文本 UTF-8 邮件到 A1 邮箱。成功返回 true，失败 err 给原因。</summary>
        public static bool Send(string subject, string body, out string err)
        {
            err = null;
            Load();
            if (_user.Length == 0 || _auth.Length == 0) { err = L.T("未配置发信通道"); return false; }
            try
            {
                using (TcpClient tcp = new TcpClient())
                {
                    tcp.ReceiveTimeout = 20000;
                    tcp.SendTimeout = 20000;
                    tcp.Connect(Host, Port);
                    using (SslStream ssl = new SslStream(tcp.GetStream(), false, new RemoteCertificateValidationCallback(ValidCert)))
                    {
                        ssl.ReadTimeout = 20000;
                        ssl.WriteTimeout = 20000;
                        // 3072 = Tls12（.NET 4.0 的枚举里还没有这个名字，只能强转）
                        ssl.AuthenticateAsClient(Host, null, (SslProtocols)3072, false);

                        Expect(ReadReply(ssl), "220");
                        SendLine(ssl, "EHLO zogos-launcher");
                        Expect(ReadReply(ssl), "250");
                        SendLine(ssl, "AUTH LOGIN");
                        Expect(ReadReply(ssl), "334");
                        SendLine(ssl, Convert.ToBase64String(Encoding.UTF8.GetBytes(_user)));
                        Expect(ReadReply(ssl), "334");
                        SendLine(ssl, Convert.ToBase64String(Encoding.UTF8.GetBytes(_auth)));
                        Expect(ReadReply(ssl), "235");
                        SendLine(ssl, "MAIL FROM:<" + _user + ">");
                        Expect(ReadReply(ssl), "250");
                        SendLine(ssl, "RCPT TO:<" + To + ">");
                        Expect(ReadReply(ssl), "250");
                        SendLine(ssl, "DATA");
                        Expect(ReadReply(ssl), "354");

                        StringBuilder m = new StringBuilder();
                        m.Append("From: <").Append(_user).Append(">\r\n");
                        m.Append("To: <").Append(To).Append(">\r\n");
                        m.Append("Subject: ").Append(EncodeHeader(subject)).Append("\r\n");
                        m.Append("Date: ").Append(DateTime.Now.ToString("r")).Append("\r\n");
                        m.Append("MIME-Version: 1.0\r\n");
                        m.Append("Content-Type: text/plain; charset=UTF-8\r\n");
                        m.Append("Content-Transfer-Encoding: base64\r\n\r\n");
                        m.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(body), Base64FormattingOptions.InsertLineBreaks));
                        m.Append("\r\n.\r\n");
                        byte[] data = Encoding.UTF8.GetBytes(m.ToString());
                        ssl.Write(data, 0, data.Length);
                        ssl.Flush();
                        Expect(ReadReply(ssl), "250");
                        try { SendLine(ssl, "QUIT"); } catch { }
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        // ── 内部小工具 ────────────────────────────────────────────
        private static bool ValidCert(object sender, X509Certificate cert, X509Chain chain, SslPolicyErrors errors)
        {
            return errors == SslPolicyErrors.None;
        }

        private static void SendLine(SslStream s, string line)
        {
            byte[] d = Encoding.UTF8.GetBytes(line + "\r\n");
            s.Write(d, 0, d.Length);
            s.Flush();
        }

        private static string ReadLine(SslStream s)
        {
            byte[] b = new byte[1];
            MemoryStream ms = new MemoryStream();
            while (s.Read(b, 0, 1) > 0)
            {
                if (b[0] == (byte)'\n') break;
                if (b[0] != (byte)'\r') ms.WriteByte(b[0]);
            }
            return Encoding.UTF8.GetString(ms.ToArray());
        }

        // SMTP 应答可能是多行（NNN-xxx ... NNN xxx），读到「NNN 空格」那行才算一条结束
        private static string ReadReply(SslStream s)
        {
            StringBuilder all = new StringBuilder();
            for (int i = 0; i < 50; i++)
            {
                string l = ReadLine(s);
                all.Append(l).Append("\n");
                if (l.Length < 4) break;
                char c = l[3];
                if (c == ' ' || c != '-') break;
            }
            return all.ToString().TrimEnd('\n');
        }

        private static void Expect(string reply, string code)
        {
            if (reply == null || !reply.StartsWith(code)) throw new Exception("SMTP " + (reply == null ? "" : reply.Replace("\n", " | ")));
        }

        // 主题用 RFC 2047 编码；太长时按 60 字符折行，避免单行头超长
        private static string EncodeHeader(string s)
        {
            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(s == null ? "" : s));
            if (b64.Length <= 60) return "=?UTF-8?B?" + b64 + "?=";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < b64.Length; i += 60)
            {
                if (sb.Length > 0) sb.Append("\r\n ");
                sb.Append("=?UTF-8?B?").Append(b64.Substring(i, Math.Min(60, b64.Length - i))).Append("?=");
            }
            return sb.ToString();
        }
    }
}