# Astra 5.1A 年度版 · 项目交接文档

> 交接对象：下一位接手的工程师 / 接手 AI。
> 写于 2026-12-24 23:xx，对应源码快照与 `G:\ZOGOS_Delivery` 下的四个产物同一版本。
> 旧文档 `项目交接文档.md`（v1.7.0，2026-12-01，只讲 Steam++ 内置那一轮）**已过时**，保留仅作历史参考。

---

## 0. 三十秒摘要

这是 **RimWorld 整合包一键启动器**（Windows / WinForms / .NET Framework 4.0 手写 csc 构建）。玩家的操作只有三步：选排序 → 点「缘神启动」→ 玩。启动器负责把 173 个模组的排序写进 `ModsConfig.xml`、把配置指向整合包内的 `UserData`、拉起游戏，并附带工坊浏览、模组诊断、整合包导出导入、运行监测、创意工坊加速（内置 Steam++ + steamcmd）、模组管理器（内置 RimCrow）等外围能力。

- 版本：`Log.Version = "5.1A"`，界面显示 `Log.VersionName = "5.1A 年度版"`
- 窗口标题：`Edition.TitleNormal` / `TitleSponsor`
- 构建戳：`SteamBundle.BuildStamp = "2026-12-24 5.1A"`
- 产物包名：`Astra5.1A年度版`（`Setup.cs` 里 `SetupForm.AppName`）

**接手第一件事**：读第 4 章（构建）跑一次编译，确认能出包；再读第 7 章（本轮改动）了解最近动了什么。

---

## 1. 交付物与运行环境

### 1.1 四个产物（`G:\ZOGOS_Delivery\`）

| 文件 | 体积 | 说明 |
|---|---|---|
| `Astra5.1A年度版.exe` | 81.8 MB | 免安装 · 普通版 |
| `Astra5.1A年度版_赞助版.exe` | 81.8 MB | 免安装 · 赞助版（多第 05 页「外观」，四档配色 + 背景/视频透明度） |
| `Astra5.1A年度版_安装包_普通版.exe` | 241.7 MB | 安装包，内嵌启动器 + cli + ffmpeg + Steam++ + steamcmd + RimCrow |
| `Astra5.1A年度版_安装包_赞助版.exe` | 241.7 MB | 同上，装出来是赞助版 |

其它：`G:\ZOGOS_Delivery\管理员工具\zogos-cli.exe`（命令行外壳）、`G:\ZOGOS_Delivery\使用说明.txt`。

### 1.2 安装后的实际落点

