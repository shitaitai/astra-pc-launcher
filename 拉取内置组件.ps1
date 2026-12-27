# =====================================================================
#  拉取内置组件（Steam++ / steamcmd）
#
#  用法（在 源码 目录下）：
#      powershell -ExecutionPolicy Bypass -File .\拉取内置组件.ps1
#  指定镜像/代理：
#      powershell -ExecutionPolicy Bypass -File .\拉取内置组件.ps1 -GitHubProxy https://ghfast.top/
#
#  拉完之后 tools\steam\ 里应该有两个文件：
#      Steam++_portable.7z   43 MB   GitHub 开源 Steam++（Watt Toolkit）便携版
#      steamcmd.zip          757 KB  Valve 官方 steamcmd 引导包
#  然后直接跑 打包两版.bat 就能把两个组件打进安装包。
# =====================================================================
param(
    [string]$SteamPPVersion = "3.3.0",
    [string]$SteamPPUrl = "",
    [string]$SteamPPHash = "1755A0085712BEA1A389DB5445AF13F1D48AB39CC713DF061AA67F60D27BF26D",
    [string]$SteamCmdUrl = "",
    [string]$GitHubProxy = "",
    [switch]$Force
)

$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 -bor [Net.SecurityProtocolType]::Tls11 } catch { }

$here = Split-Path -Parent $MyInvocation.MyCommand.Definition
$stage = Join-Path $here "tools\steam"
if (-not (Test-Path $stage)) { New-Item -ItemType Directory -Path $stage -Force | Out-Null }

$ppOut = Join-Path $stage "Steam++_portable.7z"
$cmdOut = Join-Path $stage "steamcmd.zip"

function Write-Step([string]$msg) { Write-Host ("  " + $msg) -ForegroundColor Cyan }
function Write-Ok([string]$msg) { Write-Host ("  " + $msg) -ForegroundColor Green }
function Write-Bad([string]$msg) { Write-Host ("  " + $msg) -ForegroundColor Yellow }

