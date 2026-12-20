; Installs for the current user only, so it never asks for admin rights.
; Built by build.ps1.

Unicode true
ManifestDPIAware true

!define NAME "Smart Sidebar"
!define EXE "SmartSidebar.exe"
!define ARPKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SmartSidebar"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define APPROVEDKEY "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"

Name "${NAME}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\${NAME}"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "${NAME} ${VERSION}"

VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${NAME}"
VIAddVersionKey "FileDescription" "${NAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" ""

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

!define MUI_ICON "${__FILEDIR__}\smart-sidebar.ico"
!define MUI_UNICON "${__FILEDIR__}\smart-sidebar.ico"

!define MUI_WELCOMEFINISHPAGE_BITMAP "${__FILEDIR__}\finish-100.bmp"
!define MUI_FINISHPAGE_TITLE "${NAME} is installed"
!define MUI_FINISHPAGE_TEXT " "
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Start ${NAME}"
; the readme checkbox, used for something else
!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Start with Windows"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION StartWithWindows

!insertmacro MUI_PAGE_INSTFILES
!define MUI_PAGE_CUSTOMFUNCTION_PRE FinishPicture
!define MUI_PAGE_CUSTOMFUNCTION_SHOW FinishShown
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Var Upgrade

; Windows scales pictures badly, so it gets one that fits the DPI.
Function FinishPicture
  System::Call 'user32::GetDpiForSystem() i .r0'
  ${If} $0 >= 192
    File "/oname=$PLUGINSDIR\modern-wizard.bmp" "${__FILEDIR__}\finish-200.bmp"
  ${ElseIf} $0 >= 144
    File "/oname=$PLUGINSDIR\modern-wizard.bmp" "${__FILEDIR__}\finish-150.bmp"
  ${ElseIf} $0 >= 120
    File "/oname=$PLUGINSDIR\modern-wizard.bmp" "${__FILEDIR__}\finish-125.bmp"
  ${EndIf}
FunctionEnd

; An upgrade leaves "Start with Windows" the way it is.
Function FinishShown
  ${If} $Upgrade == 1
    SendMessage $mui.FinishPage.ShowReadme ${BM_SETCHECK} ${BST_UNCHECKED} 0
    ShowWindow $mui.FinishPage.ShowReadme ${SW_HIDE}
  ${EndIf}
FunctionEnd

; Files of a running program can't be replaced. The one that's running may be another copy, that's fine too.
; Whether one runs is asked from Windows, because without the .NET runtime --quit can't even start.
!macro CloseIt un
Function ${un}CloseIt
  System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "SmartSidebar is running") p .r1' ; 0x100000 = SYNCHRONIZE
  ${If} $1 P<> 0
  ${AndIf} ${FileExists} "$INSTDIR\${EXE}"
    System::Call 'kernel32::CloseHandle(p r1)'
    ExecWait '"$INSTDIR\${EXE}" --quit' $0
    ${If} $0 != 0
      MessageBox MB_ICONSTOP "${NAME} is running and doesn't close. End it in Task Manager, then try again." /SD IDOK
      Abort
    ${EndIf}
  ${EndIf}
FunctionEnd
!macroend
!insertmacro CloseIt ""
!insertmacro CloseIt "un."

Section
  ${If} ${FileExists} "$INSTDIR\${EXE}"
    StrCpy $Upgrade 1
  ${EndIf}
  Call CloseIt
  SetOutPath "$INSTDIR"
  File "${STAGE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${NAME}.lnk" "$INSTDIR\${EXE}"

  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegStr   HKCU "${ARPKEY}" "DisplayName" "${NAME}"
  WriteRegStr   HKCU "${ARPKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr   HKCU "${ARPKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr   HKCU "${ARPKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr   HKCU "${ARPKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr   HKCU "${ARPKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${ARPKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${ARPKEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${ARPKEY}" "EstimatedSize" "$0"
SectionEnd

; The same values as the switch in the settings (Autostart.cs). The second is where Task Manager turns it off.
Function StartWithWindows
  DeleteRegValue HKCU "${APPROVEDKEY}" "SmartSidebar"
  WriteRegStr HKCU "${RUNKEY}" "SmartSidebar" '"$INSTDIR\${EXE}"'
FunctionEnd

; Settings stay, in %APPDATA%\SmartSidebar.
Section "Uninstall"
  Call un.CloseIt
  System::Call 'kernel32::SetEnvironmentVariableW(w "DOTNET_DISABLE_GUI_ERRORS", w "1")' ; without the runtime it can't do this, and needn't say so
  ExecWait '"$INSTDIR\${EXE}" --disconnect'
  Delete "$SMPROGRAMS\${NAME}.lnk"
  DeleteRegValue HKCU "${RUNKEY}" "SmartSidebar"
  DeleteRegValue HKCU "${APPROVEDKEY}" "SmartSidebar"
  DeleteRegKey HKCU "${ARPKEY}"
  !include "${FILES}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
