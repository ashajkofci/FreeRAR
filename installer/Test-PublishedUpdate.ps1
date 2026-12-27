# The original client writes to the normal settings and update cache paths.
param([ValidateSet('portable', 'user', 'machine')][string]$Mode = 'portable')

$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows) {
    throw 'This test requires a disposable GitHub-hosted Windows runner.'
}
$dir = New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP ('FreeRAR upgrade ' + [guid]::NewGuid()))
$repo = 'https://github.com/ashajkofci/FreeRAR/releases/download'
$version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
$from = '0.3.9'
if ($Mode -eq 'portable') {
    $app = Join-Path $dir 'app'
    Invoke-WebRequest "$repo/v$from/FreeRAR-$from-windows.zip" -OutFile "$dir\previous.zip"
    if ((Get-FileHash "$dir\previous.zip").Hash -ne 'f685218d01c2f3ef63c29b3dbad872030bd60e361b8af28ee81b4e2d2ee59162') {
        throw "Unexpected v$from portable ZIP."
    }
    Expand-Archive -LiteralPath "$dir\previous.zip" -DestinationPath $app
} else {
    $uninstall = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FreeRAR'
    $app = Join-Path $env:LOCALAPPDATA 'Programs\FreeRAR'
    $key = "HKCU:\$uninstall"
    $options = @('/S')
    if ($Mode -eq 'machine') {
        $app = Join-Path $env:ProgramFiles 'FreeRAR'
        $key = "HKLM:\$uninstall.AllUsers"
        $options += '/ALLUSERS=65733'
    }
    if (Test-Path -LiteralPath $app) { throw "Unexpected existing installation at $app." }
    Invoke-WebRequest "$repo/v$from/FreeRAR-$from-setup.exe" -OutFile "$dir\previous.exe"
    if ((Get-FileHash "$dir\previous.exe").Hash -ne '0d859938b5f20090984834c74c3fe4b942f724045d2084f3b93edd9b2fad97da') {
        throw "Unexpected v$from installer."
    }
    $setup = Start-Process "$dir\previous.exe" -ArgumentList $options -WindowStyle Hidden -PassThru
    if (!$setup.WaitForExit(60000) -or $setup.ExitCode -ne 0 -or
        (Get-ItemPropertyValue -LiteralPath $key -Name DisplayVersion) -ne $from) { throw 'Previous installation failed.' }
}
if ([Reflection.AssemblyName]::GetAssemblyName("$app\FreeRAR.exe").Version.ToString(3) -ne $from) {
    throw 'Wrong starting version.'
}
$settings = Join-Path $env:LOCALAPPDATA 'FreeRAR\settings.xml'
New-Item -ItemType Directory -Path (Split-Path $settings) -Force | Out-Null
'<Settings><Language>en</Language><Format>.zip</Format><Favorites><string>C:\Photos</string></Favorites><BackgroundExtraction>true</BackgroundExtraction><Profiles><CompressionProfile><Name>Backup</Name><Format>.rar</Format><Method>Best</Method></CompressionProfile></Profiles></Settings>' |
    Set-Content -LiteralPath $settings -Encoding utf8NoBOM
$hash = (Get-FileHash $settings).Hash
Set-Content "$app\notes.txt" 'keep'

# The test host uses the version's actual status link, updater and installer.
Push-Location -LiteralPath $app
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /r:FreeRAR.exe,System.Windows.Forms.dll,System.Drawing.dll /out:FreeRAR.Tests.exe "$PSScriptRoot\UpdateProbe.cs"
    if ($LASTEXITCODE) { throw 'Test harness failed to compile.' }
    Copy-Item FreeRAR.exe.config FreeRAR.Tests.exe.config
    $process = Start-Process .\FreeRAR.Tests.exe -ArgumentList $version -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir\click.log"
    $exited = $process.WaitForExit(180000)
    Get-Content "$dir\click.log"
    if (!$exited -or $process.ExitCode) { throw 'No successful one-click handoff.' }
} finally { Pop-Location }

Invoke-WebRequest "$repo/v$version/FreeRAR-$version-windows.zip" -OutFile "$dir\current.zip"
Expand-Archive -LiteralPath "$dir\current.zip" -DestinationPath "$dir\expected"
$files = Get-ChildItem -LiteralPath "$dir\expected" -File
foreach ($file in $files) {
    $target = Join-Path $app $file.Name
    $expected = (Get-FileHash -LiteralPath $file.FullName).Hash
    for ($i = 0; $i -lt 100; ++$i) {
        if ((Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target).Hash -eq $expected) { break }
        Start-Sleep -Milliseconds 200
    }
    if ($i -eq 100) { throw "Wrong updated file $($file.Name)" }
}
if ([Reflection.AssemblyName]::GetAssemblyName("$app\FreeRAR.exe").Version.ToString(3) -ne $version) {
    throw 'Wrong final version.'
}
if ((Get-FileHash $settings).Hash -ne $hash -or (Get-Content "$app\notes.txt") -ne 'keep' -or
    (Test-Path "$app\Uninstall.exe") -ne ($Mode -ne 'portable')) { throw 'Settings, extra files or mode changed.' }
if ($Mode -ne 'portable' -and (Get-ItemPropertyValue -LiteralPath $key -Name DisplayVersion) -ne $version) {
    throw 'Installed version was not updated in Windows.'
}
"PASS $from to $version via the update link. All $($files.Count) files match. Preferences, extra files and $Mode mode preserved."
