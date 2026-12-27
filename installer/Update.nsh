; Updates only replace packaged files. They never run setup registration,
; change shortcuts, or save the installer's language over user preferences.
Var UpdateMode
Var UpdateStage
Var WaitPID

Function RestartAfterUpdate
    ${If} $WaitPID != ""
        UserInfo::GetAccountType
        Pop $0
        ${If} $0 != "Admin"
            SetOutPath "$INSTDIR"
            Exec '"$INSTDIR\FreeRAR.exe"'
        ${EndIf}
    ${EndIf}
FunctionEnd

Function UpdateFailed
    ${If} $WaitPID != ""
        MessageBox MB_ICONEXCLAMATION|MB_OK "FreeRAR could not update. Close other FreeRAR windows and try again."
    ${EndIf}
    SetErrorLevel 2
    Quit
FunctionEnd

Function InitUpdate
    ${IfNot} ${Silent}
        SetErrorLevel 87
        Quit
    ${EndIf}
    ${If} $UpdateMode == "user"
        StrCpy $INSTDIR "$LOCALAPPDATA\Programs\FreeRAR"
    ${ElseIf} $UpdateMode == "machine"
        StrCpy $INSTDIR "$PROGRAMFILES64\FreeRAR"
        StrCpy $UninstallKey "${UNINSTALL}.AllUsers"
        SetShellVarContext all
    ${ElseIf} $UpdateMode != "portable"
        SetErrorLevel 87
        Quit
    ${EndIf}
    ${If} $UpdateMode != "portable"
        ReadRegStr $0 SHCTX "$UninstallKey" "InstallLocation"
        ${If} $0 != $INSTDIR
            SetErrorLevel 87
            Quit
        ${EndIf}
    ${EndIf}
    ${IfNot} ${FileExists} "$INSTDIR\FreeRAR.exe"
    ${OrIfNot} ${FileExists} "$INSTDIR\freerar-engine.exe"
        SetErrorLevel 87
        Quit
    ${EndIf}

    ${GetParameters} $1
    ClearErrors
    ${GetOptions} $1 "/WAITPID=" $WaitPID
    ${If} ${Errors}
        StrCpy $WaitPID ""
    ${Else}
        IntOp $0 $WaitPID + 0
        ${If} $0 <= 0
        ${OrIf} $0 != $WaitPID
            SetErrorLevel 87
            Quit
        ${EndIf}
        System::Call 'kernel32::OpenProcess(i 0x100000, i 0, i r0) p.r1'
        ${If} $1 != 0
            System::Call 'kernel32::WaitForSingleObject(p r1, i 30000) i.r2'
            System::Call 'kernel32::CloseHandle(p r1)'
            ${If} $2 != 0
                Call UpdateFailed
            ${EndIf}
        ${EndIf}
    ${EndIf}

    ; Only the fixed machine destination needs elevation. The original
    ; non-elevated process handles restart, including after declined consent.
    ${If} $UpdateMode == "machine"
        UserInfo::GetAccountType
        Pop $0
        ${If} $0 != "Admin"
            ClearErrors
            ExecShellWait "runas" "$EXEPATH" "/S /UPDATE=machine" SW_SHOWNORMAL
            ${If} ${Errors}
                SetErrorLevel 1
            ${Else}
                ; A successful launch alone does not mean the elevated update succeeded.
                ReadRegStr $0 SHCTX "$UninstallKey" "DisplayVersion"
                ${If} $0 != "${VERSION}"
                    Call UpdateFailed
                ${EndIf}
            ${EndIf}
            Call RestartAfterUpdate
            Quit
        ${EndIf}
    ${EndIf}
FunctionEnd

Function StageUpdate
    ClearErrors
    GetTempFileName $UpdateStage "$INSTDIR"
    IfErrors failed
    Delete "$UpdateStage"
    CreateDirectory "$UpdateStage\old"
    SetOutPath "$UpdateStage"
    IfErrors failed
    Return
    failed:
    Call UpdateFailed
FunctionEnd

!macro UpdateEach action
    !define UpdateAction ${action}
    !include "..\artifacts\update-files.nsh"
    !undef UpdateAction
    ${If} $UpdateMode != "portable"
        !insertmacro ${action} "Uninstall.exe"
    ${EndIf}
!macroend

!macro ReplaceFile name
    ; A user folder or link with a package filename must stay where it is.
    System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR\${name}") i.r0'
    ${If} $0 != -1
        IntOp $0 $0 & 0x410 ; FILE_ATTRIBUTE_DIRECTORY | FILE_ATTRIBUTE_REPARSE_POINT
        ${If} $0 != 0
            Goto rollback
        ${EndIf}
        Rename "$INSTDIR\${name}" "$UpdateStage\old\${name}"
        IfErrors rollback
    ${EndIf}
    Rename "$UpdateStage\${name}" "$INSTDIR\${name}"
    IfErrors rollback
!macroend

!macro RestoreFile name
    ${IfNot} ${FileExists} "$UpdateStage\${name}"
        Rename "$INSTDIR\${name}" "$UpdateStage\${name}"
    ${EndIf}
    ${If} ${FileExists} "$UpdateStage\old\${name}"
        Rename "$UpdateStage\old\${name}" "$INSTDIR\${name}"
    ${EndIf}
    Delete "$UpdateStage\${name}"
!macroend

!macro DiscardOld name
    Delete /REBOOTOK "$UpdateStage\old\${name}"
!macroend

Function ApplyUpdate
    ${If} $UpdateMode != "portable"
        WriteUninstaller "$UpdateStage\Uninstall.exe"
    ${EndIf}
    SetOutPath "$INSTDIR"
    IfErrors failed
    !insertmacro UpdateEach ReplaceFile
    ${If} $UpdateMode != "portable"
        WriteRegStr SHCTX "$UninstallKey" "DisplayVersion" "${VERSION}"
        IfErrors rollback
    ${EndIf}
    !insertmacro UpdateEach DiscardOld
    RMDir /REBOOTOK "$UpdateStage\old"
    RMDir /REBOOTOK "$UpdateStage"
    Call RestartAfterUpdate
    Return
    rollback:
    !insertmacro UpdateEach RestoreFile
    RMDir "$UpdateStage\old"
    RMDir "$UpdateStage"
    failed:
    Call UpdateFailed
FunctionEnd
