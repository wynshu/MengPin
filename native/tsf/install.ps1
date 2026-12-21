$ErrorActionPreference = "Stop"
$clsid = "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"
$profileGuid = "{B4E92C77-3A1D-4E58-9F60-7C2D8A5B1E93}"
$tip = "0804:$clsid$profileGuid"

function Find-TsfDll {
    foreach ($p in @((Join-Path $PSScriptRoot "MengPinTsf.dll"), (Join-Path $PSScriptRoot "..\build\MengPinTsf.dll"))) {
        if (Test-Path $p) { return (Resolve-Path $p).Path }
    }
    return $null
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    $dll = Find-TsfDll
    if (-not $dll) { & (Join-Path $PSScriptRoot "build.ps1") }
    "Requesting administrator rights (click Yes on UAC)..."
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-Elevated")
    if ($p.ExitCode -ne 0) { throw "elevated registration failed: $($p.ExitCode)" }
} else {
    $dll = Find-TsfDll
    if (-not $dll) {
        & (Join-Path $PSScriptRoot "build.ps1")
        $dll = Find-TsfDll
    }
    if (-not $dll) { throw "MengPinTsf.dll not found" }
    $ico = Join-Path (Split-Path -Parent $dll) "MengPinTsf.ico"
    if (-not (Test-Path $ico)) {
        $src = Join-Path (Split-Path -Parent (Split-Path -Parent (Split-Path -Parent $dll))) "src\LocalIME.App\Assets\app.ico"
        if (Test-Path $src) { Copy-Item $src $ico -Force }
    }
    & "$env:WINDIR\System32\regsvr32.exe" /s "`"$dll`""
    if ($LASTEXITCODE -ne 0) { throw "regsvr32 failed: $LASTEXITCODE" }
    if ($args -contains "-Elevated") { exit 0 }
}

Add-Type -Namespace MengPin -Name Native -MemberDefinition @'
[DllImport("input.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool InstallLayoutOrTip(string psz, uint dwFlags);
'@
if (-not [MengPin.Native]::InstallLayoutOrTip($tip, 0)) {
    $code = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw "InstallLayoutOrTip failed: $code"
}
Start-Sleep -Milliseconds 300
$found = $false
foreach ($lang in Get-WinUserLanguageList) {
    if (@($lang.InputMethodTips) -contains $tip) { $found = $true }
}
if (-not $found) { throw "TSF registered but profile missing from user input list: $tip" }
"Installed: $tip"
"Press Win+Space and pick 萌拼输入法."