| 东西 | 路径 |
|---|---|
| 安装目录（默认） | `%LOCALAPPDATA%\ZOGOS创世神启动器\` |
| 主程序 | `安装目录\Astra5.1A年度版.exe` |
| 桌面/开始菜单快捷方式 | 同名 `Astra5.1A年度版.lnk` |
| 内置加速器 | `安装目录\tools\steam\Steam++\Steam++.exe` |
| steamcmd 引导包 | `安装目录\tools\steam\steamcmd.zip` |
| 模组管理器 | `安装目录\RimCrow\RimCrow.exe`（解出来是 `RimCrow\` 子目录，即 `安装目录\RimCrow\RimCrow.exe`） |
| 视频组件 | `安装目录\tools\ffmpeg.exe` |

### 1.3 用户侧数据（不在安装目录里）

| 东西 | 路径 |
|---|---|
| 设置文件 | `%LOCALAPPDATA%\ZOGOS创世神启动器\settings.ini` |
| 启动器日志 | `%LOCALAPPDATA%\ZOGOS创世神启动器\ZOGOS启动器日志.txt` |
| 密钥 | 同目录（`KeyGate` / `Gate` 负责落盘与校验） |
| 运行监测诊断导出 | `<整合包根>\ZOGOS_诊断\运行监测_{live|exit|crash}_YYYYMMDD_HHMMSS.csv` |
| 游戏日志（读的） | `%USERPROFILE%\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios\Logs\Player.log` |

### 1.4 环境事实（别当成一般项目）

- 目标框架 **.NET Framework 4.0**（不是 .NET Core / 6 / 8）。
- **没有 `.csproj` / `.sln`**，工程就是一堆平铺的 `.cs` + 一个 `.bat` 里的 `csc.exe` 命令。
- 编译器：`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`（回落到 32 位目录）。
- 界面全自绘（GDI+），不用设计器、不用第三方 UI 库。
- 资源用 `/resource:` 直接嵌进 exe：图片、视频、payload、第三方组件都走这条路。
- 所有 `.cs` 存为 **UTF-8 无 BOM**，编译加 `/codepage:65001`。

---

## 2. 源码目录地图

`G:\ZOGOS_Delivery\源码\` 平铺 75 个 `.cs`（约 36,100 行）+ 构建脚本 + 资源。

### 2.1 入口与骨架

| 文件 | 行数 | 内容 |
|---|---|---|
| `Program.cs` | 1111 | `Main`、单实例、DPI、启动链、`Boot`（启动计时）、`ShotWin`（截图辅助） |
| `MainForm.cs` | 4636 | 主窗体：7 页容器、右侧功能入口、启动游戏全流程、备份/写配置、RimCrow 跳转、运行监测巡检 |
| `Cli.cs` | 325 | `CliMain`：命令行第二外壳，自动化测试与排错用 |
| `Log.cs` | 98 | 版本常量 + 环形缓冲日志 + 磁盘追加 |
| `I18n.cs` | 260 | `L.T()` 翻译层，词典没收录就回落中文原文 |
| `Edition.cs` | 28 | 普通版/赞助版标题与开关 |

### 2.2 路径、整合包、配置

| 文件 | 行数 | 内容 |
|---|---|---|
| `Core.cs` | 1090 | `PathHelp`、`SortScheme`(+Loader)、`PackContext`（全局上下文）、`ShellOpen`、`Settings`、`FileOps` |
| `Core2.cs` | 797 | `ModIndex`、`ConfigDeployer`（写配置/排序）、`SteamHelp`、`Diag` |
| `Core3.cs` | 89 | `GameLauncher`：拉起游戏本体的公共入口（GUI 与 CLI 共用） |
| `Core4.cs` | 368 | `PackMarker`、`PackCandidate`、`PackDetector`：整合包识别与打分 |
| `Core5.cs` | 597 | `PackSpec`、`PackExporter`、`PackImporter`：`.zogos` 整合包导出/导入 |
| `Core6.cs` | 110 | `DeployState`：部署记录与还原 |
| `PackRegistry.cs` | 375 | 已导入整合包登记、`ProfileStore`、`PackSwitcher` |
| `PackSwitchForm.cs` | 173 | 切换整合包 |
| `MiniPack.cs` | 469 | 轻量包（只带 Config + 排序 + 令牌） |
| `ExitCodes.cs` | 64 | 进程退出码翻译 |

### 2.3 模组与排序

| 文件 | 行数 | 内容 |
|---|---|---|
| `ModAnalyzer.cs` | 707 | 模组体检：缺前置、版本不符、重复、AOT/渲染类问题分类 |
| `ModClassifier.cs` | 140 | 模组分类（汉化/框架/内容…） |
| `ModNameZh.cs` | 246 | 中文译名（AI 翻译 + 本地词表兜底 + 磁盘缓存） |
| `ModGraph*.cs` | 185 / 362 / 665 | 依赖网状图：数据、控件、窗体 |
| `ModDetailForm.cs` | 184 | 单个模组详情 |
| `CustomOrderForm.cs` | 949 | 自定义排序（游戏内 > 整合包的优先级规则） |

### 2.4 创意工坊与下载

| 文件 | 行数 | 内容 |
|---|---|---|
| `WorkshopForm.cs` | 1409 | 工坊主界面 |
| `WorkshopClient.cs` | 834 | 工坊 Web API 客户端、`ModDep` 依赖解析 |
| `WorkshopNet.cs` | 499 | `SteamCmdInstall`、`WorkshopWebApi` |
| `WorkshopSync.cs` | 754 | `ModCatalog`、`ModIdIndex`、`SteamCmd`、同步动作 |
| `WorkshopSyncForm.cs` | 847 | 批量同步/更新界面 |
| `WorkshopBrowserForm.cs` | 660 | 内嵌浏览器 + `WinInetProxy` |
| `SteamBundle.cs` | 971 | `SteamPlusPlus`、`WorkshopAuto`（一键：解包→起 Steam++→等就绪→开工坊）、`SteamHttp`、`BuildStamp` |
| `SteamAccelForm.cs` | 605 | 加速诊断面板（通道/证书/页面/组件四层） |
| `Accel.cs` | 327 | 加速器状态探测 |
| `ThumbCache.cs` | 141 | 工坊缩略图磁盘缓存 |

### 2.5 模组管理器（RimCrow）桥接

| 文件 | 行数 | 内容 |
|---|---|---|
| `RimCrowBridge.cs` | 354 | `RimCrow.FindExe / Configure / Start / WaitReady / KillAll`，改 `config.json` + `known_game_installs.json` |
| `RimCrowDb.cs` | 74 | `RimCrowDb.InUse / SyncProfile`，用 `winsqlite3.dll` 直接 UPDATE `gameprofile` 表 |

### 2.6 运行监测

| 文件 | 行数 | 内容 |
|---|---|---|
| `Perf.cs` | 389 | `PerfSampler`：CPU / 内存 / GPU Engine / 显存 / 进程内存，1 秒一点，环形 3600 点 |
| `PerfPage.cs` | 954 | 第 06 页「运行监测」自绘面板 + CSV 导出 + 摘要 |

### 2.7 资源获取 / 二源通道 / 钥匙卡

| 文件 | 行数 | 内容 |
|---|---|---|
| `PackFeed.cs` / `PackFeedForm.cs` | 568 / 1032 | 远端整合包表与卡片 |
| `PackSubmit.cs` | 224 | 整合包投稿 |
| `GateForm.cs` | 602 | 双门（创世神界门 / 二源通道） |
| `SecondGate.cs` | 355 | 二源通道钥匙卡状态机：`fake`（耐久）/ `perm`（永久），签到与兑换 |
| `KeyGate.cs` | 137 | 密钥落盘与校验；`MasterKey = "https://afdian.com/a/07210d00"`，`LinkNorm` 做归一化 |
| `KeyAlgo.cs` | 74 | 离线密钥算法 `ZOGOS-XXXX-XXXX-XXXX`（12 位载荷 + 4 位校验），安装包与密钥生成器共用 |
| `密钥生成器.cs` | 60 | 发密钥的小工具 |

### 2.8 安装器

| 文件 | 行数 | 内容 |
|---|---|---|
| `Setup.cs` | 1149 | `SetupForm`（三步：引导/密钥/选项）、`SetupPayload`（解内嵌资源）、`PackLocator`、`ManualForm`、`SetupMain`（含 `--silent` / `--selftest`） |
| `SetupIntro.cs` | 149 | 引导页那组卡片 |

### 2.9 UI 底座与主题

| 文件 | 行数 | 内容 |
|---|---|---|
| `Widgets.cs` | 1051 | `Pal` 配色、`Fonts`、`Native`、`Draw`、`ZCard`、`ZButton`、`ZTabBar` 等自绘控件 |
| `P3UI.cs` | 1961 | P3 风格骨架：`P3`、`P3Paint`、`P3Hub`、`ZVideoWall`（视频背景）、`ZWipe`（转场） |
| `P5Setup.cs` | 385 | 安装器的 P5 纸片风格：`P5SetupBack`、`P5Paper`、`P5Title`、`P5Check` |
| `CyberTheme.cs` | 123 | 斜切底板 |
| `CyberHub.cs` | 246 | 启动枢纽（外环脉冲 + 中央启动键） |
| `ZNavRail.cs` | 374 | 左侧导航栏 |
| `LoadingOverlay.cs` | 154 | 启动遮罩 |
| `Progress.cs` | 553 | 进度条 / 进度窗 |
| `AlertForm.cs` | 452 | 自绘告警窗（不用系统 MessageBox） |
| `MakePdf.cs` / `PdfDoc.cs` | 428 / 218 | 极简 PDF（每页一张 JPEG） |

### 2.10 其它

`SusuWindow.cs` / `SusuForms.cs` / `SusuVoice.cs` / `SusuDiag.cs` / `SusuQrForm.cs` / `GuideData.cs`：苏苏（AI 助手形象）悬浮窗、选项窗、语音、诊断、二维码；`AiClient.cs` / `AiSetupForm.cs`：AI 接口配置；`Updater.cs` / `UpdateForm.cs`：检查更新；`MobileExport*.cs`：手机版整合包导出；`ForeignPack.cs` / `ForeignScoreForm.cs`：外部整合包打分；`MakeIcon.cs` / `MakeLogo.cs`：图标生成（构建期工具）。

### 2.11 非 .cs 文件

| 类别 | 说明 |
|---|---|
| `打包两版.bat` | **唯一权威构建脚本**（详见第 3 章） |
| `打包两版_nopause.bat` | 由上面脚本去掉 `pause` 生成的自动化副本，给脚本化构建用 |
| `编译.bat` / `打包安装包.bat` / `打包手机版工具.bat` / `生成PDF.bat` / `编译密钥生成器.bat` | 历史脚本，源码清单**滞后**，别用 |
| `拉取内置组件.ps1` | 下载 Steam++ / steamcmd 到 `tools\steam\` |
| `voice.resources.rsp` | 语音资源响应文件 |
| `app.ico` / `logo.png` / `topicon.png` / `bg1.jpg` / `bg2.png` / `party_qr.png` / `susu1..15.jpg` | 内嵌进 exe 的图标与贴图 |
| `bgvideo*.mp4`（11 个，共 155 MB） | 动态背景；`bgvideo_pink/cyan/amber` 是三档配色变体 |
| `tools\`（第三方，不进源码包） | `RimCrow.zip` 67 MB、`ffmpeg.exe` 50 MB、`steam\Steam++_portable.7z` 41 MB、`steam\steamcmd.zip` 0.74 MB、`steam\licenses\第三方组件许可与出处.txt` |
| `*.cs.cn2.bak`（46 个） | 历史备份，构建不需要，可删 |

---

## 3. 构建：从零到四个产物

### 3.1 一行命令

```bat
cd /d G:\ZOGOS_Delivery\源码
打包两版.bat
```

脚本内部依次执行 5 步，约 14–20 秒出全部产物：

1. `[1/5]` 普通版启动器 → `..\Astra5.1A年度版.exe`
2. `[2/5]` 赞助版启动器（加 `/define:SPONSOR`）→ `..\Astra5.1A年度版_赞助版.exe`
3. `[3/5]` 命令行工具 → `..\管理员工具\zogos-cli.exe`
4. `[4/5]` 普通版安装包（`/resource:` 打入 payload、cli、ffmpeg、Steam++、steamcmd、RimCrow）
5. `[5/5]` 赞助版安装包

### 3.2 脚本里四个文件清单变量

```
COMMON      公共层：I18n / Edition / Log / Core* / ModAnalyzer / ExitCodes
GUI_FILES   COMMON + 全部界面与业务（含 MainForm、Program、CyberTheme）
CLI_FILES   COMMON + Core5 + PackRegistry + Cli
SETUP_FILES COMMON + Widgets + P3UI + CyberTheme + P5Setup + SetupIntro + KeyGate + KeyAlgo + Setup
RES         全部 /resource: 映射（图片、视频）
```

### 3.3 三个必须知道的前提

1. **`tools\` 里三个第三方件缺一个就报错退出**：`steam\Steam++_portable.7z`、`steam\steamcmd.zip`、`RimCrow.zip`。缺失按提示跑 `拉取内置组件.ps1` 或手动放。`RimCrow.zip` 目前是 RimCrow v0.23.9，zip 内层就是 `RimCrow/` 目录。
2. **新增 `.cs` 必须手动加进对应清单变量**，否则编译报 `CS0246` 找不到类型——这是本项目最高频的踩坑（历史上一次漏了 20 个文件）。
3. **产物 exe 被占用就报 `CS0016: 未能写入输出文件`**：先关掉正在运行的启动器/安装包再编。

### 3.4 自动化构建（无 pause）

```powershell
$src='G:\ZOGOS_Delivery\源码\打包两版.bat'
$dst='G:\ZOGOS_Delivery\源码\打包两版_nopause.bat'
Get-Content -LiteralPath $src | Where-Object { $_.Trim() -ne 'pause' } |
  Set-Content -LiteralPath $dst -Encoding utf8NoBOM
