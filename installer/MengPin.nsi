Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "nsDialogs.nsh"
!include "FileFunc.nsh"

!define APP_NAME "MengPin 萌拼输入法"
!define APP_VERSION "0.12.1"
!define APP_PUBLISHER "MengPin contributors"
!define APP_EXE "MengPin.exe"
!define TIP_KEY "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\LanguageProfile\0x00000804\{B4E92C77-3A1D-4E58-9F60-7C2D8A5B1E93}"

Name "${APP_NAME}"
OutFile "..\release\MengPinSetup.exe"
InstallDir "$PROGRAMFILES64\MengPin"
InstallDirRegKey HKCU "Software\MengPin" "InstallDir"
RequestExecutionLevel admin
SetCompressor /SOLID lzma
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "0.12.1.0"
VIAddVersionKey "ProductName" "${APP_NAME}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey "FileDescription" "${APP_NAME} 安装程序"
VIAddVersionKey "FileVersion" "${APP_VERSION}"
VIAddVersionKey "LegalCopyright" "Copyright (c) 2026 MengPin contributors. GPL-3.0."

!define MUI_ICON "..\src\LocalIME.App\Assets\app.ico"
!define MUI_UNICON "..\src\LocalIME.App\Assets\app.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "欢迎安装萌拼输入法"
!define MUI_WELCOMEPAGE_TEXT "萌拼是一款本地运行的拼音输入法，提供六套界面皮肤。$\r$\n$\r$\n安装过程不会上传你的词库或输入记录。"
!define MUI_LICENSEPAGE_TEXT_TOP "萌拼以 GPL-3.0-only 开源。继续安装前请阅读许可证。"
!define MUI_DIRECTORYPAGE_TEXT_TOP "请选择萌拼输入法的安装位置（默认 C:\Program Files\MengPin）。安装程序启动时会请求一次管理员权限，用于静默注册系统输入法；个人设置与词库会保存在当前用户的 AppData 目录。"
!define MUI_FINISHPAGE_TITLE "安装完成"
!define MUI_FINISHPAGE_TEXT "萌拼已静默注册为系统输入法。$\r$\n$\r$\n按 Win+Space 选择「萌拼输入法」，任务栏日期旁会出现输入法指示器；也可以直接点任务栏的输入法图标切换。$\r$\n$\r$\n如需开启双拼：打开「萌拼设置」→ 高级 → 双拼输入 → 选择「萌拼双拼」。$\r$\n$\r$\n如果之后输入法列表里找不到萌拼，请双击安装目录下的 tsf\register.cmd 重新注册。"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\LICENSE"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
UninstPage custom un.ConfigPage un.ConfigPageLeave
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

Var RemoveConfig
Var RemoveConfigCheckbox

Function un.onInit
    ; 静默卸载默认保留；/REMOVECONFIG=1 与勾选复选框等价，便于自动化验证。
    ${GetOptions} $CMDLINE "/REMOVECONFIG=" $RemoveConfig
FunctionEnd

Function un.ConfigPage
    !insertmacro MUI_HEADER_TEXT "个人配置" "选择卸载后是否保留个人数据"
    nsDialogs::Create 1018
    Pop $0
    ${If} $0 == error
        Abort
    ${EndIf}
    ${NSD_CreateLabel} 0 0 100% 32u "个人配置包括输入法设置、学习记录和自行导入的词库。默认保留，重新安装后可以继续使用。"
    Pop $0
    ${NSD_CreateCheckbox} 0 44u 100% 16u "同时删除个人配置、学习记录和导入词库"
    Pop $RemoveConfigCheckbox
    ${NSD_SetState} $RemoveConfigCheckbox ${BST_UNCHECKED}
    nsDialogs::Show
FunctionEnd

Function un.ConfigPageLeave
    ${NSD_GetState} $RemoveConfigCheckbox $RemoveConfig
FunctionEnd

