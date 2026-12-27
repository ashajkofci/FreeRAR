Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "LogicLib.nsh"
!include "x64.nsh"
!include "FileFunc.nsh"

Name "FreeRAR"
Caption "FreeRAR"
Icon "..\src\FreeRAR.ico"
UninstallIcon "..\src\FreeRAR.ico"
BrandingText "FreeRAR  ${VERSION}"
AutoCloseWindow true
!ifdef SIGN_CERT
    !uninstfinalize '"${SIGN_TOOL}" sign /fd SHA256 /sha1 ${SIGN_CERT} "%1"' = 0
!endif
ShowInstDetails nevershow
!ifdef VERIFY
    OutFile "..\artifacts\verify-setup.exe"
    InstallDir "$TEMP\FreeRAR-setup-${VERIFY}"
!else
    OutFile "..\artifacts\FreeRAR-${VERSION}-setup.exe"
    InstallDir "$LOCALAPPDATA\Programs\FreeRAR"
!endif
LoadLanguageFile "${NSISDIR}\Contrib\Language files\English.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Arabic.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Czech.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\German.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Spanish.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\French.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Hindi.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Indonesian.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Italian.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Japanese.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Korean.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Dutch.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Polish.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\PortugueseBR.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Portuguese.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Russian.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Swedish.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Thai.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Turkish.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Ukrainian.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\Vietnamese.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\SimpChinese.nlf"
LoadLanguageFile "${NSISDIR}\Contrib\Language files\TradChinese.nlf"
Page instfiles
UninstPage uninstConfirm
UninstPage instfiles

Var Types
Var Shell
Var Defaults
Var Shortcut
Var Locale
Var Machine
Var UninstallKey

!define UNINSTALL "Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR"
!include "Update.nsh"

; A machine install is a separate, elevated run of this same installer.
; Its destination and command are fixed. Never read the user's INI here.
Function MachineInstall
    UserInfo::GetAccountType
    Pop $1
    ${If} $1 != "Admin"
        SetErrorLevel 740
        Quit
    ${EndIf}
    IntOp $1 $0 + 0
    ; Language index 0 through 22, eight selection bits and optional binding bit 16.
    IntOp $2 $1 & 65535
    ${If} $0 != $1
    ${OrIf} $1 < 0
    ${OrIf} $1 > 71423
    ${OrIf} $2 > 5887
        SetErrorLevel 87
        Quit
    ${EndIf}
    StrCpy $Machine $1
    IntOp $Shortcut $Machine & 128
    SetShellVarContext all
!ifndef VERIFY
    StrCpy $INSTDIR "$PROGRAMFILES64\FreeRAR"
!endif
    StrCpy $UninstallKey "${UNINSTALL}.AllUsers"
FunctionEnd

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
    StrCpy $Locale "auto"
    StrCpy $Machine ""
    StrCpy $UninstallKey "${UNINSTALL}"
    ${GetParameters} $1
    ClearErrors
    ${GetOptions} $1 "/UPDATE=" $UpdateMode
    ${IfNot} ${Errors}
        Call InitUpdate
        Return
    ${EndIf}
    StrCpy $UpdateMode ""
    ClearErrors
    ${GetOptions} $1 "/ALLUSERS=" $0
    ${IfNot} ${Errors}
        Call MachineInstall
        Return
    ${EndIf}
    ${IfNot} ${Silent}
        InitPluginsDir
        SetOutPath "$PLUGINSDIR"
!ifdef SIGN_CERT
        File "..\artifacts\signed\FreeRAR.Welcome.exe"
!else
        File "..\setup\bin\Release\net48\FreeRAR.Welcome.exe"
!endif
        ClearErrors
        ExecWait '"$PLUGINSDIR\FreeRAR.Welcome.exe" "$PLUGINSDIR\options.ini" "$EXEPATH"' $0
        ${If} ${Errors}
        ${OrIf} $0 != 0
            SetErrorLevel 1
            Abort
        ${EndIf}
        ReadINIStr $Types "$PLUGINSDIR\options.ini" "Options" "Types"
        ReadINIStr $Shell "$PLUGINSDIR\options.ini" "Options" "Shell"
        ReadINIStr $Shortcut "$PLUGINSDIR\options.ini" "Options" "Shortcut"
        ReadINIStr $Defaults "$PLUGINSDIR\options.ini" "Options" "Defaults"
        ReadINIStr $Locale "$PLUGINSDIR\options.ini" "Options" "Locale"
        ${If} $Locale == ""
            SetErrorLevel 2
            Abort
        ${EndIf}
        ReadINIStr $0 "$PLUGINSDIR\options.ini" "Options" "AllUsers"
        ${If} $0 == 1
!ifndef VERIFY
            ; The approved child has already installed the shared files.
            ; Only the initiating account gets preferences and Default apps.
            SetOutPath "$PROGRAMFILES64\FreeRAR"
            ClearErrors
            ExecWait '"$PROGRAMFILES64\FreeRAR\FreeRAR.exe" --finish-machine $Defaults "$Locale"' $1
            ${If} ${Errors}
            ${OrIf} $1 != 0
                SetErrorLevel 2
            ${EndIf}
