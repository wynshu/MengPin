$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Version = '3.11'
$Url = "https://downloads.sourceforge.net/project/nsis/NSIS%203/$Version/nsis-$Version.zip"
$ExpectedSha256 = 'c7d27f780ddb6cffb4730138cd1591e841f4b7edb155856901cdf5f214394fa1'
$Tools = Join-Path $Root '.tools'
$Zip = Join-Path $env:TEMP "nsis-$Version.zip"
New-Item -ItemType Directory -Force $Tools | Out-Null

if (-not (Test-Path $Zip) -or (Get-FileHash $Zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $ExpectedSha256) {
    Write-Host "从 NSIS 官方 SourceForge 下载 $Url"
    curl.exe -L --fail --connect-timeout 20 --max-time 180 -sS -o $Zip $Url
    if ($LASTEXITCODE -ne 0) { throw 'NSIS 下载失败' }
}
$actual = (Get-FileHash $Zip -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actual -ne $ExpectedSha256) { throw "NSIS SHA-256 不匹配：$actual" }
Expand-Archive -LiteralPath $Zip -DestinationPath $Tools -Force
Write-Host "NSIS 已准备：$Tools\nsis-$Version\makensis.exe"
