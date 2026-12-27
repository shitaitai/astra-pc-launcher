@echo off
chcp 65001 >nul
setlocal
title 编译 ZOGOS 密钥生成器

set "SRC=%~dp0"
set "ROOT=%~dp0.."
set "OUT=%ROOT%\ZOGOS密钥生成器.exe"

set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\System.dll" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "CSC=%FW%\csc.exe"

echo 正在编译密钥生成器...
"%CSC%" /nologo /codepage:65001 /target:exe /main:Zogos.KeyGenMain /win32icon:"%SRC%app.ico" /out:"%OUT%" /reference:"%FW%\System.dll" "%SRC%KeyAlgo.cs" "%SRC%密钥生成器.cs"
if errorlevel 1 goto fail

echo.
echo 编译完成:
echo   %OUT%
echo.
echo 用法：双击运行，或在命令行里 ZOGOS密钥生成器.exe 20 一次生成 20 枚
echo       校验某一枚：ZOGOS密钥生成器.exe --check ZOGOS-XXXX-XXXX-XXXX
echo.
pause
exit /b 0

:fail
echo.
echo [错误] 编译失败，请看上面的提示。
pause
exit /b 1
