!define PRODUCT_NAME "KiCadRender"
!define PRODUCT_PUBLISHER "Tobias Netzer"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${PRODUCT_NAME}"

; The app is published framework dependent and needs this .NET runtime
!define DOTNET_MAJOR "11"
!define DOTNET_DOWNLOAD_URL "https://dotnet.microsoft.com/download/dotnet/11.0"

; List of the installed files in the program folder: uninstalling and updating delete exactly these files, so files
; the user added stay and a program folder like C:\Program Files is never emptied
!define MANIFEST "install.manifest"

; Extract version from published KiCadRender.exe (set from the release tag by the workflow)
!getdllversion "..\..\out\KiCadRender.exe" APP_VER_
!define APP_VERSION "${APP_VER_1}.${APP_VER_2}.${APP_VER_3}.${APP_VER_4}"
; What the user sees, like the release tag
!define APP_DISPLAY_VERSION "${APP_VER_1}.${APP_VER_2}.${APP_VER_3}"

!system 'powershell -NoProfile -ExecutionPolicy Bypass -File "${__FILEDIR__}\gen-manifest.ps1" -Source "${__FILEDIR__}\..\..\out" -Output "${__FILEDIR__}\manifest.nsh"' = 0
!include "${__FILEDIR__}\manifest.nsh"

!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"

!define MUI_ABORTWARNING
!define MUI_ICON "install.ico"
!define MUI_UNICON "uninstall.ico"

!define MUI_WELCOMEPAGE_TITLE "Welcome to the ${PRODUCT_NAME} Installer"
!define MUI_WELCOMEPAGE_TITLE_3LINES
!define MUI_WELCOMEPAGE_TEXT "Setup will install ${PRODUCT_NAME} version ${APP_DISPLAY_VERSION}.$\r$\n$\r$\n${PRODUCT_NAME} renders KiCad boards to images with kicad-cli. KiCad itself must be installed to use it.$\r$\n$\r$\nClick Next to continue."

; Launched through a function, so the app does not inherit the installer's administrator rights
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_TEXT "Launch ${PRODUCT_NAME}"
!define MUI_FINISHPAGE_RUN_FUNCTION LaunchApp

!define MUI_FINISHPAGE_SHOWREADME
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Create a desktop shortcut"
!define MUI_FINISHPAGE_SHOWREADME_FUNCTION CreateDesktopShortcut

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "..\..\LICENSE"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

; With the version: window title, folder and finish page show what is installed
Name "${PRODUCT_NAME} ${APP_DISPLAY_VERSION}"
OutFile "KiCadRender-setup.exe"
InstallDir "$PROGRAMFILES64\${PRODUCT_NAME}"
RequestExecutionLevel admin
BrandingText "${PRODUCT_NAME} Installer"

VIProductVersion "${APP_VERSION}"
VIAddVersionKey "ProductName" "${PRODUCT_NAME}"
VIAddVersionKey "CompanyName" "${PRODUCT_PUBLISHER}"
VIAddVersionKey "FileDescription" "${PRODUCT_NAME} Installer"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "FileVersion" "${APP_VERSION}"
VIAddVersionKey "LegalCopyright" "© 2026 ${PRODUCT_PUBLISHER}"

; ----- Shared by installer and uninstaller -----

!macro DEFINE_FUNCTIONS un

; Files of a running program cannot be replaced or deleted
Function ${un}EnsureAppClosed
  check:
    ${If} ${FileExists} "$INSTDIR\${PRODUCT_NAME}.exe"
      ClearErrors
      FileOpen $0 "$INSTDIR\${PRODUCT_NAME}.exe" a
      ${If} ${Errors}
        MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "${PRODUCT_NAME} is still running.$\r$\n$\r$\nClose it and click Retry." /SD IDCANCEL IDRETRY check
        Quit
      ${EndIf}
      FileClose $0
    ${EndIf}
FunctionEnd

