; Nothing X for Windows — Silent SFX Bootstrapper for NothingX.Setup (Concept 02 WPF UI)
; Extracts the staged payload to $PLUGINSDIR\nxsetup and launches the native Nothing OS Setup card
; with zero classic Win32 wizard chrome shown.

!ifndef APP_VERSION
  !define APP_VERSION "1.3.8"
!endif
!ifndef APP_VERSION_QUAD
  !define APP_VERSION_QUAD "1.3.8.0"
!endif
!ifndef APP_NAME
  !define APP_NAME "Nothing X"
!endif
!ifndef APP_PUBLISHER
  !define APP_PUBLISHER "Nothing X Community (Unofficial)"
!endif
!ifndef PAYLOAD_DIR
  !error "PAYLOAD_DIR must be defined via -DPAYLOAD_DIR=..."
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
!ifndef SETUP_MODE
  !define SETUP_MODE "full"
!endif
!ifndef CHECK_DOTNET
  !define CHECK_DOTNET 0
!endif

!include "LogicLib.nsh"

Unicode True
SilentInstall silent
AutoCloseWindow true
SetCompressor /SOLID lzma
SetCompressorDictSize 32

Name "${APP_NAME} ${APP_VERSION} Setup"
OutFile "${OUT_FILE}"
Icon "${ICON_FILE}"
RequestExecutionLevel user
BrandingText "${APP_NAME} v${APP_VERSION} · ${VARIANT_DESC}"

VIProductVersion "${APP_VERSION_QUAD}"
VIAddVersionKey "ProductName" "Nothing X for Windows Setup"
VIAddVersionKey "FileDescription" "Nothing X for Windows Setup (${VARIANT_DESC})"
VIAddVersionKey "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey "LegalCopyright" "Unofficial companion app — AGPL-3.0"
VIAddVersionKey "FileVersion" "${APP_VERSION_QUAD}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"

Function .onInit
  SetRegView 64
  InitPluginsDir
  !if ${CHECK_DOTNET} == 1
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
    MessageBox MB_YESNO|MB_ICONINFORMATION "Nothing X Setup (Lite) requires the .NET 10 Desktop Runtime (x64), which was not detected on this PC.$\r$\n$\r$\nOpen the Microsoft download page now?" IDNO abort_install
      ExecShell "open" "https://dotnet.microsoft.com/download/dotnet/10.0"
    abort_install:
    Abort
  ${EndIf}
  Pop $4
  Pop $3
  Pop $2
  Pop $1
  Pop $0
FunctionEnd
!endif

Section "Bootstrap"
  SetOutPath "$PLUGINSDIR\nxsetup"
  File /r "${PAYLOAD_DIR}\*.*"

  ; Forward /S (silent) flag if passed to the bootstrapper
  StrCpy $0 ""
  IfSilent 0 +2
    StrCpy $0 "--silent"

  ExecWait '"$PLUGINSDIR\nxsetup\NothingX.Setup.exe" --mode ${SETUP_MODE} --version ${APP_VERSION} --payload "$PLUGINSDIR\nxsetup" $0'
SectionEnd
