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
    "Requesting administrator rights (click Yes on UAC)..."
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-Elevated")
    if ($p.ExitCode -ne 0) { throw "elevated unregister failed: $($p.ExitCode)" }
} else {
    $dll = Find-TsfDll
    if ($dll) { & "$env:WINDIR\System32\regsvr32.exe" /s /u "`"$dll`"" }
    Remove-Item "HKLM:\SOFTWARE\Microsoft\CTF\TIP\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
    if ($args -contains "-Elevated") { exit 0 }
}

$profileKey = "HKCU:\Control Panel\International\User Profile\zh-Hans-CN"
if (Test-Path $profileKey) {
    $item = Get-Item $profileKey
    foreach ($name in @($item.GetValueNames())) {
        if ($name -like "*$clsid*") {
            Remove-ItemProperty -Path $profileKey -Name $name -Force
            "Removed user input entry: $name"
        }
    }
}
Remove-Item "HKCU:\Software\Microsoft\CTF\TIP\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item "HKCU:\Software\Microsoft\CTF\Assemblies\0x00000804\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
"Uninstalled. Sign out and back in (or restart Explorer) to refresh the input list."
