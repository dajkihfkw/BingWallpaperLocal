<#
.SYNOPSIS
    在 Windows 上构建 BingWallpaperLocal（.NET Framework 4.8，WinExe）。

.DESCRIPTION
    构建脚本只在构建期使用，可以调用 msbuild / csc。
    运行时（生成的 exe）不依赖任何脚本宿主。

.PARAMETER Configuration
    Debug 或 Release，默认 Release。

.PARAMETER Output
    产物目录，默认 dist。

.EXAMPLE
    .\build.ps1
    .\build.ps1 -Configuration Debug
#>

[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [string]$Output = 'dist'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Definition
$Project  = Join-Path $RepoRoot 'src\BingWallpaperLocal\BingWallpaperLocal.csproj'
$Solution = Join-Path $RepoRoot 'BingWallpaperLocal.sln'
$OutDir   = Join-Path $RepoRoot $Output

Write-Host "==> 仓库根目录: $RepoRoot"
Write-Host "==> 配置: $Configuration"

if (-not (Test-Path $Project)) {
    throw "找不到项目文件: $Project"
}

$built = $false

# ---------------------------------------------------------------------------
# 1) 优先使用 Visual Studio / Build Tools 的 msbuild
# ---------------------------------------------------------------------------
function Find-MSBuild {
    $candidates = @()

    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $vswhere) {
        $found = & $vswhere -latest -products * `
            -requires Microsoft.Component.MSBuild `
            -find 'MSBuild\**\Bin\MSBuild.exe' 2>$null
        if ($found) { $candidates += $found }
    }

    $candidates += @(
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path $env:ProgramFiles 'Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\2019\Community\MSBuild\Current\Bin\MSBuild.exe')
    )

    foreach ($c in $candidates) {
        if ($c -and (Test-Path $c)) { return $c }
    }

    $cmd = Get-Command msbuild.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }

    return $null
}

$msbuild = Find-MSBuild

if ($msbuild) {
    Write-Host "==> 使用 MSBuild: $msbuild"
    & $msbuild $Solution /t:Restore,Build /p:Configuration=$Configuration /p:Platform='Any CPU' /v:minimal /nologo
    if ($LASTEXITCODE -ne 0) { throw "MSBuild 构建失败，退出码 $LASTEXITCODE" }
    $built = $true
}
else {
    # -----------------------------------------------------------------------
    # 2) 退回到 .NET SDK（dotnet build）
    # -----------------------------------------------------------------------
    $dotnet = Get-Command dotnet.exe -ErrorAction SilentlyContinue
    if ($dotnet) {
        Write-Host "==> 未找到 MSBuild，使用 dotnet SDK: $($dotnet.Source)"
        & $dotnet.Source build $Project -c $Configuration --nologo
        if ($LASTEXITCODE -ne 0) { throw "dotnet build 失败，退出码 $LASTEXITCODE" }
        $built = $true
    }
}

# ---------------------------------------------------------------------------
# 3) 最后手段：直接用 .NET Framework 自带的 csc.exe
# ---------------------------------------------------------------------------
if (-not $built) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (-not (Test-Path $csc)) {
        $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    if (-not (Test-Path $csc)) {
        throw '找不到 MSBuild、dotnet SDK 或 csc.exe。请安装 Visual Studio Build Tools 或 .NET SDK。'
    }

    Write-Host "==> 使用 csc.exe: $csc"
    $srcDir = Join-Path $RepoRoot 'src\BingWallpaperLocal'
    $sources = Get-ChildItem -Path $srcDir -Filter *.cs -Recurse |
        Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } |
        ForEach-Object { $_.FullName }

    $tmpOut = Join-Path $RepoRoot 'obj-csc'
    New-Item -ItemType Directory -Force -Path $tmpOut | Out-Null

    & $csc /nologo /target:winexe /platform:anycpu /optimize+ `
        /out:"$tmpOut\BingWallpaperLocal.exe" `
        /win32icon:"$srcDir\BingWallpaperLocal.ico" `
        /r:System.dll /r:System.Core.dll /r:System.Data.dll `
        /r:System.Drawing.dll /r:System.Net.Http.dll /r:System.Web.Extensions.dll `
        /r:System.Windows.Forms.dll /r:System.Xml.dll /r:System.Xml.Linq.dll `
        $sources

    if ($LASTEXITCODE -ne 0) { throw "csc 编译失败，退出码 $LASTEXITCODE" }

    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    Copy-Item "$tmpOut\BingWallpaperLocal.exe" (Join-Path $OutDir 'BingWallpaperLocal.exe') -Force
    $built = $true
}

# ---------------------------------------------------------------------------
# 收集产物
# ---------------------------------------------------------------------------
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$exe = Join-Path $OutDir 'BingWallpaperLocal.exe'

