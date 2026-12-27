using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Threading;
using Microsoft.Win32;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Zogos
{
    public class WorkshopItem
    {
        public string Id;
        public string Title;
        public string Description;
        public string PreviewUrl;
        public int Subscriptions;
        public string ItemType = "mod";
        public List<string> Tags = new List<string>();
        public string Url { get { return "https://steamcommunity.com/sharedfiles/filedetails/?id=" + Id; } }
    }

    public static class WorkshopClient
    {
        public const string RimWorldAppId = "294100";

        public static List<WorkshopItem> Search(string query, out string err)
        {
            return Search(query, "", false, out err);
        }

        public static List<WorkshopItem> Search(string query, string version, bool collections, out string err)
        {
            List<WorkshopItem> list = new List<WorkshopItem>();
            err = null;
            try
            {
                string section = collections ? "collections" : "readytouseitems";
                string url;
                if (string.IsNullOrEmpty(query))
                {
                    // 关键词为空 = 看最近热门（工坊首页 tab，不需要搜索词）
                    url = "https://steamcommunity.com/workshop/browse/?appid=" + RimWorldAppId
                        + "&browsesort=trend&section=" + section + "&days=7&p=1";
                }
                else
                {
                    url = "https://steamcommunity.com/workshop/browse/?appid=" + RimWorldAppId
                        + "&searchtext=" + Uri.EscapeDataString(query)
                        + "&browsesort=textsearch&section=" + section + "&actualsort=textsearch&p=1";
                }
                if (!string.IsNullOrEmpty(version)) url += "&requiredtags%5B%5D=" + Uri.EscapeDataString(version);
                string html = Get(url, out err);
                if (html == null) return list;
                list = ParseHtml(html, out err);
                for (int i = 0; i < list.Count; i++) list[i].ItemType = collections ? "collection" : "mod";
                return list;
            }
            catch (Exception ex) { err = ex.Message; return list; }
        }

        public static List<WorkshopItem> ParseHtml(string html, out string err)
        {
            List<WorkshopItem> list = new List<WorkshopItem>();
            err = null;
            if (string.IsNullOrEmpty(html)) { err = L.T("页面是空的"); return list; }
            try
            {
                // Steam 把结果 JSON 塞在 JS 字符串里，先还原转义引号
                html = html.Replace("\\\"", "\"").Replace("\\\\", "\\");
                MatchCollection ids = Regex.Matches(html, "\"publishedfileid\":\"(\\d+)\"");
                HashSet<string> seen = new HashSet<string>();
                for (int i = 0; i < ids.Count; i++)
                {
                    int start = ids[i].Index;
                    int end = (i + 1 < ids.Count) ? ids[i + 1].Index : Math.Min(html.Length, start + 20000);
                    string chunk = html.Substring(start, Math.Max(0, end - start));
                    string id = ids[i].Groups[1].Value;
                    if (!seen.Add(id)) continue;
                    string title = ExtractJsonString(chunk, "title");
                    if (string.IsNullOrEmpty(title)) continue;
                    WorkshopItem item = new WorkshopItem();
                    item.Id = id;
                    item.Title = WebUtility.HtmlDecode(Unescape(title));
                    item.Description = WebUtility.HtmlDecode(Unescape(ExtractJsonString(chunk, "short_description")));
                    item.PreviewUrl = ExtractJsonString(chunk, "preview_url");
                    Match tags = Regex.Match(chunk, "\"tags\":\\[(.*?)\\]", RegexOptions.Singleline);
                    if (tags.Success)
                    {
                        MatchCollection tagMatches = Regex.Matches(tags.Groups[1].Value, "\"tag\":\"((?:\\.|[^\"])*)\"");
                        for (int ti = 0; ti < tagMatches.Count; ti++) item.Tags.Add(Unescape(tagMatches[ti].Groups[1].Value));
                    }
                    Match subs = Regex.Match(chunk, "\"subscriptions\":(\\d+)");
                    if (subs.Success) { int n; int.TryParse(subs.Groups[1].Value, out n); item.Subscriptions = n; }
                    list.Add(item);
                    if (list.Count >= 30) break;
                }
                if (list.Count == 0) err = L.T("搜索页打开了，但没有解析到模组。Steam 页面结构可能变了。");
            }
            catch (Exception ex) { err = ex.Message; }
            return list;
        }

        public static string TranslateQuery(Settings st, string text, out bool usedAi, out string err)
        {
            usedAi = false;
            err = null;
            if (string.IsNullOrEmpty(text)) return "";
            text = text.Trim();
            if (!HasChinese(text)) return text;
            if (st == null || string.IsNullOrEmpty(st.ApiBase) || string.IsNullOrEmpty(st.ApiModel))
            {
                err = L.T("未配置苏苏 AI，已用本地词典翻译");
                return LocalTranslate(text);
            }
            try
            {
                string system = L.T("你是 RimWorld 创意工坊搜索关键词翻译器。把用户的中文需求翻译成适合 Steam 创意工坊搜索的英文关键词。")
                    + L.T("只输出英文关键词，不要解释，不要加引号，不要输出中文。保留模组专有名词。");
                string user = L.T("翻译成英文搜索关键词：") + text;
                string res = AiClient.Chat(st.ApiBase, st.ApiKey, st.ApiModel, system, user, 30000, out err);
                if (string.IsNullOrEmpty(res))
                {
                    err = L.T("AI 翻译失败：") + (err == null ? L.T("没有返回内容") : err) + L.T("；已用本地词典");
                    return LocalTranslate(text);
                }
                res = CleanTranslation(res);
                if (res.Length == 0) { err = L.T("AI 翻译结果为空，已用本地词典"); return LocalTranslate(text); }
                usedAi = true;
                return res;
            }
            catch (Exception ex)
            {
                err = L.T("AI 翻译失败：") + ex.Message + L.T("；已用本地词典");
                return LocalTranslate(text);
            }
        }

        public static string LocalTranslate(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string s = text;
            string[,] map = new string[,] {
                {L.T("鼠族"), "ratkin"}, {L.T("老鼠"), "rat"}, {L.T("鼠鼠"), "rat"}, {L.T("鼠"), "rat"}, {L.T("脸部动画"), "facial animation"}, {L.T("面部动画"), "facial animation"}, {L.T("动画"), "animation"},
                {L.T("种族"), "race"}, {L.T("派系"), "faction"}, {L.T("武器"), "weapon"}, {L.T("装备"), "equipment"},
                {L.T("服装"), "apparel"}, {L.T("医疗"), "medical"}, {L.T("动物"), "animal"}, {L.T("基因"), "gene"},
                {L.T("机械族"), "mech"}, {L.T("机械"), "mech"}, {L.T("家具"), "furniture"}, {L.T("存储"), "storage"},
                {L.T("电力"), "power"}, {L.T("农业"), "farming"}, {L.T("食物"), "food"}, {L.T("烹饪"), "cooking"},
                {L.T("战斗"), "combat"}, {L.T("界面"), "UI"}, {L.T("汉化"), "Chinese translation"}, {L.T("中文"), "Chinese"},
                {L.T("兼容"), "compatibility"}, {L.T("补丁"), "patch"}, {L.T("框架"), "framework"}, {L.T("前置"), "library"},
                {L.T("美化"), "retexture"}, {L.T("头发"), "hair"}, {L.T("建筑"), "building"}, {L.T("地形"), "terrain"},
                {L.T("载具"), "vehicle"}, {L.T("太空"), "space"}, {L.T("飞船"), "ship"}, {L.T("吸血鬼"), "vampire"},
                {L.T("魔法"), "magic"}, {L.T("赛博"), "cyber"}, {L.T("中世纪"), "medieval"}, {L.T("边缘世界"), "RimWorld"}
            };
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < map.GetLength(0); i++)
            {
                if (s.IndexOf(map[i, 0], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    string term = map[i, 1];
                    if (sb.ToString().IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        if (sb.Length > 0) sb.Append(" ");
                        sb.Append(term);
                    }
                }
            }
            if (sb.Length > 0)
            {
                MatchCollection en = Regex.Matches(s, "[A-Za-z][A-Za-z0-9_\\-]{2,}");
                for (int i = 0; i < en.Count; i++)
                {
                    string w = en[i].Value;
                    if (sb.ToString().IndexOf(w, StringComparison.OrdinalIgnoreCase) < 0) sb.Append(" ").Append(w);
                }
                return sb.ToString().Trim();
            }
            return s;
        }

        public static string FindWorkshopContentDir()
        {
            List<string> roots = new List<string>();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey("Software\\Valve\\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("SteamPath");
                        if (v != null) roots.Add(Path.Combine(v.ToString().Replace('/', '\\'), "steamapps"));
                    }
                }
            }
            catch { }
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey("SOFTWARE\\WOW6432Node\\Valve\\Steam"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("InstallPath");
                        if (v != null) roots.Add(Path.Combine(v.ToString().Replace('/', '\\'), "steamapps"));
                    }
                }
            }
            catch { }
            roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam", "steamapps"));
            roots.Add(Path.Combine("D:\\Steam", "steamapps"));
            roots.Add(Path.Combine("D:\\steam", "steamapps"));
            // 内置 steamcmd 自己下载到的地方（没装 Steam 客户端也能用）
            try { roots.Add(Path.Combine(SteamCmdInstall.RootDir(), "steamapps")); } catch { }

            // ★ 追加：主库之外的分库。RimWorld 常常装在 D:/E: 的 SteamLibrary 里，
            //   只看 SteamPath 会漏掉，玩家就会看到「没有找到 Steam 创意工坊下载目录」。
            int baseCount = roots.Count;
            for (int i = 0; i < baseCount; i++)
            {
                string vdf = Path.Combine(Path.GetDirectoryName(roots[i]) ?? "", "steamapps", "libraryfolders.vdf");
                if (!File.Exists(vdf)) vdf = Path.Combine(roots[i], "libraryfolders.vdf");
                if (!File.Exists(vdf)) continue;
                try
                {
                    string txt = File.ReadAllText(vdf);
                    MatchCollection ms = Regex.Matches(txt, "\"path\"\\s+\"([^\"]+)\"");
                    for (int j = 0; j < ms.Count; j++)
                    {
                        string lib = ms[j].Groups[1].Value.Replace("\\\\", "\\").Replace('/', '\\');
                        if (lib.Length > 0) roots.Add(Path.Combine(lib, "steamapps"));
                    }
                }
                catch { }
            }

            for (int i = 0; i < roots.Count; i++)
            {
                string p = Path.Combine(Path.Combine(Path.Combine(roots[i], "workshop"), "content"), RimWorldAppId);
                if (Directory.Exists(p)) return p;
            }

            // ★ 最后兜底：各盘根目录直接扫一遍（Steam 装在非常规位置、注册表被清理过都能救）
            try
            {
                DriveInfo[] ds = DriveInfo.GetDrives();
                for (int i = 0; i < ds.Length; i++)
                {
                    try
                    {
                        DriveType t = ds[i].DriveType;
                        if (t != DriveType.Fixed && t != DriveType.Removable) continue;
                        string p = Path.Combine(Path.Combine(Path.Combine(Path.Combine(ds[i].RootDirectory.FullName,
                            "steamapps"), "workshop"), "content"), RimWorldAppId);
                        if (Directory.Exists(p)) return p;
                    }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        public static bool DownloadToPack(PackContext ctx, string id, bool collection, out string dests, out string err)
        {
            return DownloadToPack(ctx, id, collection, true, out dests, out err);
        }

        public static bool DownloadToPack(PackContext ctx, string id, bool collection, bool allowSteamCmd,
            out string dests, out string err)
        {
            dests = null;
            err = null;
            if (ctx == null || string.IsNullOrEmpty(ctx.ModsDir)) { err = L.T("没有找到整合包 Mods 目录"); return false; }
            string root = FindWorkshopContentDir();
            if (string.IsNullOrEmpty(root))
            {
                // 没装 Steam 客户端、或工坊目录既不在主库也不在 libraryfolders 里列出的分库：
                // 就地用内置 steamcmd 匿名下载，别让玩家只看到一行红字。
                if (allowSteamCmd)
                {
                    string cerr;
                    string dir = SteamCmdDirect(id, out cerr);
                    if (dir != null)
                    {
                        dests = CopyDownloaded(ctx, new List<string>(new string[] { dir }), null);
                        Log.Info(L.T("创意工坊下载完成（steamcmd 兜底）：") + dests);
                        ResolveDepsFor(null, ctx, dests, null);
                        return true;
                    }
                    err = L.T("没有找到 Steam 创意工坊下载目录（steamapps\\workshop\\content\\294100），内置 steamcmd 也没成功：")
                        + (string.IsNullOrEmpty(cerr) ? L.T("未知原因") : cerr);
                    return false;
                }
                err = L.T("没有找到 Steam 创意工坊下载目录（steamapps\\workshop\\content\\294100）。"
                    + "没装 Steam 客户端的机器，请在【设置】里把 steamcmd 路径指定好，或改用内置 steamcmd 下载。");
                return false;
            }
            HashSet<string> before = SnapshotDirs(root);
            string dummy;
            if (!OpenSteamDownload(id, out dummy)) { err = dummy; return false; }
            DateTime end = DateTime.Now.AddMinutes(4);
            List<string> copied = new List<string>();
            while (DateTime.Now < end)
            {
                Thread.Sleep(2000);
                List<string> candidates = new List<string>();
                if (!collection)
                {
                    string one = Path.Combine(root, id);
                    if (Directory.Exists(one)) candidates.Add(one);
                }
                else
                {
                    string[] dirs = Directory.GetDirectories(root);
                    for (int i = 0; i < dirs.Length; i++) if (!before.Contains(Path.GetFileName(dirs[i]))) candidates.Add(dirs[i]);
                }
                for (int i = 0; i < candidates.Count; i++)
                {
                    string src = candidates[i];
                    if (!File.Exists(Path.Combine(Path.Combine(src, "About"), "About.xml"))) continue;
                    string dest = Path.Combine(ctx.ModsDir, Path.GetFileName(src));
                    if (Directory.Exists(dest)) { try { FileOps.ClearDir(dest, null); } catch { } }
                    List<string> errs = new List<string>();
                    FileOps.CopyTree(src, dest, errs, false);
                    copied.Add(dest);
                }
                if (copied.Count > 0)
                {
                    if (collection) Thread.Sleep(4000);
                    dests = string.Join("\r\n", copied.ToArray());
                    Log.Info(L.T("创意工坊下载完成并复制到 Mods：") + dests);
                    ResolveDepsFor(null, ctx, dests, null);
                    return true;
                }
            }
            err = L.T("Steam 下载超时，或该合集没有可复制的模组。请确认 Steam 已登录并完成订阅。");
            return false;
        }

        /// <summary>直接用内置 steamcmd 匿名下载一个条目，成功返回内容目录；不依赖 Steam 客户端。</summary>
        private static string SteamCmdDirect(string id, out string err)
        {
            err = null;
            try
            {
                string sc = SteamCmd.Find(null);
                if (string.IsNullOrEmpty(sc))
                {
                    string ierr;
                    if (SteamCmdInstall.Ensure(null, 300, out ierr)) sc = SteamCmd.Find(null);
                    else { err = L.T("steamcmd 释放/下载失败：") + ierr; return null; }
                }
                if (string.IsNullOrEmpty(sc)) { err = L.T("steamcmd 不可用"); return null; }
                string log;
                string e2;
                string dir = SteamCmd.DownloadItem(sc, id, 600, out log, out e2);
                if (dir == null) err = e2;
                return dir;
            }
            catch (Exception ex) { err = ex.Message; return null; }
        }

        /// <summary>
        /// 按 id 下载工坊内容：优先用内置 steamcmd（不需要 Steam 客户端、不需要登录、不走梯子），
        /// 这条路失败再回落「steam:// 协议 + 等客户端下完」的老路。
        /// collection=true 时先用 Web API 展开合集，再逐个 id 下载。
        /// </summary>
        public static bool DownloadById(Settings st, PackContext ctx, string id, bool collection,
            Action<string> progress, out string dests, out string err)
        {
            dests = null;
            err = null;
            if (string.IsNullOrEmpty(id) || !ModCatalog.IsDigits(id))
            {
                err = L.T("工坊 id 不合法：") + id;
                return false;
            }

            string sc = EnsureSteamCmd(st, progress);
            StringBuilder errs = new StringBuilder();
            if (!string.IsNullOrEmpty(sc))
            {
                List<string> ids = new List<string>();
                if (collection)
                {
                    string ce;
                    List<string> kids = WorkshopWebApi.GetCollectionChildren(id, out ce);
                    if (kids.Count == 0)
                    {
                        if (progress != null)
                            progress(L.T("合集没展开出子项（") + (ce == null ? L.T("可能不是合集") : ce) + L.T("），按单个条目下载。"));
                        ids.Add(id);
                    }
                    else
                    {
                        if (progress != null) progress(L.T("合集里有 ") + kids.Count + L.T(" 个条目，逐个下载…"));
                        ids.AddRange(kids.ToArray());
                    }
                }
                else ids.Add(id);

                List<string> dirs = new List<string>();
                for (int i = 0; i < ids.Count; i++)
                {
                    string log;
                    string e2;
                    if (progress != null) progress(L.T("steamcmd 下载 ") + (i + 1) + "/" + ids.Count + L.T("：") + ids[i]);
                    string dir = SteamCmd.DownloadItem(sc, ids[i], 600, out log, out e2);
                    if (dir != null) dirs.Add(dir);
                    else errs.Append(ids[i]).Append(": ").Append(e2 == null ? L.T("失败") : e2).Append('\n');
                }
                if (dirs.Count > 0)
                {
                    dests = CopyDownloaded(ctx, dirs, progress);
                    err = errs.Length > 0 ? errs.ToString().Trim() : null;
                    Log.Info(L.T("工坊下载完成（steamcmd）：") + dests);
                    ResolveDepsFor(st, ctx, dests, progress);
                    return true;
                }
                if (progress != null) progress(L.T("steamcmd 没成功，改用 Steam 客户端协议…"));
            }

            if (ctx != null)
            {
                // 上面 steamcmd 已经试过了，这里别再试第二次（每条要等 10 分钟）
                bool ok2 = DownloadToPack(ctx, id, collection, false, out dests, out err);
                if (!ok2 && errs.Length > 0)
                    err = L.T("steamcmd：") + errs.ToString().Trim() + "\r\n" + err;
                return ok2;
            }
            bool ok = OpenSteamDownload(id, out err);
            if (ok) dests = id;
            return ok;
        }

        private static string EnsureSteamCmd(Settings st, Action<string> progress)
        {
            string sc = SteamCmd.Find(st);
            if (!string.IsNullOrEmpty(sc)) return sc;
            string ierr;
            if (progress != null) progress(L.T("第一次使用，正在释放内置 steamcmd…"));
            if (SteamCmdInstall.Ensure(progress, 300, out ierr)) return SteamCmd.Find(st);
            if (progress != null) progress(L.T("内置 steamcmd 不可用：") + ierr);
            return "";
        }

        /// <summary>把 steamcmd 下到 steamapps\workshop\content 的目录复制进整合包 Mods。</summary>
        private static string CopyDownloaded(PackContext ctx, List<string> dirs, Action<string> progress)
        {
            List<string> copied = new List<string>();
            if (ctx == null || string.IsNullOrEmpty(ctx.ModsDir)) return string.Join("\r\n", dirs.ToArray());
            for (int i = 0; i < dirs.Count; i++)
            {
                string dst;
                string e;
                string leaf = Path.GetFileName(dirs[i].TrimEnd('\\', '/'));
                if (WorkshopSync.CopyItemToMods(dirs[i], leaf, ctx.ModsDir, out dst, out e)) copied.Add(dst);
                else if (progress != null) progress(L.T("复制到 Mods 失败：") + e);
            }
            return copied.Count > 0 ? string.Join("\r\n", copied.ToArray()) : string.Join("\r\n", dirs.ToArray());
        }

        private static HashSet<string> SnapshotDirs(string root)
        {
            HashSet<string> set = new HashSet<string>();
            try { string[] dirs = Directory.GetDirectories(root); for (int i = 0; i < dirs.Length; i++) set.Add(Path.GetFileName(dirs[i])); } catch { }
            return set;
        }

        // =================================================================
        //  前置模组：下完一个模组，把它 About.xml 里声明的硬前置一并装进 Mods
        // =================================================================

        /// <summary>最近一次下载连带补装的前置摘要，给界面显示用。</summary>
        public static string LastDependencyReport = "";

        public class ModDep
        {
            public string PackageId = "";
            public string WorkshopUrl = "";
            public string DisplayName = "";
        }

        /// <summary>
        /// 只读 modDependencies（硬前置）。loadAfter / loadBefore / forceLoadAfter 只是排序提示，
        /// 不是"没它就报错"的依赖，绝不能当依赖去下，否则会把半个工坊拖下来。
        /// </summary>
        public static List<ModDep> ReadDependencies(string modDir)
        {
            List<ModDep> list = new List<ModDep>();
            try
            {
                string root = ModCatalog.FindModRoot(modDir);
                if (root == null) root = modDir;
                string about = Path.Combine(Path.Combine(root, "About"), "About.xml");
                if (!File.Exists(about)) return list;

                XmlDocument doc = new XmlDocument();
                try { doc.Load(about); }
                catch { return list; }   // 有裸 & 的 About.xml 整份解析失败，宁可少装也不要装错

                XmlNodeList nodes = doc.SelectNodes("//modDependencies/li");
                if (nodes == null) return list;
                for (int i = 0; i < nodes.Count; i++)
                {
                    XmlNode li = nodes[i];
                    ModDep d = new ModDep();
                    XmlNode pid = li.SelectSingleNode("packageId");
                    if (pid != null) d.PackageId = pid.InnerText.Trim();
                    XmlNode url = li.SelectSingleNode("steamWorkshopUrl");
                    if (url != null) d.WorkshopUrl = url.InnerText.Trim();
                    XmlNode nm = li.SelectSingleNode("displayName");
                    if (nm != null) d.DisplayName = nm.InnerText.Trim();
                    if (d.PackageId.Length > 0 || d.WorkshopUrl.Length > 0) list.Add(d);
                }
            }
            catch { }
            return list;
        }

        /// <summary>从工坊链接里抠 id（sharedfiles/filedetails/?id=123456）。</summary>
        public static string WorkshopIdOf(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            Match m = Regex.Match(url, "id=(\\d{5,})");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string DepLabel(ModDep d)
        {
            if (!string.IsNullOrEmpty(d.DisplayName)) return d.DisplayName;
            if (!string.IsNullOrEmpty(d.PackageId)) return d.PackageId;
            return d.WorkshopUrl;
        }

        /// <summary>
        /// 给刚装好的模组补前置。来源优先级：About.xml 的 steamWorkshopUrl → 本地 packageId↔id 索引 → 放弃并汇报。
        /// maxDepth 限制向下追的层数（常见是 2～3 层），防止互引成环。
        /// 已经在 Mods 里的前置一律跳过，不会重复下载。
        /// </summary>
        public static int InstallMissingDependencies(Settings st, PackContext ctx, List<string> installedDirs,
            Action<string> progress, int maxDepth)
        {
            LastDependencyReport = "";
            if (ctx == null || string.IsNullOrEmpty(ctx.ModsDir) || !Directory.Exists(ctx.ModsDir)) return 0;
            if (installedDirs == null || installedDirs.Count == 0) return 0;

            HashSet<string> have = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<ModEntry> local = ModCatalog.ScanRoot(ctx.ModsDir, false);
            ModIdIndex.AddRange(local);
            for (int i = 0; i < local.Count; i++)
                if (!string.IsNullOrEmpty(local[i].PackageId)) have.Add(local[i].PackageId);

            List<string> installed = new List<string>();
            List<string> unresolved = new List<string>();
            List<ModDep> frontier = new List<ModDep>();
            for (int i = 0; i < installedDirs.Count; i++) frontier.AddRange(ReadDependencies(installedDirs[i]));

            string sc = null;
            for (int depth = 0; depth < maxDepth && frontier.Count > 0; depth++)
            {
                List<ModDep> next = new List<ModDep>();
                for (int i = 0; i < frontier.Count; i++)
                {
                    ModDep d = frontier[i];
                    if (d.PackageId.Length > 0 && have.Contains(d.PackageId)) continue;

                    string id = WorkshopIdOf(d.WorkshopUrl);
                    if (id.Length == 0 && d.PackageId.Length > 0) id = ModIdIndex.PublishedOf(d.PackageId);
                    if (id.Length == 0)
                    {
                        if (!unresolved.Contains(DepLabel(d))) unresolved.Add(DepLabel(d));
                        continue;
                    }

                    if (sc == null) sc = EnsureSteamCmd(st, progress);
                    if (string.IsNullOrEmpty(sc))
                    {
                        if (!unresolved.Contains(DepLabel(d))) unresolved.Add(DepLabel(d));
                        continue;
                    }

                    if (progress != null) progress(L.T("补装前置：") + DepLabel(d) + "（" + id + "）");
                    string log;
                    string e2;
                    string dir = SteamCmd.DownloadItem(sc, id, 600, out log, out e2);
                    if (dir == null)
                    {
                        if (!unresolved.Contains(DepLabel(d))) unresolved.Add(DepLabel(d));
                        continue;
                    }

                    string dst;
                    string ce;
                    string leaf = Path.GetFileName(dir.TrimEnd('\\', '/'));
                    if (!WorkshopSync.CopyItemToMods(dir, leaf, ctx.ModsDir, out dst, out ce))
                    {
                        if (!unresolved.Contains(DepLabel(d))) unresolved.Add(DepLabel(d));
                        continue;
                    }

                    installed.Add(DepLabel(d));
                    if (d.PackageId.Length > 0) have.Add(d.PackageId);
                    else
                    {
                        string got = ModCatalog.ReadPackageId(Path.Combine(Path.Combine(dst, "About"), "About.xml"));
                        if (!string.IsNullOrEmpty(got)) have.Add(got);
                    }
                    next.AddRange(ReadDependencies(dst));
                }
                frontier = next;
            }

            if (installed.Count > 0)
                LastDependencyReport = L.T("已补装前置 ") + installed.Count + L.T(" 个：") + string.Join("、", installed.ToArray());
            if (unresolved.Count > 0)
                LastDependencyReport = (LastDependencyReport.Length > 0 ? LastDependencyReport + "；" : "")
                    + L.T("有 ") + unresolved.Count + L.T(" 个前置没找到工坊来源：") + string.Join("、", unresolved.ToArray());
            if (LastDependencyReport.Length > 0) Log.Info(LastDependencyReport);
            return installed.Count;
        }

        /// <summary>把 dests（多行路径）拆成列表，交给前置解析。</summary>
        private static void ResolveDepsFor(Settings st, PackContext ctx, string dests, Action<string> progress)
        {
            if (string.IsNullOrEmpty(dests)) return;
            try
            {
                List<string> dirs = new List<string>();
                string[] lines = dests.Split(new string[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < lines.Length; i++)
                {
                    string p = lines[i].Trim();
                    if (p.Length > 0 && Directory.Exists(p)) dirs.Add(p);
                }
                InstallMissingDependencies(st, ctx, dirs, progress, 3);
            }
            catch (Exception ex) { Log.Info(L.T("前置解析失败：") + ex.Message); }
        }

        public static bool OpenSteamDownload(string id, out string err)
        {
            err = null;
            if (string.IsNullOrEmpty(id)) { err = L.T("模组 id 是空的"); return false; }
            try
            {
                try { SteamHelp.EnsureRunning(); } catch { }
                Process.Start("steam://workshop_download_item/" + RimWorldAppId + "/" + id);
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        public static bool OpenPage(string id, out string err)
        {
            err = null;
            if (string.IsNullOrEmpty(id)) { err = L.T("模组 id 是空的"); return false; }
            try
            {
                Process.Start("https://steamcommunity.com/sharedfiles/filedetails/?id=" + id);
                return true;
            }
            catch (Exception ex)
            {
                err = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 自动选后端：配了 API Key 就走 api.steampowered.com（不需要梯子）；
        /// 没配或没结果，再退回网页抓取（需要梯子）。
        /// </summary>
        /// <summary>
        /// 完全离线的本地检索：只查本机已装的 Mods + 工坊缓存，不需要任何网络。
        /// 注意：搜索词可能是翻译出来的一串（例如 "Ratkin rat mouse"），
        /// 必须按词切分后「任一词命中即算」，整串当子串匹配会一条都搜不到。
        /// </summary>
        public static List<WorkshopItem> LocalSearch(string query, string modsDir, int max)
        {
            List<WorkshopItem> list = new List<WorkshopItem>();
            if (string.IsNullOrEmpty(query)) return list;

            char[] seps = new char[] { ' ', '\t', ',', ';', '|', '/', '\\', '，', '、', '+' };
            string[] raw = query.ToLowerInvariant().Split(seps, StringSplitOptions.RemoveEmptyEntries);
            List<string> tokens = new List<string>();
            for (int i = 0; i < raw.Length && tokens.Count < 8; i++)
            {
                string t = raw[i].Trim();
                if (t.Length >= 2 && !tokens.Contains(t)) tokens.Add(t);
            }
            if (tokens.Count == 0) return list;

            List<ModEntry> all = new List<ModEntry>();
            try { all.AddRange(ModCatalog.ScanRoot(modsDir, false)); } catch { }
            try { all.AddRange(ModCatalog.ScanRoot(FindWorkshopContentDir(), true)); } catch { }

            List<int> scores = new List<int>();
            List<ModEntry> hits = new List<ModEntry>();
            for (int i = 0; i < all.Count; i++)
            {
                ModEntry e = all[i];
                string nm = e.Name == null ? "" : e.Name.ToLowerInvariant();
                string pk = e.PackageId == null ? "" : e.PackageId.ToLowerInvariant();
                int score = 0;
                for (int k = 0; k < tokens.Count; k++)
                {
                    if (nm.IndexOf(tokens[k], StringComparison.Ordinal) >= 0) score += 3;
                    else if (pk.IndexOf(tokens[k], StringComparison.Ordinal) >= 0) score += 1;
                }
                if (score <= 0) continue;

                int pos = scores.Count;
                for (int k = 0; k < scores.Count; k++)
                {
                    if (score > scores[k]) { pos = k; break; }
                }
                scores.Insert(pos, score);
                hits.Insert(pos, e);
                if (hits.Count > max * 3)
                {
                    scores.RemoveAt(scores.Count - 1);
                    hits.RemoveAt(hits.Count - 1);
                }
            }

            for (int i = 0; i < hits.Count && list.Count < max; i++)
            {
                ModEntry e = hits[i];
                WorkshopItem it = new WorkshopItem();
                it.Id = e.PublishedId;
                it.Title = e.Name;
                string pub = string.IsNullOrEmpty(e.PublishedId) ? L.T("（无工坊id）") : e.PublishedId;
                it.Description = L.T("本地已装  id=") + pub + "   " + e.PackageId + "     " + e.Dir;
                it.ItemType = "local";
                list.Add(it);
            }
            return list;
        }

        public static List<WorkshopItem> SearchAuto(Settings st, string query, string version, bool collections,
            string modsDir, string originalQuery, out string err, out string backend, out int total)
        {
            err = null;
            backend = "";
            total = 0;
            Log.Info(L.T("创意工坊搜索：<") + query + L.T(">  版本=") + (string.IsNullOrEmpty(version) ? L.T("全部") : version)
                + L.T("  合集=") + (collections ? L.T("是") : L.T("否")) + "  APIKey=" + (WorkshopWebApi.HasKey(st) ? L.T("有") : L.T("无")));

            if (!collections && WorkshopWebApi.HasKey(st))
            {
                string e1;
                int t1;
                List<WorkshopItem> r1 = WorkshopWebApi.QueryFiles(st, query, version, 1, 30, out e1, out t1);
                Log.Info(L.T("  └ 官方接口：") + r1.Count + L.T(" 条") + (e1 == null ? "" : L.T("，错误：") + e1));
                if (r1.Count > 0) { backend = L.T("官方接口"); total = t1; return r1; }
                err = L.T("官方接口：") + (e1 == null ? L.T("没有结果") : e1);
            }

            string e2;
            List<WorkshopItem> r2 = Search(query, version, collections, out e2);
            Log.Info(L.T("  └ 网页抓取：") + r2.Count + L.T(" 条") + (e2 == null ? "" : L.T("，错误：") + e2));
            if (r2.Count > 0) { backend = L.T("工坊网页（自动加速）"); total = r2.Count; return r2; }
            if (string.IsNullOrEmpty(err)) err = e2;
            else err = err + L.T("；网页抓取：") + e2;

            // 注意：这里【不再】把「本地已装模组」混进搜索结果。
            // 用户要的是创意工坊上的模组，拿本地已装的去凑数会误导。
            // 本地检索能力保留在 LocalSearch()，供别的入口显式使用。
            Log.Warn(L.T("创意工坊搜索失败（官方接口无 key / 网页被屏蔽）：") + err);
            return r2;
        }

        private static string Get(string url, out string err)
        {
            // 直连 → 系统代理 → 内置 Steam++ 本地反代，三级回落
            string route;
            string html = SteamHttp.Get(url, 30000, out err, out route);
            if (html != null && html.Length > 32) Log.Info(L.T("工坊网页取到：") + route);
            return html;
        }

        private static string ExtractJsonString(string chunk, string key)
        {
            Match m = Regex.Match(chunk, "\"" + Regex.Escape(key) + "\":\"((?:\\\\.|[^\"])*)\"");
            return m.Success ? m.Groups[1].Value : "";
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            string uPrefix = "\\" + "u";
            s = Regex.Replace(s, Regex.Escape(uPrefix) + "([0-9a-fA-F]{4})", delegate(Match m)
            {
                return ((char)Convert.ToInt32(m.Groups[1].Value, 16)).ToString();
            });
            s = s.Replace("\\\"", "\"");
            s = s.Replace("\\n", "\n");
            s = s.Replace("\\r", "\r");
            s = s.Replace("\\t", "\t");
            s = s.Replace("\\\\", "\\");
            return s;
        }

        private static bool HasChinese(string s)
        {
            for (int i = 0; i < s.Length; i++)
                if (s[i] >= 0x4E00 && s[i] <= 0x9FFF) return true;
            return false;
        }

        private static string CleanTranslation(string res)
        {
            if (res == null) return "";
            string[] lines = res.Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim().Trim('"').Trim();
                line = line.Replace("'", "").Trim();
                if (line.Length == 0) continue;
                int colon = line.LastIndexOf(':');
                if (colon >= 0 && colon + 1 < line.Length) line = line.Substring(colon + 1).Trim();
                if (Regex.IsMatch(line, "[A-Za-z]")) return line;
            }
            return res.Trim();
        }
    }
}
