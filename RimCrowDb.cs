using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Zogos
{
    /// <summary>
    /// 直接改进 RimCrow 的 mod_manager.db（SQLite）。
    /// 为什么非要碰库：RimCrow 的「游戏安装目录 / 用户数据目录」真正的读取源是 gameprofile 表，
    /// config.json 和 profiles\*.json 只是镜像。只写 JSON 的话，它的界面还是显示旧路径，
    /// 还会弹「需要确认路径配置」。这里用系统自带的 winsqlite3.dll 改那一行。
    /// </summary>
    public static class RimCrowDb
    {
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2(byte[] filename, out IntPtr db, int flags, IntPtr vfs);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_exec(IntPtr db, byte[] sql, IntPtr cb, IntPtr arg, out IntPtr errmsg);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern void sqlite3_free(IntPtr p);
        [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_changes(IntPtr db);

        private static byte[] B(string s) { return Encoding.UTF8.GetBytes(s + "\0"); }
        private static string Q(string v) { return "'" + (v ?? "").Replace("'", "''") + "'"; }

        public static bool InUse()
        {
            try { return Process.GetProcessesByName("RimCrow").Length > 0; }
            catch { return false; }
        }

        /// <summary>把当前 profile 的游戏本体路径 / 用户数据目录写进 RimCrow 的库。成功返回 ""。</summary>
        public static string SyncProfile(string dbPath, string profileId, string gameDir, string userData, string version)
        {
            if (string.IsNullOrEmpty(dbPath) || !System.IO.File.Exists(dbPath)) return "没有 mod_manager.db";
            if (InUse()) return "RimCrow 正在运行，库被占用";

            IntPtr db;
            int rc;
            try { rc = sqlite3_open_v2(B(dbPath), out db, 0x00000002, IntPtr.Zero); }
            catch (DllNotFoundException) { return "系统里没有 winsqlite3.dll"; }
            catch (Exception ex) { return "打开库失败：" + ex.Message; }
            if (rc != 0) return "打开库失败 rc=" + rc;

            try
            {
                StringBuilder sb = new StringBuilder();
                sb.Append("UPDATE gameprofile SET ");
                sb.Append("game_install_path=").Append(Q(gameDir)).Append(", ");
                sb.Append("user_data_path=").Append(Q(userData));
                if (!string.IsNullOrEmpty(version)) sb.Append(", game_version=").Append(Q(version));
                // 整合包不是 Steam 装的：标记成非 Steam，省得 RimCrow 点「启动游戏」时去调 steam:// 拉起 Steam 原版
                sb.Append(", is_steam=0, prefer_steam_launch=0");
                sb.Append(" WHERE id=").Append(Q(profileId)).Append(";");

                IntPtr err;
                int r = sqlite3_exec(db, B(sb.ToString()), IntPtr.Zero, IntPtr.Zero, out err);
                if (r != 0)
                {
                    string msg = err == IntPtr.Zero ? ("rc=" + r) : Marshal.PtrToStringAnsi(err);
                    if (err != IntPtr.Zero) sqlite3_free(err);
                    return "写库失败：" + msg;
                }
                if (sqlite3_changes(db) == 0) return "库里没有 id=" + profileId + " 的档";
                return "";
            }
            finally { sqlite3_close(db); }
        }
    }
}
