using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Zogos
{
    // =====================================================================
    //  野包兼容
    //
    //  「野包」= 玩家/UP 主自己在网盘发的整合包，不是极简包也不是 ZOGOS 包：
    //    · 外面套一层同名目录（拖进来的是目录）
    //    · 包内再套一层「包名\RimWorld-v1.7.xxxx\Mods\...」
    //    · 文件名是 GBK 且没有置 UTF-8 标志位（.NET 自带解压会读出 U+FFFD）
    //    · 没有 ModsConfig.xml，只有 RimSort 的 .rml 排序表，甚至什么都没有
    //    · 体积几个 GB，里面还夹着 Source\bin\Debug 之类的开发残留
    //
    //  做法：用 7-Zip 列目录（它按本机代码页解码，GBK 名不会烂），
    //        按「哪个 Mods 前缀下 About.xml 最多」定位真正的模组目录，
    //        只解 Mods 那一支，拍平到实例的 Mods\，排序从 .rml / ModsConfig.xml
    //        推回，推不出来就按 About.xml 的 packageId 生成一份。
    //        实在认不出结构，就把整包结构写成报告上报给发布台后台留档。
    // =====================================================================

    public class ForeignLayout
    {
        public string Archive = "";
        public string Name = "";
        public string SevenZip = "";
        public string RootPrefix = "";
        public string ModsPrefix = "";
        public string GamePrefix = "";
        public string ConfigEntry = "";
        public string SortEntry = "";
        public string VersionGuess = "";
        public bool HasGameBody;
        public bool GbkGuessed;
        public bool Ok;
        public string Reason = "";
        public long Bytes;
        public long Entries;
        public int AboutCount;
        public int ModDirs;
        public int ExeCount;
        public int SourceCount;
        public int PidCount;
        public List<string> TopDirs = new List<string>();
        public List<string> Samples = new List<string>();
        public Dictionary<string, long> ExtStats = new Dictionary<string, long>();

        public string SizeText()
        {
            double mb = Bytes / 1048576.0;
            if (mb >= 1024) return (mb / 1024.0).ToString("0.00") + " GB";
            return mb.ToString("0.0") + " MB";
        }

        /// <summary>给确认框看的结构摘要（不含任何密钥/路径外泄）。</summary>
        public string Describe()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.T("压缩包：") + Name + "（" + SizeText() + L.T("，") + Entries + L.T(" 条记录）"));
            sb.AppendLine(L.T("归档工具：") + (string.IsNullOrEmpty(SevenZip) ? L.T("系统自带（中文名可能乱码）") : "7-Zip"));
            if (!string.IsNullOrEmpty(RootPrefix)) sb.AppendLine(L.T("包内根目录：") + RootPrefix);
            sb.AppendLine(L.T("模组目录：") + ModsPrefix);
            sb.AppendLine(L.T("  · 可识别模组：") + AboutCount + L.T(" 个（以 About\\About.xml 为准）"));
            sb.AppendLine(L.T("游戏本体：") + (HasGameBody ? L.T("包内自带") : L.T("包内没有，用本机「游戏本体」或现有实例")));
            if (!string.IsNullOrEmpty(SortEntry)) sb.AppendLine(L.T("包内排序：") + SortEntry);
            else if (!string.IsNullOrEmpty(ConfigEntry)) sb.AppendLine(L.T("包内排序：") + ConfigEntry);
            else sb.AppendLine(L.T("包内排序：没有，按 About.xml 的 packageId 生成"));
            if (!string.IsNullOrEmpty(VersionGuess)) sb.AppendLine(L.T("推测版本：") + VersionGuess);
            sb.AppendLine();
            sb.AppendLine(L.T("安装方式：只解压 Mods 那一支（不走 steamcmd），其余按实例布局重建。"));
            return sb.ToString();
        }
    }

    public class ForeignMod
    {
        public string Dir = "";
        public string DirName = "";
        public string PackageId = "";
        public string DisplayName = "";
        public string WorkshopId = "";
        public string ModVersion = "";
        public string SupportedCsv = "";
    }

    public static class ForeignPack
    {
        // ------------------------------------------------------------ 工具定位

        public static string Find7z()
        {
            string[] names = new string[] { "7z.exe", "7za.exe", "7zz.exe" };
            List<string> dirs = new List<string>();
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                dirs.Add(baseDir);
                dirs.Add(Path.Combine(baseDir, "tools"));
                dirs.Add(Path.Combine(baseDir, "7z"));
                dirs.Add(Path.Combine(baseDir, "bin"));
            }
            catch { }
            string[] envs = new string[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" };
            for (int i = 0; i < envs.Length; i++)
            {
                try
                {
                    string p = Environment.GetEnvironmentVariable(envs[i]);
                    if (!string.IsNullOrEmpty(p)) dirs.Add(Path.Combine(p, "7-Zip"));
                }
                catch { }
            }
            try
            {
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "7-Zip"));
            }
            catch { }
            try
            {
                string path = Environment.GetEnvironmentVariable("PATH");
                if (!string.IsNullOrEmpty(path))
                {
                    string[] segs = path.Split(';');
                    for (int i = 0; i < segs.Length; i++)
                    {
                        string s = segs[i].Trim().Trim('"');
                        if (s.Length > 0) dirs.Add(s);
                    }
                }
            }
            catch { }
            for (int i = 0; i < dirs.Count; i++)
            {
                for (int j = 0; j < names.Length; j++)
                {
                    try
                    {
                        string f = Path.Combine(dirs[i], names[j]);
                        if (File.Exists(f)) return f;
                    }
                    catch { }
                }
            }
            return null;
        }

        /// <summary>拖进来的可能是目录、可能是 .zip/.7z/.rar，统一解析出一个压缩包路径。</summary>
        public static string ResolveArchive(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            try
            {
                if (File.Exists(path))
                {
                    string e = Path.GetExtension(path).ToLowerInvariant();
                    if (e == ".zip" || e == ".7z" || e == ".rar" || e == ".tar" || e == ".gz") return path;
                    return null;
                }
                if (Directory.Exists(path))
                {
                    // 外层同名目录：挑里面最大的那个压缩包
                    string[] pats = new string[] { "*.zip", "*.7z", "*.rar" };
                    string best = null;
                    long bestLen = -1;
                    for (int i = 0; i < pats.Length; i++)
                    {
                        string[] fs = Directory.GetFiles(path, pats[i], SearchOption.TopDirectoryOnly);
                        for (int j = 0; j < fs.Length; j++)
                        {
                            long len = 0;
                            try { len = new FileInfo(fs[j]).Length; } catch { }
                            if (len > bestLen) { bestLen = len; best = fs[j]; }
                        }
                    }
                    return best;
                }
            }
            catch { }
            return null;
        }

        // ------------------------------------------------------------ 探测

        public static ForeignLayout Probe(string path)
        {
            ForeignLayout lay = new ForeignLayout();
            string zip = ResolveArchive(path);
            if (string.IsNullOrEmpty(zip))
            {
                lay.Reason = L.T("这不是一个能读的压缩包（支持 zip / 7z / rar，也可以直接拖外面那层文件夹）");
                return lay;
            }
            lay.Archive = zip;
            lay.Name = Path.GetFileNameWithoutExtension(zip);
            try { lay.Bytes = new FileInfo(zip).Length; } catch { }
            lay.SevenZip = Find7z();

            List<string> paths = null;
            if (!string.IsNullOrEmpty(lay.SevenZip))
            {
                paths = ListBy7z(lay.SevenZip, zip);
                if (paths == null || paths.Count == 0)
                {
                    lay.Reason = L.T("7-Zip 打不开这个压缩包（可能加密或损坏）");
                    return lay;
                }
            }
            else
            {
                paths = ListManaged(zip, lay);
                if (paths == null || paths.Count == 0)
                {
                    lay.Reason = L.T("没找到 7-Zip，系统解压也读不出目录（中文名压缩包基本都要 7-Zip）");
                    return lay;
                }
            }

            Analyze(lay, paths);

            if (string.IsNullOrEmpty(lay.ModsPrefix) || lay.AboutCount <= 0)
            {
                lay.Ok = false;
                lay.Reason = L.T("包里没有找到可用的 Mods 目录（没有 About\\About.xml 的模组）");
                return lay;
            }
            lay.Ok = true;
            return lay;
        }

        /// <summary>7-Zip 列目录；-slt 的 Path = 行就是要的东西，-sccUTF-8 让它按 UTF-8 输出。</summary>
        private static List<string> ListBy7z(string exe, string zip)
        {
            List<string> res = new List<string>();
            string log;
            string args = "l -slt -sccUTF-8 -p \"" + zip + "\"";
            int code = Run7z(exe, args, delegate(string line)
            {
                if (line == null) return;
                if (line.StartsWith("Path = ", StringComparison.Ordinal))
                {
                    string p = line.Substring(7).Trim();
                    if (p.Length > 0 && res.Count < 3000000) res.Add(p);
                }
            }, out log);
            if (code != 0 && res.Count == 0)
            {
                try { Log.Warn("[ForeignPack] 7z 列目录退出码 " + code + "：" + Tail(log, 400)); } catch { }
                return null;
            }
            return res;
        }

        /// <summary>没有 7-Zip 时的退路：.NET 自带解压能读 zip，但 GBK 名会变成 U+FFFD。</summary>
        private static List<string> ListManaged(string zip, ForeignLayout lay)
        {
            List<string> res = new List<string>();
            try
            {
                using (ZipArchive za = ZipFile.OpenRead(zip))
                {
                    for (int i = 0; i < za.Entries.Count; i++)
                    {
                        string n = za.Entries[i].FullName;
                        if (n.IndexOf('\uFFFD') >= 0) lay.GbkGuessed = true;
                        if (res.Count < 3000000) res.Add(n.Replace('/', '\\'));
                    }
                }
                return res;
            }
            catch (Exception ex)
            {
                try { Log.Warn("[ForeignPack] 内置解压读目录失败：" + ex.Message); } catch { }
                return null;
            }
        }

        // ------------------------------------------------------------ 结构分析

        private sealed class PrefixScore
        {
            public string Prefix = "";
            public int About1;
            public int Nested;
            public HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public int Score { get { return About1 * 100 + Nested * 10 + 1; } }
        }

        private static void Analyze(ForeignLayout lay, List<string> paths)
        {
            Dictionary<string, PrefixScore> scores = new Dictionary<string, PrefixScore>(StringComparer.OrdinalIgnoreCase);
            List<string> configs = new List<string>();
            List<string> sorts = new List<string>();
            List<string> exes = new List<string>();
            HashSet<string> tops = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lay.Entries = paths.Count;

            for (int i = 0; i < paths.Count; i++)
            {
                string p = paths[i];
                if (p == null) continue;
                p = p.Replace('/', '\\').TrimEnd('\\');
                if (p.Length == 0) continue;
                // 7z -slt 会把归档文件自己用绝对路径列一行，别当成包内路径
                if (p.Length > 1 && p[1] == ':' && !p.StartsWith(lay.Archive, StringComparison.OrdinalIgnoreCase)) continue;
                if (string.Equals(p, lay.Archive, StringComparison.OrdinalIgnoreCase)) continue;

                int slash = p.IndexOf('\\');
                string top = slash < 0 ? p : p.Substring(0, slash);
                if (tops.Count < 200) tops.Add(top);

                string ext = "";
                int dot = p.LastIndexOf('.');
                if (dot > 0 && dot > p.LastIndexOf('\\')) ext = p.Substring(dot).ToLowerInvariant();
                if (ext.Length > 0 && ext.Length <= 8)
                {
                    long c;
                    lay.ExtStats.TryGetValue(ext, out c);
                    lay.ExtStats[ext] = c + 1;
                }

                int mi = p.IndexOf("\\Mods\\", StringComparison.OrdinalIgnoreCase);
                if (mi >= 0)
                {
                    string prefix = mi > 0 ? p.Substring(0, mi) : "";
                    string rest = p.Substring(mi + 6);
                    string[] segs = rest.Length == 0 ? new string[0] : rest.Split('\\');
                    PrefixScore ps;
                    if (!scores.TryGetValue(prefix, out ps))
                    {
                        ps = new PrefixScore();
                        ps.Prefix = prefix;
                        scores[prefix] = ps;
                    }
                    if (segs.Length >= 3 && Eq(segs[1], "About") && Eq(segs[2], "About.xml")) ps.About1++;
                    else if (segs.Length >= 4 && Eq(segs[2], "About") && Eq(segs[3], "About.xml")) ps.Nested++;
                    if (segs.Length >= 2 && segs[0].Length > 0) ps.Dirs.Add(segs[0]);
                }

                if (ext == ".exe") lay.ExeCount++;
                if (p.IndexOf("\\Source\\", StringComparison.OrdinalIgnoreCase) >= 0) lay.SourceCount++;
                if (Eq(p, "PublishedFileId.txt") || p.EndsWith("\\PublishedFileId.txt", StringComparison.OrdinalIgnoreCase)) lay.PidCount++;

                if (p.EndsWith("\\ModsConfig.xml", StringComparison.OrdinalIgnoreCase)) configs.Add(p);
                if (p.EndsWith(".rml", StringComparison.OrdinalIgnoreCase)) sorts.Add(p);
                if (Eq(p, "RimWorld.exe") || p.EndsWith("\\RimWorld.exe", StringComparison.OrdinalIgnoreCase)
                    || p.EndsWith("\\RimWorldWin64.exe", StringComparison.OrdinalIgnoreCase)
                    || p.EndsWith("\\RimWorldLinux", StringComparison.OrdinalIgnoreCase)) exes.Add(p);

                if (lay.Samples.Count < 400 && p.Length < 260 && (ext == ".xml" || ext == ".txt" || ext == ".rml" || ext == ".json"))
                {
                    if (p.EndsWith("About.xml", StringComparison.OrdinalIgnoreCase)
                        || p.EndsWith("ModsConfig.xml", StringComparison.OrdinalIgnoreCase)
                        || ext == ".rml") lay.Samples.Add(p);
                }
            }

            PrefixScore best = null;
            foreach (KeyValuePair<string, PrefixScore> kv in scores)
            {
                if (best == null || kv.Value.Score > best.Score) best = kv.Value;
            }

            lay.TopDirs.Clear();
            foreach (string t in tops) lay.TopDirs.Add(t);
            lay.TopDirs.Sort(StringComparer.OrdinalIgnoreCase);

            if (best != null)
            {
                lay.ModsPrefix = best.Prefix.Length == 0 ? "Mods" : best.Prefix + "\\Mods";
                lay.GamePrefix = best.Prefix;
                lay.AboutCount = best.About1 + best.Nested;
                lay.ModDirs = best.Dirs.Count;
                int ri = lay.ModsPrefix.IndexOf('\\');
                lay.RootPrefix = ri > 0 ? lay.ModsPrefix.Substring(0, ri) : "";
            }

            lay.HasGameBody = exes.Count > 0;
            if (lay.HasGameBody)
            {
                string d = "";
                try { d = Path.GetDirectoryName(exes[0]); } catch { }
                if (!string.IsNullOrEmpty(d))
                {
                    // 只有和 Mods 同一层才认，避免把包内别的 exe 当本体
                    if (string.IsNullOrEmpty(lay.GamePrefix) || Eq(d, lay.GamePrefix)) lay.GamePrefix = d;
                }
            }

            string cfg = PickConfig(configs, lay.GamePrefix, lay.ModsPrefix);
            lay.ConfigEntry = cfg == null ? "" : cfg;
            string srt = PickSort(sorts, lay.GamePrefix);
            lay.SortEntry = srt == null ? "" : srt;

            if (!string.IsNullOrEmpty(lay.GamePrefix))
            {
                Match m = Regex.Match(lay.GamePrefix, @"RimWorld[^\\]*?(\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
                if (!m.Success) m = Regex.Match(lay.GamePrefix, @"(\d+\.\d+(?:\.\d+)?)");
                if (m.Success) lay.VersionGuess = m.Groups[1].Value;
            }
            if (string.IsNullOrEmpty(lay.VersionGuess) && !string.IsNullOrEmpty(lay.Name))
            {
                Match m2 = Regex.Match(lay.Name, @"(\d+\.\d+(?:\.\d+)?)");
                if (m2.Success) lay.VersionGuess = m2.Groups[1].Value;
            }
        }

        private static bool Eq(string a, string b)
        {
            return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        }

        private static string PickConfig(List<string> configs, string gamePrefix, string modsPrefix)
        {
            if (configs == null || configs.Count == 0) return null;
            string want = string.IsNullOrEmpty(gamePrefix) ? "" : gamePrefix + "\\Config\\ModsConfig.xml";
            for (int i = 0; i < configs.Count; i++)
            {
                if (want.Length > 0 && Eq(configs[i], want)) return configs[i];
            }
            // 其次：任意「\Config\ModsConfig.xml」
            for (int i = 0; i < configs.Count; i++)
            {
                if (configs[i].EndsWith("\\Config\\ModsConfig.xml", StringComparison.OrdinalIgnoreCase)) return configs[i];
            }
            return configs[0];
        }

        private static string PickSort(List<string> sorts, string gamePrefix)
        {
            if (sorts == null || sorts.Count == 0) return null;
            for (int i = 0; i < sorts.Count; i++)
            {
                if (sorts[i].EndsWith(".rml", StringComparison.OrdinalIgnoreCase)
                    && sorts[i].IndexOf("排序", StringComparison.Ordinal) >= 0) return sorts[i];
            }
            for (int i = 0; i < sorts.Count; i++)
            {
                if (sorts[i].IndexOf("排序文件", StringComparison.Ordinal) >= 0
                    || sorts[i].IndexOf("Sort", StringComparison.OrdinalIgnoreCase) >= 0
                    || sorts[i].EndsWith(".rml", StringComparison.OrdinalIgnoreCase)) return sorts[i];
            }
            return sorts[0];
        }

        // ------------------------------------------------------------ 导入

        public static string Build(ForeignLayout lay, string parentDir, string bodyZip, string srcPackRoot,
            Action<string> progress, List<string> failed, out string err)
        {
            err = null;
            if (lay == null || !lay.Ok)
            {
                err = lay == null ? L.T("没有可用的包结构") : lay.Reason;
                return null;
            }
            if (string.IsNullOrEmpty(lay.SevenZip))
            {
                err = L.T("导出野包必须用 7-Zip（中文文件名要靠它解码）。请装一个 7-Zip 再重试。");
                return null;
            }

            string root = UniqueDir(parentDir, SafeName(lay.Name));
            string tmp = Path.Combine(root, ".zp");
            try
            {
                Directory.CreateDirectory(root);

                // 1) 本体
                if (!PrepareBody(lay, root, bodyZip, srcPackRoot, progress, out err))
                {
                    SafeDelete(root);
                    return null;
                }

                // 2) 解压 Mods 那一支
                Directory.CreateDirectory(tmp);
                Say(progress, L.T("正在解出模组：") + lay.ModsPrefix);
                string log;
                string args = "x -y -bd -bso1 -bsp1 -o\"" + tmp + "\" \"" + lay.Archive + "\" \"-ir!" + lay.ModsPrefix + "\\*\"";
                int code = Run7z(lay.SevenZip, args, delegate(string line)
                {
                    int pct = ParsePct(line);
                    if (pct >= 0) Say(progress, L.T("解压模组 ") + pct + "%");
                }, out log);
                if (code != 0)
                {
                    err = L.T("解压模组失败（7-Zip 退出码 ") + code + L.T("）：") + Tail(log, 300);
                    SafeDelete(root);
                    return null;
                }

                // 3) 归位 + 拍平（版本层）
                string srcMods = Path.Combine(tmp, lay.ModsPrefix);
                if (!Directory.Exists(srcMods))
                {
                    // 极少见：7z 把前缀当成目录条目，刨一层再找
                    srcMods = FindModsDir(tmp);
                }
                if (string.IsNullOrEmpty(srcMods) || !Directory.Exists(srcMods))
                {
                    err = L.T("解压完了但没找到 Mods 目录，包结构可能和探测结果不一致");
                    SafeDelete(root);
                    return null;
                }
                string targetMods = Path.Combine(root, "RimWorld", "Mods");   // 必须是 <实例>\RimWorld\Mods：启动器按 GameDir\Mods 扫描，放上一级等于没装
                List<ForeignMod> mods = CollectMods(srcMods, targetMods, progress);
                if (mods.Count == 0)
                {
                    err = L.T("Mods 目录里没有可用模组（都缺 About 资料）");
                    SafeDelete(root);
                    return null;
                }

                // 4) 排序：包内 .rml / ModsConfig.xml → 否则按 packageId 生成
                string packConfig = ExtractOne(lay.SevenZip, lay.Archive, lay.ConfigEntry, tmp);
                string packSort = ExtractOne(lay.SevenZip, lay.Archive, lay.SortEntry, tmp);
                List<string> order = ReadOrder(packSort, packConfig);
                FillModInfo(mods);
                List<string> folded = new List<string>();
                DedupeByPackageId(mods, root, lay.VersionGuess, folded);
                if (folded.Count > 0)
                    Say(progress, L.T("折叠了 ") + folded.Count + L.T(" 份重复模组（同 packageId）"));
                string xml = BuildModsConfigXml(mods, order, lay.VersionGuess, Path.Combine(root, "RimWorld"));
                string schemePath = Path.Combine(root, L.T("排序文件"), "ModsConfig.xml");
                WriteText(Path.Combine(root, "Config", "ModsConfig.xml"), xml);
                WriteText(Path.Combine(root, "UserData", "Config", "ModsConfig.xml"), xml);
                WriteText(schemePath, xml);
                string listText = BuildListText(mods);
                if (folded.Count > 0)
                {
                    StringBuilder fl = new StringBuilder(listText);
                    fl.AppendLine();
                    fl.AppendLine("--- 以下模组与上面的某条 packageId 重复，已折叠进 _重复模组 备查，未加入排序 ---");
                    for (int i = 0; i < folded.Count; i++) fl.AppendLine(folded[i]);
                    listText = fl.ToString();
                }
                WriteText(Path.Combine(root, L.T("模组列表.txt")), listText);

                // 5) 清理临时 + 登记
                try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
                try
                {
                    string werr;
                    PackMarker.Write(root, Guid.NewGuid().ToString("N").Substring(0, 12),
                        lay.VersionGuess, schemePath, mods.Count, out werr);
                }
                catch { }

                Say(progress, L.T("野包已装好：") + mods.Count + L.T(" 个模组"));
                return root;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                try { Log.Error(L.T("[ForeignPack] 导入失败"), ex); } catch { }
                SafeDelete(root);
                return null;
            }
        }

        /// <summary>复制游戏本体，跳过源包的 Mods：那批旧模组随后必被清空重填，
        /// 白复制几 GB 既慢又可能把目标盘写满，是导入"卡到一半没动静"的主因。</summary>
        private static void CopyBodyNoMods(string src, string dst, List<string> errs)
        {
            try
            {
                if (!Directory.Exists(dst)) Directory.CreateDirectory(dst);
                string[] files = Directory.GetFiles(src);
                for (int i = 0; i < files.Length; i++)
                {
                    try { File.Copy(files[i], Path.Combine(dst, Path.GetFileName(files[i])), true); }
                    catch (Exception ex) { if (errs != null) errs.Add(ex.Message); }
                }
                string[] dirs = Directory.GetDirectories(src);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string nm = Path.GetFileName(dirs[i]);
                    if (Eq(nm, "Mods")) continue;
                    FileOps.CopyTree(dirs[i], Path.Combine(dst, nm), errs, false);
                }
            }
            catch (Exception ex) { if (errs != null) errs.Add(ex.Message); }
        }

        private static bool PrepareBody(ForeignLayout lay, string root, string bodyZip, string srcPackRoot,
            Action<string> progress, out string err)
        {
            err = null;
            string gameDir = Path.Combine(root, "RimWorld");

            if (!string.IsNullOrEmpty(srcPackRoot) && Directory.Exists(Path.Combine(srcPackRoot, "RimWorld")))
            {
                Say(progress, L.T("正在从现有整合包复制游戏本体…"));
                List<string> errs = new List<string>();
                CopyBodyNoMods(Path.Combine(srcPackRoot, "RimWorld"), gameDir, errs);
                if (PackContext.LooksLikeGameFolder(gameDir)) return true;
            }

            if (!string.IsNullOrEmpty(bodyZip) && File.Exists(bodyZip))
            {
                Say(progress, L.T("正在解压游戏本体包…"));
                string tmpBody = Path.Combine(root, ".body");
                string log;
                string args = "x -y -bd -o\"" + tmpBody + "\" \"" + bodyZip + "\"";
                int code = Run7z(lay.SevenZip, args, null, out log);
                if (code == 0)
                {
                    string found = PackContext.FindRoot(tmpBody);
                    string src = found == null ? tmpBody : (PackContext.LooksLikeGameFolder(tmpBody) ? tmpBody : Path.Combine(found, "RimWorld"));
                    if (!Directory.Exists(src)) src = tmpBody;
                    try
                    {
                        if (!Directory.Exists(gameDir)) Directory.CreateDirectory(gameDir);
                        string[] subs = Directory.GetDirectories(src);
                        for (int i = 0; i < subs.Length; i++)
                        {
                            string nm = Path.GetFileName(subs[i]);
                            if (Eq(nm, "Mods")) continue;
                            FileOps.CopyTree(subs[i], Path.Combine(gameDir, nm), new List<string>(), true);
                        }
                        string[] files = Directory.GetFiles(src);
                        for (int i = 0; i < files.Length; i++)
                        {
                            try { File.Copy(files[i], Path.Combine(gameDir, Path.GetFileName(files[i])), true); } catch { }
                        }
                    }
                    catch (Exception ex) { Log.Warn("[ForeignPack] 本体复制告警：" + ex.Message); }
                    try { if (Directory.Exists(tmpBody)) Directory.Delete(tmpBody, true); } catch { }
                    if (PackContext.LooksLikeGameFolder(gameDir)) return true;
                }
                else
                {
                    try { Log.Warn("[ForeignPack] 本体包解压失败：" + Tail(log, 300)); } catch { }
                }
            }

            if (lay.HasGameBody && !string.IsNullOrEmpty(lay.GamePrefix))
            {
                Say(progress, L.T("正在从压缩包里解出游戏本体（这一步比较久）…"));
                string tmpBody = Path.Combine(root, ".body");
                string log;
                string args = "x -y -bd -o\"" + tmpBody + "\" \"" + lay.Archive
                    + "\" \"-ir!" + lay.GamePrefix + "\\*\" \"-xr!" + lay.ModsPrefix + "\\*\"";
                int code = Run7z(lay.SevenZip, args, delegate(string line)
                {
                    int pct = ParsePct(line);
                    if (pct >= 0) Say(progress, L.T("解压本体 ") + pct + "%");
                }, out log);
                if (code == 0)
                {
                    string src = Path.Combine(tmpBody, lay.GamePrefix);
                    if (!Directory.Exists(src)) src = FindGameDir(tmpBody);
                    if (!string.IsNullOrEmpty(src) && Directory.Exists(src))
                    {
                        try
                        {
                            if (!Directory.Exists(gameDir)) Directory.CreateDirectory(gameDir);
                            string[] subs = Directory.GetDirectories(src);
                            for (int i = 0; i < subs.Length; i++)
                            {
                                string nm = Path.GetFileName(subs[i]);
                                if (Eq(nm, "Mods")) continue;
                                FileOps.CopyTree(subs[i], Path.Combine(gameDir, nm), new List<string>(), true);
                            }
                            string[] files = Directory.GetFiles(src);
                            for (int i = 0; i < files.Length; i++)
                            {
                                try { File.Copy(files[i], Path.Combine(gameDir, Path.GetFileName(files[i])), true); } catch { }
                            }
                        }
                        catch (Exception ex) { Log.Warn("[ForeignPack] 本体复制告警：" + ex.Message); }
                    }
                    try { if (Directory.Exists(tmpBody)) Directory.Delete(tmpBody, true); } catch { }
                    if (PackContext.LooksLikeGameFolder(gameDir)) return true;
                }
                else
                {
                    try { Log.Warn("[ForeignPack] 本体解压失败：" + Tail(log, 300)); } catch { }
                }
            }

            err = L.T("没有可用的游戏本体：把本体 zip 放进安装目录的「游戏本体」文件夹，或先装好一个现有整合包再导入这个野包。");
            return false;
        }

        private static string FindModsDir(string tmp)
        {
            try
            {
                string[] dirs = Directory.GetDirectories(tmp, "Mods", SearchOption.AllDirectories);
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (Directory.GetDirectories(dirs[i]).Length > 0) return dirs[i];
                }
            }
            catch { }
            return null;
        }

        private static string FindGameDir(string tmp)
        {
            try
            {
                string[] exes = Directory.GetFiles(tmp, "RimWorld*.exe", SearchOption.AllDirectories);
                if (exes.Length > 0) return Path.GetDirectoryName(exes[0]);
            }
            catch { }
            return null;
        }

        /// <summary>把解出来的 Mods 拍平成「Mods\&lt;id&gt;\About」，版本层再下钻一层。</summary>
        private static List<ForeignMod> CollectMods(string srcMods, string targetMods, Action<string> progress)
        {
            List<ForeignMod> list = new List<ForeignMod>();
            try
            {
                if (!Directory.Exists(targetMods)) Directory.CreateDirectory(targetMods);
                string[] dirs = Directory.GetDirectories(srcMods);
                int done = 0;
                for (int i = 0; i < dirs.Length; i++)
                {
                    string d = dirs[i];
                    if (LooksLikeMod(d))
                    {
                        ForeignMod fm = TakeMod(d, targetMods);
                        if (fm != null) list.Add(fm);
                    }
                    else
                    {
                        // 版本层 / 分组层：下钻一层
                        string[] subs = Directory.GetDirectories(d);
                        for (int j = 0; j < subs.Length; j++)
                        {
                            if (LooksLikeMod(subs[j]))
                            {
                                ForeignMod fm = TakeMod(subs[j], targetMods);
                                if (fm != null) list.Add(fm);
                            }
                        }
                    }
                    done++;
                    if (progress != null && done % 20 == 0) Say(progress, L.T("归位模组 ") + done + "/" + dirs.Length);
                }
            }
            catch (Exception ex)
            {
                try { Log.Error("[ForeignPack] 归位模组失败", ex); } catch { }
            }
            return list;
        }

        private static bool LooksLikeMod(string dir)
        {
            try
            {
                if (Directory.Exists(Path.Combine(dir, "About"))) return true;
                if (File.Exists(Path.Combine(dir, "About.xml"))) return true;
                if (File.Exists(Path.Combine(dir, "PublishedFileId.txt"))) return true;
            }
            catch { }
            return false;
        }

        private static ForeignMod TakeMod(string srcDir, string targetMods)
        {
            try
            {
                string name = Path.GetFileName(srcDir.TrimEnd('\\'));
                if (string.IsNullOrEmpty(name)) return null;
                string dst = Path.Combine(targetMods, name);
                int n = 1;
                while (Directory.Exists(dst) || File.Exists(dst))
                {
                    n++;
                    dst = Path.Combine(targetMods, name + "_" + n);
                }
                Directory.Move(srcDir, dst);
                ForeignMod fm = new ForeignMod();
                fm.Dir = dst;
                fm.DirName = Path.GetFileName(dst);
                if (Regex.IsMatch(fm.DirName, @"^\d+$")) fm.WorkshopId = fm.DirName;
                return fm;
            }
            catch (Exception ex)
            {
                try { Log.Warn("[ForeignPack] 移动模组失败：" + srcDir + " → " + ex.Message); } catch { }
                return null;
            }
        }

        private static void FillModInfo(List<ForeignMod> mods)
        {
            for (int i = 0; i < mods.Count; i++)
            {
                ForeignMod fm = mods[i];
                try
                {
                    string about = Path.Combine(fm.Dir, "About", "About.xml");
                    if (File.Exists(about))
                    {
                        string t = File.ReadAllText(about, Encoding.UTF8);
                        Match mid = Regex.Match(t, @"<\s*packageId\s*>\s*([^<]+?)\s*<", RegexOptions.IgnoreCase);
                        if (mid.Success) fm.PackageId = mid.Groups[1].Value.Trim();
                        Match mn = Regex.Match(t, @"<\s*name\s*>\s*([^<]+?)\s*<", RegexOptions.IgnoreCase);
                        if (mn.Success) fm.DisplayName = StripTags(mn.Groups[1].Value).Trim();
                        Match mv = Regex.Match(t, @"<\s*modVersion\s*>\s*([^<]*?)\s*<", RegexOptions.IgnoreCase);
                        if (mv.Success) fm.ModVersion = mv.Groups[1].Value.Trim();
                        Match sv = Regex.Match(t, @"<\s*supportedVersions\s*>(.*?)<\s*/\s*supportedVersions\s*>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                        if (sv.Success)
                        {
                            MatchCollection vs = Regex.Matches(sv.Groups[1].Value, @"<\s*li\s*>\s*([^<]+?)\s*<", RegexOptions.IgnoreCase);
                            StringBuilder sc = new StringBuilder();
                            for (int k = 0; k < vs.Count; k++)
                            {
                                if (sc.Length > 0) sc.Append(",");
                                sc.Append(vs[k].Groups[1].Value.Trim());
                            }
                            fm.SupportedCsv = sc.ToString();
                        }
                    }
                    if (string.IsNullOrEmpty(fm.WorkshopId))
                    {
                        string pid = Path.Combine(fm.Dir, "PublishedFileId.txt");
                        if (File.Exists(pid))
                        {
                            string v = File.ReadAllText(pid, Encoding.UTF8).Trim();
                            if (Regex.IsMatch(v, @"^\d+$")) fm.WorkshopId = v;
                        }
                    }
                }
                catch { }
                if (string.IsNullOrEmpty(fm.DisplayName)) fm.DisplayName = fm.DirName;
                if (string.IsNullOrEmpty(fm.PackageId)) fm.PackageId = "zogos.foreign." + Regex.Replace(fm.DirName.ToLowerInvariant(), @"[^a-z0-9_]", "_");
            }
        }

        private static string StripTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return Regex.Replace(s, "<[^>]+>", "");
        }

        /// <summary>同一个 packageId 有多份副本时折叠成一份。野包常见：打包者把同一模组的历史版本全塞进来
        /// （红桃包里 Harmony 一个包就有十几份不同工坊 ID），不折叠会让 ModsConfig 出现重复条目、游戏重复加载。
        /// 落选的那份不删，挪到实例下的「_重复模组」里备查。</summary>
        private static void DedupeByPackageId(List<ForeignMod> mods, string root, string targetVersion, List<string> folded)
        {
            Dictionary<string, int> slot = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<ForeignMod> keep = new List<ForeignMod>();
            string park = Path.Combine(root, L.T("_重复模组"));
            for (int i = 0; i < mods.Count; i++)
            {
                ForeignMod fm = mods[i];
                string key = fm.PackageId == null ? "" : fm.PackageId.Trim().ToLowerInvariant();
                if (key.Length == 0) { keep.Add(fm); continue; }
                if (!slot.ContainsKey(key)) { slot[key] = keep.Count; keep.Add(fm); continue; }

                int at = slot[key];
                ForeignMod cur = keep[at];
                ForeignMod loser;
                if (BetterMod(fm, cur, targetVersion)) { keep[at] = fm; loser = cur; }
                else loser = fm;
                try
                {
                    if (!Directory.Exists(park)) Directory.CreateDirectory(park);
                    string dst = Path.Combine(park, loser.DirName);
                    int n = 1;
                    while (Directory.Exists(dst)) { n++; dst = Path.Combine(park, loser.DirName + "_" + n); }
                    Directory.Move(loser.Dir, dst);
                }
                catch (Exception ex)
                {
                    try { Log.Warn("[ForeignPack] 折叠重复模组失败：" + loser.DirName + " → " + ex.Message); } catch { }
                }
                if (folded != null)
                    folded.Add(loser.DirName + "  " + loser.DisplayName + "  (packageId " + key + ")");
            }
            mods.Clear();
            mods.AddRange(keep);
        }

        private static bool BetterMod(ForeignMod x, ForeignMod y, string ver)
        {
            bool sx = SupportsVersion(x, ver), sy = SupportsVersion(y, ver);
            if (sx != sy) return sx;
            bool hx = !string.IsNullOrEmpty(x.ModVersion), hy = !string.IsNullOrEmpty(y.ModVersion);
            if (hx != hy) return hx;
            if (hx && hy)
            {
                int c = Updater.CompareVersion(x.ModVersion, y.ModVersion);
                if (c != 0) return c > 0;
            }
            long wx = 0, wy = 0;
            long.TryParse(x.WorkshopId, out wx);
            long.TryParse(y.WorkshopId, out wy);
            if (wx != wy) return wx > wy;
            return string.Compare(x.DirName, y.DirName, StringComparison.OrdinalIgnoreCase) > 0;
        }

        private static bool SupportsVersion(ForeignMod fm, string ver)
        {
            if (string.IsNullOrEmpty(ver) || string.IsNullOrEmpty(fm.SupportedCsv)) return false;
            string[] parts = fm.SupportedCsv.Split(',');
            for (int i = 0; i < parts.Length; i++)
                if (string.Equals(parts[i].Trim(), ver.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>从包内排序文件里抠出 packageId 顺序（.rml 是 JSON；ModsConfig.xml 是 XML）。</summary>
        private static List<string> ReadOrder(string sortFile, string configFile)
        {
            List<string> ids = new List<string>();
            try
            {
                if (!string.IsNullOrEmpty(sortFile) && File.Exists(sortFile))
                {
                    string t = File.ReadAllText(sortFile, Encoding.UTF8);
                    int at = t.IndexOf("\"active\"", StringComparison.OrdinalIgnoreCase);
                    if (at < 0) at = t.IndexOf("\"mods\"", StringComparison.OrdinalIgnoreCase);
                    if (at >= 0)
                    {
                        int lb = t.IndexOf('[', at);
                        int rb = lb < 0 ? -1 : t.IndexOf(']', lb);
                        if (lb > 0 && rb > lb)
                        {
                            MatchCollection ms = Regex.Matches(t.Substring(lb, rb - lb), "\"([A-Za-z0-9_.\\-]+)\"");
                            for (int i = 0; i < ms.Count; i++) ids.Add(ms[i].Groups[1].Value.ToLowerInvariant());
                        }
                    }
                }
                if (ids.Count == 0 && !string.IsNullOrEmpty(configFile) && File.Exists(configFile))
                {
                    string t = File.ReadAllText(configFile, Encoding.UTF8);
                    MatchCollection ms = Regex.Matches(t, @"<\s*li\s*>\s*([^<]+?)\s*<\s*/\s*li\s*>", RegexOptions.IgnoreCase);
                    for (int i = 0; i < ms.Count; i++) ids.Add(ms[i].Groups[1].Value.Trim().ToLowerInvariant());
                }
            }
            catch (Exception ex)
            {
                try { Log.Warn("[ForeignPack] 读排序失败：" + ex.Message); } catch { }
            }
            return ids;
        }

        private static string BuildModsConfigXml(List<ForeignMod> mods, List<string> order, string version, string gameDir)
        {
            // 排序：包内顺序优先，没提到的按工坊 ID / 名称兜底
            List<int> idx = new List<int>();
            for (int i = 0; i < mods.Count; i++) idx.Add(i);
            if (order != null && order.Count > 0)
            {
                idx.Sort(delegate(int a, int b)
                {
                    int ia = order.IndexOf(mods[a].PackageId.ToLowerInvariant());
                    int ib = order.IndexOf(mods[b].PackageId.ToLowerInvariant());
                    if (ia < 0) ia = int.MaxValue;
                    if (ib < 0) ib = int.MaxValue;
                    if (ia != ib) return ia.CompareTo(ib);
                    return string.Compare(mods[a].DirName, mods[b].DirName, StringComparison.OrdinalIgnoreCase);
                });
            }
            else
            {
                idx.Sort(delegate(int a, int b)
                {
                    long wa = 0, wb = 0;
                    long.TryParse(mods[a].WorkshopId, out wa);
                    long.TryParse(mods[b].WorkshopId, out wb);
                    if (wa != wb) return wa.CompareTo(wb);
                    return string.Compare(mods[a].DirName, mods[b].DirName, StringComparison.OrdinalIgnoreCase);
                });
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<ModsConfigData>");
            sb.AppendLine("  <version>" + Escape(version == null || version.Length == 0 ? "1.7" : version) + "</version>");
            sb.AppendLine("  <activeMods>");
            for (int i = 0; i < idx.Count; i++)
            {
                sb.AppendLine("    <li>" + Escape(mods[idx[i]].PackageId) + "</li>");
            }
            sb.AppendLine("  </activeMods>");
            sb.AppendLine("  <knownExpansions>");
            string[] dlc = new string[] { "Royalty", "Ideology", "Biotech", "Anomaly", "Odyssey" };
            for (int i = 0; i < dlc.Length; i++)
            {
                try
                {
                    if (Directory.Exists(Path.Combine(Path.Combine(gameDir, "Data"), dlc[i]))) sb.AppendLine("    <li>" + dlc[i] + "</li>");
                }
                catch { }
            }
            sb.AppendLine("  </knownExpansions>");
            sb.AppendLine("</ModsConfigData>");
            return sb.ToString();
        }

        private static string BuildListText(List<ForeignMod> mods)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 工坊ID\t名称");
            for (int i = 0; i < mods.Count; i++)
            {
                string id = string.IsNullOrEmpty(mods[i].WorkshopId) ? "local:" + mods[i].PackageId : mods[i].WorkshopId;
                sb.AppendLine(id + "\t" + mods[i].DisplayName);
            }
            return sb.ToString();
        }

        /// <summary>从压缩包里单独抽一个文件出来（排序表、ModsConfig.xml）。</summary>
        private static string ExtractOne(string exe, string zip, string entry, string tmpRoot)
        {
            if (string.IsNullOrEmpty(entry)) return null;
            try
            {
                string dir = Path.Combine(tmpRoot, ".cfg");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string log;
                string args = "e -y -bd -sccUTF-8 -o\"" + dir + "\" \"" + zip + "\" \"" + entry + "\"";
                int code = Run7z(exe, args, null, out log);
                if (code != 0) return null;
                string f = Path.Combine(dir, Path.GetFileName(entry));
                if (File.Exists(f)) return f;
                string[] fs = Directory.GetFiles(dir);
                return fs.Length > 0 ? fs[0] : null;
            }
            catch { return null; }
        }

        // ------------------------------------------------------------ 小工具

        private static void Say(Action<string> progress, string msg)
        {
            try
            {
                if (progress != null) progress(msg);
                Log.Info("[ForeignPack] " + msg);
            }
            catch { }
        }

        private static int ParsePct(string line)
        {
            if (string.IsNullOrEmpty(line)) return -1;
            Match m = Regex.Match(line, @"(\d{1,3})%");
            if (!m.Success) return -1;
            int v;
            if (!int.TryParse(m.Groups[1].Value, out v)) return -1;
            return v;
        }

        private static string Tail(string s, int n)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length <= n ? s : s.Substring(s.Length - n);
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return L.T("导入的整合包");
            string s = name;
            char[] bad = new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' };
            for (int i = 0; i < bad.Length; i++) s = s.Replace(bad[i], '_');
            s = s.Trim().TrimEnd('.');
            if (s.Length > 60) s = s.Substring(0, 60);
            return s.Length == 0 ? L.T("导入的整合包") : s;
        }

        private static string UniqueDir(string parent, string name)
        {
            string p = Path.Combine(parent, name);
            int n = 1;
            while (Directory.Exists(p))
            {
                n++;
                p = Path.Combine(parent, name + " (" + n + ")");
            }
            return p;
        }

        private static void SafeDelete(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        }

        private static void WriteText(string path, string text)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, text, new UTF8Encoding(false));
        }

        /// <summary>跑 7-Zip：逐行/逐段回调（7z 的进度用 \r 刷同一行），返回退出码。</summary>
        private static int Run7z(string exe, string args, Action<string> onLine, out string log)
        {
            log = "";
            StringBuilder sb = new StringBuilder();
            Process p = null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = new UTF8Encoding(false);
                psi.StandardErrorEncoding = new UTF8Encoding(false);
                p = new Process();
                p.StartInfo = psi;
                p.Start();

                Thread errT = new Thread(delegate()
                {
                    try
                    {
                        StreamReader er = p.StandardError;
                        string l;
                        while ((l = er.ReadLine()) != null)
                        {
                            lock (sb) { if (sb.Length < 400000) sb.AppendLine(l); }
                        }
                    }
                    catch { }
                });
                errT.IsBackground = true;
                errT.Start();

                StreamReader sr = p.StandardOutput;
                char[] buf = new char[4096];
                StringBuilder cur = new StringBuilder();
                int n;
                while ((n = sr.Read(buf, 0, buf.Length)) > 0)
                {
                    for (int i = 0; i < n; i++)
                    {
                        char c = buf[i];
                        if (c == '\r' || c == '\n')
                        {
                            if (cur.Length > 0)
                            {
                                string line = cur.ToString();
                                cur.Length = 0;
                                lock (sb) { if (sb.Length < 400000) sb.AppendLine(line); }
                                if (onLine != null) { try { onLine(line); } catch { } }
                            }
                        }
                        else if (cur.Length < 1000) cur.Append(c);
                    }
                }
                if (cur.Length > 0 && onLine != null) { try { onLine(cur.ToString()); } catch { } }

                p.WaitForExit();
                int code = p.ExitCode;
                lock (sb) log = sb.ToString();
                return code;
            }
            catch (Exception ex)
            {
                lock (sb) log = ex.Message;
                return -1;
            }
            finally
            {
                try { if (p != null) p.Dispose(); } catch { }
            }
        }

        // ------------------------------------------------------------ 结构报告 + 上报

        public static string ReportDir()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    L.T("ZOGOS创世神启动器"), L.T("野包报告"));
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
            catch { return Path.GetTempPath(); }
        }

        public static string BuildReportJson(ForeignLayout lay)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"schema\": \"zogos.foreign.report/1\",");
            sb.AppendLine("  \"generatedAt\": \"" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\",");
            sb.AppendLine("  \"launcher\": \"" + JsonEscape(Log.Version) + "\",");
            sb.AppendLine("  \"archive\": {");
            sb.AppendLine("    \"name\": \"" + JsonEscape(lay.Name) + "\",");
            sb.AppendLine("    \"bytes\": " + lay.Bytes + ",");
            sb.AppendLine("    \"entries\": " + lay.Entries + ",");
            sb.AppendLine("    \"sevenZip\": " + (string.IsNullOrEmpty(lay.SevenZip) ? "false" : "true"));
            sb.AppendLine("  },");
            sb.AppendLine("  \"detect\": {");
            sb.AppendLine("    \"ok\": " + (lay.Ok ? "true" : "false") + ",");
            sb.AppendLine("    \"reason\": \"" + JsonEscape(lay.Reason) + "\",");
            sb.AppendLine("    \"rootPrefix\": \"" + JsonEscape(lay.RootPrefix) + "\",");
            sb.AppendLine("    \"modsPrefix\": \"" + JsonEscape(lay.ModsPrefix) + "\",");
            sb.AppendLine("    \"gamePrefix\": \"" + JsonEscape(lay.GamePrefix) + "\",");
            sb.AppendLine("    \"configEntry\": \"" + JsonEscape(lay.ConfigEntry) + "\",");
            sb.AppendLine("    \"sortEntry\": \"" + JsonEscape(lay.SortEntry) + "\",");
            sb.AppendLine("    \"aboutCount\": " + lay.AboutCount + ",");
            sb.AppendLine("    \"hasGameBody\": " + (lay.HasGameBody ? "true" : "false"));
            sb.AppendLine("  },");
            sb.AppendLine("  \"topDirs\": [");
            for (int i = 0; i < lay.TopDirs.Count && i < 60; i++)
            {
                sb.AppendLine("    \"" + JsonEscape(lay.TopDirs[i]) + "\"" + (i + 1 < Math.Min(lay.TopDirs.Count, 60) ? "," : ""));
            }
            sb.AppendLine("  ],");
            sb.AppendLine("  \"extStats\": {");
            int k = 0;
            int total = 0;
            foreach (KeyValuePair<string, long> kv in lay.ExtStats) total++;
            foreach (KeyValuePair<string, long> kv in lay.ExtStats)
            {
                k++;
                sb.AppendLine("    \"" + JsonEscape(kv.Key) + "\": " + kv.Value + (k < total ? "," : ""));
            }
            sb.AppendLine("  },");
            sb.AppendLine("  \"samples\": [");
            for (int i = 0; i < lay.Samples.Count && i < 200; i++)
            {
                sb.AppendLine("    \"" + JsonEscape(lay.Samples[i]) + "\"" + (i + 1 < Math.Min(lay.Samples.Count, 200) ? "," : ""));
            }
            sb.AppendLine("  ]");
            sb.AppendLine("}");
            return sb.ToString();
        }

        public static string BuildReportMarkdown(ForeignLayout lay)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 野包结构上报 · " + lay.Name);
            sb.AppendLine();
            sb.AppendLine("- 生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("- 启动器：" + Log.Version);
            sb.AppendLine("- 压缩包：" + lay.Name + "（" + lay.SizeText() + "，" + lay.Entries + " 条记录）");
            sb.AppendLine("- 识别结果：" + (lay.Ok ? "可用" : "不可用") + (string.IsNullOrEmpty(lay.Reason) ? "" : "（" + lay.Reason + "）"));
            sb.AppendLine();
            sb.AppendLine("## 探测细节");
            sb.AppendLine();
            sb.AppendLine("| 项 | 值 |");
            sb.AppendLine("| --- | --- |");
            sb.AppendLine("| 包内根目录 | " + (lay.RootPrefix.Length == 0 ? "（无）" : lay.RootPrefix) + " |");
            sb.AppendLine("| 模组目录 | " + (lay.ModsPrefix.Length == 0 ? "未找到" : lay.ModsPrefix) + " |");
            sb.AppendLine("| 本体目录 | " + (lay.GamePrefix.Length == 0 ? "未找到" : lay.GamePrefix) + " |");
            sb.AppendLine("| 包内 ModsConfig | " + (lay.ConfigEntry.Length == 0 ? "没有" : lay.ConfigEntry) + " |");
            sb.AppendLine("| 包内排序表 | " + (lay.SortEntry.Length == 0 ? "没有" : lay.SortEntry) + " |");
            sb.AppendLine("| 可识别模组 | " + lay.AboutCount + " |");
            sb.AppendLine("| 包内自带本体 | " + (lay.HasGameBody ? "是" : "否") + " |");
            sb.AppendLine();
            sb.AppendLine("## 顶层目录");
            sb.AppendLine();
            for (int i = 0; i < lay.TopDirs.Count && i < 60; i++) sb.AppendLine("- " + lay.TopDirs[i]);
            sb.AppendLine();
            sb.AppendLine("## 关键样本路径");
            sb.AppendLine();
            for (int i = 0; i < lay.Samples.Count && i < 200; i++) sb.AppendLine("- `" + lay.Samples[i] + "`");
            sb.AppendLine();
            sb.AppendLine("## 扩展名分布（前 40）");
            sb.AppendLine();
            List<KeyValuePair<string, long>> ext = new List<KeyValuePair<string, long>>(lay.ExtStats);
            ext.Sort(delegate(KeyValuePair<string, long> a, KeyValuePair<string, long> b) { return b.Value.CompareTo(a.Value); });
            for (int i = 0; i < ext.Count && i < 40; i++) sb.AppendLine("- " + ext[i].Key + "：" + ext[i].Value);
            sb.AppendLine();
            sb.AppendLine("> 这份报告只含目录结构与文件名，不含任何文件内容、账号或密钥信息。");
            return sb.ToString();
        }

        /// <summary>把报告落盘（本地档案），返回 json 路径。</summary>
        public static string SaveReport(ForeignLayout lay, out string mdPath)
        {
            mdPath = null;
            try
            {
                string dir = ReportDir();
                string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string safe = SafeName(lay.Name);
                string json = Path.Combine(dir, stamp + "_" + safe + ".json");
                mdPath = Path.Combine(dir, stamp + "_" + safe + ".md");
                File.WriteAllText(json, BuildReportJson(lay), new UTF8Encoding(false));
                File.WriteAllText(mdPath, BuildReportMarkdown(lay), new UTF8Encoding(false));
                try { Log.Info("[ForeignPack] 野包结构报告已留档：" + json); } catch { }
                return json;
            }
            catch (Exception ex)
            {
                try { Log.Warn("[ForeignPack] 报告落盘失败：" + ex.Message); } catch { }
                return null;
            }
        }

        /// <summary>上报到发布台后台；失败不抛，只回原因，报告留在本机等下次补传。</summary>
        public static bool Upload(string url, string jsonPath, string mdPath, out string msg)
        {
            msg = "";
            if (string.IsNullOrEmpty(url))
            {
                msg = L.T("没有配置上报地址，报告只留在本机");
                return false;
            }
            try
            {
                string json = File.ReadAllText(jsonPath, Encoding.UTF8);
                string md = File.Exists(mdPath) ? File.ReadAllText(mdPath, Encoding.UTF8) : "";
                StringBuilder body = new StringBuilder();
                body.Append("{\"report\":").Append(json).Append(",\"markdown\":\"").Append(JsonEscape(md)).Append("\"}");

                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;
                req.UserAgent = "zogos-launcher/" + Log.Version;
                byte[] data = Encoding.UTF8.GetBytes(body.ToString());
                req.ContentLength = data.Length;
                using (Stream s = req.GetRequestStream()) s.Write(data, 0, data.Length);
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string text = sr.ReadToEnd();
                        msg = L.T("已上报（HTTP ") + (int)resp.StatusCode + L.T("）：") + Tail(text, 200);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                msg = L.T("上报失败（") + ex.Message + L.T("），报告已留在本机，下次会自动补传");
                return false;
            }
        }

        private static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 16);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }

        /// <summary>补传：本机报告目录里还没上报过的 json，挨个试一次。</summary>
        public static void FlushQueue(string url, Action<string> progress)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                string dir = ReportDir();
                string[] js = Directory.GetFiles(dir, "*.json");
                for (int i = 0; i < js.Length; i++)
                {
                    if (File.Exists(js[i] + ".sent")) continue;
                    string md = Path.ChangeExtension(js[i], ".md");
                    string msg;
                    if (Upload(url, js[i], md, out msg))
                    {
                        try { File.WriteAllText(js[i] + ".sent", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch { }
                        if (progress != null) progress(L.T("已补传 ") + Path.GetFileName(js[i]));
                    }
                }
            }
            catch { }
        }
    }

    // =====================================================================
    //  野包完整性评分
    //
    //  沿用 PackDetector.Score 那套 100 分制口径（令牌 100 / 主程序 40 /
    //  ModsConfig 30 / 排序 25 / Mods 15 / Version 5），但野包没有令牌，
    //  改成看「包内到底有没有能把这个包装成可玩实例的东西」：
    //    模组结构 40 · 游戏本体 20 · 排序 25 · 卫生与可维护 15
    //  分数只做参考，问题清单才是给玩家看的重点。
    // =====================================================================

    public class ForeignScoreItem
    {
        public string Name = "";
        public int Got;
        public int Max;
        public string Note = "";
        public string Text { get { return Name + "  " + Got + "/" + Max + (Note.Length > 0 ? "  " + Note : ""); } }
    }

    public class ForeignScore
    {
        public int Total;
        public string Grade = "";
        public List<ForeignScoreItem> Items = new List<ForeignScoreItem>();
        public List<string> Issues = new List<string>();
        public List<string> Goods = new List<string>();

        public static ForeignScore Evaluate(ForeignLayout lay, bool bodyUsable, string currentVersion)
        {
            ForeignScore fs = new ForeignScore();
            if (lay == null) { fs.Grade = L.T("无法评分"); return fs; }

            // 1) 模组结构 40：有 Mods 15，About 覆盖率 25
            int a = 0;
            string aNote = "";
            if (!string.IsNullOrEmpty(lay.ModsPrefix))
            {
                a += 15;
                aNote = L.T("模组 ") + lay.ModDirs + L.T(" 个");
                int dirs = lay.ModDirs <= 0 ? lay.AboutCount : lay.ModDirs;
                double cover = dirs <= 0 ? 0 : (double)lay.AboutCount / dirs;
                if (cover >= 0.9) { a += 25; aNote += L.T("，资料齐全"); }
                else if (cover >= 0.7) { a += 15; aNote += L.T("，资料基本齐"); }
                else if (cover >= 0.4) { a += 8; aNote += L.T("，部分缺 About"); }
                else { aNote += L.T("，About 缺失严重"); }
            }
            else aNote = L.T("没有找到 Mods");
            fs.Items.Add(Item(L.T("模组结构"), a, 40, aNote));

            // 2) 游戏本体 20：包内自带 20 / 本机可复用 15
            int b = lay.HasGameBody ? 20 : (bodyUsable ? 15 : 0);
            fs.Items.Add(Item(L.T("游戏本体"), b, 20,
                lay.HasGameBody ? L.T("包内自带") : (bodyUsable ? L.T("没有，用本机的") : L.T("包里和本机都没有"))));

            // 3) 排序 25
            int c = 0;
            string cNote;
            if (!string.IsNullOrEmpty(lay.ConfigEntry)) { c = 25; cNote = L.T("包内有 ModsConfig.xml"); }
            else if (!string.IsNullOrEmpty(lay.SortEntry)) { c = 20; cNote = L.T("包内有排序表，可反推"); }
            else { c = 8; cNote = L.T("没有排序，按 packageId 生成"); }
            fs.Items.Add(Item(L.T("排序结构"), c, 25, cNote));

            // 4) 卫生与可维护 15
            int d = 15;
            string dNote = L.T("干净");
            if (lay.ExeCount > 0) { d -= 6; dNote = L.T("含 ") + lay.ExeCount + L.T(" 个 exe 残留"); }
            if (lay.SourceCount > 0) { d -= 4; dNote += (dNote.Length > 0 ? L.T("；") : "") + L.T("含源码/编译残留"); }
            if (lay.PidCount == 0 && lay.ModDirs > 0) { d -= 2; dNote += L.T("；没有工坊 ID"); }
            if (d < 0) d = 0;
            fs.Items.Add(Item(L.T("整洁度"), d, 15, dNote));

            fs.Total = a + b + c + d;
            if (fs.Total >= 85) fs.Grade = L.T("优秀");
            else if (fs.Total >= 70) fs.Grade = L.T("良好");
            else if (fs.Total >= 55) fs.Grade = L.T("可用");
            else if (fs.Total >= 40) fs.Grade = L.T("勉强");
            else fs.Grade = L.T("不建议");

            // 亮点
            if (lay.HasGameBody) fs.Goods.Add(L.T("包内自带完整游戏本体，解压即可玩"));
            if (!string.IsNullOrEmpty(lay.ConfigEntry)) fs.Goods.Add(L.T("作者留了 ModsConfig.xml，排序可以直接沿用"));
            else if (!string.IsNullOrEmpty(lay.SortEntry)) fs.Goods.Add(L.T("作者留了排序表（") + Path.GetFileName(lay.SortEntry) + L.T("），能反推出作者用的顺序"));
            if (lay.AboutCount >= 100) fs.Goods.Add(L.T("模组数量 ") + lay.AboutCount + L.T(" 个，内容量大"));

            // 问题清单
            if (string.IsNullOrEmpty(lay.ConfigEntry) && string.IsNullOrEmpty(lay.SortEntry))
                fs.Issues.Add(L.T("没有任何排序文件：首次进游戏可能红字或加载顺序不对，进游戏前建议在「排序选择」里过一遍"));
            if (lay.AboutCount < lay.ModDirs)
                fs.Issues.Add(L.T("有 ") + (lay.ModDirs - lay.AboutCount) + L.T(" 个目录没有 About 资料，可能不是模组或本身残缺，会被跳过"));
            if (lay.ExeCount > 0)
                fs.Issues.Add(L.T("包里带 ") + lay.ExeCount + L.T(" 个 exe（多为作者打包残留），杀毒软件可能误报，删掉不影响游戏"));
            if (lay.SourceCount > 0)
                fs.Issues.Add(L.T("含 Source 源码目录 ") + lay.SourceCount + L.T(" 条，属于开发残留，会白占空间"));
            if (lay.PidCount == 0 && lay.ModDirs > 0)
                fs.Issues.Add(L.T("模组都没有工坊 ID：这个包没法用 steamcmd 单独更新，升级只能整包重下"));
            if (!string.IsNullOrEmpty(currentVersion) && !string.IsNullOrEmpty(lay.VersionGuess)
                && currentVersion.IndexOf(lay.VersionGuess, StringComparison.Ordinal) < 0)
                fs.Issues.Add(L.T("包是 ") + lay.VersionGuess + L.T(" 版，和你现在的 ") + currentVersion + L.T(" 不一样，配置不要混用"));
            if (lay.Bytes > 15L * 1024 * 1024 * 1024)
                fs.Issues.Add(L.T("压缩包超过 15GB：解压会再占一份空间，注意盘符剩余容量"));
            if (lay.ModDirs > 400)
                fs.Issues.Add(L.T("模组 ") + lay.ModDirs + L.T(" 个：首次进游戏会很慢，耐心等"));
            if (string.IsNullOrEmpty(lay.SevenZip))
                fs.Issues.Add(L.T("没装 7-Zip：中文文件名会乱码，这种包必须用它解"));
            return fs;
        }

        private static ForeignScoreItem Item(string name, int got, int max, string note)
        {
            ForeignScoreItem it = new ForeignScoreItem();
            it.Name = name;
            it.Got = got;
            it.Max = max;
            it.Note = note == null ? "" : note;
            return it;
        }

        public string Summary()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(L.T("完整性评分：") + Total + L.T(" / 100（") + Grade + L.T("）"));
            for (int i = 0; i < Items.Count; i++) sb.AppendLine("  · " + Items[i].Text);
            return sb.ToString();
        }
    }
}
