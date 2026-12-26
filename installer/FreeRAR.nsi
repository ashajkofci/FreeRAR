Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "LogicLib.nsh"
!include "nsDialogs.nsh"
!include "x64.nsh"

Name "FreeRAR"
Caption "FreeRAR Setup"
Icon "..\src\FreeRAR.ico"
UninstallIcon "..\src\FreeRAR.ico"
BrandingText "FreeRAR  ${VERSION}"
AutoCloseWindow true
ShowInstDetails nevershow
!ifdef VERIFY
    OutFile "..\artifacts\verify-setup.exe"
    InstallDir "$TEMP\FreeRAR-setup-${VERIFY}"
!else
    OutFile "..\artifacts\FreeRAR-${VERSION}-setup.exe"
    InstallDir "$LOCALAPPDATA\Programs\FreeRAR"
!endif
Page custom Options ReadOptions
Page instfiles
UninstPage uninstConfirm
UninstPage instfiles

Var Types
Var Shell
Var Defaults
Var Shortcut
Var PageHandle
Var Rar
Var Zip
Var Seven
Var Tar
Var Gzip
Var Tgz
Var Explorer
Var DesktopBox
Var Change

Function .onInit
    ${IfNot} ${RunningX64}
        MessageBox MB_OK|MB_ICONSTOP "FreeRAR requires 64-bit Windows."
        Abort
    ${EndIf}
    SetRegView 64
    ReadRegDWORD $0 HKLM "SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full" "Release"
    ${If} $0 < 528040
        MessageBox MB_OK|MB_ICONSTOP "Install .NET Framework 4.8 or later, then run setup again."
        Abort
    ${EndIf}
    StrCpy $Types ".rar,.zip,.7z,.tar,.gz,.tgz"
    StrCpy $Shell 1
    StrCpy $Shortcut 0
    StrCpy $Defaults 0
FunctionEnd

Function Options
    nsDialogs::Create 1018
    Pop $PageHandle
    ${NSD_CreateLabel} 0 1u 100% 14u "Install FreeRAR for your Windows account"
    Pop $0
    CreateFont $1 "Segoe UI" 10 700
    SendMessage $0 ${WM_SETFONT} $1 1
    ${NSD_CreateLabel} 0 19u 100% 12u "Offer FreeRAR for these file types"
    Pop $0
    ${NSD_CreateCheckbox} 0 33u 48u 13u ".rar"
    Pop $Rar
    ${NSD_CreateCheckbox} 44u 33u 44u 13u ".zip"
    Pop $Zip
    ${NSD_CreateCheckbox} 88u 33u 44u 13u ".7z"
    Pop $Seven
    ${NSD_CreateCheckbox} 132u 33u 44u 13u ".tar"
    Pop $Tar
    ${NSD_CreateCheckbox} 176u 33u 44u 13u ".gz"
    Pop $Gzip
    ${NSD_CreateCheckbox} 220u 33u 44u 13u ".tgz"
    Pop $Tgz
    ${NSD_Check} $Rar
    ${NSD_Check} $Zip
    ${NSD_Check} $Seven
    ${NSD_Check} $Tar
    ${NSD_Check} $Gzip
    ${NSD_Check} $Tgz
    ${NSD_CreateCheckbox} 0 55u 100% 13u "Add FreeRAR commands to File Explorer and Send to"
    Pop $Explorer
    ${NSD_Check} $Explorer
    ${NSD_CreateCheckbox} 0 72u 100% 13u "Create a desktop shortcut"
    Pop $DesktopBox
    ${NSD_CreateCheckbox} 0 89u 100% 13u "Open Windows Default apps to set these defaults"
    Pop $Change
    ${NSD_Check} $Change
    ${NSD_CreateLabel} 0 109u 100% 28u "Windows asks you to confirm default apps. Clear the last box to keep your current choices and only add Open with entries."
    Pop $0
    nsDialogs::Show
FunctionEnd

!macro Pick handle ext
    ${NSD_GetState} $${handle} $0
    ${If} $0 == ${BST_CHECKED}
        StrCpy $Types "$Types${ext},"
    ${EndIf}
!macroend
Function ReadOptions
    StrCpy $Types ""
    !insertmacro Pick Rar ".rar"
    !insertmacro Pick Zip ".zip"
    !insertmacro Pick Seven ".7z"
    !insertmacro Pick Tar ".tar"
    !insertmacro Pick Gzip ".gz"
    !insertmacro Pick Tgz ".tgz"
    ${NSD_GetState} $Explorer $Shell
    ${NSD_GetState} $DesktopBox $Shortcut
    ${NSD_GetState} $Change $Defaults
FunctionEnd

Section "FreeRAR"
    SetOutPath "$INSTDIR"
    SetOverwrite on
    !include "..\artifacts\install-files.nsh"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
!ifndef VERIFY
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "DisplayName" "FreeRAR"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "Publisher" "FreeRAR contributors"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "DisplayIcon" "$INSTDIR\FreeRAR.exe"
    WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    CreateShortcut "$SMPROGRAMS\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe"
    ${If} $Shortcut == 1
        CreateShortcut "$DESKTOP\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe"
        WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "DesktopShortcut" 1
    ${EndIf}
    ${If} $Shell == 1
        CreateShortcut "$SENDTO\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe" "--add"
    ${Else}
        Delete "$SENDTO\FreeRAR.lnk"
    ${EndIf}
    ClearErrors
    ExecWait '"$INSTDIR\FreeRAR.exe" --register "$Types" $Shell $Defaults' $0
    ${If} ${Errors}
    ${OrIf} $0 != 0
        MessageBox MB_OK|MB_ICONEXCLAMATION "FreeRAR was copied. Open Options > Windows integration to finish registration."
        SetErrorLevel 2
    ${EndIf}
!endif
SectionEnd

Section "Uninstall"
    SetRegView 64
!ifndef VERIFY
    ExecWait '"$INSTDIR\FreeRAR.exe" --unregister' $0
    ReadRegDWORD $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR" "DesktopShortcut"
    ${If} $0 == 1
        Delete "$DESKTOP\FreeRAR.lnk"
    ${EndIf}
    Delete "$SMPROGRAMS\FreeRAR.lnk"
    Delete "$SENDTO\FreeRAR.lnk"
    DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR"
!endif
    !include "..\artifacts\remove-files.nsh"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
