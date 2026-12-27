using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Zogos
{
    /// <summary>
    /// 把 RimCrow 模组管理器接进启动器：找到它 → 把游戏本体路径 / config 路径自动写好 → 直接打开。
    /// 只改 RimCrow 自己 data\config.json 与当前 profile 里的路径字段，其余内容原样保留（不做整体反序列化，
    /// 免得把玩家自己攒的模组排序、设置、备份记录冲掉）。
    /// </summary>
    public static class RimCrow
    {
        public const string ExeName = "RimCrow.exe";
        /// <summary>Configure 的返回提示：RimCrow 还没生成配置，需要先启动一次。</summary>
        public const string NeedInit = "NEED_INIT";

        // RimWorld 的 workshop 内容目录固定是这个 appid
        private const string RimWorldAppId = "294100";

        /// <summary>按优先级找 RimCrow.exe；找不到返回 null。</summary>
        public static string FindExe(Settings st, PackContext ctx)
        {
            List<string> cand = new List<string>();

            // 1) 设置里手动指定的（最优先）
            if (st != null && !string.IsNullOrEmpty(st.RimCrowExe))
            {
                string p = st.RimCrowExe.Trim().Trim('"');
                if (Directory.Exists(p)) p = Path.Combine(p, ExeName);
                if (File.Exists(p)) return p;
            }

            // 2) 启动器旁边 / 整合包里 常见位置
            string launcher = "";
            try { launcher = Path.GetDirectoryName(Application.ExecutablePath); } catch { }
            if (!string.IsNullOrEmpty(launcher))
            {
                cand.Add(Path.Combine(launcher, ExeName));
                cand.Add(Path.Combine(launcher, "RimCrow", ExeName));
                cand.Add(Path.Combine(launcher, "tools", "RimCrow", ExeName));
                cand.Add(Path.Combine(launcher, "工具", "RimCrow", ExeName));
            }
            if (ctx != null && !string.IsNullOrEmpty(ctx.Root))
            {
                cand.Add(Path.Combine(ctx.Root, ExeName));
                cand.Add(Path.Combine(ctx.Root, "RimCrow", ExeName));
                cand.Add(Path.Combine(ctx.Root, "tools", "RimCrow", ExeName));
                cand.Add(Path.Combine(ctx.Root, "工具", "RimCrow", ExeName));
            }
            for (int i = 0; i < cand.Count; i++)
                if (File.Exists(cand[i])) return cand[i];

            // 3) 各盘根目录的 RimCrow（作者/老玩家的常见放法）
            try
            {
                foreach (DriveInfo drv in DriveInfo.GetDrives())
                {
                    if (!drv.IsReady) continue;
                    if (drv.DriveType == DriveType.CDRom || drv.DriveType == DriveType.NoRootDirectory) continue;
                    string p = Path.Combine(drv.RootDirectory.FullName, "RimCrow", ExeName);
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        /// <summary>把当前整合包/游戏的路径写进 RimCrow 的配置。成功返回 true。</summary>
        public static bool Configure(string exe, PackContext ctx, out string message)
        {
            message = "";
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) { message = "没有找到 RimCrow.exe"; return false; }
            if (ctx == null || string.IsNullOrEmpty(ctx.GameDir)) { message = "启动器还没识别到游戏本体路径"; return false; }

            string root = Path.GetDirectoryName(exe);
            string data = Path.Combine(root, "data");
            if (!Directory.Exists(data))
            {
                message = "这个 RimCrow 目录里没有 data 文件夹，可能不是完整版：" + root;
                return false;
            }

            // ---------- data\config.json ----------
            string cfgPath = Path.Combine(data, "config.json");
            // 全新下载的 RimCrow 第一次启动才会生成完整配置；这时候先别自己造一个，
            // 否则缺字段可能让它启动失败。交给外层「先启动一次、4 秒后再写」的流程。
            if (!File.Exists(cfgPath)) { message = NeedInit; return false; }
            string cfg;
            try { cfg = File.ReadAllText(cfgPath, Encoding.UTF8); }
            catch (Exception ex) { message = "读不了 RimCrow 配置：" + ex.Message; return false; }

            cfg = SetStr(cfg, "home_path", root);
            cfg = SetStr(cfg, "ripgrep_path", Path.Combine(root, "tools", "ripgrep"));
            cfg = SetStr(cfg, "steamcmd_path", Path.Combine(root, "tools", "steamcmd"));
            cfg = SetStr(cfg, "steamcmd_mods_path",
                Path.Combine(root, "tools", "steamcmd", "steamapps", "workshop", "content", RimWorldAppId));
            cfg = SetStr(cfg, "self_mods_path", Path.Combine(root, "mods"));
            cfg = SetStr(cfg, "community_workshop_db_path", Path.Combine(data, "steamDB.json"));
            cfg = SetStr(cfg, "community_instead_db_path", Path.Combine(data, "replacements.json.gz"));
            cfg = SetStr(cfg, "community_rules_path", Path.Combine(data, "rules", "communityRules.json"));
            cfg = SetStr(cfg, "multiplayer_compatibility_path", Path.Combine(data, "multiplayerCompatibility.json"));
            cfg = SetStr(cfg, "mp_compat_package_ids_path", Path.Combine(data, "mpCompatPackageIds.json"));
            cfg = SetStr(cfg, "user_rules_path", Path.Combine(data, "rules", "user_rules.json"));
            cfg = SetStr(cfg, "texture_tools_path", Path.Combine(root, "tools", "texture_tools"));

            // 内嵌的这一份固定是整合包配套版本：关掉它自己的「发现新版本」弹框，
            // 免得玩家一进来就被更新提示挡住，点了升级还会把这份脚本换掉。
            cfg = SetBool(cfg, "enable_auto_update_check", false);

            // workshop 目录：原来的值还存在就不动，不存在才按 steam 库猜一个（猜不到就留空，让 RimCrow 只认本体 Mods）
            string oldWs = GetStr(cfg, "workshop_mods_path");
            if (string.IsNullOrEmpty(oldWs) || !Directory.Exists(oldWs))
            {
                string ws = GuessWorkshop(ctx);
                cfg = SetStr(cfg, "workshop_mods_path", ws);
            }

            // ---------- 当前 profile：游戏本体 + config 路径 ----------
            string profileId = GetStr(cfg, "current_profile_id");
            if (string.IsNullOrEmpty(profileId)) profileId = "default";
            string profPath = Path.Combine(data, "profiles", profileId, "profile.json");
            if (!File.Exists(profPath))
            {
                // 指定的 profile 不在就退回 default（RimCrow 自己的默认档）
                profileId = "default";
                profPath = Path.Combine(data, "profiles", profileId, "profile.json");
            }
            if (File.Exists(profPath))
            {
                try
                {
                    string prof = File.ReadAllText(profPath, Encoding.UTF8);
                    prof = SetStr(prof, "game_install_path", ctx.GameDir);
                    if (!string.IsNullOrEmpty(ctx.SaveDataDir)) prof = SetStr(prof, "user_data_path", ctx.SaveDataDir);
                    if (!string.IsNullOrEmpty(ctx.GameVersion) && ctx.GameVersion != L.T("未知"))
                        prof = SetStr(prof, "game_version", ctx.GameVersion);
                    File.WriteAllText(profPath, prof, new UTF8Encoding(false));
                }
                catch (Exception ex) { message = "写 RimCrow 存档档失败：" + ex.Message; }
            }
            else
            {
                // RimCrow 0.2x 的路径真源是 mod_manager.db 的 gameprofile 表，本来就没有 profiles 目录，
                // 这里不算失败，交给下面 SyncProfile 写库就行（写不进去才提示）。
            }

            // 不配的兜底字段：装过这个游戏就记进去，RimCrow 启动时能直接认出本体
            try { PatchKnownInstalls(data, ctx); } catch { }

            // ★ 关键一步：RimCrow 界面上的「游戏安装目录 / 用户数据目录」读的是数据库 gameprofile 表，
            //   只改 JSON 它还会显示旧路径并弹「需要确认路径配置」，所以这里把库也一起改了。
            string dbErr = "";
            try
            {
                dbErr = RimCrowDb.SyncProfile(Path.Combine(data, "mod_manager.db"), profileId,
                    ctx.GameDir, ctx.SaveDataDir,
                    (ctx.GameVersion == L.T("未知") ? "" : ctx.GameVersion));
            }
            catch (Exception ex) { dbErr = ex.Message; }
            if (dbErr.Length != 0 && message.Length == 0) message = dbErr;

            try { File.WriteAllText(cfgPath, cfg, new UTF8Encoding(false)); }
            catch (Exception ex) { message = "写 RimCrow 配置失败：" + ex.Message; return false; }
            return true;
        }

        /// <summary>开始 RimCrow；返回错误信息（空 = 成功）。</summary>
        public static string Start(string exe, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe);
                if (!string.IsNullOrEmpty(args)) psi.Arguments = args;
                psi.WorkingDirectory = Path.GetDirectoryName(exe);
                psi.UseShellExecute = false;
                Process.Start(psi);
                return "";
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>
        /// 等 RimCrow 自己把 data\config.json 与 mod_manager.db 生成出来（onefile 首启要解包，最长一两分钟）。
        /// 生成后才好把整合包路径写进它的库，否则写进去会被它初始化时覆盖。
        /// </summary>
        public static bool WaitReady(string exe, int timeoutMs)
        {
            try
            {
                string data = Path.Combine(Path.GetDirectoryName(exe), "data");
                string cfg = Path.Combine(data, "config.json");
                string db = Path.Combine(data, "mod_manager.db");
                int waited = 0;
                while (waited < timeoutMs)
                {
                    if (File.Exists(cfg) && File.Exists(db))
                    {
                        // 库刚建出来时可能还在写，给它一点收尾时间
                        System.Threading.Thread.Sleep(3000);
                        return File.Exists(cfg) && File.Exists(db);
                    }
                    System.Threading.Thread.Sleep(1000);
                    waited += 1000;
                }
                return false;
            }
            catch { return false; }
        }

        /// <summary>
        /// 关掉 RimCrow（含它解包出来的 pythonw 子进程）。
        /// 只用在「首启初始化完、要立刻改写路径」这一步，别的时候不动它。
        /// </summary>
        public static void KillAll()
        {
            try
            {
                Process[] ps = Process.GetProcessesByName("RimCrow");
                for (int i = 0; i < ps.Length; i++) { try { ps[i].Kill(); } catch { } }
                Process[] pys = Process.GetProcessesByName("pythonw");
                for (int i = 0; i < pys.Length; i++)
                {
                    try
                    {
                        string p = pys[i].MainModule == null ? "" : pys[i].MainModule.FileName;
                        if (p != null && p.IndexOf("RimCrow", StringComparison.OrdinalIgnoreCase) >= 0)
                            pys[i].Kill();
                    }
                    catch { }
                }
                for (int i = 0; i < 25 && RimCrowDb.InUse(); i++) System.Threading.Thread.Sleep(300);
            }
            catch { }
        }

        // ================= 内部 =================

        private static string GuessWorkshop(PackContext ctx)
        {
            // 从游戏本体往上找 steamapps，再拼 workshop\content\294100
            try
            {
                DirectoryInfo di = new DirectoryInfo(ctx.GameDir);
                for (int i = 0; i < 6 && di != null; i++)
                {
                    string sa = Path.Combine(di.FullName, "steamapps");
                    if (Directory.Exists(sa))
                    {
                        string ws = Path.Combine(sa, "workshop", "content", RimWorldAppId);
                        return ws; // 不要求已存在：Steam 会在用到时创建
                    }
                    di = di.Parent;
                }
            }
            catch { }
            return "";
        }

        private static string Esc(string v)
        {
            if (v == null) v = "";
            return v.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        /// <summary>把一个字符串字段改名；字段不存在就补在 JSON 开头。</summary>
        private static string SetStr(string json, string key, string val)
        {
            if (string.IsNullOrEmpty(json)) json = "{ }";
            string rep = "\"" + key + "\": \"" + Esc(val) + "\"";
            Regex re = new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"");
            if (re.IsMatch(json)) return re.Replace(json, rep, 1);
            int i = json.IndexOf('{');
            if (i < 0) return json;
            return json.Substring(0, i + 1) + " " + rep + "," + json.Substring(i + 1);
        }

        /// <summary>把一个布尔字段改成指定值；字段不存在就补在 JSON 开头。</summary>
        private static string SetBool(string json, string key, bool val)
        {
            if (string.IsNullOrEmpty(json)) json = "{ }";
            string rep = "\"" + key + "\": " + (val ? "true" : "false");
            Regex re = new Regex("\"" + Regex.Escape(key) + "\"\\s*:\\s*(?:true|false)");
            if (re.IsMatch(json)) return re.Replace(json, rep, 1);
            int i = json.IndexOf('{');
            if (i < 0) return json;
            return json.Substring(0, i + 1) + " " + rep + "," + json.Substring(i + 1);
        }

        private static string GetStr(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            Match m = Regex.Match(json, "\"" + Regex.Escape(key) + "\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!m.Success) return "";
            return m.Groups[1].Value.Replace("\\\\", "\\").Replace("\\\"", "\"");
        }

        /// <summary>把当前游戏写进 RimCrow 的「已知安装」缓存，省得它启动时再扫一遍盘。</summary>
        private static void PatchKnownInstalls(string data, PackContext ctx)
        {
            string p = Path.Combine(data, "known_game_installs.json");
            string key = (ctx.GameDir ?? "").ToLowerInvariant().Replace('/', '\\');
            string body;
            if (File.Exists(p))
            {
                body = File.ReadAllText(p, Encoding.UTF8);
            }
            else
            {
                body = "{\r\n  \"installs\": {\r\n  }\r\n}";
            }

            if (body.IndexOf("\"" + key + "\"", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                // 已有这条：只在它那一段里替换三个值，别动别的安装记录
                int at = body.IndexOf("\"" + key + "\"", StringComparison.OrdinalIgnoreCase);
                int end = body.IndexOf("}", at);
                if (end < 0) end = body.Length - 1;
                string seg = body.Substring(at, end - at + 1);
                seg = Regex.Replace(seg, "\"install_path\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"",
                    "\"install_path\": \"" + Esc(ctx.GameDir) + "\"");
                if (!string.IsNullOrEmpty(ctx.GameExe))
                    seg = Regex.Replace(seg, "\"executable_path\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"",
                        "\"executable_path\": \"" + Esc(ctx.GameExe) + "\"");
                if (!string.IsNullOrEmpty(ctx.GameVersion) && ctx.GameVersion != L.T("未知"))
                    seg = Regex.Replace(seg, "\"game_version\"\\s*:\\s*\"(?:[^\"\\\\]|\\\\.)*\"",
                        "\"game_version\": \"" + Esc(ctx.GameVersion) + "\"");
                body = body.Substring(0, at) + seg + body.Substring(end + 1);
            }
            else
            {
                int i = body.IndexOf("\"installs\"");
                int brace = i < 0 ? -1 : body.IndexOf('{', i);
                if (brace < 0) return;
                StringBuilder sb = new StringBuilder();
                sb.Append("\r\n    \"").Append(key).Append("\": {\r\n");
                sb.Append("      \"install_path\": \"").Append(Esc(ctx.GameDir)).Append("\",\r\n");
                sb.Append("      \"executable_path\": \"").Append(Esc(ctx.GameExe ?? "")).Append("\",\r\n");
                sb.Append("      \"game_version\": \"").Append(Esc(ctx.GameVersion ?? "")).Append("\",\r\n");
                sb.Append("      \"is_steam\": false,\r\n");
                sb.Append("      \"is_steam_managed\": false,\r\n");
                sb.Append("      \"signals\": [\"zogos\"],\r\n");
                sb.Append("      \"checked_at\": ").Append(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).Append("\r\n");
                sb.Append("    },");
                body = body.Insert(brace + 1, sb.ToString());
            }
            File.WriteAllText(p, body, new UTF8Encoding(false));
        }
    }
}
