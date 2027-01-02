# 用 Windows 自带的 C# 编译器构建，不下载任何东西。
# 用法：.\build.ps1          只编译
#       .\build.ps1 -Test    编译并运行单元测试
#       .\build.ps1 -E2E     另外运行端到端测试（会短暂弹出测试窗口并模拟按键）
param([switch]$Test, [switch]$E2E)
$ErrorActionPreference = 'Stop'
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$bin = Join-Path $PSScriptRoot 'bin'
$src = Join-Path $PSScriptRoot 'src'
New-Item -ItemType Directory -Force $bin | Out-Null

$common = @('/nologo', '/codepage:65001', '/utf8output', '/platform:anycpu', '/optimize+', '/warn:4',
    "/win32manifest:$src\app.manifest",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Web.Extensions.dll',
    "/win32icon:$PSScriptRoot\icons\Eye.ico")
Get-ChildItem (Join-Path $PSScriptRoot 'icons') -Filter *.ico | ForEach-Object { $common += "/resource:$($_.FullName),FarSeer.icons.$($_.Name)" }

& $csc @common /target:winexe "/out:$bin\FarSeer.exe" "/recurse:$src\*.cs"
if ($LASTEXITCODE -ne 0) { throw '编译失败' }
Write-Host "已生成 $bin\FarSeer.exe"

if ($Test -or $E2E) {
    $lib = Get-ChildItem $src -Recurse -Filter *.cs | Where-Object Name -ne 'Program.cs' | ForEach-Object FullName
    & $csc @common /target:exe "/out:$bin\FarSeer.Tests.exe" $lib "$PSScriptRoot\tests\*.cs"
    if ($LASTEXITCODE -ne 0) { throw '测试编译失败' }
    $testArgs = @(); if ($E2E) { $testArgs += '--e2e' }
    & "$bin\FarSeer.Tests.exe" @testArgs
    if ($LASTEXITCODE -ne 0) { throw '测试未通过' }
}
