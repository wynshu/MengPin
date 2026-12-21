param(
    [string]$Dll = "",
    [switch]$NoUac
)

$ErrorActionPreference = "Stop"
$clsid = "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"

if (-not $Dll) { $Dll = Join-Path $PSScriptRoot "MengPinTsf.dll" }
if (-not (Test-Path $Dll)) { $Dll = "" }

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$elevate = Join-Path $PSScriptRoot "elevate.ps1"

$args2 = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$elevate`"", "-Mode", "unregister")
if ($Dll) { $args2 += @("-Dll", "`"$Dll`"") }

if (-not $isAdmin) {
    if ($NoUac) { throw "注销 TSF 需要管理员权限" }
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList $args2
    if ($p.ExitCode -ne 0) { throw "管理员注销失败，退出码 $($p.ExitCode)" }
} else {
    & $elevate -Mode unregister
}

$profileKey = "HKCU:\Control Panel\International\User Profile\zh-Hans-CN"
if (Test-Path $profileKey) {
    $item = Get-Item $profileKey
    foreach ($name in @($item.GetValueNames())) {
        if ($name -like "*$clsid*") { Remove-ItemProperty -Path $profileKey -Name $name -Force }
    }
}
Remove-Item "HKCU:\Software\Microsoft\CTF\TIP\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item "HKCU:\Software\Microsoft\CTF\Assemblies\0x00000804\$clsid" -Recurse -Force -ErrorAction SilentlyContinue
"已注销。注销后重新登录或重启资源管理器可刷新输入法列表。"
