; SigxorToolbox installer (NSIS 3, Unicode).
;
; Per-user install to %LOCALAPPDATA%\Programs\SigxorToolbox so the built-in updater can
; replace files without elevation. User data stays in Documents\FNSoftware\SigxorToolbox
; (legacy Documents\FNSoftware\SigxorDevEnv, DevEnv and DevBox are read-only imported and kept intact).
;
; Build with:
;   makensis /DAPP_VERSION=1.3.0 /DSOURCE_EXE=... /DOUTFILE=... installer.nsi

Unicode True
ManifestDPIAware true
ManifestSupportedOS Win10

!include "MUI2.nsh"
!include "x64.nsh"

!ifndef APP_VERSION
    !error "APP_VERSION is required"
!endif
!ifndef SOURCE_EXE
    !error "SOURCE_EXE is required"
!endif
!ifndef OUTFILE
    !error "OUTFILE is required"
!endif
!ifndef APP_EXE
    !define APP_EXE "SigxorToolbox.exe"
!endif
!ifndef LICENSE_FILE
    !define LICENSE_FILE "..\LICENSE"
!endif
!ifndef NOTICE_FILE
    !define NOTICE_FILE "..\NOTICE"
!endif
!ifndef ICON_FILE
    !define ICON_FILE "..\SigxorToolbox\Resources\icon.ico"
!endif

!define APP_NAME "SigxorToolbox"
!define APP_DISPLAY_NAME "燧岚工具箱"

; 旧标识 / 旧显示名 / 旧英文别名（仅用于安装与卸载清理，BRAND-05、BRAND-08）
!define APP_LEGACY_NAME "SigxorDevEnv"
!define APP_LEGACY_NAME_2 "DevEnv"
!define APP_LEGACY_ALIAS "Sigxor Dev Env"
!define APP_LEGACY_DISPLAY_NAME "燧岚开发盒子"
!define APP_LEGACY_EXE "SigxorDevEnv.exe"
!define APP_LEGACY_EXE_2 "DevEnv.exe"
!define APP_LEGACY_EXE_3 "燧岚开发盒子.exe"

!define UNINST_EXE "Uninstall.exe"
!define PRODUCT_PUBLISHER "燧岚"
!define PRODUCT_WEB_SITE "https://devenv.cn/"
!define PRODUCT_UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_NAME}"
!define LEGACY_UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_LEGACY_NAME}"
!define LEGACY_UNINST_KEY_2 "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_LEGACY_NAME_2}"
!define LEGACY_UNINST_KEY_3 "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_LEGACY_DISPLAY_NAME}"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define LEGACY_INSTALL_DIR "$LOCALAPPDATA\Programs\${APP_LEGACY_NAME}"
!define LEGACY_INSTALL_DIR_2 "$LOCALAPPDATA\Programs\${APP_LEGACY_NAME_2}"
!define LEGACY_INSTALL_DIR_3 "$LOCALAPPDATA\Programs\${APP_LEGACY_DISPLAY_NAME}"
!define SHORTCUT_DESC "${APP_NAME} 燧岚工具箱：开发环境管理与系统维护工具箱"

Name "${APP_DISPLAY_NAME} ${APP_VERSION}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\${APP_NAME}"
InstallDirRegKey HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 64
BrandingText "${PRODUCT_PUBLISHER}"

VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=2052 "ProductName" "${APP_NAME}"
VIAddVersionKey /LANG=2052 "FileDescription" "${APP_DISPLAY_NAME} 安装程序"
VIAddVersionKey /LANG=2052 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "ProductVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=2052 "CompanyName" "${PRODUCT_PUBLISHER}"
VIAddVersionKey /LANG=2052 "LegalCopyright" "© 2026 pengcunfu <contact@fireneb.com>"

!define MUI_ABORTWARNING
!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "运行 ${APP_DISPLAY_NAME}"
!define MUI_LICENSEPAGE_TEXT_TOP "请阅读以下许可协议。"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${LICENSE_FILE}"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

; 清理某个开始菜单目录中本程序创建过的快捷方式（当前与历史标识 / 英文别名 / 旧显示名 / 卸载入口），
; 目录内的其他用户快捷方式保留（RMDir 只在目录为空时删除目录）。
!macro CleanStartMenuFolder FOLDER
    Delete "$SMPROGRAMS\${FOLDER}\${APP_DISPLAY_NAME}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\${APP_NAME}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\${APP_LEGACY_NAME}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\${APP_LEGACY_NAME_2}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\${APP_LEGACY_ALIAS}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\${APP_LEGACY_DISPLAY_NAME}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\卸载.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\卸载 ${APP_DISPLAY_NAME}.lnk"
    Delete "$SMPROGRAMS\${FOLDER}\卸载 ${APP_LEGACY_DISPLAY_NAME}.lnk"
    RMDir "$SMPROGRAMS\${FOLDER}"
!macroend

