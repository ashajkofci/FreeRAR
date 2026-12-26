Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
!include "LogicLib.nsh"
!include "x64.nsh"

Name "FreeRAR"
Caption "FreeRAR"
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
    ${IfNot} ${Silent}
        InitPluginsDir
        SetOutPath "$PLUGINSDIR"
        File "..\setup\bin\Release\net48\FreeRAR.Welcome.exe"
        ClearErrors
        ExecWait '"$PLUGINSDIR\FreeRAR.Welcome.exe" "$PLUGINSDIR\options.ini"' $0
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
    ${EndIf}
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
    ExecWait '"$INSTDIR\FreeRAR.exe" --register "$Types" $Shell $Defaults "$Locale"' $0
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
