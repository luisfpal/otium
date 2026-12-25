; One file to open: it installs for this person only, so Windows asks for no password, and starts the app.
Unicode true
!include MUI2.nsh
!include LogicLib.nsh
Name "Otium"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\Otium"
RequestExecutionLevel user
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "Otium"
VIAddVersionKey FileDescription "Otium"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey LegalCopyright "GPL-3.0"
!define MUI_ICON "App/otium.ico"
!define MUI_UNICON "App/otium.ico"
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Otium"
!include FileFunc.nsh
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
AutoCloseWindow true

; Asks the app to close, as its own button does, and waits until its files are free.
!macro Leave
  nsExec::Exec 'taskkill /IM Otium.exe'
  Pop $0
  StrCpy $1 0
  ${DoWhile} ${FileExists} "$INSTDIR\Otium.exe"
    ClearErrors
    FileOpen $2 "$INSTDIR\Otium.exe" a
    ${IfNot} ${Errors}
      FileClose $2
      ${ExitDo}
    ${EndIf}
    IntOp $1 $1 + 1
    ${If} $1 > 40
      MessageBox MB_OK "Otium is still open. Close it, then open this file again." /SD IDOK
      Abort
    ${EndIf}
    Sleep 250
  ${Loop}
!macroend

Section
  !insertmacro Leave
  ; What an older version had and this one has not goes away. His list and files live elsewhere.
  ${If} ${FileExists} "$INSTDIR\Otium.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}
  SetOutPath "$INSTDIR"
  File /r "${FROM}"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Otium.lnk" "$INSTDIR\Otium.exe"
  WriteRegStr HKCU "${KEY}" DisplayName "Otium"
  WriteRegStr HKCU "${KEY}" DisplayIcon "$INSTDIR\Otium.exe"
  WriteRegStr HKCU "${KEY}" DisplayVersion "${VERSION}"
  WriteRegStr HKCU "${KEY}" UninstallString '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" NoModify 1
  WriteRegDWORD HKCU "${KEY}" NoRepair 1
  ; "Open with" offers Otium for songs and videos. Nothing is taken over.
  WriteRegStr HKCU "Software\Classes\Applications\Otium.exe\shell\open\command" "" '"$INSTDIR\Otium.exe" "%1"'
  WriteRegStr HKCU "Software\Classes\Applications\Otium.exe" "FriendlyAppName" "Otium"
  !macro Kind ENDING
    WriteRegStr HKCU "Software\Classes\Applications\Otium.exe\SupportedTypes" ".${ENDING}" ""
  !macroend
  !include "${KINDS}"
  ; Otium updates itself with /S, and with /OPEN too when he asked for a restart.
  ${GetParameters} $3
  ClearErrors
  ${GetOptions} $3 "/OPEN" $4
  ${IfNot} ${Errors}
  ${OrIfNot} ${Silent}
    Exec '"$INSTDIR\Otium.exe"'
  ${EndIf}
SectionEnd

Section Uninstall
  !insertmacro Leave
  ${If} ${FileExists} "$INSTDIR\Otium.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}
  Delete "$SMPROGRAMS\Otium.lnk"
  DeleteRegKey HKCU "${KEY}"
  DeleteRegKey HKCU "Software\Classes\Applications\Otium.exe"
SectionEnd