!endif
            Quit
        ${EndIf}
    ${EndIf}
FunctionEnd

Section "FreeRAR"
    ${If} $UpdateMode != ""
        Call StageUpdate
    ${Else}
        SetOutPath "$INSTDIR"
    ${EndIf}
    ; Explorer can keep a previously loaded handler mapped until its next restart.
    ${If} $UpdateMode == ""
    ${AndIf} ${FileExists} "$INSTDIR\FreeRAR.Shell.dll"
        ClearErrors
        GetTempFileName $0 "$INSTDIR"
        ${IfNot} ${Errors}
            Delete "$0"
            Rename "$INSTDIR\FreeRAR.Shell.dll" "$0"
            ${IfNot} ${Errors}
                Delete /REBOOTOK "$0"
            ${EndIf}
        ${EndIf}
    ${EndIf}
    SetOverwrite on
    !include "..\artifacts\install-files.nsh"
    ${If} $UpdateMode != ""
        Call ApplyUpdate
        Goto finished
    ${EndIf}
    ; Earlier versions shipped this template as a separate file.
    Delete "$INSTDIR\FreeRAR.Sfx.exe"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
!ifndef VERIFY
    ${If} $Machine != ""
        WriteRegStr SHCTX "$UninstallKey" "DisplayName" "FreeRAR (All users)"
    ${Else}
        WriteRegStr SHCTX "$UninstallKey" "DisplayName" "FreeRAR"
        ${If} $Shell == 1
            CreateShortcut "$SENDTO\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe" "--add"
        ${Else}
            Delete "$SENDTO\FreeRAR.lnk"
        ${EndIf}
    ${EndIf}
    WriteRegStr SHCTX "$UninstallKey" "DisplayVersion" "${VERSION}"
    WriteRegStr SHCTX "$UninstallKey" "Publisher" "FreeRAR contributors"
    WriteRegStr SHCTX "$UninstallKey" "InstallLocation" "$INSTDIR"
    WriteRegStr SHCTX "$UninstallKey" "DisplayIcon" "$INSTDIR\FreeRAR.exe"
    WriteRegStr SHCTX "$UninstallKey" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    CreateShortcut "$SMPROGRAMS\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe"
    ${If} $Shortcut != 0
        CreateShortcut "$DESKTOP\FreeRAR.lnk" "$INSTDIR\FreeRAR.exe"
        WriteRegDWORD SHCTX "$UninstallKey" "DesktopShortcut" 1
    ${EndIf}
    ClearErrors
    ${If} $Machine != ""
        ExecWait '"$INSTDIR\FreeRAR.exe" --register-machine $Machine' $0
    ${Else}
        ExecWait '"$INSTDIR\FreeRAR.exe" --register "$Types" $Shell $Defaults "$Locale"' $0
    ${EndIf}
    ${If} ${Errors}
    ${OrIf} $0 != 0
        MessageBox MB_OK|MB_ICONEXCLAMATION "FreeRAR was copied. Open Options > Windows integration to finish registration." /SD IDOK
        SetErrorLevel 2
    ${EndIf}
!endif
    finished:
SectionEnd

Function un.onInit
    SetRegView 64
    StrCpy $UninstallKey "${UNINSTALL}"
!ifndef VERIFY
    ${If} $INSTDIR == "$PROGRAMFILES64\FreeRAR"
        UserInfo::GetAccountType
        Pop $0
        ${If} $0 != "Admin"
            ${GetParameters} $1
            ${If} $1 == "/ELEVATED"
                SetErrorLevel 740
                Quit
            ${EndIf}
            SetOutPath "$SYSDIR"
            ClearErrors
            ExecShell "runas" "$PROGRAMFILES64\FreeRAR\Uninstall.exe" "/ELEVATED"
            ${If} ${Errors}
                SetErrorLevel 1
            ${EndIf}
            Quit
        ${EndIf}
        SetShellVarContext all
        StrCpy $UninstallKey "${UNINSTALL}.AllUsers"
    ${EndIf}
!endif
FunctionEnd

Section "Uninstall"
!ifndef VERIFY
    ${If} $UninstallKey == "${UNINSTALL}.AllUsers"
        ExecWait '"$INSTDIR\FreeRAR.exe" --unregister-machine' $0
    ${Else}
        ExecWait '"$INSTDIR\FreeRAR.exe" --unregister' $0
        Delete "$SENDTO\FreeRAR.lnk"
    ${EndIf}
    ReadRegDWORD $0 SHCTX "$UninstallKey" "DesktopShortcut"
    ${If} $0 == 1
        Delete "$DESKTOP\FreeRAR.lnk"
    ${EndIf}
    Delete "$SMPROGRAMS\FreeRAR.lnk"
    DeleteRegKey SHCTX "$UninstallKey"
!endif
    Delete /REBOOTOK "$INSTDIR\FreeRAR.Shell.dll"
    !include "..\artifacts\remove-files.nsh"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
SectionEnd