; Deletes the files and then the (empty) folders listed in the manifest of the installed version
Function ${un}RemoveInstalledFiles
  ClearErrors
  FileOpen $9 "$INSTDIR\${MANIFEST}" r
  IfErrors done

  loop:
    ClearErrors
    FileRead $9 $8
    IfErrors close

    ; Strip the line break
    StrCpy $7 $8 1 -1
    StrCmp $7 "$\n" 0 +2
      StrCpy $8 $8 -1
    StrCpy $7 $8 1 -1
    StrCmp $7 "$\r" 0 +2
      StrCpy $8 $8 -1

    StrCpy $7 $8 2
    StrCpy $8 $8 "" 2
    StrCmp $8 "" loop

    StrCmp $7 "F|" 0 +3
      Delete "$INSTDIR\$8"
      Goto loop
    StrCmp $7 "D|" 0 loop
      RMDir "$INSTDIR\$8"
      Goto loop

  close:
    FileClose $9
    Delete "$INSTDIR\${MANIFEST}"
  done:
FunctionEnd

!macroend

!insertmacro DEFINE_FUNCTIONS ""
!insertmacro DEFINE_FUNCTIONS "un."

; ----- Installer -----

Function .onInit
  ; For all users: Start menu and desktop shortcuts of the public profile, not of the admin account that installs
  SetShellVarContext all
  ; The installer is a 32-bit program; without this, its registry entries would land in WOW6432Node
  SetRegView 64

  Call CheckDotNetRuntime
FunctionEnd

Function CheckDotNetRuntime
  IfSilent done
  FindFirst $0 $1 "$PROGRAMFILES64\dotnet\shared\Microsoft.NETCore.App\${DOTNET_MAJOR}.*"
  FindClose $0
  StrCmp $1 "" 0 done

  MessageBox MB_YESNO|MB_ICONEXCLAMATION "${PRODUCT_NAME} needs the .NET ${DOTNET_MAJOR} Desktop Runtime (x64), which is not installed on this computer.$\r$\n$\r$\nOpen the download page now? Setup continues either way; install the runtime before you start ${PRODUCT_NAME}." IDNO done
  ; Through Explorer, so the browser does not run with the installer's administrator rights
  Exec '"$WINDIR\explorer.exe" "${DOTNET_DOWNLOAD_URL}"'
  done:
FunctionEnd

Function LaunchApp
  ; Through Explorer, so the app runs with the user's normal rights: settings go to the user's profile and drag & drop
  ; from Explorer works
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\${PRODUCT_NAME}.exe"'
FunctionEnd

Function CreateDesktopShortcut
  CreateShortcut "$DESKTOP\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_NAME}.exe"
FunctionEnd

Section "Install ${PRODUCT_NAME}"

  SetOutPath "$INSTDIR"

  Call EnsureAppClosed

  ; Update: remove the files of the installed version first, so files the new version no longer has do not stay
  Call RemoveInstalledFiles

  File /r "..\..\out\*.*"

  FileOpen $9 "$INSTDIR\${MANIFEST}" w
  !insertmacro WRITE_MANIFEST
  FileClose $9

  CreateShortcut "$SMPROGRAMS\${PRODUCT_NAME}.lnk" "$INSTDIR\${PRODUCT_NAME}.exe"

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayName" "${PRODUCT_NAME}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayVersion" "${APP_DISPLAY_VERSION}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "Publisher" "${PRODUCT_PUBLISHER}"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${PRODUCT_NAME}.exe"
  WriteRegStr HKLM "${UNINSTALL_KEY}" "UninstallString" "$INSTDIR\Uninstall.exe"

  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "NoRepair" 1

SectionEnd

Section -Post

  ${GetSize} "$INSTDIR" "/S=0B" $0 $1 $2
  IntOp $0 $0 / 1024
  WriteRegDWORD HKLM "${UNINSTALL_KEY}" "EstimatedSize" $0

SectionEnd

; ----- Uninstaller -----

Function un.onInit
  SetShellVarContext all
  SetRegView 64
FunctionEnd

Section "Uninstall"

  Call un.EnsureAppClosed

  Delete "$SMPROGRAMS\${PRODUCT_NAME}.lnk"
  Delete "$DESKTOP\${PRODUCT_NAME}.lnk"

  ; Only the installed files; the program folder itself only if nothing else is left in it
  Call un.RemoveInstalledFiles
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"

  DeleteRegKey HKLM "${UNINSTALL_KEY}"

SectionEnd
