param(
    [string]$ExeDir = (Join-Path $PSScriptRoot '..\src\LocalIME.App\bin\Release\net10.0-windows'),
    [switch]$KeepRunning
)
# 端到端测试：启动 萌拼输入法 + 一个自建 WinForms 文本框宿主，用真实按键事件驱动，逐条校验文本结果。
# 每次运行都会清空用户词库，保证结果可复现。
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type @"
using System; using System.Runtime.InteropServices; using System.Text; using System.Threading;
public static class E2E {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int n);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  public static string Title(IntPtr h){ var sb=new StringBuilder(256); GetWindowText(h,sb,256); return sb.ToString(); }
  public static void Tap(byte vk){ keybd_event(vk,0,0,UIntPtr.Zero); Thread.Sleep(40); keybd_event(vk,0,2,UIntPtr.Zero); }
  public static void Combo(byte mod, byte key){
    keybd_event(mod,0,0,UIntPtr.Zero); Thread.Sleep(60);
    keybd_event(key,0,0,UIntPtr.Zero); Thread.Sleep(60);
    keybd_event(key,0,2,UIntPtr.Zero); Thread.Sleep(50);
    keybd_event(mod,0,2,UIntPtr.Zero); Thread.Sleep(80);
  }
  public static void ComboRev(byte key, byte mod){
    keybd_event(key,0,0,UIntPtr.Zero); Thread.Sleep(60);
    keybd_event(mod,0,0,UIntPtr.Zero); Thread.Sleep(60);
    keybd_event(mod,0,2,UIntPtr.Zero); Thread.Sleep(50);
    keybd_event(key,0,2,UIntPtr.Zero); Thread.Sleep(80);
  }
  public static bool Activate(IntPtr h){
    ShowWindow(h, 9);
    uint pid; uint tid = GetWindowThreadProcessId(h, out pid);
    uint my = GetCurrentThreadId();
    AttachThreadInput(my, tid, true);
    BringWindowToTop(h); SetForegroundWindow(h);
    AttachThreadInput(my, tid, false);
    Thread.Sleep(200);
    if (GetForegroundWindow() != h) { Tap(0x12); Thread.Sleep(120); SetForegroundWindow(h); Thread.Sleep(200); }
    return GetForegroundWindow() == h;
  }
}
"@

$imeExe = (Resolve-Path (Join-Path $ExeDir 'MengPin.exe')).Path
$hostExe = (Resolve-Path (Join-Path $PSScriptRoot 'LocalIME.TestHost\bin\Release\net10.0-windows\LocalIME.TestHost.exe')).Path
$outFile = Join-Path $env:TEMP 'localime_host.txt'
$logFile = Join-Path $ExeDir 'data\ime.log'
$userDict = Join-Path $ExeDir 'config\user_dict.tsv'

Get-Process -Name 'MengPin', '萌拼', 'LocalIME', 'LocalIME.TestHost' -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
Remove-Item $outFile, $logFile, $userDict -ErrorAction SilentlyContinue

$env:LOCALIME_DEBUG = '1'
$ime = Start-Process $imeExe -PassThru
Remove-Item Env:LOCALIME_DEBUG
# 等词库加载完成（日志里出现“启动成功”再继续；现在带细胞词库加载约 5~6 秒，最多等 25 秒）
$ready = $false
for ($i = 0; $i -lt 500; $i++) {
    if ((Test-Path $logFile) -and (Select-String -Path $logFile -Pattern '启动成功' -Quiet -ErrorAction SilentlyContinue)) { $ready = $true; break }
    Start-Sleep -Milliseconds 50
}
if (-not $ready) { throw '萌拼启动超时（日志里没等到“启动成功”）' }
Start-Sleep -Milliseconds 200