Section "萌拼输入法（必需）" SEC_MAIN
    SectionIn RO
    SetShellVarContext current
    SetOverwrite on
    SetOutPath "$INSTDIR"
    nsExec::ExecToLog 'taskkill /IM "MengPin.exe" /F'
    nsExec::ExecToLog 'taskkill /IM "萌拼.exe" /F'
    Sleep 500

    ; 0.1.0 起采用扁平目录：主程序、词典和卸载器直接位于安装根目录。
    File "..\dist\MengPin.exe"
    SetOutPath "$INSTDIR\data"
    File "..\dist\data\MengPin.dict.tsv"
    File "..\dist\data\word_pairs.tsv"
    SetOutPath "$INSTDIR\data\cells"
    File "..\dist\data\cells\MengPin.Anime.tsv"

    ${IfNot} ${FileExists} "$INSTDIR\src\LocalIME.App\LocalIME.App.csproj"
        SetOutPath "$INSTDIR\tsf"
        ; TSF 正在使用时 DLL 会被占用：先写成 .new 再改名，占用时自动安排重启后替换。
        File "..\native\build\MengPinIcon.dll"
        File "..\native\build\MengPinTsf.ico"
        File /oname=MengPinTsf.dll.new "..\native\build\MengPinTsf.dll"
        Rename /REBOOTOK "$INSTDIR\tsf\MengPinTsf.dll.new" "$INSTDIR\tsf\MengPinTsf.dll"
        File /oname=elevate.ps1 "..\installer\tsf-elevate.ps1"
        File /oname=register.ps1 "..\installer\tsf-register.ps1"
        File /oname=unregister.ps1 "..\installer\tsf-unregister.ps1"
        File /oname=register.cmd "..\installer\tsf-register.cmd"
        File /oname=unregister.cmd "..\installer\tsf-unregister.cmd"
        SetOutPath "$INSTDIR\components\skins"
        File "..\components\skins\*.json"
        CreateDirectory "$INSTDIR\components\extensions"
    ${EndIf}

    SetOutPath "$INSTDIR"
    ; 个人配置不再写到安装目录：程序首次运行时会自动放到 %LOCALAPPDATA%\MengPin\config，
    ; 旧安装目录里的 settings.tsv / user_dict.tsv 也会在首次运行时自动迁移过去。

    ; 清理旧的 1.0.0 版本目录。
    ${If} ${FileExists} "$INSTDIR\1.0.0\MengPin.exe"
        RMDir /r "$INSTDIR\1.0.0"
    ${EndIf}

    ${IfNot} ${FileExists} "$INSTDIR\src\LocalIME.App\LocalIME.App.csproj"
        SetOutPath "$INSTDIR\licenses"
        File /oname=LICENSE.txt "..\LICENSE"
        File /r "..\licenses\*"
        Delete "$INSTDIR\萌拼.exe"
        Delete "$INSTDIR\README.md"
        Delete "$INSTDIR\PRIVACY.md"
        Delete "$INSTDIR\THIRD_PARTY_NOTICES.md"
        Delete "$INSTDIR\data\dict.tsv"
    ${EndIf}

    SetOutPath "$INSTDIR"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    WriteRegStr HKCU "Software\MengPin" "InstallDir" "$INSTDIR"
    WriteRegStr HKCU "Software\MengPin" "Version" "${APP_VERSION}"
    ; TSF 由系统按输入法配置加载，不再需要给托盘程序写开机自启动项。
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "萌拼输入法"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "DisplayName" "${APP_NAME}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "Publisher" "${APP_PUBLISHER}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "DisplayIcon" "$INSTDIR\${APP_EXE}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "NoModify" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "NoRepair" 1
    WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin" "EstimatedSize" 140000

    CreateDirectory "$SMPROGRAMS\MengPin 萌拼输入法"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\萌拼设置.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "萌拼输入法的设置窗口（改皮肤、双拼、词库等）" "$INSTDIR"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\重新注册系统输入法.lnk" "$INSTDIR\tsf\register.cmd" "" "$INSTDIR\MengPinTsf.ico" 0 SW_SHOWNORMAL "" "以管理员权限重新注册 TSF"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\开源许可与第三方声明.lnk" "$INSTDIR\licenses\THIRD_PARTY_NOTICES.md"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\卸载萌拼输入法.lnk" "$INSTDIR\Uninstall.exe"
    SetOutPath "$INSTDIR"

    ; 安装程序已以管理员权限运行，这里静默完成 TSF 注册并写入用户输入法列表，不再二次弹 UAC。
    ; 安装包本身是 32 位进程，注册 64 位 TSF 必须用 64 位 PowerShell（Sysnative）。
    DetailPrint "正在注册系统输入法（静默）…"
    ${If} ${FileExists} "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
        StrCpy $2 "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
    ${Else}
        StrCpy $2 "$WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
    ${EndIf}
    nsExec::ExecToLog '"$2" -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\tsf\register.ps1" -Dll "$INSTDIR\tsf\MengPinTsf.dll" -NoUac'
    Pop $0
    ; 图标从纯资源 DLL 读取（与微软拼音/搜狗一样从可执行资源加载，避免列表显示默认的「简体」图标）。
    WriteRegStr HKLM "${TIP_KEY}" "IconFile" "$INSTDIR\tsf\MengPinIcon.dll"
    WriteRegDWORD HKLM "${TIP_KEY}" "IconIndex" 0
    ; 直接写入输入模式指示相关的 TSF 类别（DLL 被占用无法重新注册时也能生效）。
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{CCF05DD7-4A87-11D7-A6E2-00065B84435C}" "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" ""
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{13A016DF-560B-46CD-947A-4C3AF1E0E35D}" "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" ""
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{25504FB4-7BAB-4BC1-9C69-CF81890F0EF5}" "{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" ""
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Item\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" "{CCF05DD7-4A87-11D7-A6E2-00065B84435C}" ""
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Item\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" "{13A016DF-560B-46CD-947A-4C3AF1E0E35D}" ""
    WriteRegStr HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Item\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}" "{25504FB4-7BAB-4BC1-9C69-CF81890F0EF5}" ""
    ${If} $0 != "0"
        DetailPrint "TSF 注册未完成（退出码 $0）。安装完成后可运行 tsf\register.cmd 重试。"
    ${Else}
        DetailPrint "萌拼输入法已加入系统输入法列表。"
    ${EndIf}
