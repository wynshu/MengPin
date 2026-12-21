Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "nsDialogs.nsh"
!include "FileFunc.nsh"

!define APP_NAME "MengPin 萌拼输入法"
!define APP_VERSION "0.11.0"
!define APP_PUBLISHER "MengPin contributors"
!define APP_EXE "MengPin.exe"

Name "${APP_NAME}"
OutFile "..\release\MengPinSetup.exe"
InstallDir "$LOCALAPPDATA\Programs\MengPin"
InstallDirRegKey HKCU "Software\MengPin" "InstallDir"
RequestExecutionLevel user
SetCompressor /SOLID lzma
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "0.11.0.0"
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
!define MUI_DIRECTORYPAGE_TEXT_TOP "请选择萌拼输入法的安装位置。默认位置无需管理员权限。"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "立即启动萌拼输入法"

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
        SetOutPath "$INSTDIR\components\skins"
        File "..\components\skins\*.json"
        CreateDirectory "$INSTDIR\components\extensions"
    ${EndIf}

    SetOutPath "$INSTDIR"
    CreateDirectory "$INSTDIR\config"
    ; 从旧版本目录或旧便携 data 目录迁移个人配置。
    ${IfNot} ${FileExists} "$INSTDIR\config\settings.tsv"
        ${If} ${FileExists} "$INSTDIR\1.0.0\config\settings.tsv"
            CopyFiles "$INSTDIR\1.0.0\config\settings.tsv" "$INSTDIR\config\settings.tsv"
        ${ElseIf} ${FileExists} "$INSTDIR\data\settings.tsv"
            CopyFiles "$INSTDIR\data\settings.tsv" "$INSTDIR\config\settings.tsv"
        ${EndIf}
    ${EndIf}
    ${IfNot} ${FileExists} "$INSTDIR\config\user_dict.tsv"
        ${If} ${FileExists} "$INSTDIR\1.0.0\config\user_dict.tsv"
            CopyFiles "$INSTDIR\1.0.0\config\user_dict.tsv" "$INSTDIR\config\user_dict.tsv"
        ${ElseIf} ${FileExists} "$INSTDIR\data\user_dict.tsv"
            CopyFiles "$INSTDIR\data\user_dict.tsv" "$INSTDIR\config\user_dict.tsv"
        ${EndIf}
    ${EndIf}

    ; 已迁移配置后清理旧的 1.0.0 版本目录。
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
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\萌拼输入法.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "萌拼输入法" "$INSTDIR"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\开源许可与第三方声明.lnk" "$INSTDIR\licenses\THIRD_PARTY_NOTICES.md"
    CreateShortcut "$SMPROGRAMS\MengPin 萌拼输入法\卸载萌拼输入法.lnk" "$INSTDIR\Uninstall.exe"
    SetOutPath "$INSTDIR"
SectionEnd

Section "创建桌面快捷方式" SEC_DESKTOP
    SetShellVarContext current
    CreateShortcut "$DESKTOP\萌拼输入法.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "萌拼输入法" "$INSTDIR"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_MAIN} "安装主程序、整合词典、六套皮肤和卸载程序。"
    !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DESKTOP} "在桌面创建萌拼输入法快捷方式。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
    SetShellVarContext current
    nsExec::ExecToLog 'taskkill /IM "MengPin.exe" /F'
    Sleep 500

    Delete "$INSTDIR\${APP_EXE}"
    Delete "$INSTDIR\data\MengPin.dict.tsv"
    Delete "$INSTDIR\data\word_pairs.tsv"
    Delete "$INSTDIR\data\cells\MengPin.Anime.tsv"
    Delete "$INSTDIR\data\ime.log"
    Delete "$INSTDIR\Uninstall.exe"
    Delete "$DESKTOP\萌拼输入法.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\萌拼输入法.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\开源许可与第三方声明.lnk"
    Delete "$SMPROGRAMS\MengPin 萌拼输入法\卸载萌拼输入法.lnk"
    RMDir "$SMPROGRAMS\MengPin 萌拼输入法"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\MengPin"
    DeleteRegKey HKCU "Software\MengPin"

    ${If} $RemoveConfig == ${BST_CHECKED}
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
