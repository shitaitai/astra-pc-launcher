using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Zogos
{
    /// <summary>发密钥用的小工具：生成 / 校验 ZOGOS-XXXX-XXXX-XXXX。</summary>
    internal static class KeyGenMain
    {
        private static void Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }

            int n = 10;
            string check = null;
            string outPath = null;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--check" && i + 1 < args.Length) check = args[++i];
                else if (args[i] == "--out" && i + 1 < args.Length) outPath = args[++i];
                else
                {
                    int v;
                    if (int.TryParse(args[i], out v) && v > 0 && v <= 5000) n = v;
                }
            }

            if (check != null)
            {
                bool ok = KeyAlgo.Verify(check);
                Console.WriteLine(ok ? "OK  密钥有效：" + KeyAlgo.Format(KeyAlgo.Normalize(check))
                                     : "BAD 密钥无效：" + check);
                Environment.Exit(ok ? 0 : 1);
            }

            Random rnd = new Random(Environment.TickCount ^ Guid.NewGuid().GetHashCode());
            List<string> keys = new List<string>();
            for (int i = 0; i < n; i++) keys.Add(KeyAlgo.NewKey(rnd));

            if (outPath == null) outPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "密钥.txt");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ZOGOS 创世神协议 · 安装密钥");
            sb.AppendLine("发放渠道：https://afdian.com/a/07210d00");
            sb.AppendLine("生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("共 " + keys.Count + " 枚，一枚对应一次安装授权");
            sb.AppendLine(new string('-', 48));
            foreach (string k in keys)
            {
                sb.AppendLine(k);
                Console.WriteLine(k);
            }
            try { File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(true)); }
            catch (Exception ex) { Console.WriteLine("写文件失败：" + ex.Message); }

            Console.WriteLine();
            Console.WriteLine("已写入：" + outPath);
        }
    }
}
