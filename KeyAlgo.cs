using System;
using System.Text;

namespace Zogos
{
    /// <summary>离线密钥算法：ZOGOS-XXXX-XXXX-XXXX（12 位载荷 + 4 位校验）。安装包与密钥生成器共用。</summary>
    internal static class KeyAlgo
    {
        // 改了这串盐，老密钥全废，重新生成即可
        internal const string Salt = "ZOGOS|ASTRA|P5|2026|afdian/07210d00|k9Qv";
        internal const string ABC = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

        public static string Normalize(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char ch in s.ToUpperInvariant())
                if ((ch >= '0' && ch <= '9') || (ch >= 'A' && ch <= 'Z')) sb.Append(ch);
            string r = sb.ToString();
            if (r.StartsWith("ZOGOS")) r = r.Substring(5);
            return r;
        }

        private static uint Hash(string s)
        {
            uint h = 2166136261u;
            foreach (char c in s)
            {
                h ^= (uint)c;
                h *= 16777619u;
            }
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
            return h;
        }

        public static string Check(string payload12)
        {
            uint h = Hash(payload12 + "|" + Salt);
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 4; i++)
            {
                sb.Append(ABC[(int)(h & 31)]);
                h = (h >> 5) | (h << 27);
            }
            return sb.ToString();
        }

        public static string Format(string payload12)
        {
            // 允许传 12 位载荷，也允许直接传一整串（多出来的校验位会被忽略）
            string p = Normalize(payload12);
            if (p.Length > 12) p = p.Substring(0, 12);
            if (p.Length < 12) p = p.PadRight(12, '2');
            return "ZOGOS-" + p.Substring(0, 4) + "-" + p.Substring(4, 4) + "-" + p.Substring(8, 4) + "-" + Check(p);
        }

        public static string NewKey(Random rnd)
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < 12; i++) sb.Append(ABC[rnd.Next(ABC.Length)]);
            return Format(sb.ToString());
        }

        public static bool Verify(string input)
        {
            string n = Normalize(input);
            if (n.Length != 16) return false;
            string payload = n.Substring(0, 12);
            string check = n.Substring(12, 4);
            foreach (char c in payload) if (ABC.IndexOf(c) < 0) return false;
            return check == Check(payload);
        }
    }
}