if (-not (Test-Path $exe)) {
    $found = Get-ChildItem -Path (Join-Path $RepoRoot 'src\BingWallpaperLocal') -Filter 'BingWallpaperLocal.exe' -Recurse |
        Where-Object { $_.FullName -match $Configuration } |
        Select-Object -First 1

    if (-not $found) {
        $found = Get-ChildItem -Path (Join-Path $RepoRoot 'src\BingWallpaperLocal') -Filter 'BingWallpaperLocal.exe' -Recurse |
            Select-Object -First 1
    }

    if (-not $found) { throw '构建完成，但找不到 BingWallpaperLocal.exe' }

    Copy-Item $found.FullName $exe -Force
}

Write-Host "==> 产物: $exe"

# ---------------------------------------------------------------------------
# 校验 PE 子系统：必须是 Windows GUI (2)，不能是 Console (3)
# ---------------------------------------------------------------------------
$bytes = [System.IO.File]::ReadAllBytes($exe)
$peOffset = [System.BitConverter]::ToInt32($bytes, 0x3C)
$subsystem = [System.BitConverter]::ToUInt16($bytes, $peOffset + 24 + 68)

Write-Host "==> PE 子系统: $subsystem"
if ($subsystem -ne 2) {
    throw "产物不是 Windows GUI 子系统（期望 2，实际 $subsystem）。"
}

# ---------------------------------------------------------------------------
# 校验图标：.rsrc 中必须同时存在 RT_ICON(3) 与 RT_GROUP_ICON(14)
# 缺失图标不会让构建失败，只会在资源管理器里显示空白图标，所以必须显式检查。
# ---------------------------------------------------------------------------
$numSections = [System.BitConverter]::ToUInt16($bytes, $peOffset + 6)
$optSize     = [System.BitConverter]::ToUInt16($bytes, $peOffset + 20)
$secStart    = $peOffset + 24 + $optSize

$rsrcRaw = 0
for ($i = 0; $i -lt $numSections; $i++) {
    $o = $secStart + ($i * 40)
    $name = [System.Text.Encoding]::ASCII.GetString($bytes, $o, 8).TrimEnd([char]0)
    if ($name -eq '.rsrc') {
        $rsrcRaw = [System.BitConverter]::ToUInt32($bytes, $o + 20)
    }
}

if ($rsrcRaw -eq 0) {
    throw '产物没有 .rsrc 节：图标未嵌入。'
}

$named   = [System.BitConverter]::ToUInt16($bytes, $rsrcRaw + 12)
$idCount = [System.BitConverter]::ToUInt16($bytes, $rsrcRaw + 14)
$types   = @()
for ($i = 0; $i -lt ($named + $idCount); $i++) {
    $entryOff = $rsrcRaw + 16 + ($i * 8)
    $types += [System.BitConverter]::ToUInt16($bytes, $entryOff)
}

Write-Host "==> 资源类型 ID: $($types -join ', ')"
if ($types -notcontains 3)  { throw '缺少 RT_ICON(3)：图标未嵌入。' }
if ($types -notcontains 14) { throw '缺少 RT_GROUP_ICON(14)：图标未嵌入。' }
Write-Host '==> 图标已嵌入 (RT_ICON + RT_GROUP_ICON)'

# ---------------------------------------------------------------------------
# 离线自检
# ---------------------------------------------------------------------------
if ($Configuration -eq 'Release') {
    Write-Host '==> 运行 --selftest（离线，不安装，不改壁纸）'
    $p = Start-Process -FilePath $exe -ArgumentList '--selftest' -NoNewWindow -Wait -PassThru
    if ($p.ExitCode -ne 0) {
        throw "自检未通过，退出码 $($p.ExitCode)"
    }
    Write-Host '==> 自检通过'
}

# ---------------------------------------------------------------------------
# 打包 + 校验和
# ---------------------------------------------------------------------------
if ($Configuration -eq 'Release') {
    $zip = Join-Path $OutDir 'BingWallpaperLocal-v2.0.zip'
    if (Test-Path $zip) { Remove-Item $zip -Force }

    $stage = Join-Path $OutDir 'stage'
    if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null

    Copy-Item $exe (Join-Path $stage 'BingWallpaperLocal.exe') -Force
    Copy-Item (Join-Path $RepoRoot 'README.md') (Join-Path $stage 'README.md') -Force -ErrorAction SilentlyContinue
    Copy-Item (Join-Path $RepoRoot 'LICENSE') (Join-Path $stage 'LICENSE') -Force -ErrorAction SilentlyContinue

    Compress-Archive -Path "$stage\*" -DestinationPath $zip -Force
    Remove-Item $stage -Recurse -Force

    $hash = Get-FileHash -Path $exe -Algorithm SHA256
    $sumLine = '{0}  BingWallpaperLocal.exe' -f $hash.Hash.ToLowerInvariant()
    Set-Content -Path (Join-Path $OutDir 'SHA256SUMS.txt') -Value $sumLine -Encoding ASCII

    Write-Host "==> 压缩包: $zip"
    Write-Host "==> SHA256SUMS.txt 已生成"
}

Write-Host '==> 完成'