; 清理历史桌面快捷方式（当前与历史标识 / 英文别名 / 旧显示名）。
!macro CleanDesktopShortcuts
    Delete "$DESKTOP\${APP_DISPLAY_NAME}.lnk"
    Delete "$DESKTOP\${APP_NAME}.lnk"
    Delete "$DESKTOP\${APP_LEGACY_NAME}.lnk"
    Delete "$DESKTOP\${APP_LEGACY_NAME_2}.lnk"
    Delete "$DESKTOP\${APP_LEGACY_ALIAS}.lnk"
    Delete "$DESKTOP\${APP_LEGACY_DISPLAY_NAME}.lnk"
!macroend

; 清理旧安装目录（旧标识 SigxorDevEnv、更早 DevEnv 与旧显示名目录）：先删文件再 RMDir。
!macro CleanLegacyInstallDir DIR EXE
    Delete "${DIR}\${EXE}.bak"
    Delete "${DIR}\${EXE}.rollback"
    Delete "${DIR}\.update_ok"
    Delete "${DIR}\${EXE}"
    Delete "${DIR}\NOTICE"
    Delete "${DIR}\LICENSE"
    Delete "${DIR}\${UNINST_EXE}"
    RMDir "${DIR}"
!macroend

; ---------------------------------------------------------------------------
; Init: verify 64-bit Windows, check .NET runtime and WebView2 Runtime.
; ---------------------------------------------------------------------------
Function .onInit
    SetRegView 64
    SetShellVarContext current

    ${IfNot} ${RunningX64}
        MessageBox MB_ICONSTOP "本程序仅支持 64 位 Windows 10 / 11。" /SD IDOK
        Abort
    ${EndIf}

    ; The host is framework-dependent: warn when the .NET 10 Desktop Runtime is missing.
    ClearErrors
    FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.WindowsDesktop.App\10.*"
    ${If} ${Errors}
        MessageBox MB_YESNO|MB_ICONQUESTION \
            "未检测到 .NET 10 Desktop Runtime。$\r$\n$\r$\n程序运行需要它，安装程序将继续。是否现在打开下载页面？" \
            /SD IDNO IDNO +2
        ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/10.0"
    ${Else}
        FindClose $0
    ${EndIf}

    ; The Vue shell requires the WebView2 Runtime; the installer warns but continues.
    ClearErrors
    ReadRegStr $2 HKLM "SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${If} $2 == ""
        ReadRegStr $2 HKLM "SOFTWARE\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${EndIf}
    ${If} $2 == ""
        ReadRegStr $2 HKCU "Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}" "pv"
    ${EndIf}
    ${If} $2 == ""
        MessageBox MB_YESNO|MB_ICONEXCLAMATION \
            "未检测到 Microsoft Edge WebView2 Runtime。$\r$\n$\r$\n新版界面需要它，安装程序将继续。是否现在打开下载页面？" \
            /SD IDYES IDNO +2
        ExecShell "open" "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
    ${EndIf}
FunctionEnd

; ---------------------------------------------------------------------------
; Silent install (upgrade): start the app after install, matching the
; default-checked "run" option on the interactive finish page.
; ---------------------------------------------------------------------------
Function .onInstSuccess
    IfSilent 0 +2
    Exec '"$INSTDIR\${APP_EXE}"'
FunctionEnd

; ---------------------------------------------------------------------------
; Install
; ---------------------------------------------------------------------------
Section "主程序" SecMain
    SectionIn RO
    SetShellVarContext current

    ; Close running instances (new and legacy names) only when installation begins.
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_2}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_3}" /T'
    Pop $0
    Sleep 1200
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_2}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_3}" /F /T'
    Pop $0
    Sleep 300

    SetOutPath "$INSTDIR"
    SetOverwrite on

    File "/oname=${APP_EXE}" "${SOURCE_EXE}"
    File "/oname=NOTICE" "${NOTICE_FILE}"
    File "/oname=LICENSE" "${LICENSE_FILE}"

    ; 移除旧文件名的程序文件，避免同目录留下两个可执行文件。
    Delete "$INSTDIR\${APP_LEGACY_EXE}"
    Delete "$INSTDIR\${APP_LEGACY_EXE_2}"
    Delete "$INSTDIR\${APP_LEGACY_EXE_3}"
    Delete "$INSTDIR\燧岚开发盒子.dll"
    Delete "$INSTDIR\${APP_LEGACY_EXE}.bak"
    Delete "$INSTDIR\${APP_LEGACY_EXE}.rollback"

    WriteUninstaller "$INSTDIR\${UNINST_EXE}"

    ; 清理旧标识（SigxorDevEnv / DevEnv）、旧英文别名（Sigxor Dev Env）与旧显示名遗留的
    ; 开始菜单目录与快捷方式（BRAND-05、BRAND-08）。只删除我们创建的快捷方式。
    !insertmacro CleanStartMenuFolder "${APP_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_NAME_2}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_DISPLAY_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_DISPLAY_NAME}"

    ; 历史桌面快捷方式（含旧显示名、旧别名与旧标识）统一清理
    !insertmacro CleanDesktopShortcuts

    ; 清理旧安装目录（旧标识 SigxorDevEnv、更早 DevEnv 与旧显示名目录）
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR}" "${APP_LEGACY_EXE}"
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR_2}" "${APP_LEGACY_EXE_2}"
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR_3}" "${APP_LEGACY_EXE_3}"

    ; 清理旧 Run 值与旧卸载注册表键
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_NAME}"
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_NAME_2}"
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_DISPLAY_NAME}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY_2}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY_3}"

    ; 开始菜单目录统一为无空格的 SigxorToolbox；目录内只创建「燧岚工具箱.lnk」一个启动快捷方式
    ; （BRAND-05，英文搜索别名已废弃）。不创建卸载快捷方式，卸载走 Windows「设置 > 应用」。
    CreateDirectory "$SMPROGRAMS\${APP_NAME}"
    CreateShortCut "$SMPROGRAMS\${APP_NAME}\${APP_DISPLAY_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "${SHORTCUT_DESC}"

    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayName" "${APP_DISPLAY_NAME}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "URLInfoAbout" "${PRODUCT_WEB_SITE}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "UninstallString" '"$INSTDIR\${UNINST_EXE}"'
    WriteRegStr HKCU "${PRODUCT_UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\${UNINST_EXE}" /S'
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoModify" 1
    WriteRegDWORD HKCU "${PRODUCT_UNINST_KEY}" "NoRepair" 1
