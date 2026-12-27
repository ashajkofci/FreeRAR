# Integration test for the disposable Windows runner. Never install on a developer PC.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows) {
    throw 'This test requires a disposable GitHub-hosted Windows runner.'
}
$setup = @(Get-ChildItem "$PSScriptRoot\..\artifacts\FreeRAR-*-setup.exe")
if ($setup.Count -ne 1) { throw 'Expected one Windows installer.' }
$shared = Join-Path $env:ProgramFiles 'FreeRAR'
$personal = Join-Path $env:LOCALAPPDATA 'Programs\FreeRAR'
$uninstall = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR'
$menu = 'Software\Classes\*\shellex\ContextMenuHandlers\FreeRAR'
$associations = 'Software\FreeRAR\Capabilities\FileAssociations'
$start = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'FreeRAR.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'FreeRAR.lnk'
$userStart = Join-Path ([Environment]::GetFolderPath('Programs')) 'FreeRAR.lnk'
foreach ($path in @($shared, $personal, $start, $desktop, $userStart)) {
    if (Test-Path -LiteralPath $path) { throw "Unexpected pre-existing path $path" }
}

function Invoke-ScopeTestProcess([string]$File, [string[]]$Options) {
    $proc = Start-Process -FilePath $File -ArgumentList $Options -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(60000)) { throw "Timeout running $File" }
    if ($proc.ExitCode -ne 0) { throw "$File returned $($proc.ExitCode)" }
}

function Confirm-ScopePath([string]$Path, [bool]$Present) {
    if ((Test-Path -LiteralPath $Path) -ne $Present) { throw "Unexpected installation state at $Path" }
}

# Use both real scopes simultaneously. An elevated runner exercises the approved child.
Invoke-ScopeTestProcess $setup[0].FullName @('/S', '/ALLUSERS=65733')
foreach ($path in @("$shared\FreeRAR.exe", $start, $desktop, "HKLM:\$uninstall.AllUsers", "HKLM:\$menu")) {
    Confirm-ScopePath $path $true
}
$types = Get-Item -LiteralPath "HKLM:\$associations"
if (($types.GetValueNames() | Sort-Object) -join ',' -ne '.7z,.rar') { throw 'Machine extension selection changed.' }
foreach ($ext in '.rar','.7z') {
    $handler = (Get-Item -LiteralPath "HKLM:\Software\Classes\$ext").GetValue('')
    if ($handler -ne "FreeRAR$ext") { throw "Unexpected handler for $ext - $handler" }
}
$command = (Get-Item -LiteralPath "HKLM:\Software\Classes\FreeRAR.rar\shell\open\command").GetValue('')
if ($command -ne ('"' + $shared + '\FreeRAR.exe" "%1"')) { throw "Incorrect machine open command $command" }
& "$PSScriptRoot\..\shell\bin\MenuTests.exe" --installed "$shared\FreeRAR.exe"
if ($LASTEXITCODE) { throw 'Windows did not resolve the installed archive handler or Explorer menu.' }
Invoke-ScopeTestProcess $setup[0].FullName @('/S')
Confirm-ScopePath "$personal\FreeRAR.exe" $true
Confirm-ScopePath $userStart $true
Confirm-ScopePath "HKCU:\$uninstall" $true
if ((Get-Item -LiteralPath "HKCU:\$associations").GetValueNames().Count -ne 6) { throw 'User registration changed.' }
& "$PSScriptRoot\..\tests\bin\Release\net48\FreeRAR.Tests.exe" --installed-bindings
if ($LASTEXITCODE) { throw 'Per-user extension or confirmation status check failed.' }

if ($env:RELEASE_TAG -or (Test-Path "$PSScriptRoot\..\artifacts\signed\FreeRAR.pem")) {
    & "$PSScriptRoot\Test-Signing.ps1" -Setup $setup[0].FullName -Shared $shared -Personal $personal
}
foreach ($dir in @($shared, $personal)) {
    Invoke-ScopeTestProcess "$dir\Uninstall.exe" @('/S')
    for ($i = 0; $i -lt 100 -and (Test-Path -LiteralPath $dir); $i++) { Start-Sleep -Milliseconds 200 }
    Confirm-ScopePath $dir $false
    if ($dir -eq $shared) {
        foreach ($path in @($start, $desktop, "HKLM:\$uninstall.AllUsers", "HKLM:\$menu", "HKLM:\$associations")) {
            Confirm-ScopePath $path $false
        }
        foreach ($path in @($userStart, "$personal\FreeRAR.exe", "HKCU:\$uninstall", "HKCU:\$menu")) {
            Confirm-ScopePath $path $true
        }
    }
}
Confirm-ScopePath $userStart $false
Confirm-ScopePath "HKCU:\$uninstall" $false
Confirm-ScopePath "HKCU:\$associations" $false
'PASS current-user and all-users installs, independent associations, shortcuts and uninstall'