& cmd /c $dst *> G:\ZOGOS_Delivery\build_5.1A.log
Select-String -LiteralPath G:\ZOGOS_Delivery\build_5.1A.log -Pattern 'error CS'
```

### 3.5 版号要同步改的四处

| 位置 | 常量 |
|---|---|
| `Log.cs` | `Version`（给检查更新比数字用）、`VersionName`（界面显示） |
| `Edition.cs` | `TitleNormal`、`TitleSponsor`（窗口标题） |
| `MainForm.cs` | `_hub.AppVersion = Log.VersionName` |
| `SteamBundle.cs` | `BuildStamp`（界面左下角 BUILD 戳，用来确认跑的是不是新构建） |
| （仅改名时）`Setup.cs` | `AppName`（装出来的 exe 名与快捷方式名）+ `打包两版.bat` 里四个产物名 |

---

## 4. 运行时架构

### 4.1 启动链

```
Program.Main
  → 单实例检查、DPI 感知、日志初始化（Log）
  → PackDetector 定位整合包根（PackContext：Root / GameDir / GameExe / ModsDir / SaveDataDir / SortDir / SettingsDir …）
  → new MainForm(ctx, st) → OnLoaded()
        ReloadSchemes / LoadSettingsToUi / UpdateAllUi / RefreshLogText
        ApplyBackground / RenderNavSlice / RenderBodySlice
        StartPerfWatch()          ← 常态运行的监测巡检（2 秒）
        SwitchPage(0)