SectionEnd

Section "创建桌面快捷方式" SEC_DESKTOP
    SetShellVarContext current
    Delete "$DESKTOP\萌拼设置（可选）.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\萌拼设置（可选）.lnk"
    CreateShortcut "$DESKTOP\萌拼设置.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "萌拼输入法的设置窗口（改皮肤、双拼、词库等）" "$INSTDIR"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_MAIN} "安装原生 TSF 输入法、词库、六套皮肤、卸载程序，并注册到 Windows 输入法列表。"
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DESKTOP} "在桌面创建「萌拼设置」快捷方式。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
    SetShellVarContext current
    ; 卸载程序同样以管理员权限运行，静默注销 TSF（32 位安装包需用 64 位 PowerShell）。
    ${If} ${FileExists} "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
        StrCpy $2 "$WINDIR\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
    ${Else}
        StrCpy $2 "$WINDIR\System32\WindowsPowerShell\v1.0\powershell.exe"
    ${EndIf}
    nsExec::ExecToLog '"$2" -NoProfile -ExecutionPolicy Bypass -File "$INSTDIR\tsf\unregister.ps1" -Dll "$INSTDIR\tsf\MengPinTsf.dll" -NoUac'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "MengPin.exe" /F'
    Sleep 500

    ; 清理安装时直接写入的 TSF 类别键
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{CCF05DD7-4A87-11D7-A6E2-00065B84435C}"
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{13A016DF-560B-46CD-947A-4C3AF1E0E35D}"
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category\{25504FB4-7BAB-4BC1-9C69-CF81890F0EF5}"
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Item\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}"
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category\Category"
    DeleteRegKey HKLM "SOFTWARE\Microsoft\CTF\TIP\{6D3C9A51-7B2E-4F0A-9C5D-2E8B1A4F7C31}\Category"

    Delete "$INSTDIR\tsf\MengPinTsf.dll"
    Delete "$INSTDIR\tsf\MengPinTsf.dll.new"
    Delete "$INSTDIR\tsf\MengPinIcon.dll"
    Delete "$INSTDIR\tsf\MengPinTsf.ico"
    Delete "$INSTDIR\tsf\elevate.ps1"
    Delete "$INSTDIR\tsf\register.ps1"
    Delete "$INSTDIR\tsf\unregister.ps1"
    Delete "$INSTDIR\tsf\register.cmd"
    Delete "$INSTDIR\tsf\unregister.cmd"
    RMDir "$INSTDIR\tsf"
    Delete "$INSTDIR\${APP_EXE}"
    Delete "$INSTDIR\data\MengPin.dict.tsv"
    Delete "$INSTDIR\data\word_pairs.tsv"
    Delete "$INSTDIR\data\cells\MengPin.Anime.tsv"
    Delete "$INSTDIR\data\ime.log"
    Delete "$INSTDIR\Uninstall.exe"
    Delete "$DESKTOP\萌拼输入法.lnk"
    Delete "$DESKTOP\萌拼设置.lnk"
    Delete "$DESKTOP\萌拼设置（可选）.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\萌拼输入法.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\萌拼设置.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\萌拼设置（可选）.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\重新注册系统输入法.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\开源许可与第三方声明.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\卸载萌拼输入法.lnk"
    RMDir "$SMPROGRAMS\MengPin 萌拼输入法"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin"
    DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "萌拼输入法"
    DeleteRegKey HKCU "Software\MengPin"

    ${If} $RemoveConfig == ${BST_CHECKED}
        ; 个人配置位于当前用户的 %LOCALAPPDATA%\MengPin\config；同时兼容旧版本目录。
        Delete "$LOCALAPPDATA\MengPin\config\settings.tsv"
        Delete "$LOCALAPPDATA\MengPin\config\user_dict.tsv"
        Delete "$LOCALAPPDATA\MengPin\config\ime.log"
        Delete "$LOCALAPPDATA\MengPin\config\caret_anchor.tsv"
        RMDir "$LOCALAPPDATA\MengPin\config"
        RMDir "$LOCALAPPDATA\MengPin"
        Delete "$LOCALAPPDATA\Programs\MengPin\config\settings.tsv"
        Delete "$LOCALAPPDATA\Programs\MengPin\config\user_dict.tsv"
        Delete "$LOCALAPPDATA\Programs\MengPin\config\ime.log"
        RMDir "$LOCALAPPDATA\Programs\MengPin\config"
        Delete "$INSTDIR\config\settings.tsv"
        Delete "$INSTDIR\config\user_dict.tsv"
        Delete "$INSTDIR\config\ime.log"
        RMDir "$INSTDIR\config"
        ${IfNot} ${FileExists} "$INSTDIR\src\LocalIME.App\LocalIME.App.csproj"
            Delete "$INSTDIR\data\settings.tsv"
            Delete "$INSTDIR\data\user_dict.tsv"
            Delete "$INSTDIR\data\cells\*.tsv"
        ${EndIf}
    ${EndIf}

    ${IfNot} ${FileExists} "$INSTDIR\src\LocalIME.App\LocalIME.App.csproj"
        Delete "$INSTDIR\components\skins\*.json"
        RMDir "$INSTDIR\components\skins"
        RMDir "$INSTDIR\components\extensions"
        RMDir "$INSTDIR\components"
        RMDir /r "$INSTDIR\licenses"
    ${EndIf}
    RMDir "$INSTDIR\data\cells"
    RMDir "$INSTDIR\data"
    RMDir "$INSTDIR"
SectionEnd
