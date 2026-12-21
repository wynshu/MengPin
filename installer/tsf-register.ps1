param(
    [string]$Dll = "",
    [switch]$NoUac
)

$ErrorActionPreference = "Stop"
$clsid = "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"
$profileGuid = "{B4E92C77-3A1D-4E58-9F60-7C2D8A5B1E93}"
$tip = "0804:$clsid$profileGuid"

if (-not $Dll) { $Dll = Join-Path $PSScriptRoot "MengPinTsf.dll" }
if (-not (Test-Path $Dll)) { throw "找不到 MengPinTsf.dll：$Dll" }
$Dll = (Resolve-Path $Dll).Path
$dir = Split-Path -Parent $Dll
$ico = Join-Path $dir "MengPinTsf.ico"
if (-not (Test-Path $ico)) {
    $src = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "src\LocalIME.App\Assets\app.ico"
    if (Test-Path $src) { Copy-Item $src $ico -Force }
}

$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
$elevate = Join-Path $PSScriptRoot "elevate.ps1"

if (-not $isAdmin) {
    if ($NoUac) { throw "注册 TSF 需要管理员权限" }
    $p = Start-Process powershell.exe -Verb RunAs -PassThru -Wait -ArgumentList @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$elevate`"", "-Dll", "`"$Dll`"", "-Mode", "register"
    )
    if ($p.ExitCode -ne 0) { throw "管理员注册失败，退出码 $($p.ExitCode)" }
} else {
    & $elevate -Dll $Dll -Mode register
    if ($LASTEXITCODE -ne 0) { throw "管理员注册失败" }
}

Add-Type -Namespace MengPin -Name Native -MemberDefinition @'
[DllImport("input.dll", CharSet = CharSet.Unicode, SetLastError = true)]
public static extern bool InstallLayoutOrTip(string psz, uint dwFlags);
'@
if (-not [MengPin.Native]::InstallLayoutOrTip($tip, 0)) {
    $code = [Runtime.InteropServices.Marshal]::GetLastWin32Error()
    throw "InstallLayoutOrTip 失败，错误码 $code"
}
Start-Sleep -Milliseconds 300
$found = $false
foreach ($lang in Get-WinUserLanguageList) {
    if (@($lang.InputMethodTips) -contains $tip) { $found = $true }
}
if (-not $found) { throw "输入法未出现在用户语言列表：$tip" }
"已注册：$tip"
"按 Win+Space 选择「萌拼输入法」，任务栏日期旁会显示输入法指示器。"