```

### 4.2 七个页面（`SwitchPage(int)`）

| 索引 | 页面 |
|---|---|
| 0 | 主页（启动枢纽：版本名、排序方案、中央「缘神启动」、右侧功能入口） |
| 1 | 排序选择 |
| 2 | 路径设置 |
| 3 | 运行日志 |
| 4 | 分享 / 导出 |
| 5 | 外观 / 视频背景（赞助版）· 资源获取 |
| 6 | 运行监测 |

右侧五个入口是弹窗不是页面：导入整合包、创意工坊、模组管理（→ RimCrow）、资源获取、AI 诊断。

### 4.3 启动游戏全流程（`StartGame`）

1. 备份用户原 `Config`（`ConfigDeployer` + `Core6.DeployState`，出问题可还原）
2. 写入整合包 `ModsConfig.xml` + 选中的排序方案
3. 便携模式下带 `-savedatafolder=<Root>\UserData` 拉起本体
4. **可选**：`Settings.PrecheckOnLaunch`（默认 `false`）为真时才跑 `ModAnalyzer.Analyze` + `Player.log` 分析，有问题弹选项框
5. `PerfStart(p, switchPage: true)` 挂上采样器并切到第 06 页
6. 后台 `MonitorProcess` 等进程退出 → `PerfStop(code, knownExit: true)`，退出码非 0 视为崩溃并自动导出诊断

### 4.4 UI 自绘约定

- 颜色走 `Pal`，字体走 `Fonts`（`Fonts.F(size)` / `Fonts.B(size)`），不直接 new Font。
- 卡片 `ZCard`、按钮 `ZButton`、导航 `ZNavRail`/`ZTabBar`，告警用 `AlertForm` 而不是 `MessageBox`。
- 背景视频 `ZVideoWall`，转场 `ZWipe`；四档配色（紫红/青/琥珀/…）由赞助版第 05 页切换，落在 `Settings` 里。
- 高 DPI 下按客户区尺寸布局，不要写死像素窗口尺寸。

---

## 5. 本轮（5.1A）改动明细

按需求顺序，含落点，方便追查。

### 5.1 安装包内置 Steam++ 与 RimCrow + 模组管理跳转

- `打包两版.bat` 新增 `RIMCROW` 变量与存在性检查，两条 Setup 编译命令各加 `/resource:"%RIMCROW%",Zogos.Setup.RimCrow.zip`。
- `Setup.cs` 新增 `PayloadRimCrow` 常量与 `SetupPayload.InstallRimCrow(dir, status)`：把内嵌 zip 解到安装根目录（zip 内层已是 `RimCrow/`，所以得到 `安装目录\RimCrow\RimCrow.exe`），已存在则跳过；在 GUI 与静默安装两条路径上都在 `InstallWorkshopTools` 之后调用。
- `MainForm.cs`：`idx == 2`（模组管理）由 `OpenModGraph()` 改为 `OpenModManager()`；依赖网状图仍挂在 `_hub.ModsClicked` 上。

### 5.2 授权页改造（`Setup.cs` → `OpenLicensePage()`）

- 新增按钮 `_btnGetKey`「前往获取授权地址 →」，与输入框**并排**布局（`getW=168`）。
- 点击 `Process.Start` + `UseShellExecute=true` 打开 `https://afdian.com/a/07210d00`；失败则复制到剪贴板并显示地址。
- 文案改为「复制爱发电首页链接即可完成激活」。
- 新增红字小字 `_lbAntiResale`：最近有人倒卖本启动器项目；本启动器完全开源免费，注意识别；有能力请赞助开发者 ZOGOS。

