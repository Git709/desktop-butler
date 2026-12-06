# 桌面管家 一键编译脚本
# 用法：在本目录右键「使用 PowerShell 运行」，或终端里执行  .\build.ps1
# 依赖：Windows 自带的 .NET Framework 4.x 编译器 csc.exe，不需要装 Visual Studio
#      如果 PowerShell 拦截脚本，先执行  Set-ExecutionPolicy -Scope Process Bypass

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$out  = Join-Path $root "桌面管家.exe"

# --- 1. 找编译器 ---
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "找不到 csc.exe，请确认系统装的是 Windows + .NET Framework 4.x" }

# --- 2. 编译中的 exe 会占用文件，先关掉 ---
Get-Process -Name "桌面管家" -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); $_.WaitForExit(3000) }

# --- 3. 资源（收款码缺了就跳过，方便你自己换图或直接不要）---
$res = @(
    "/resource:$root\src\app.ico,DeskSuite.AppIcon.ico"
)
foreach ($qr in @(@("qr-alipay.png", "DeskSuite.QrAlipay"), @("qr-wechat.png", "DeskSuite.QrWechat"))) {
    $p = Join-Path $root "src\$($qr[0])"
    if (Test-Path $p) { $res += "/resource:$p,$($qr[1])" }
    else { Write-Host "  · 未找到 src\$($qr[0])，跳过该资源" }
}

# --- 4. 编译 ---
$opts = @(
    "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/codepage:65001",
    "/main:DeskSuite.Program",
    "/win32icon:$root\src\app.ico",
    "/win32manifest:$root\src\app.manifest"
) + $res + @(
    "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll"
)

$src = @(
    "src\Program.cs", "src\Widget.cs", "src\Dock.cs", "src\Suite.cs", "src\FlatDialog.cs", "src\Donate.cs"
) | ForEach-Object { Join-Path $root $_ }

Write-Host "正在编译 …"
& $csc @opts "/out:$out" @src
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }

Write-Host ""
Write-Host "完成：$out" -ForegroundColor Green
Write-Host ("大小：{0:N0} 字节" -f (Get-Item $out).Length)