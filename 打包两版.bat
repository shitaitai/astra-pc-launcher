@echo off
chcp 65001 >nul
setlocal
rem rsp 资源路径是相对路径，csc 按当前目录解析，必须先切到脚本所在目录
cd /d "%~dp0"
title 打包 Astra（两版启动器 + 命令行 + 两版安装包）

set "SRC=%~dp0"
set "ROOT=%~dp0.."
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\System.dll" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "CSC=%FW%\csc.exe"

rem ── 内置创意工坊组件（Steam++ / steamcmd）────────────────
rem 缺失就明确报错，别让 csc 报一堆「找不到资源」，让人懵
set "STEAMPP=%SRC%tools\steam\Steam++_portable.7z"
set "STEAMCMD=%SRC%tools\steam\steamcmd.zip"
if not exist "%STEAMPP%" (
  echo [错误] 缺少内置 Steam++ 压缩包：
  echo        %STEAMPP%
  echo        先运行一次 拉取内置组件.ps1 把它下载下来（见 内置加速器说明.md）
  pause
  exit /b 1
)
if not exist "%STEAMCMD%" (
  echo [错误] 缺少内置 steamcmd 压缩包：
  echo        %STEAMCMD%
  echo        先运行一次 拉取内置组件.ps1，或手动下载 steamcmd.zip 放进该目录
  pause
  exit /b 1
)

rem ── 内置 RimCrow 模组管理器（v0.23.9，67 MB）──────────────
rem 装到 安装目录\RimCrow\ ，启动器「模组管理」按钮就是打开它
set "RIMCROW=%SRC%tools\RimCrow.zip"
if not exist "%RIMCROW%" (
  echo [错误] 缺少内置 RimCrow 压缩包：
  echo        %RIMCROW%
  echo        把 RimCrow-v0.23.9-windows.zip 复制到该路径并改名 RimCrow.zip
  pause
  exit /b 1
)

set REFS=/reference:"%FW%\System.dll" /reference:"%FW%\System.Core.dll" /reference:"%FW%\System.Xml.dll" /reference:"%FW%\System.Drawing.dll" /reference:"%FW%\System.Windows.Forms.dll" /reference:"%FW%\System.IO.Compression.dll" /reference:"%FW%\System.IO.Compression.FileSystem.dll" /reference:"%FW%\System.Management.dll" /reference:"%FW%\System.Web.Extensions.dll"

