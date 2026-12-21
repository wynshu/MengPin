param(
    [string]$Dll = "",
    [Parameter(Mandatory = $true)][ValidateSet("register", "unregister")][string]$Mode
)

$ErrorActionPreference = "Stop"
$clsid = "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"
$sysnative = Join-Path $env:WINDIR "Sysnative\regsvr32.exe"
$regsvr = Join-Path $env:WINDIR "System32\regsvr32.exe"
if (Test-Path $sysnative) { $regsvr = $sysnative }

if ($Mode -eq "register") {
    if (-not (Test-Path $Dll)) { exit 2 }
    & $regsvr /s "`"$Dll`""
    if ($LASTEXITCODE -ne 0) { exit 3 }
} else {
    if ($Dll -and (Test-Path $Dll)) { & $regsvr /s /u "`"$Dll`"" }
    Remove-Item "HKLM:\SOFTWARE\Microsoft\CTF\TIP\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
}
exit 0
