; Per-user installer for CatToolBox (no administrator rights needed).
; Build it with build-installer.ps1, which passes VERSION, APP_DIR, FILE_LIST and OUT_FILE.
; User data in Documents\CatToolBox is never touched, neither on install nor on uninstall.

Unicode true
ManifestDPIAware true
SetCompressor /SOLID lzma

!include "MUI2.nsh"
!include "x64.nsh"

!define APP_NAME "CatToolBox"
!define APP_EXE "CatToolBox.App.exe"
; Must match SingleInstanceMutexName in App.xaml.cs.
!define APP_MUTEX "Local\CatToolBox.App.SingleInstance"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_NAME}"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "$(AppTitle)"
OutFile "${OUT_FILE}"
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\${APP_NAME}"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"

!define MUI_ICON "..\src\CatToolBox.App\Assets\app.ico"
!define MUI_UNICON "..\src\CatToolBox.App\Assets\app.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

; The first language is the fallback; NSIS picks the one matching Windows.
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "TradChinese"

LangString AppTitle ${LANG_ENGLISH} "CatToolBox"
LangString AppTitle ${LANG_TRADCHINESE} "貓貓工具箱"
LangString SecApp ${LANG_ENGLISH} "Program (required)"
LangString SecApp ${LANG_TRADCHINESE} "主程式（必要）"
LangString SecDesktop ${LANG_ENGLISH} "Desktop shortcut"
LangString SecDesktop ${LANG_TRADCHINESE} "桌面捷徑"
LangString SecAutoStart ${LANG_ENGLISH} "Start with Windows (in the tray)"
LangString SecAutoStart ${LANG_TRADCHINESE} "開機時自動啟動（縮到系統匣）"
LangString AppRunning ${LANG_ENGLISH} "CatToolBox is running. Exit it from the tray menu, then press Retry."
LangString AppRunning ${LANG_TRADCHINESE} "貓貓工具箱正在執行。請從系統匣選單結束程式，再按「重試」。"
LangString Need64Bit ${LANG_ENGLISH} "CatToolBox needs 64-bit Windows."
LangString Need64Bit ${LANG_TRADCHINESE} "貓貓工具箱需要 64 位元的 Windows。"

; Waits until the app is closed: its files cannot be replaced or deleted while it runs.
; A silent run cannot ask, so it aborts with a non-zero exit code.
!macro WaitForAppClosed un
Function ${un}WaitForAppClosed
  check:
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "${APP_MUTEX}") p .r0'
    StrCmp $0 0 done
    System::Call 'kernel32::CloseHandle(p r0)'
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(AppRunning)" /SD IDCANCEL IDRETRY check
    SetErrorLevel 2
    Abort
  done:
FunctionEnd
!macroend
!insertmacro WaitForAppClosed ""
!insertmacro WaitForAppClosed "un."

Section "$(SecApp)" SectionApp
  SectionIn RO
  Call WaitForAppClosed

  ; Upgrade: let the previous uninstaller remove its own files, so none are left behind.
  ; _?= makes it run in place and wait.
  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $1 "" install
  IfFileExists "$1\Uninstall.exe" 0 install
  ExecWait '"$1\Uninstall.exe" /S _?=$1'

  install:
  SetOutPath "$INSTDIR"
  File /r "${APP_DIR}\*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateShortcut "$SMPROGRAMS\$(AppTitle).lnk" "$INSTDIR\${APP_EXE}"

  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "$(AppTitle)"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  ; Remembered so the uninstaller removes the shortcut under the name it was created with.
  WriteRegStr HKCU "${UNINSTALL_KEY}" "ShortcutName" "$(AppTitle)"
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section /o "$(SecDesktop)" SectionDesktop
  CreateShortcut "$DESKTOP\$(AppTitle).lnk" "$INSTDIR\${APP_EXE}"
SectionEnd

Section "$(SecAutoStart)" SectionAutoStart
  ; --minimized must match LaunchOptions.MinimizedArgument.
  WriteRegStr HKCU "${RUN_KEY}" "${APP_NAME}" '"$INSTDIR\${APP_EXE}" --minimized'
SectionEnd

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "$(Need64Bit)" /SD IDOK
    Abort
  ${EndIf}
  ; Ticked on a fresh install; an upgrade keeps the previous choice. Read here, before the
  ; previous uninstaller runs and deletes the value.
  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "InstallLocation"
  StrCmp $1 "" shortcut
  ReadRegStr $2 HKCU "${RUN_KEY}" "${APP_NAME}"
  StrCmp $2 "" 0 shortcut
  SectionSetFlags ${SectionAutoStart} 0
  shortcut:
  ; Keep the desktop shortcut ticked when upgrading an install that has one.
  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "ShortcutName"
  StrCmp $1 "" done
  IfFileExists "$DESKTOP\$1.lnk" 0 done
  SectionSetFlags ${SectionDesktop} ${SF_SELECTED}
  done:
FunctionEnd

Section "Uninstall"
  Call un.WaitForAppClosed

  DeleteRegValue HKCU "${RUN_KEY}" "${APP_NAME}"

  ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "ShortcutName"
  StrCmp $1 "" files
  Delete "$SMPROGRAMS\$1.lnk"
  Delete "$DESKTOP\$1.lnk"

  files:
  !include "${FILE_LIST}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
