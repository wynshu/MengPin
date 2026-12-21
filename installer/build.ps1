param(
    [string]$Makensis = ""
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
Set-Location $Root

if (-not $Makensis) {
    $Makensis = Join-Path $Root '.tools\nsis-3.11\makensis.exe'
}
if (-not (Test-Path $Makensis)) {
    Write-Host '首次构建：准备官方 NSIS 便携编译器…'
    & (Join-Path $PSScriptRoot 'fetch-nsis.ps1')
}
if (-not (Test-Path $Makensis)) {
    throw '找不到 makensis.exe。请安装 NSIS 3.11，或用 -Makensis 指定路径。'
}

Write-Host '关闭正在运行的萌拼并清理旧的发布输出…'
Get-Process -Name 'MengPin', '萌拼', 'LocalIME' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400
if (Test-Path 'dist') { Remove-Item 'dist' -Recurse -Force }
New-Item -ItemType Directory -Force 'dist', 'release' | Out-Null

Write-Host '编译原生 C++17 / TSF 输入法…'
& (Join-Path $PSScriptRoot '..\native\tsf\build.ps1')

Write-Host '发布自包含的 64 位 Windows 程序（目标电脑无需安装 .NET）…'
dotnet publish src/LocalIME.App/LocalIME.App.csproj `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:DebugType=none `
    -o dist --nologo -v minimal
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败' }

# 发布产物不得携带开发机的个人配置、学习记录或日志。
foreach ($forbidden in @('dist/config', 'dist/data/user_dict.tsv', 'dist/data/settings.tsv', 'dist/data/ime.log', 'dist/data/caret_anchor.tsv')) {
    if (Test-Path $forbidden) { Remove-Item $forbidden -Recurse -Force }
}

foreach ($required in @('dist/MengPin.exe', 'dist/data/MengPin.dict.tsv', 'dist/data/word_pairs.tsv', 'dist/data/cells/MengPin.Anime.tsv', 'native/build/MengPinTsf.dll', 'native/build/MengPinTsf.ico', 'installer/tsf-elevate.ps1', 'installer/tsf-register.ps1', 'installer/tsf-unregister.ps1', 'installer/tsf-register.cmd', 'installer/tsf-unregister.cmd', 'LICENSE', 'licenses/THIRD_PARTY_NOTICES.md', 'components/skins/anime-purple.json')) {
    if (-not (Test-Path $required)) { throw "缺少打包文件：$required" }
}
foreach ($forbidden in @('dist/config', 'dist/data/user_dict.tsv', 'dist/data/settings.tsv', 'dist/data/ime.log', 'dist/data/caret_anchor.tsv')) {
    if (Test-Path $forbidden) { throw "发布目录残留用户数据：$forbidden" }
}

Write-Host "使用 NSIS 编译图形安装包：$Makensis"
$nsiPath = Join-Path $Root 'installer/MengPin.nsi'
$nsiText = [IO.File]::ReadAllText($nsiPath)
[IO.File]::WriteAllText($nsiPath, $nsiText, [Text.UTF8Encoding]::new($true))
& $Makensis /V3 installer/MengPin.nsi
if ($LASTEXITCODE -ne 0) { throw 'NSIS 编译失败' }

$setup = Join-Path $Root 'release/MengPinSetup.exe'
$hash = (Get-FileHash $setup -Algorithm SHA256).Hash.ToLowerInvariant()
$hash | Set-Content -LiteralPath "$setup.sha256" -Encoding ascii
@(
    "MengPinSetup.exe SHA-256"
    $hash
    ""
    "文件大小：$((Get-Item $setup).Length) 字节"
) | Set-Content -LiteralPath 'release/SHA256.txt' -Encoding utf8

Write-Host ''
Write-Host "安装包已生成：$setup"
Write-Host "SHA-256：$hash"
