; TwinClip installer (for the current user; no administrator rights needed)
Unicode true
SetCompressor /SOLID lzma
!include "MUI2.nsh"

!define APP      "TwinClip"
!ifndef VERSION
  !define VERSION "2.4"  ; the GitHub workflow passes /DVERSION from the VERSION file
!endif
!define EXE      "TwinClip.exe"
!define UNKEY    "Software\Microsoft\Windows\CurrentVersion\Uninstall\TwinClip"

Name "${APP}"
OutFile "..\dist\TwinClip-Setup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\TwinClip"
InstallDirRegKey HKCU "${UNKEY}" "InstallLocation"
RequestExecutionLevel user
BrandingText "${APP} ${VERSION}"

!ifndef VIVERSION
  !define VIVERSION "${VERSION}.0.0"  ; four parts, as Windows wants them
!endif
VIProductVersion "${VIVERSION}"
VIAddVersionKey "ProductName" "${APP}"
VIAddVersionKey "FileDescription" "${APP} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "Developed by Mostakim Alam"
VIAddVersionKey "CompanyName" "Mostakim Alam"

!define MUI_ICON   "..\pc\twinclip.ico"
!define MUI_UNICON "..\pc\twinclip.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Start TwinClip now"
!define MUI_FINISHPAGE_SHOWREADME ""
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Create a desktop shortcut"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION DesktopShortcut
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED   ; runs in the background: a desktop shortcut is rarely needed

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Install"
  nsExec::Exec 'taskkill /F /IM ${EXE}'
  SetOutPath "$INSTDIR"
  File "..\pc\out\${EXE}"
  File "..\pc\out\TwinClip.exe.config"
  WriteUninstaller "$INSTDIR\Uninstall TwinClip.exe"
  CreateShortCut "$SMPROGRAMS\${APP}.lnk" "$INSTDIR\${EXE}"

  WriteRegStr HKCU "${UNKEY}" "DisplayName" "${APP}"
  WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNKEY}" "Publisher" "Mostakim Alam"
  WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "UninstallString" '"$INSTDIR\Uninstall TwinClip.exe"'
  WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  nsExec::Exec 'taskkill /F /IM ${EXE}'
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "TwinClip"
  Delete "$SMPROGRAMS\${APP}.lnk"
  Delete "$DESKTOP\${APP}.lnk"
  RMDir /r "$INSTDIR"
  DeleteRegKey HKCU "${UNKEY}"
SectionEnd

; ticked on the last page
Function DesktopShortcut
  CreateShortCut "$DESKTOP\${APP}.lnk" "$INSTDIR\${EXE}" "" "$INSTDIR\${EXE}" 0
FunctionEnd