$hostProc = Start-Process $hostExe -ArgumentList "`"$outFile`"" -PassThru
$hwnd = [IntPtr]::Zero
for ($i = 0; $i -lt 60; $i++) { $hostProc.Refresh(); if ($hostProc.MainWindowHandle -ne 0) { $hwnd = $hostProc.MainWindowHandle; break }; Start-Sleep -Milliseconds 100 }
if ($hwnd -eq [IntPtr]::Zero) { throw '测试宿主窗口未出现' }
Start-Sleep -Milliseconds 400
if (-not [E2E]::Activate($hwnd)) { throw "无法把测试宿主切到前台（当前前台：$([E2E]::Title([E2E]::GetForegroundWindow()))）" }

$ws = New-Object -ComObject WScript.Shell
$script:results = @()
$script:fgLost = 0
$script:exp = ''

function Get-HostText {
    for ($i = 0; $i -lt 3; $i++) {
        try { return [IO.File]::ReadAllText($outFile, [Text.Encoding]::UTF8) } catch { Start-Sleep -Milliseconds 30 }
    }
    return ''
}
function Check([string]$name) {
    $expected = $script:exp
    $actual = ''
    for ($i = 0; $i -lt 40; $i++) { $actual = Get-HostText; if ($actual -ceq $expected) { break }; Start-Sleep -Milliseconds 50 }
    $fg = [E2E]::GetForegroundWindow()
    $fgOk = ($fg -eq $hwnd)
    if (-not $fgOk) { $script:fgLost++ }
    $ok = ($actual -ceq $expected) -and $fgOk
    $script:results += [pscustomobject]@{ Case = $name; Pass = $ok; Expected = $expected; Actual = $actual; FgOk = $fgOk }
    $tag = if ($ok) { 'PASS' } else { 'FAIL' }
    Write-Host ("[{0}] {1} | 期望=<{2}> 实际=<{3}>{4}" -f $tag, $name, $expected, $actual, $(if ($fgOk) { '' } else { " [前台丢失: $([E2E]::Title($fg))]" }))
}
function Send([string]$keys, [int]$wait = 350) {
    if ([E2E]::GetForegroundWindow() -ne $hwnd) { [void][E2E]::Activate($hwnd) }
    $ws.SendKeys($keys)
    Start-Sleep -Milliseconds $wait
}

# ========== 翻页（最前面做，此时用户词库还是干净的） ==========
# 干净列表: 是 时 事 实 十 | 师 使 屎 世 始 | 失 士 湿 石 识 ...
Send 'shi' 250
Send '{PGDN}' 250
Send '{PGDN}' 250
Send '-' 250
Send '1' 300
$script:exp += '师'
Check '翻页: shi + PGDN×2 + PGUP + 1 → 师'

# 学会“师”后它会被置顶：师 是 时 事 实 | 十 使 屎 世 始 | 失 士 湿 石 识 ...
Send 'shi' 250
Send '{PGDN}' 250
Send '{PGDN}' 250
Send '1' 300
$script:exp += '失'
Check '翻页: shi + PGDN×2 + 1 → 失（师已置顶）'

# ========== 中文模式：全拼 + 空格提交 ==========
Send 'nihao' 220
Send ' '
$script:exp += '你好'
Check '中文: nihao+空格'

Send 'dy ' 350
$script:exp += '抖音'
Check '高频简拼: dy + 空格 → 抖音'

Send 'nh ' 350
$script:exp += '你好'
Check '高频简拼: nh + 空格 → 你好'

Send 'dd ' 350
$script:exp += '等等'
Check '高频简拼: dd + 空格 → 等等'

Send 'v1{+}2*3 ' 450
$script:exp += '7'
Check 'V 模式: v1+2*3 + 空格 → 7'

# ========== 轻按 Shift 切到英文 ==========
if ([E2E]::GetForegroundWindow() -ne $hwnd) { [void][E2E]::Activate($hwnd) }
[E2E]::Tap(0x10)
Start-Sleep -Milliseconds 350
Send 'hello world' 500
$script:exp += 'hello world'
Check '英文: hello world'

# ========== 切回中文 ==========
if ([E2E]::GetForegroundWindow() -ne $hwnd) { [void][E2E]::Activate($hwnd) }
[E2E]::Tap(0x10)
Start-Sleep -Milliseconds 350
Send 'zhongguo ' 350
$script:exp += '中国'
Check '中文: zhongguo'

Send 'wodediannao ' 350
$script:exp += '我的电脑'
Check '中文: wodediannao'

Send 'sjz ' 350
$script:exp += '石家庄'
Check '中文: 简拼 sjz'

# ========== 智能纠错：相邻字母颠倒 huanchegn → huancheng ==========
Send 'huanchegn' 300
Send ' ' 350
$script:exp += '换成'
Check '智能纠错: huanchegn + 空格 → 换成'

# ========== 模糊音：平翘舌 zongguo → 中国 ==========
Send 'zongguo' 300
Send ' ' 350
$script:exp += '中国'
Check '模糊音: zongguo + 空格 → 中国'

# ========== 模糊音：平翘舌 senme → 什么 ==========
Send 'senme' 300
Send ' ' 350
$script:exp += '什么'
Check '模糊音: senme + 空格 → 什么'

# ========== 混拼：首字母 + 全拼 d + man → 动漫 ==========
Send 'dman' 300
Send ' ' 350
$script:exp += '动漫'
Check '混拼: dman + 空格 → 动漫'

# ========== 组词中按回车：拼音原文当英文上屏 ==========
Send 'nihao' 300
Send '{ENTER}' 350
$script:exp += 'nihao'
Check '回车: nihao + Enter → 原文 nihao'

# ========== 组词中轻按 Shift：原文上屏并切到英文 ==========
Send 'wode' 300
[E2E]::Tap(0xA0); Start-Sleep -Milliseconds 350
$script:exp += 'wode'
Check '组词中按 Shift: 原文 wode 上屏并切英文'
Send 'ok' 350
$script:exp += 'ok'
Check '组词中 Shift 之后已是英文: ok 直接上屏'
[E2E]::Tap(0xA0); Start-Sleep -Milliseconds 350
Send 'nihao ' 350
$script:exp += '你好'
Check '再按 Shift 切回中文: nihao + 空格 → 你好'

# ========== 中文模式 Shift+字母：直接上屏大写 ==========
Send 'H' 300
$script:exp += 'H'
Check '中文: Shift+H 直接上屏大写'

# ========== 中文标点 ==========
Send ',' 300
$script:exp += '，'
Check '中文标点: 逗号'

# ========== 非组合状态数字直接上屏 ==========
Send '1' 300
$script:exp += '1'
Check '中文(空闲): 数字 1 直接上屏'
Send '{BACKSPACE}' 300
$script:exp = $script:exp.Substring(0, $script:exp.Length - 1)
Check '退格删除 1'

# ========== 数字选词：选第 2 候选 ==========
Send 'nihao' 220
Send '2' 350
$script:exp += '利好'
Check '数字选词: nihao 选第2候选'

# ========== Esc 取消组合 ==========
Send 'zhongguo' 250
Send '{ESC}' 250
Check 'Esc 取消组合: 不应有输出'

# ========== Esc 后状态正常 ==========
Send 'zhongguo ' 350
$script:exp += '中国'
Check 'Esc 后继续正常输入'

# ========== 轻按 Shift 切到英文 ==========
[E2E]::Tap(0xA0); Start-Sleep -Milliseconds 350
Send 'ok' 350
$script:exp += 'ok'
Check '轻按 Shift 切英文: ok'

# ========== 再轻按 Shift 切回中文 ==========
[E2E]::Tap(0xA0); Start-Sleep -Milliseconds 350
Send 'nihao ' 350
$script:exp += '你好'
Check '再按 Shift 切回中文: nihao'

# ========== → 选中第 2 候选后空格提交 ==========
Send 'nihao' 250
Send '{RIGHT}' 250
Send ' ' 300
$script:exp += '利好'
Check '方向键选词: nihao + → + 空格'

# 说明：Ctrl+Shift 现在原样放行给 Windows 用来切换输入法（萌拼不再占用它切中英文），
# 所以这里不再有 Ctrl+Shift 切中英的用例——真按 Ctrl+Shift 会触发系统切换键盘布局，不适合用文本宿主做断言。

# ========== 联想词：zhongguo + 空格 → 中国，弹出联想（中国人…），按 1 选第一个 ==========
Send 'zhongguo ' 350
$script:exp += '中国'
Check '联想前置: zhongguo + 空格 → 中国'
Send '1' 350
$script:exp += '中国人'
Check '联想词: 按 1 选第一个联想 → 中国人'

# ========== 简拼整句：wsmbzd → 为什么不知道 ==========
Send 'wsmbzd ' 350
$script:exp += '为什么不知道'
Check '简拼整句: wsmbzd + 空格 → 为什么不知道'

$summary = $script:results
Write-Host ''
Write-Host ("==== 共 {0} 项，通过 {1} 项，失败 {2} 项，前台丢失 {3} 次 ====" -f $summary.Count, ($summary | Where-Object Pass).Count, ($summary | Where-Object { -not $_.Pass }).Count, $script:fgLost)

if (-not $KeepRunning) {
    Get-Process -Name 'MengPin', '萌拼', 'LocalIME', 'LocalIME.TestHost' -ErrorAction SilentlyContinue | Stop-Process -Force
}
if (($summary | Where-Object { -not $_.Pass }).Count -gt 0) { exit 1 }