### 5.3 启动自检改为可选（默认关）

- `Core.cs` `Settings` 新增 `public bool PrecheckOnLaunch = false;`（含 Load 的 `case`、Save 的追加行）。
- `MainForm.cs` `_chk` 扩到 8 项，第 8 项文案「启动前做模组体检（默认关；模组出问题了再勾，勾了会慢几秒）」。
- `StartGame()` 里原来整段体检（`Analyze` + `AnalyzePlayerLog` + 弹框）包进 `if (_st.PrecheckOnLaunch)`。
- 遮罩文案由「正在加载中…／正在备份并写入配置，请不要关闭窗口」改为「正在启动，请稍候…／正在套用排序并写入配置，几秒就好」。

### 5.4 版号与包名

- `Log.Version = "5.1A"`、`Log.VersionName = "5.1A 年度版"`；`Edition` 两个标题；`SteamBundle.BuildStamp = "2026-12-24 5.1A"`。
- `SetupForm.AppName = "Astra5.1A年度版"`，装出来的 exe、桌面/开始菜单快捷方式、快捷方式描述、安装器窗口标题与左上角品牌字全部用它。
- `打包两版.bat` 四个产物名同步为 `Astra5.1A年度版*`。

### 5.5 RimCrow 默认路径同步到整合包（重点）

