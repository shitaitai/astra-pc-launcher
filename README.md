# 糖水限定装「Astra典藏版」缘神启动器 · PC 版

面向 **RimWorld 电脑版（1.6 / 1.7）** 的整合包一键启动器。玩家的操作只有三步：**选排序 → 点「缘神启动」→ 玩**。

作者 / 维护：**ZOGOS**（GitHub `shitaitai`）　·　当前版本 **5.1.1 · 5.1A 年度版**　·　Windows · WinForms · .NET Framework 4.0

<p>
  <a href="LICENSE"><img alt="license" src="https://img.shields.io/badge/license-MIT-blue"></a>
  <img alt="platform" src="https://img.shields.io/badge/Windows-7%2B-0078d4">
  <img alt="runtime" src="https://img.shields.io/badge/.NET%20Framework-4.0-512bd4">
</p>

> 本仓库只放启动器自身的代码、构建脚本与界面资源：**不含 RimWorld 游戏本体与 DLC，也不含任何整合包里的模组**。

---

## 群内第一时间测试

启动器新闻更新都在群内第一时间测试，欢迎更多人来群内反馈测试结果，帮助我们改善启动器体验。

- QQ 群：**边缘世界之翼『Z』**　群号 **1065764792**
- 扫码入群：

![QQ群 1065764792](docs/screenshots/qq-group.jpg)

## 支持作者

如果启动器帮到了你，欢迎到爱发电支持作者，赞助版会解锁外观自定义（四档配色 + 背景 / 视频透明度）：

- 爱发电：<https://afdian.com/a/07210d00>

---

## 截图

| 主页 | 排序选择 |
|---|---|
| ![主页](docs/screenshots/home.png) | ![排序选择](docs/screenshots/order.png) |

| 分享与导出 | 运行监测 |
|---|---|
| ![分享与导出](docs/screenshots/share.png) | ![运行监测](docs/screenshots/perf.png) |

## 它解决什么问题

RimWorld 整合包动辄 150+ 模组，排序写错一步就红字开不了局。这个启动器把「写配置、排顺序、拉工坊、看日志」这些事收进一个壳里：

| 能力 | 做法 |
|---|---|
| 一键启动 | 备份原 `Config` → 写入整合包 `ModsConfig.xml` 与选中的排序方案 → 把配置指向整合包内的 `UserData` → 拉起游戏 |
| 排序选择 / 自定义排序 | 多套排序方案切换；支持「游戏内 > 整合包」的优先级规则，改完可保存命名 |
| 模组体检 | 缺前置、版本不符、重复、AOT / 渲染类风险分类；依赖网状图，点开看单个模组详情 |
| 创意工坊 | 内置 Steam++（Watt Toolkit）本地反代 + steamcmd 下载：浏览、搜索、依赖解析、批量同步 / 更新 |
| 整合包导出 / 导入 | 按启动器规则导出轻量包（`111hua/…` + `ZOGOS整合包说明.txt`），带识别令牌 `zogos.pack`，改名挪目录照样认得 |
| 整合包资源获取 | 拉取远端整合包表；双门「创世神界门 / 二源通道」，二源通道用钥匙卡（仿制卡按次 / 永久卡） |
| 运行监测 | CPU / 内存 / GPU / 显存 1 秒 1 点，环形 3600 点，可导出 CSV 与摘要 |
| 模组管理 | 桥接 RimCrow，一键拉起模组管理器并同步当前整合包配置 |
| 苏苏 AI 助手 | 悬浮窗问答、诊断与引导；AI 接口可自行配置 |
| 检查更新 | 读 GitHub raw 的 `pc-version.json`，比对版本号后提示更新 |

## 下载

成品（免安装 exe 与安装包）在另一个仓库的 Releases 里，标签形如 `pc-v5.1.1`：

<https://github.com/shitaitai/astra-launcher/releases>

## 从源码构建

