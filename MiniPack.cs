using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Zogos
{
    // =====================================================================
    //  极简整合包（MiniPack）
    //  —— 一个 zip 里只放「模组列表.txt + ModsConfig.xml（+ 可选 Mods\ 本地模组）」，
    //     玩家拖进启动器后：建实例 → 装本体 → 写配置 → 按工坊 ID 现下模组 → 登记。
    //  —— 规范见《极简整合包仓库与「二源通道」接入规范》。
    // =====================================================================

    public class MiniMod
    {
        public string Id = "";
        public string Name = "";
        /// <summary>本地模组的 packageId（清单里写作 local:xxx）。</summary>
        public string Local = "";

        public bool IsLocal { get { return Id.Length == 0 && Local.Length > 0; } }
    }

    public class MiniPackSpec
    {
        public string Name = "";
        public string ZipPath = "";
        public List<MiniMod> Mods = new List<MiniMod>();
        public string ModsConfigXml = "";
        public bool HasLocalMods = false;

        public int WorkshopCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Mods.Count; i++) if (!Mods[i].IsLocal) n++;
                return n;
            }
        }

        public int LocalCount { get { return Mods.Count - WorkshopCount; } }

        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.T("整合包：") + Name);
            sb.AppendLine(L.T("工坊模组：") + WorkshopCount + L.T(" 个（按 ID 现下）"));
            if (LocalCount > 0) sb.AppendLine(L.T("随包本地模组：") + LocalCount + L.T(" 个（从 zip 的 Mods\\ 复制）"));
            sb.AppendLine(L.T("排序文件：") + (ModsConfigXml.Length > 0 ? L.T("已包含") : L.T("缺失")));
            return sb.ToString();
        }
    }

    public static class MiniPack
    {
        public static readonly string[] ListNames = new string[] { "模组列表.txt", "mods.txt", "modlist.txt" };

        private static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            char[] bad = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = true;
                for (int k = 0; k < bad.Length; k++) if (bad[k] == c) { ok = false; break; }
                if (ok) sb.Append(c);
            }
            string r = sb.ToString().Trim().TrimEnd('.');
            if (r.Length == 0) r = "极简整合包";
            return r;
        }

        // ── 解析 ───────────────────────────────────────────────
        /// <summary>只读不写：看看这个 zip 是不是极简整合包，内容是否齐全。</summary>
        public static MiniPackSpec Inspect(string zipPath)
        {
            if (string.IsNullOrEmpty(zipPath) || !File.Exists(zipPath))
                throw new Exception(L.T("文件不存在"));

            MiniPackSpec spec = new MiniPackSpec();
            spec.ZipPath = zipPath;
            spec.Name = SafeName(Path.GetFileNameWithoutExtension(zipPath));

            using (ZipArchive zip = ZipFile.OpenRead(zipPath))
            {
                ZipArchiveEntry listEntry = null, cfgEntry = null, metaEntry = null;
                for (int i = 0; i < zip.Entries.Count; i++)
                {
                    ZipArchiveEntry en = zip.Entries[i];
                    string full = en.FullName.Replace('/', '\\').TrimStart('\\');
                    string leaf = Path.GetFileName(full);
                    if (full.IndexOf('\\') < 0)
                    {
                        for (int k = 0; k < ListNames.Length; k++)
                            if (string.Equals(leaf, ListNames[k], StringComparison.OrdinalIgnoreCase)) listEntry = en;
                        if (string.Equals(leaf, "ModsConfig.xml", StringComparison.OrdinalIgnoreCase)) cfgEntry = en;
                        if (string.Equals(leaf, "pack.json", StringComparison.OrdinalIgnoreCase)) metaEntry = en;
                    }
                    else if (full.StartsWith("Mods\\", StringComparison.OrdinalIgnoreCase) && full.Length > 5)
                        spec.HasLocalMods = true;
                }

                if (listEntry == null)
                    throw new Exception(L.T("压缩包根目录里没有「模组列表.txt」，不是极简整合包。"));

                string text = ReadEntry(listEntry);
                ParseList(text, spec.Mods);

                if (cfgEntry != null) spec.ModsConfigXml = ReadEntry(cfgEntry);
                if (metaEntry != null)
                {
                    try
                    {
                        string mj = ReadEntry(metaEntry);
                        Match m = Regex.Match(mj, "\"name\"\\s*:\\s*\"([^\"]*)\"");
                        if (m.Success && m.Groups[1].Value.Trim().Length > 0) spec.Name = SafeName(m.Groups[1].Value);
                    }
                    catch { }
                }
            }

            if (spec.Mods.Count == 0) throw new Exception(L.T("模组列表是空的，没有可下载的内容。"));
            return spec;
        }

        private static string ReadEntry(ZipArchiveEntry en)
        {
            using (Stream s = en.Open())
            using (StreamReader sr = new StreamReader(s, Encoding.UTF8, true))
                return sr.ReadToEnd().TrimStart('\ufeff');
        }

        /// <summary>一行一个模组：ID + 可选名称；分隔符支持 Tab / 竖线 / 逗号 / 空格；# 为注释。</summary>
        public static void ParseList(string text, List<MiniMod> outList)
        {
            if (string.IsNullOrEmpty(text)) return;
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            List<string> seen = new List<string>();
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == '/' && line.Length > 1 && line[1] == '/') continue;

                string[] parts = line.Split(new char[] { '\t' });
                if (parts.Length < 2) parts = line.Split('|');
                if (parts.Length < 2) parts = line.Split(',');
                if (parts.Length < 2) parts = line.Split(new char[] { ' ' }, 2);

                string key = parts[0].Trim();
                string name = parts.Length > 1 ? parts[1].Trim() : "";
                if (key.Length == 0) continue;

                MiniMod mm = new MiniMod();
                mm.Name = name;
                if (key.StartsWith("local:", StringComparison.OrdinalIgnoreCase))
                {
                    mm.Local = key.Substring(6).Trim();
                    if (mm.Local.Length == 0) continue;
                    if (seen.Contains("L:" + mm.Local)) continue;
                    seen.Add("L:" + mm.Local);
                }
                else
                {
                    if (!ModCatalog.IsDigits(key)) continue;   // 不像 ID 的行直接跳过，不报错
                    if (seen.Contains("W:" + key)) continue;
                    seen.Add("W:" + key);
                    mm.Id = key;
                }
                outList.Add(mm);
            }
        }

        // ── 建实例 ─────────────────────────────────────────────
        /// <summary>
        /// 在 parentDir 下建出实例并装好。成功返回实例根目录（含 RimWorld\ 的那一层）。
        /// srcPackRoot：没有本体 zip 时，从这个已有整合包复制本体（跳过 Mods）。
        /// </summary>
        public static string Build(MiniPackSpec spec, string parentDir, string gameBodyZip, string srcPackRoot,
            string settingsDir, Action<string> progress, List<string> failed, out string err)
        {
            return Build(spec, parentDir, gameBodyZip, srcPackRoot, settingsDir, progress, failed, out err, null);
        }

        /// <summary>
        /// 同上，额外把分阶段进度写进 pp：
        ///   0-2 建目录 / 2-25 本体 / 25-30 随包模组 / 30-35 配置 / 35-95 工坊下载 / 95-100 登记
        /// 工坊下载段按「已下条目数 + 当前条目子进度」算，所以一根条能反映真实进度。
        /// </summary>
        public static string Build(MiniPackSpec spec, string parentDir, string gameBodyZip, string srcPackRoot,
            string settingsDir, Action<string> progress, List<string> failed, out string err, PackProgress pp)
        {
            err = null;
            if (failed == null) failed = new List<string>();
            if (spec == null) { err = L.T("没有可导入的整合包"); return null; }
            if (string.IsNullOrEmpty(parentDir) || !Directory.Exists(parentDir)) { err = L.T("目标文件夹不存在：") + parentDir; return null; }

            string root = Path.Combine(parentDir, spec.Name);
            if (Directory.Exists(root) && Directory.GetFileSystemEntries(root).Length > 0)
            {
                err = L.T("目标已存在且不为空：") + root + L.T("\r\n换个位置，或先手动改名旧目录。");
                return null;
            }

            try
            {
                Step(pp, L.T("正在创建实例目录…"), 1);
                Say(progress, L.T("正在创建实例目录…"));
                Directory.CreateDirectory(root);
                string cfgDir = Path.Combine(root, "Config");
                string sortDir = Path.Combine(root, "排序文件");
                string userCfg = Path.Combine(root, "UserData", "Config");
                // 游戏只扫 <游戏目录>\Mods（PackContext.ModsDir 也是这么算的），
                // 模组必须落到 root\RimWorld\Mods，放 root\Mods 游戏一个都读不到。
                string gameDir = Path.Combine(root, "RimWorld");
                string modsDir = Path.Combine(gameDir, "Mods");
                Directory.CreateDirectory(cfgDir);
                Directory.CreateDirectory(sortDir);
                Directory.CreateDirectory(userCfg);

                // 1) 本体
                if (!string.IsNullOrEmpty(gameBodyZip) && File.Exists(gameBodyZip))
                {
                    Step(pp, L.T("正在解压游戏本体…"), 6);
                    Say(progress, L.T("正在解压游戏本体…"));
                    ZipFile.ExtractToDirectory(gameBodyZip, root);
                    string found = PackContext.FindRoot(root);
                    if (!string.IsNullOrEmpty(found))
                    {
                        // 本体 zip 多套了一层时把内容提上来
                        string innerGame = Path.Combine(found, "RimWorld");
                        if (!string.Equals(Path.GetFullPath(found), Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase)
                            && Directory.Exists(innerGame) && !Directory.Exists(gameDir))
                        {
                            MoveDir(innerGame, gameDir);
                            string innerCfg = Path.Combine(found, "Config");
                            if (Directory.Exists(innerCfg)) MoveDir(innerCfg, cfgDir);
                        }
                    }
                }
                else if (!string.IsNullOrEmpty(srcPackRoot) && Directory.Exists(Path.Combine(srcPackRoot, "RimWorld")))
                {
                    Step(pp, L.T("没有本体压缩包，先从当前整合包复制本体（不含 Mods）…"), 6);
                    Say(progress, L.T("没有本体压缩包，正在从当前整合包复制游戏本体（不含 Mods，可能需要几分钟）…"));
                    string srcGame = Path.Combine(srcPackRoot, "RimWorld");
                    Directory.CreateDirectory(gameDir);
                    DirectoryInfo di = new DirectoryInfo(srcGame);
                    DirectoryInfo[] subs = di.GetDirectories();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        if (string.Equals(subs[i].Name, "Mods", StringComparison.OrdinalIgnoreCase)) continue;
                        Say(progress, L.T("复制本体：") + subs[i].Name);
                        Step(pp, L.T("复制本体：") + subs[i].Name, 6 + 18.0 * i / Math.Max(1, subs.Length));
                        List<string> e2 = new List<string>();
                        FileOps.CopyTree(subs[i].FullName, Path.Combine(gameDir, subs[i].Name), e2, true);
                    }
                    FileInfo[] files = di.GetFiles();
                    for (int i = 0; i < files.Length; i++)
                    {
                        try { files[i].CopyTo(Path.Combine(gameDir, files[i].Name), true); } catch { }
                    }
                }
                else
                {
                    err = L.T("找不到游戏本体：请在启动器目录下放一个「游戏本体\\*.zip」，或先绑定一个可用的整合包再导入。");
                    SafeDelete(root);
                    return null;
                }

                if (!PackContext.LooksLikeGameFolder(gameDir))
                {
                    err = L.T("本体解压后没找到 RimWorldWin64.exe，压缩包结构可能不对。");
                    SafeDelete(root);
                    return null;
                }

                // 2) 随包本地模组
                if (!Directory.Exists(modsDir)) Directory.CreateDirectory(modsDir);
                if (spec.HasLocalMods)
                {
                    Step(pp, L.T("正在解包随包本地模组…"), 26);
                    Say(progress, L.T("正在解包随包本地模组…"));
                    using (ZipArchive zip = ZipFile.OpenRead(spec.ZipPath))
                    {
                        for (int i = 0; i < zip.Entries.Count; i++)
                        {
                            ZipArchiveEntry en = zip.Entries[i];
                            string full = en.FullName.Replace('/', '\\');
                            if (!full.StartsWith("Mods\\", StringComparison.OrdinalIgnoreCase)) continue;
                            string rel = full.Substring(5);
                            if (rel.Length == 0) continue;
                            string dest = Path.Combine(modsDir, rel);
                            if (full.EndsWith("\\", StringComparison.Ordinal))
                            {
                                Directory.CreateDirectory(dest);
                                continue;
                            }
                            string parent = Path.GetDirectoryName(dest);
                            if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);
                            en.ExtractToFile(dest, true);
                        }
                    }
                }

                // 3) 配置与排序（三处同写，游戏与启动器都认）
                string schemePath = "";
                if (spec.ModsConfigXml.Length > 0)
                {
                    Step(pp, L.T("正在写入排序与配置…"), 31);
                    Say(progress, L.T("正在写入排序与配置…"));
                    WriteText(Path.Combine(cfgDir, "ModsConfig.xml"), spec.ModsConfigXml);
                    WriteText(Path.Combine(userCfg, "ModsConfig.xml"), spec.ModsConfigXml);
                    schemePath = Path.Combine(sortDir, "ModsConfig.xml");
                    WriteText(schemePath, spec.ModsConfigXml);
                }
                WriteText(Path.Combine(root, "模组列表.txt"), BuildListText(spec));

                // 4) 按工坊 ID 下载
                if (spec.WorkshopCount > 0)
                {
                    Settings st = Settings.Load(settingsDir);
                    string steamCmdExe = SteamCmd.Find(st);
                    if (string.IsNullOrEmpty(steamCmdExe))
                    {
                        err = L.T("没有找到 steamcmd.exe，模组下不下来。可在【设置】里指定路径后重试（实例已建好，模组可稍后补）。");
                        // 保留实例：至少配置和本体是好的
                        return Finish(root, spec, schemePath, settingsDir, failed, progress);
                    }
                    int done = 0;
                    int consecFail = 0;
                    int batchNo = 0;
                    int batchSize = 20;
                    int totalW = Math.Max(1, spec.WorkshopCount);
                    int batchTotal = (spec.WorkshopCount + batchSize - 1) / batchSize;
                    for (int i = 0; i < spec.Mods.Count; i++)
                    {
                        MiniMod mm = spec.Mods[i];
                        if (mm.IsLocal) continue;
                        done++;
                        string itemName = mm.Name.Length > 0 ? mm.Name : mm.Id;
                        if ((done - 1) % batchSize == 0)
                        {
                            batchNo++;
                            Say(progress, L.T("第 ") + batchNo + "/" + batchTotal + L.T(" 批（每批 ") + batchSize + L.T(" 个）"));
                        }
                        Say(progress, L.T("下载模组 ") + done + "/" + spec.WorkshopCount + "：" + itemName);
                        int idx = done;
                        if (pp != null)
                        {
                            pp.Set(L.T("下载模组 ") + idx + "/" + totalW, itemName, 35 + 60.0 * (idx - 1) / totalW, 0, "");
                        }
                        Action<double> onSub = null;
                        if (pp != null)
                        {
                            onSub = delegate(double v)
                            {
                                pp.Set(null, null, 35 + 60.0 * (idx - 1 + v / 100.0) / totalW, v, "");
                            };
                        }
                        string log, derr;
                        string itemDir = SteamCmd.DownloadItem(steamCmdExe, mm.Id, 300, onSub, out log, out derr);
                        if (string.IsNullOrEmpty(itemDir))
                        {
                            failed.Add(mm.Id + " " + mm.Name + "：" + (derr == null ? L.T("下载失败") : derr));
                            consecFail++;
                            // 连续失败太多说明网络或 steamcmd 出问题了，早点停，别让玩家干等
                            if (consecFail >= 8)
                            {
                                failed.Add(L.T("已连续失败 ") + consecFail + L.T(" 个，主动中止；剩下的模组请在网络恢复后重新导入。"));
                                break;
                            }
                            continue;
                        }
                        string dest, cerr;
                        if (!WorkshopSync.CopyItemToMods(itemDir, mm.Id, modsDir, out dest, out cerr))
                        {
                            failed.Add(mm.Id + " " + mm.Name + "：" + (cerr == null ? L.T("安装失败") : cerr));
                            consecFail++;
                        }
                        else consecFail = 0;
                    }
                }

                Step(pp, L.T("正在登记整合包…"), 96);
                return Finish(root, spec, schemePath, settingsDir, failed, progress);
            }
            catch (Exception ex)
            {
                err = ex.Message;
                try { Log.Error(L.T("极简整合包安装失败"), ex); } catch { }
                SafeDelete(root);
                return null;
            }
        }

        private static string Finish(string root, MiniPackSpec spec, string schemePath, string settingsDir,
            List<string> failed, Action<string> progress)
        {
            Say(progress, L.T("正在登记整合包…"));
            string packId = "";
            try
            {
                packId = Guid.NewGuid().ToString("N").Substring(0, 12);
                string werr;
                string ver = "";
                Match mv = Regex.Match(spec.ModsConfigXml == null ? "" : spec.ModsConfigXml, "<version>([^<]*)</version>");
                if (mv.Success) ver = mv.Groups[1].Value.Trim();
                PackMarker.Write(root, packId, ver, schemePath, spec.Mods.Count, out werr);
            }
            catch { }
            return root;
        }

        private static string BuildListText(MiniPackSpec spec)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 工坊ID\t名称");
            for (int i = 0; i < spec.Mods.Count; i++)
            {
                MiniMod mm = spec.Mods[i];
                if (mm.IsLocal) sb.AppendLine("local:" + mm.Local + "\t" + mm.Name);
                else sb.AppendLine(mm.Id + "\t" + mm.Name);
            }
            return sb.ToString();
        }

        private static void WriteText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        private static void MoveDir(string src, string dst)
        {
            try
            {
                if (!Directory.Exists(dst)) Directory.CreateDirectory(dst);
                List<string> errs = new List<string>();
                FileOps.CopyTree(src, dst, errs, true);
                FileOps.ClearDir(src, null);
            }
            catch { }
        }

        private static void SafeDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        private static void Say(Action<string> progress, string msg)
        {
            try { if (progress != null) progress(msg); Log.Info("[MiniPack] " + msg); } catch { }
        }

        /// <summary>把当前步骤与总进度写进进度条模型；msg 只更新明细行，不换阶段名。</summary>
        private static void Step(PackProgress pp, string msg, double pct)
        {
            if (pp == null) return;
            pp.Set(null, msg, pct);
        }
    }
}