set COMMON="%SRC%I18n.cs" "%SRC%Edition.cs" "%SRC%Log.cs" "%SRC%Core.cs" "%SRC%Core2.cs" "%SRC%Core3.cs" "%SRC%Core4.cs" "%SRC%Core6.cs" "%SRC%ModAnalyzer.cs" "%SRC%ExitCodes.cs"
set GUI_FILES=%COMMON% "%SRC%Core5.cs" "%SRC%Widgets.cs" "%SRC%P3UI.cs" "%SRC%ZNavRail.cs" "%SRC%CyberHub.cs" "%SRC%GuideData.cs" "%SRC%SusuWindow.cs" "%SRC%SusuForms.cs" "%SRC%SusuDiag.cs" "%SRC%AiClient.cs" "%SRC%AiSetupForm.cs" "%SRC%LoadingOverlay.cs" "%SRC%ModNameZh.cs" "%SRC%PackFeed.cs" "%SRC%PackFeedForm.cs" "%SRC%PackSubmit.cs" "%SRC%WorkshopNet.cs" "%SRC%WorkshopSync.cs" "%SRC%WorkshopClient.cs" "%SRC%WorkshopForm.cs" "%SRC%ThumbCache.cs" "%SRC%WorkshopSyncForm.cs" "%SRC%SteamBundle.cs" "%SRC%Accel.cs" "%SRC%SteamAccelForm.cs" "%SRC%WorkshopBrowserForm.cs" "%SRC%ModGraph.cs" "%SRC%ModClassifier.cs" "%SRC%ModGraphControl.cs" "%SRC%ModGraphForm.cs" "%SRC%ModDetailForm.cs" "%SRC%SusuQrForm.cs" "%SRC%SusuVoice.cs" "%SRC%RimCrowBridge.cs" "%SRC%RimCrowDb.cs" "%SRC%PackRegistry.cs" "%SRC%PackSwitchForm.cs" "%SRC%Perf.cs" "%SRC%PerfPage.cs" "%SRC%MiniPack.cs" "%SRC%Progress.cs" "%SRC%ForeignPack.cs" "%SRC%ForeignScoreForm.cs" "%SRC%AlertForm.cs" "%SRC%GateForm.cs" "%SRC%SecondGate.cs" "%SRC%KeyGate.cs" "%SRC%KeyAlgo.cs" "%SRC%OrderMail.cs" "%SRC%CustomOrderForm.cs" "%SRC%GuildForm.cs" "%SRC%GuildMenuForm.cs" "%SRC%TourOverlay.cs" "%SRC%MobileExport.cs" "%SRC%MobileExportForm.cs" "%SRC%PdfDoc.cs" "%SRC%P5Setup.cs" "%SRC%CyberTheme.cs" "%SRC%Updater.cs" "%SRC%UpdateForm.cs" "%SRC%MainForm.cs" "%SRC%Program.cs"
set CLI_FILES=%COMMON% "%SRC%Core5.cs" "%SRC%PackRegistry.cs" "%SRC%Cli.cs"
set SETUP_FILES=%COMMON% "%SRC%Widgets.cs" "%SRC%P3UI.cs" "%SRC%CyberTheme.cs" "%SRC%P5Setup.cs" "%SRC%SetupIntro.cs" "%SRC%KeyGate.cs" "%SRC%KeyAlgo.cs" "%SRC%Setup.cs"

set RES=/resource:"%SRC%swipe.mp4",Zogos.Swipe.mp4 /resource:"%SRC%guildbg.png",Zogos.GuildBg.png /resource:"%SRC%guildmenubg.png",Zogos.GuildMenuBg.png /resource:"%SRC%logo.png",Zogos.AppLogo.png /resource:"%SRC%topicon.png",Zogos.TopIcon.png /resource:"%SRC%bg1.jpg",Zogos.BG1.jpg /resource:"%SRC%bg2.png",Zogos.BG2.png /resource:"%SRC%bgvideo.mp4",Zogos.BGVideo.mp4 /resource:"%SRC%bgvideo_pink.mp4",Zogos.BGVideo.Pink.mp4 /resource:"%SRC%bgvideo_cyan.mp4",Zogos.BGVideo.Cyan.mp4 /resource:"%SRC%bgvideo_amber.mp4",Zogos.BGVideo.Amber.mp4 /resource:"%SRC%party_qr.png",Zogos.PartyQr.png /resource:"%SRC%gatecard.png",Zogos.GateCard.png /resource:"%SRC%a1avatar.jpg",Zogos.A1Avatar.jpg /resource:"%SRC%susu1.jpg",Zogos.susu01.jpg /resource:"%SRC%susu2.jpg",Zogos.susu02.jpg /resource:"%SRC%susu3.jpg",Zogos.susu03.jpg /resource:"%SRC%susu4.jpg",Zogos.susu04.jpg /resource:"%SRC%susu5.jpg",Zogos.susu05.jpg /resource:"%SRC%susu6.jpg",Zogos.susu06.jpg /resource:"%SRC%susu7.jpg",Zogos.susu07.jpg /resource:"%SRC%susu8.jpg",Zogos.susu08.jpg /resource:"%SRC%susu9.jpg",Zogos.susu09.jpg /resource:"%SRC%susu10.jpg",Zogos.susu10.jpg /resource:"%SRC%susu11.jpg",Zogos.susu11.jpg /resource:"%SRC%susu12.jpg",Zogos.susu12.jpg /resource:"%SRC%susu13.jpg",Zogos.susu13.jpg /resource:"%SRC%susu14.jpg",Zogos.susu14.jpg /resource:"%SRC%susu15.jpg",Zogos.susu15.jpg