**根因**：RimCrow 界面显示的「游戏安装目录」**不读** `data\config.json`，真源是 `data\mod_manager.db` 的 `gameprofile` 表。而这张表只有在 RimCrow 首次运行、自己把库建出来之后才存在；此前实现只轮询 10 秒就开始写，onefile 版首启要解包 60–120 秒，必然写空 → 它回落到自己搜到的 Steam 原版路径。

**新流程**（`MainForm.OpenModManager()` 的 `NeedInit` 分支）：

```
Configure 返回 NEED_INIT
  → RimCrow.Start(exe)
  → 后台线程 RimCrow.WaitReady(exe, 300000)   等 config.json + mod_manager.db 同时出现，再多等 3 秒
  → RimCrow.KillAll()                          杀掉引导进程与 pythonw 子进程，等库解锁
  → Sleep(1500)
  → RimCrow.Configure(...) ×2                   写 config.json + known_game_installs.json + gameprofile
  → BeginInvoke 回 UI：报告结果，重新 RimCrow.Start(exe)
```

配套：

- `RimCrowDb.SyncProfile` 的 UPDATE 追加 `is_steam=0, prefer_steam_launch=0`（整合包不是 Steam 装的，否则在 RimCrow 里点「启动游戏」会走 `steam://` 拉起 Steam 原版）。
- `Configure` 里新增 `SetBool(cfg, "enable_auto_update_check", false)`：内嵌的这份是配套固定版本，不能让它每次启动弹「发现新版本」并把脚本换掉。
- profile.json 缺失不再当成失败（老版本 `profiles/` 目录本来就不存在），静默交给 DB 写库。
- 实测：首启 9 秒就绪；落库结果 `game_install_path=G:\111hua\RimWorld`、`user_data_path=G:\111hua\UserData`、`game_version=1.7.4976 rev1043`、`is_steam=0`；重启后 RimCrow 模组列表里全部路径指向整合包。