function Get-File([string]$url, [string]$dest, [string]$label) {
    Write-Step ("下载 $label <- $url")
    $tmp = "$dest.part"
    if (Test-Path $tmp) { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
    try {
        Add-Type -AssemblyName System.Net.Http | Out-Null
        $client = New-Object System.Net.Http.HttpClient
        $client.Timeout = [TimeSpan]::FromMinutes(30)
        $client.DefaultRequestHeaders.UserAgent.ParseAdd("ZOGOS-Builder/1.7")
        $resp = $client.GetAsync($url, [System.Net.Http.HttpCompletionOption]::ResponseHeadersRead).GetAwaiter().GetResult()
        if (-not $resp.IsSuccessStatusCode) { throw ("HTTP " + [int]$resp.StatusCode) }
        $in = $resp.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
        $total = 0
        try { $total = $resp.Content.Headers.ContentLength } catch { }
        $fs = [IO.File]::Create($tmp)
        $buf = New-Object byte[] 262144
        $done = 0
        $lastTick = 0
        while ($true) {
            $n = $in.Read($buf, 0, $buf.Length)
            if ($n -le 0) { break }
            $fs.Write($buf, 0, $n)
            $done += $n
            if (([DateTime]::Now - $lastTick).TotalSeconds -ge 1) {
                $lastTick = [DateTime]::Now
                if ($total -gt 0) {
                    $pct = [math]::Round(($done * 100.0 / $total), 1)
                    Write-Progress -Activity $label -Status ("$pct%  " + [math]::Round($done/1MB,1) + " / " + [math]::Round($total/1MB,1) + " MB") -PercentComplete $pct
                } else {
                    Write-Progress -Activity $label -Status ([math]::Round($done/1MB,1) + " MB")
                }
            }
        }
        $fs.Close(); $in.Close(); $client.Dispose()
        Write-Progress -Activity $label -Completed
        if ($done -lt 1024) { throw "下回来的文件太小（$done 字节）" }
        if (Test-Path $dest) { Remove-Item $dest -Force }
        Move-Item $tmp $dest
        return $true
    } catch {
        Write-Bad ("  失败：" + $_.Exception.Message)
        if (Test-Path $tmp) { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
        return $false
    }
}

function Get-Sha256([string]$path) {
    try { return (Get-FileHash -Path $path -Algorithm SHA256).Hash.ToUpperInvariant() } catch { return "" }
}

Write-Host "=== 内置组件拉取 ===" -ForegroundColor Magenta
Write-Host ("输出目录：" + $stage)

# ---------------------------------------------------------------------
# 1) Steam++（Watt Toolkit）便携版
# ---------------------------------------------------------------------
$ppNames = @(
    ("Steam++_v" + $SteamPPVersion + "_win_x64_aot.7z"),
    ("Steam%2B%2B_v" + $SteamPPVersion + "_win_x64_aot.7z")
)
$baseUrls = @()
if ($SteamPPUrl -ne "") {
    $baseUrls += $SteamPPUrl
} else {
    $baseUrls += ("https://github.com/BeyondDimension/SteamTools/releases/download/" + $SteamPPVersion + "/" + $ppNames[1])
    $baseUrls += ("https://sourceforge.net/projects/watt-toolkit.mirror/files/" + $SteamPPVersion + "/" + $ppNames[1] + "/download")
}
$proxies = @()
if ($GitHubProxy -ne "") { $proxies += $GitHubProxy } else { $proxies += @("https://ghfast.top/", "https://gh-proxy.com/", "https://ghproxy.net/") }

$needPP = $true
if ((Test-Path $ppOut) -and (-not $Force)) {
    $h = Get-Sha256 $ppOut
    if ($SteamPPHash -eq "" -or $h -eq $SteamPPHash) { $needPP = $false; Write-Ok ("Steam++ 已存在，跳过：" + $ppOut) }
    else { Write-Bad ("已存在的 Steam++ 校验不一致，重新下载（" + $h + "）") }
}

if ($needPP) {
    $urls = @()
    foreach ($u in $baseUrls) { $urls += $u }
    foreach ($p in $proxies) { foreach ($u in $baseUrls) { if ($u -like "https://github.com/*") { $urls += ($p.TrimEnd("/") + "/" + $u) } } }

    $ok = $false
    foreach ($u in $urls) {
        if (Get-File $u $ppOut "Steam++ v$SteamPPVersion") {
            $h = Get-Sha256 $ppOut
            if ($SteamPPHash -ne "" -and $h -ne $SteamPPHash) {
                Write-Bad ("  校验不符：期望 " + $SteamPPHash + "，实际 " + $h)
                Remove-Item $ppOut -Force -ErrorAction SilentlyContinue
                continue
            }
            $ok = $true
            Write-Ok ("Steam++ 就位：" + [math]::Round((Get-Item $ppOut).Length/1MB,1) + " MB  SHA256=" + $h)
            break
        }
    }
    if (-not $ok) {
        Write-Bad "Steam++ 自动下载失败。"
        Write-Bad "可以手动下载下面这个文件，改名放到 $stage ："
        Write-Bad ("  https://github.com/BeyondDimension/SteamTools/releases/download/" + $SteamPPVersion + "/" + $ppNames[1])
        Write-Bad ("  期望文件名：Steam++_portable.7z   期望 SHA256：" + $SteamPPHash)
    }
}

# ---------------------------------------------------------------------
# 2) steamcmd（Valve 官方引导包）
# ---------------------------------------------------------------------
$cmdUrls = @()
if ($SteamCmdUrl -ne "") { $cmdUrls += $SteamCmdUrl }
$cmdUrls += @(
    "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip",
    "https://media.steampowered.com/client/installer/steamcmd.zip",
    "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_win32.zip"
)

$needCmd = $true
if ((Test-Path $cmdOut) -and (-not $Force)) {
    $len = (Get-Item $cmdOut).Length
    if ($len -gt 100000) { $needCmd = $false; Write-Ok ("steamcmd 已存在，跳过：" + $cmdOut) }
}

if ($needCmd) {
    $ok = $false
    foreach ($u in $cmdUrls) {
        if (Get-File $u $cmdOut "steamcmd") {
            try {
                Add-Type -AssemblyName System.IO.Compression.FileSystem
                $zip = [System.IO.Compression.ZipFile]::OpenRead($cmdOut)
                $hasExe = $false
                foreach ($e in $zip.Entries) { if ($e.FullName -match "steamcmd\.exe$") { $hasExe = $true } }
                $zip.Dispose()
                if (-not $hasExe) { throw "压缩包里没有 steamcmd.exe" }
                $ok = $true
                Write-Ok ("steamcmd 就位：" + [math]::Round((Get-Item $cmdOut).Length/1KB,0) + " KB")
                break
            } catch {
                Write-Bad ("  这个包不对：" + $_.Exception.Message)
                Remove-Item $cmdOut -Force -ErrorAction SilentlyContinue
            }
        }
    }
    if (-not $ok) {
        Write-Bad "steamcmd 自动下载失败，可以手动下载后放进 $stage ："
        Write-Bad "  https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip"
    }
}

# ---------------------------------------------------------------------
# 3) 自检
# ---------------------------------------------------------------------
Write-Host ""
Write-Host "=== 结果 ===" -ForegroundColor Magenta
$bad = 0
if (Test-Path $ppOut) { Write-Host ("  [OK] " + $ppOut + "  (" + [math]::Round((Get-Item $ppOut).Length/1MB,1) + " MB)") -ForegroundColor Green }
else { Write-Host "  [缺] Steam++_portable.7z" -ForegroundColor Red; $bad++ }
if (Test-Path $cmdOut) { Write-Host ("  [OK] " + $cmdOut + "  (" + [math]::Round((Get-Item $cmdOut).Length/1KB,0) + " KB)") -ForegroundColor Green }
else { Write-Host "  [缺] steamcmd.zip" -ForegroundColor Red; $bad++ }

if ($bad -eq 0) {
    Write-Host ""
    Write-Host "  两个组件都齐了。接下来跑 打包两版.bat，它们会被打进安装包，" -ForegroundColor Cyan
    Write-Host "  安装时自动释放到 安装目录\tools\steam\ 。" -ForegroundColor Cyan
    exit 0
} else {
    Write-Host ""
    Write-Host "  还有组件没拉下来 —— 手动补齐上面提示的文件即可，打包脚本只认文件名。" -ForegroundColor Yellow
    exit 2
}
