Unicode True
!include "MUI2.nsh"
Name "AFM Reforge"
OutFile "AFM-Reforge-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\AFM Reforge"
RequestExecutionLevel user
SetCompressor /SOLID lzma
!define UNINST "Software\Microsoft\Windows\CurrentVersion\Uninstall\AFMReforge"
!define MUI_FINISHPAGE_RUN "$INSTDIR\AFMReforge.App.exe"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--open"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "app\LICENSE.txt"
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Korean"

; A running program keeps its files open, so ask to close it first.
!macro CheckRunning ID
  IfFileExists "$INSTDIR\AFMReforge.App.exe" 0 done_${ID}
  retry_${ID}:
  ClearErrors
  FileOpen $0 "$INSTDIR\AFMReforge.App.exe" a
  IfErrors 0 closed_${ID}
  MessageBox MB_RETRYCANCEL "AFM Reforge가 실행 중입니다. AFM Reforge 창에서 종료한 뒤 다시 시도를 누르세요." IDRETRY retry_${ID}
  Abort
  closed_${ID}:
  FileClose $0
  done_${ID}:
!macroend

Section
  !insertmacro CheckRunning install
  SetOutPath "$INSTDIR"
  File /r "app\*.*"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  CreateShortcut "$DESKTOP\AFM Reforge.lnk" "$INSTDIR\AFMReforge.App.exe" "--open"
  CreateShortcut "$SMPROGRAMS\AFM Reforge.lnk" "$INSTDIR\AFMReforge.App.exe" "--open"
  WriteRegStr HKCU "${UNINST}" "DisplayName" "AFM Reforge"
  WriteRegStr HKCU "${UNINST}" "UninstallString" '"$INSTDIR\uninstall.exe"'
  WriteRegStr HKCU "${UNINST}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST}" "Publisher" "ian1104"
  WriteRegDWORD HKCU "${UNINST}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST}" "NoRepair" 1
SectionEnd

; Collected data in %LOCALAPPDATA%\AFM Reforge is kept.
Section "Uninstall"
  !insertmacro CheckRunning remove
  Delete "$DESKTOP\AFM Reforge.lnk"
  Delete "$SMPROGRAMS\AFM Reforge.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "AFM Reforge"
  DeleteRegKey HKCU "${UNINST}"
  RMDir /r "$INSTDIR"
SectionEnd