### 5.6 运行监测常态化（重点）

**原来**：只有 `PerfStart(Process p)` 一条入口，`p` 来自启动器自己的 `Process.Start`，所以从 RimCrow / Steam / 双击 exe 启动时监测页永远是「待命中」。

**现在**：

- `MainForm.StartPerfWatch()`：加载完成后起一个 2000 ms 的 WinForms Timer（`_perfWatch`）。
- `PerfWatchTick()`：
  - 采样中 → 每秒确认 `GamePid` 还活着，没了就 `PerfStop(-1, knownExit:false)`；
  - 待机中 → `FindGameProcess()` 找到就直接 `PerfStart(found, switchPage:false)`（**不抢用户页面**）。
- `FindGameProcess()`：按 `Path.GetFileNameWithoutExtension(ctx.GameExe)`（`RimWorldWin64`）找进程，优先认路径等于整合包本体的那个，路径读不到时按进程名认。
- `PerfStop(int code, bool knownExit)`：外部启动拿不到退出码，`knownExit=false` 时不判「疑似崩溃」、`ExitCode` 记为 -1、CSV 标签写 `exit`。
- 页面文案同步：「待命中 — RimWorld 一跑起来就自动记录，从哪启动都算」／「游戏一跑起来就自动记录，每秒一个点，不必从主页启动」；退出码 < 0 时不显示「退出码 -1」。

实测（从启动器外部直接拉起本体）：日志出现「检测到游戏已在运行，自动开始采样，PID=3632」，采 38 点，游戏内存涨到 1130 MB、显存 546 MB、GPU 43%；杀掉进程后自动收尾并导出 `运行监测_exit_*.csv`。

---

## 6. 已验证的排查手法（接着用）

1. **看窗口不抢前台**：`PrintWindow(hwnd, hdc, 2)` 能抓到被遮挡的窗口；配合 `GetClientRect` 算尺寸、`ClientToScreen` 换算坐标。这台机器上前台常被别的东西占着，`SetForegroundWindow` 基本失败。
2. **别用 mouse_event 盲点**：会打到当时的前台窗口（曾经点到游戏里）。也不要用 `PostMessage` 往顶层窗体发 `WM_LBUTTONDOWN` —— 本项目的按钮是自绘控件，点击判定在自绘面板里，投递消息不能可靠触发。
3. **查 RimCrow 路径真相**：直接读库，别信 JSON。
   ```bat
   q.exe <...>\data\mod_manager.db "SELECT id,game_install_path,user_data_path,is_steam FROM gameprofile;"
   ```
   小工具见 `G:\ZOGOS_Delivery\verify_51A\q.exe`（`winsqlite3.dll` P/Invoke）。