环境：Windows + .NET Framework 4.0 自带的 `csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\`），**没有 .csproj / .sln**，工程就是 `打包两版.bat` 里的一条 `csc` 命令。

1. 先拉取内置的第三方组件（Steam++ 便携版与 steamcmd 引导包，落到 `tools\steam\`）：

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\拉取内置组件.ps1
   ```

2. 自备另外两个第三方件（体积太大，不随仓库分发）：

   | 路径 | 说明 |
   |---|---|
   | `tools\RimCrow.zip` | RimCrow 模组管理器（v0.23.9），zip 内层就是 `RimCrow\` 目录 |
   | `tools\ffmpeg.exe` | 动态背景视频的解码组件 |

3. 双击运行 **`打包两版.bat`**，依次产出 5 个文件（输出在仓库根目录与 `管理员工具\`）：

   ```
   [1/5] Astra5.1A年度版.exe              普通版启动器
   [2/5] Astra5.1A年度版_赞助版.exe        赞助版启动器（/define:SPONSOR）
   [3/5] 管理员工具\zogos-cli.exe          命令行工具
   [4/5] Astra5.1A年度版_安装包_普通版.exe   安装包
   [5/5] Astra5.1A年度版_安装包_赞助版.exe   安装包
   ```

三个必须知道的坑：

- **新增 `.cs` 要手动加进 `打包两版.bat` 里的文件清单**（`COMMON` / `GUI_FILES` / `CLI_FILES` / `SETUP_FILES`），否则报 `CS0246`。历史脚本 `编译.bat` 等清单已滞后，别用。
- 编译时产物 exe 不能被占用，否则报 `CS0016`：先关掉正在运行的启动器 / 安装包。
- 所有 `.cs` 为 UTF-8 无 BOM，脚本带 `/codepage:65001`。

### 二源通道订单直发（可选）

`CustomOrderForm` 的「整合包定制委托单」默认用 `mailto:` 交给本机邮件客户端；如果源码目录存在 **`OrderSmtp.txt`**（一行 `发信账号|SMTP授权码`，163 邮箱），打包脚本会把它嵌进 exe，启动器改为 **163 SMTP over SSL 465 直发**到 A1 邮箱，发成功才扣钥匙卡耐久、失败不扣。这个文件含授权码，**已在 `.gitignore` 里，不要提交**。

更细的模块地图、启动链与改动记录见 [docs/项目交接文档-Astra5.1A.md](docs/项目交接文档-Astra5.1A.md)，加速器细节见 [docs/内置加速器说明.md](docs/内置加速器说明.md)。

## 目录结构

```
*.cs                       75 个源码文件（约 3.6 万行，全部同命名空间 Zogos）
打包两版.bat                唯一权威构建脚本
拉取内置组件.ps1             下载 Steam++ / steamcmd 到 tools\steam\
编译密钥生成器.bat           编译 密钥生成器.cs
voice/ + voice.resources.rsp  苏苏语音资源（编译时嵌入 exe）
bgvideo*.mp4               动态背景视频（普通 + 粉 / 青 / 琥珀三档配色）
susu1~15.jpg / logo.png …  界面贴图与图标
使用说明.txt                用户使用说明（构建时打进安装包）
docs/                      交接文档、加速器说明、第三方许可、截图
tools/                     第三方组件（不在仓库里，见「从源码构建」）
管理员工具/                 zogos-cli.exe 的输出目录
```

## 许可与免责

- 启动器代码：**MIT**，见 [LICENSE](LICENSE)，版权归 **ZOGOS**。
- 内置的第三方组件（Steam++ / Watt Toolkit、steamcmd、RimCrow、ffmpeg）各自遵循原作者的许可，详见 [docs/第三方组件许可与出处.txt](docs/第三方组件许可与出处.txt)，不在 MIT 覆盖范围内。
- RimWorld 及全部官方 DLC（Core / Royalty / Ideology / Biotech / Anomaly / Odyssey）的著作权归 **Ludeon Studios**，其使用受 RimWorld EULA 约束；本仓库不包含任何游戏资源文件，使用者需自备正版游戏。
- 本项目与 Ludeon Studios 无隶属关系；随包分发的第三方模组各自遵循其原作者的授权条款。