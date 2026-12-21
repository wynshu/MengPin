$ErrorActionPreference = "Stop"
$clsid = "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"
$dll = Join-Path $PSScriptRoot "MengPinTsf.dll"
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    "Requesting administrator rights (click Yes on UAC)..."
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-RegisterOnly")
    if ($p.ExitCode -ne 0) { throw "elevated unregister failed: $($p.ExitCode)" }
} else {
    if (Test-Path $dll) {
        & "$env:WINDIR\System32\regsvr32.exe" /s /u "`"$dll`""
    }
    Remove-Item "HKLM:\SOFTWARE\Microsoft\CTF\TIP\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
    if ($args -contains "-RegisterOnly") { exit 0 }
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