4. **单独测桥接逻辑不启 GUI**：把 `RimCrowBridge.cs` + `RimCrowDb.cs` 和一份桩（`L.T` / `PackContext` / `Settings` / `Log`）一起 csc 编个小 exe，直接调 `RimCrow.Configure`，见 `G:\ZOGOS_Delivery\verify_rc\test.cs`。
5. **造「首次运行」状态**：RimCrow 的 `data\` 里必须保留 `steamDB.json` 等文件，只删 `config.json` 与 `mod_manager.db*`，否则会命中「没有 data 文件夹」而不是 `NEED_INIT`。
6. **日志是唯一可信的时序证据**：`%LOCALAPPDATA%\ZOGOS创世神启动器\ZOGOS启动器日志.txt`。
7. 手机端（安卓移植）用 `adb`：`D:\Android\Sdk\platform-tools\adb.exe`。

---

## 7. 已知坑与踩过的雷

| # | 坑 | 现象 | 处理 |
|---|---|---|---|
| 1 | 打包清单滞后 | `error CS0246` 找不到类型 | 新 `.cs` 必须加进 `COMMON/GUI_FILES/CLI_FILES/SETUP_FILES` 之一 |
| 2 | exe 被占用 | `error CS0016 未能写入输出文件` | 先关运行中的启动器/安装包 |
| 3 | `Boot` 类只在 GUI 里 | Setup 编译缺 `Boot` | `P3UI.cs` 里读环境变量 `ZOGOS_BOOT_TIMING` 而不是直接引用 `Boot` |
| 4 | RimCrow 首启慢 | Configure 全失败、路径写成 Steam 原版 | 必须 `WaitReady` 等库建出来再写（见 5.5） |
| 5 | RimCrow 路径真源 | 改 JSON 界面不认 | 改 `mod_manager.db` 的 `gameprofile` |
| 6 | RimCrow 更新弹窗 | 一进来被「发现新版本」挡住，点更新会替换脚本 | `enable_auto_update_check=false` |
| 7 | `is_steam=1` | 在 RimCrow 里点启动会拉 Steam 原版 | 写库时置 0 |
| 8 | 自绘控件点不到 | 自动化点击无效 | 别投递鼠标消息，改用"直接调用业务方法 + 日志取证" |
| 9 | 前台被占 | `SetForegroundWindow` 反复失败 | 用 `PrintWindow` 截图代替真实前台操作 |
| 10 | 便携模式 | 玩家存档/配置落在整合包内 `UserData` | 传 `-savedatafolder`，别去写 `AppData\LocalLow` |
| 11 | 版本名重复维护 | 界面显示与窗口标题不一致 | 只改 `Log.VersionName`，别处都引用它 |

---

## 8. 待办与已知缺陷

### 8.1 未解决（用户已知并暂时接受）

1. **PC 端整合包建筑贴图大面积残缺**（飞船内燃料箱只剩左上角一块、置物架/操控台无贴图、野外岩石变光秃）。多轮修复无效，用户 2026-12-24 明确说「修不好就算了」。手机端同样包体却正常，怀疑与本机显卡/纹理压缩格式（DDS）或 `RimWorld\Rendering` 目录有关，但未定位。**接手若要碰，先做的是对比手机端与 PC 端的 `Rendering`/`Assets` 差异，而不是继续调模组顺序。**
2. **赞助版与普通版的差异只有** `/define:SPONSOR`：多第 05 页「外观」（四档配色 + 背景/视频透明度）。别的功能完全一致。

### 8.2 建议优先做

1. `打包两版.bat` 的四个清单改成**目录扫描**（`dir /b *.cs` 分目录），彻底消掉第 1 条坑。
2. RimCrow 版本升级：现在是 v0.23.9，官方已到 v0.24.19；升级后要重验 `config.json` 字段与 `gameprofile` 表结构有没有变。
3. 安装包内的 Steam++ 是 GPL-3.0，随包的许可证全文与出处说明还比较薄（`tools\steam\licenses\第三方组件许可与出处.txt`），对外分发前补齐。
4. 打包脚本没有清理 `tools\steam\Steam++\AppData|Cache`（里面可能有自签证书私钥），出包前该排除。

### 8.3 手机端背景（另一条线，别混）

安卓移植启动器（包名 `com.local.waylith.port`）此前查明：手机自带 `Assembly-CSharp.dll` 的 `[DefOf]` 在 AOT 下失效导致空引用、模组被兜底关闭；替换成 PC 版（10-13 构建，15,460,352 字节，hash `A75352BE43FF6FE2`）后 193 个模组全部加载。原文件备份在同目录 `Assembly-CSharp.dll.orig`，配置备份 `Config/ModsConfig.xml.bak`。

---

## 9. 约定

- 署名统一 **ZOGOS**（GitHub `shitaitai`），提交、版权头、文档都署这个。
- 界面文案全部包一层 `L.T(...)`，即使暂时没有英文也包，方便以后接 `I18n`。
- 新增用户可见文案尽量短、说人话；报错要给「下一步怎么办」，不要只抛异常文本。
- 中文标点、全角括号在源码里直接用，文件存 UTF-8 无 BOM 即可。
- 改完必须自己跑一遍（启动截图 / 日志 / 数据文件三选二），不要把验证推给用户。