rem ── 订单直发凭据（有就嵌进 exe；没有则回退 mailto，不影响编译）──
set "ORDERRES="
if exist "%SRC%OrderSmtp.txt" set ORDERRES=/resource:"%SRC%OrderSmtp.txt",Zogos.OrderSmtp.txt

set NORMAL_EXE=%ROOT%\Astra5.1A年度版.exe
set SPONSOR_EXE=%ROOT%\Astra5.1A年度版_赞助版.exe
set NORMAL_SETUP=%ROOT%\Astra5.1A年度版_安装包_普通版.exe
set SPONSOR_SETUP=%ROOT%\Astra5.1A年度版_安装包_赞助版.exe
set CLI_OUT=%ROOT%\管理员工具\zogos-cli.exe
set README=%ROOT%\使用说明.txt

echo [1/5] 普通版启动器...
"%CSC%" /nologo /codepage:65001 /target:winexe /main:Zogos.Program /win32icon:"%SRC%app.ico" %RES% %ORDERRES% /out:"%NORMAL_EXE%" %REFS% %GUI_FILES% @"%SRC%voice.resources.rsp"
if errorlevel 1 goto fail

echo [2/5] 赞助版启动器（含外观自定义）...
"%CSC%" /nologo /codepage:65001 /define:SPONSOR /target:winexe /main:Zogos.Program /win32icon:"%SRC%app.ico" %RES% %ORDERRES% /out:"%SPONSOR_EXE%" %REFS% %GUI_FILES% @"%SRC%voice.resources.rsp"
if errorlevel 1 goto fail

echo [3/5] 命令行工具...
"%CSC%" /nologo /codepage:65001 /target:exe /main:Zogos.CliMain /out:"%CLI_OUT%" %REFS% %CLI_FILES%
if errorlevel 1 goto fail

echo [4/5] 普通版安装包...
"%CSC%" /nologo /codepage:65001 /target:winexe /main:Zogos.SetupMain /win32icon:"%SRC%app.ico" /resource:"%NORMAL_EXE%",Zogos.Setup.Payload.exe /resource:"%README%",Zogos.Setup.Readme.txt /resource:"%CLI_OUT%",Zogos.Setup.Cli.exe /resource:"%SRC%tools\ffmpeg.exe",Zogos.Setup.FFmpeg.exe /resource:"%STEAMPP%",Zogos.Setup.SteamPP.7z /resource:"%STEAMCMD%",Zogos.Setup.SteamCmd.zip /resource:"%RIMCROW%",Zogos.Setup.RimCrow.zip /out:"%NORMAL_SETUP%" %REFS% %SETUP_FILES%
if errorlevel 1 goto fail

echo [5/5] 赞助版安装包...
"%CSC%" /nologo /codepage:65001 /define:SPONSOR /target:winexe /main:Zogos.SetupMain /win32icon:"%SRC%app.ico" /resource:"%SPONSOR_EXE%",Zogos.Setup.Payload.exe /resource:"%README%",Zogos.Setup.Readme.txt /resource:"%CLI_OUT%",Zogos.Setup.Cli.exe /resource:"%SRC%tools\ffmpeg.exe",Zogos.Setup.FFmpeg.exe /resource:"%STEAMPP%",Zogos.Setup.SteamPP.7z /resource:"%STEAMCMD%",Zogos.Setup.SteamCmd.zip /resource:"%RIMCROW%",Zogos.Setup.RimCrow.zip /out:"%SPONSOR_SETUP%" %REFS% %SETUP_FILES%
if errorlevel 1 goto fail

echo.
echo 全部完成！
echo   普通版启动器 : %NORMAL_EXE%
echo   赞助版启动器 : %SPONSOR_EXE%
echo   命令行工具   : %CLI_OUT%
echo   普通版安装包 : %NORMAL_SETUP%
echo   赞助版安装包 : %SPONSOR_SETUP%
echo.
pause
exit /b 0

:fail
echo.
echo [错误] 打包失败，请看上面的提示
pause
exit /b 1