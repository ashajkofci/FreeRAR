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

function Invoke-ScopeTestProcess([string]$File, [string[]]$Options, [int]$Expected = 0) {
    $proc = Start-Process -FilePath $File -ArgumentList $Options -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(60000)) { throw "Timeout running $File" }
    if ($proc.ExitCode -ne $Expected) { throw "$File returned $($proc.ExitCode), expected $Expected" }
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

# Seed non-default preferences and verify that updates don't rerun registration.
$prefs = Join-Path $env:LOCALAPPDATA 'FreeRAR\settings.xml'
New-Item -ItemType Directory -Path (Split-Path $prefs) -Force | Out-Null
'<Settings><Language>fr</Language><Format>.zip</Format><CheckForUpdates>false</CheckForUpdates><BackgroundExtraction>true</BackgroundExtraction><Favorites><string>C:\Photos</string></Favorites><Profiles><CompressionProfile><Name>Backup</Name><Format>.rar</Format><Method>Best</Method></CompressionProfile></Profiles></Settings>' |
    Set-Content -LiteralPath $prefs -Encoding utf8NoBOM
$hash = (Get-FileHash -LiteralPath $prefs).Hash
$version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
foreach ($scope in 'user','machine') {
    $key = if ($scope -eq 'user') { "HKCU:\$uninstall" } else { "HKLM:\$uninstall.AllUsers" }
    Set-ItemProperty -LiteralPath $key -Name DisplayVersion -Value '0.0.1'
    Invoke-ScopeTestProcess $setup[0].FullName @('/S', "/UPDATE=$scope")
    if ((Get-ItemPropertyValue -LiteralPath $key -Name DisplayVersion) -ne $version -or
        (Get-FileHash -LiteralPath $prefs).Hash -ne $hash) { throw "Failed to preserve $scope settings" }
}
if (((Get-Item -LiteralPath "HKLM:\$associations").GetValueNames() | Sort-Object) -join ',' -ne '.7z,.rar' -or
    (Get-Item -LiteralPath "HKCU:\$associations").GetValueNames().Count -ne 6) { throw 'Update changed associations' }
foreach ($path in @($desktop, $start, $userStart, "HKCU:\$menu", "HKLM:\$menu")) { Confirm-ScopePath $path $true }

$portable = Join-Path $env:RUNNER_TEMP ('Portable FreeRAR ' + [guid]::NewGuid().ToString('N'))
Expand-Archive -LiteralPath ($setup[0].FullName -replace '-setup\.exe$', '-windows.zip') -DestinationPath $portable
$old = Join-Path $portable 'FreeRAR.exe'
Set-Content -LiteralPath $old -Value 'prior copy'
Set-Content -LiteralPath "$portable\notes.txt" -Value 'keep'
$lock = [IO.File]::OpenRead("$portable\FreeRAR.Shell.dll")
try { Invoke-ScopeTestProcess $setup[0].FullName @('/S','/UPDATE=portable',"/D=$portable") 2 }
finally { $lock.Dispose() }
if ((Get-Content -LiteralPath $old) -ne 'prior copy') { throw 'Failed update did not roll back' }
Move-Item -LiteralPath "$portable\README.md" -Destination "$portable\saved-readme.md"
New-Item -ItemType Directory -Path "$portable\README.md" | Out-Null
Set-Content -LiteralPath "$portable\README.md\my-file.txt" -Value 'keep'
Invoke-ScopeTestProcess $setup[0].FullName @('/S','/UPDATE=portable',"/D=$portable") 2
if ((Get-Content -LiteralPath "$old") -ne 'prior copy' -or
    (Get-Content -LiteralPath "$portable\README.md\my-file.txt") -ne 'keep') { throw 'Update displaced a user folder' }
Rename-Item -LiteralPath "$portable\README.md" -NewName 'my-folder'
Invoke-ScopeTestProcess $setup[0].FullName @('/S','/UPDATE=portable',"/D=$portable")
if ((Get-FileHash $old).Hash -ne (Get-FileHash "$personal\FreeRAR.exe").Hash -or
    (Get-Content "$portable\notes.txt") -ne 'keep') { throw 'Portable update failed' }
Confirm-ScopePath "$portable\Uninstall.exe" $false
'PASS upgrade both installation scopes and portable copy, preserve settings, rollback on locked file'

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
        & "$PSScriptRoot\..\shell\bin\MenuTests.exe" --installed "$personal\FreeRAR.exe"
        if ($LASTEXITCODE) { throw 'Per-user Explorer commands failed after removing the all-users copy.' }
    }
}
Confirm-ScopePath $userStart $false
Confirm-ScopePath "HKCU:\$uninstall" $false
Confirm-ScopePath "HKCU:\$associations" $false
'PASS current-user and all-users installs, independent associations, shortcuts and uninstall'