SectionEnd

; /o：桌面快捷方式为可选组件，默认不勾选，安装器不得默认在桌面创建快捷方式（BRAND-05）
Section /o "创建桌面快捷方式" SecDesktop
    SetShellVarContext current
    CreateShortCut "$DESKTOP\${APP_DISPLAY_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0 SW_SHOWNORMAL "" "${SHORTCUT_DESC}"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
    !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "${APP_DISPLAY_NAME} 主程序、开始菜单快捷方式与卸载程序。"
    !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "在桌面创建 ${APP_DISPLAY_NAME} 快捷方式。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---------------------------------------------------------------------------
; Uninstall
; ---------------------------------------------------------------------------
Section "Uninstall"
    SetRegView 64
    SetShellVarContext current

    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_2}" /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_3}" /T'
    Pop $0
    Sleep 800
    nsExec::ExecToLog 'taskkill /IM "${APP_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_2}" /F /T'
    Pop $0
    nsExec::ExecToLog 'taskkill /IM "${APP_LEGACY_EXE_3}" /F /T'
    Pop $0
    Sleep 300

    !insertmacro CleanDesktopShortcuts

    ; 当前与旧标识 / 旧别名 / 旧显示名的开始菜单目录与快捷方式
    !insertmacro CleanStartMenuFolder "${APP_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_NAME_2}"
    !insertmacro CleanStartMenuFolder "${APP_LEGACY_DISPLAY_NAME}"
    !insertmacro CleanStartMenuFolder "${APP_DISPLAY_NAME}"

    Delete "$INSTDIR\${APP_EXE}.bak"
    Delete "$INSTDIR\${APP_EXE}.rollback"
    Delete "$INSTDIR\.update_ok"
    Delete "$INSTDIR\${APP_EXE}"
    Delete "$INSTDIR\${APP_LEGACY_EXE}"
    Delete "$INSTDIR\${APP_LEGACY_EXE_2}"
    Delete "$INSTDIR\${APP_LEGACY_EXE_3}"
    Delete "$INSTDIR\燧岚开发盒子.dll"
    Delete "$INSTDIR\NOTICE"
    Delete "$INSTDIR\LICENSE"
    Delete "$INSTDIR\${UNINST_EXE}"
    RMDir "$INSTDIR"

    ; 旧安装目录清理
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR}" "${APP_LEGACY_EXE}"
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR_2}" "${APP_LEGACY_EXE_2}"
    !insertmacro CleanLegacyInstallDir "${LEGACY_INSTALL_DIR_3}" "${APP_LEGACY_EXE_3}"

    DeleteRegValue HKCU "${RUN_KEY}" "${APP_NAME}"
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_NAME}"
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_NAME_2}"
    DeleteRegValue HKCU "${RUN_KEY}" "${APP_LEGACY_DISPLAY_NAME}"
    DeleteRegKey HKCU "${PRODUCT_UNINST_KEY}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY_2}"
    DeleteRegKey HKCU "${LEGACY_UNINST_KEY_3}"

    ; 卸载保留用户数据（含旧数据目录 文档\FNSoftware\SigxorDevEnv、DevEnv、DevBox 与 SigXor，
    ; 外部项目仍会读取），只有用户明确确认时才删除当前数据目录 文档\FNSoftware\SigxorToolbox。
    MessageBox MB_YESNO|MB_ICONQUESTION \
        "是否同时删除用户配置与数据？$\r$\n$\r$\n包括 文档\FNSoftware\SigxorToolbox 与本地缓存。$\r$\n选择「否」将保留这些数据，重新安装后可继续使用。" \
        /SD IDNO IDNO KeepData
    RMDir /r "$DOCUMENTS\FNSoftware\${APP_NAME}"
    KeepData:
SectionEnd
