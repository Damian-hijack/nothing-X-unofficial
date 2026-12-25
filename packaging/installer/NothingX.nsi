; Nothing X for Windows — Per-User Standalone NSIS Installer
; Builds both self-contained (zero runtime required) and lite (framework-dependent) installers.

!ifndef APP_VERSION
  !define APP_VERSION "1.2.0"
!endif
!ifndef APP_VERSION_QUAD
  !define APP_VERSION_QUAD "1.2.0.0"
!endif
!ifndef APP_NAME
  !define APP_NAME "Nothing X"
!endif
!ifndef APP_PUBLISHER
  !define APP_PUBLISHER "Nothing X Community (Unofficial)"
!endif
!ifndef SOURCE_EXE
  !error "SOURCE_EXE must be defined via -DSOURCE_EXE=..."
!endif
!ifndef ICON_FILE
  !error "ICON_FILE must be defined via -DICON_FILE=..."
!endif
!ifndef OUT_FILE
  !error "OUT_FILE must be defined via -DOUT_FILE=..."
!endif
!ifndef VARIANT_DESC
  !define VARIANT_DESC "Standalone Installer"
!endif
!ifndef ESTIMATED_SIZE_KB
  !define ESTIMATED_SIZE_KB 82000
!endif
!ifndef CHECK_DOTNET
  !define CHECK_DOTNET 0
!endif

!define REG_UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\NothingX"
!define REG_RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define REG_RUN_VALUE "NothingXForWindows"

Unicode True
SetCompressor /SOLID lzma
SetCompressorDictSize 32

Name "${APP_NAME} ${APP_VERSION}"
OutFile "${OUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\NothingX"
InstallDirRegKey HKCU "${REG_UNINSTALL_KEY}" "InstallLocation"
RequestExecutionLevel user
BrandingText "${APP_NAME} v${APP_VERSION} · ${VARIANT_DESC}"

VIProductVersion "${APP_VERSION_QUAD}"
VIAddVersionKey "ProductName" "Nothing X for Windows"
VIAddVersionKey "FileDescription" "Nothing X for Windows Setup (${VARIANT_DESC})"
VIAddVersionKey "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey "LegalCopyright" "Unofficial companion app — AGPL-3.0"
VIAddVersionKey "FileVersion" "${APP_VERSION_QUAD}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"

!include "MUI2.nsh"
!include "LogicLib.nsh"

!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TITLE "Install ${APP_NAME} for Windows"
!define MUI_WELCOMEPAGE_TEXT "This wizard will install ${APP_NAME} v${APP_VERSION} (${VARIANT_DESC}) for your Windows user account.$\r$\n$\r$\nNo administrator rights are required. User settings and custom JSON device profiles are stored separately in %LocalAppData%\NothingX\."

!define MUI_FINISHPAGE_RUN "$INSTDIR\NothingX.exe"
!define MUI_FINISHPAGE_RUN_PARAMETERS "--installed"
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${APP_NAME}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Function .onInit
  SetRegView 64
  !if ${CHECK_DOTNET} == 1
    IfSilent +2
    Call CheckDotNet10Runtime
  !endif
FunctionEnd

!if ${CHECK_DOTNET} == 1
Function CheckDotNet10Runtime
  Push $0
  Push $1
  Push $2
  Push $3
  Push $4
  StrCpy $0 0
  StrCpy $4 0
  loop:
    EnumRegValue $1 HKLM "SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedfx\Microsoft.WindowsDesktop.App" $0
    ${If} $1 == ""
      Goto done
    ${EndIf}
    StrCpy $3 $1 3
    ${If} $3 == "10."
      StrCpy $4 1
      Goto done
    ${EndIf}
    IntOp $0 $0 + 1
    Goto loop
  done:
  ${If} $4 == 0
    MessageBox MB_YESNO|MB_ICONINFORMATION "This Lite installer requires the .NET 10 Desktop Runtime (x64), which was not detected on this PC.$\r$\n$\r$\nDo you want to open the Microsoft download page now? (You can still continue installing Nothing X.)" IDNO skip_dl
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/10.0"
    skip_dl:
  ${EndIf}
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd
!endif

Section "${APP_NAME} (required)" SEC_CORE
  SectionIn RO

  ; Force-close running instance if sitting in the tray so upgrade overwrites cleanly.
  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM NothingX.exe'
  Sleep 400

  SetOutPath "$INSTDIR"
  File "/oname=NothingX.exe" "${SOURCE_EXE}"

  ; Mark install directory explicitly so direct EXE launches also use %LocalAppData%\NothingX\.
  Delete "$INSTDIR\portable.mode"
  FileOpen $0 "$INSTDIR\installed.mode" w
  FileWrite $0 "installed$\r$\n"
  FileClose $0

  ; Start Menu shortcuts
  CreateDirectory "$SMPROGRAMS\${APP_NAME}"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\NothingX.exe" "--installed" "$INSTDIR\NothingX.exe" 0
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk" "$INSTDIR\Uninstall.exe" "" "$INSTDIR\Uninstall.exe" 0

  ; Uninstaller & Add/Remove Programs metadata (per-user HKCU)
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "DisplayName" "${APP_NAME} for Windows"
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "Publisher" "${APP_PUBLISHER}"
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\NothingX.exe,0"
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${REG_UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${REG_UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${REG_UNINSTALL_KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${REG_UNINSTALL_KEY}" "EstimatedSize" ${ESTIMATED_SIZE_KB}
SectionEnd

Section "Desktop shortcut" SEC_DESKTOP
  SetOutPath "$INSTDIR"
  CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\NothingX.exe" "--installed" "$INSTDIR\NothingX.exe" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_CORE} "Installs Nothing X for Windows, Start Menu shortcuts, and Windows Uninstall entry."
  !insertmacro MUI_DESCRIPTION_TEXT ${SEC_DESKTOP} "Places a Nothing X shortcut on your Desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  SetRegView 64

  nsExec::Exec '"$SYSDIR\taskkill.exe" /F /T /IM NothingX.exe'
  Sleep 400

  ; Remove autostart entry created by StartupManager.cs if enabled.
  DeleteRegValue HKCU "${REG_RUN_KEY}" "${REG_RUN_VALUE}"

  ; Remove shortcuts
  Delete "$DESKTOP\${APP_NAME}.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\Uninstall ${APP_NAME}.lnk"
  RMDir "$SMPROGRAMS\${APP_NAME}"

  ; Remove installed files (preserves user settings in %LocalAppData%\NothingX\).
  Delete "$INSTDIR\NothingX.exe"
  Delete "$INSTDIR\installed.mode"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  DeleteRegKey HKCU "${REG_UNINSTALL_KEY}"
SectionEnd
