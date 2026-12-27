# The original client writes to the normal settings and update cache paths.
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or !$IsWindows) {
    throw 'This test requires a disposable GitHub-hosted Windows runner.'
}
$dir = New-Item -ItemType Directory -Path (Join-Path $env:RUNNER_TEMP ('FreeRAR upgrade ' + [guid]::NewGuid()))
$repo = 'https://github.com/ashajkofci/FreeRAR/releases/download'
$version = ([xml](Get-Content "$PSScriptRoot\..\Directory.Build.props" -Raw)).Project.PropertyGroup.Version
Invoke-WebRequest "$repo/v0.3.8/FreeRAR-0.3.8-windows.zip" -OutFile "$dir\previous.zip"
if ((Get-FileHash "$dir\previous.zip").Hash -ne '72c7aa8bfc474639dbf2698c30a7679802660d9d5f3ffdd53c8e8bac3dbccef3') {
    throw 'Unexpected v0.3.8 download.'
}
Expand-Archive -LiteralPath "$dir\previous.zip" -DestinationPath "$dir\app"
$settings = Join-Path $env:LOCALAPPDATA 'FreeRAR\settings.xml'
New-Item -ItemType Directory -Path (Split-Path $settings) -Force | Out-Null
'<Settings><Language>en</Language><Format>.zip</Format><Favorites><string>C:\Photos</string></Favorites></Settings>' |
    Set-Content -LiteralPath $settings -Encoding utf8NoBOM
$hash = (Get-FileHash $settings).Hash
Set-Content "$dir\app\notes.txt" 'keep'

# The test host uses the version's actual status link, updater and installer.
Push-Location -LiteralPath "$dir\app"
try {
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /r:FreeRAR.exe,System.Windows.Forms.dll,System.Drawing.dll /out:FreeRAR.Tests.exe "$PSScriptRoot\UpdateProbe.cs"
    if ($LASTEXITCODE) { throw 'Test harness failed to compile.' }
    Copy-Item FreeRAR.exe.config FreeRAR.Tests.exe.config
    $process = Start-Process .\FreeRAR.Tests.exe -ArgumentList $version -PassThru -WindowStyle Hidden -RedirectStandardOutput "$dir\click.log"
    if (!$process.WaitForExit(180000) -or $process.ExitCode) { throw 'No successful one-click handoff.' }
    Get-Content "$dir\click.log"
} finally { Pop-Location }

Invoke-WebRequest "$repo/v$version/FreeRAR-$version-windows.zip" -OutFile "$dir\current.zip"
Expand-Archive -LiteralPath "$dir\current.zip" -DestinationPath "$dir\expected"
$files = Get-ChildItem -LiteralPath "$dir\expected" -File
foreach ($file in $files) {
    $target = Join-Path "$dir\app" $file.Name
    $expected = (Get-FileHash -LiteralPath $file.FullName).Hash
    for ($i = 0; $i -lt 100; ++$i) {
        if ((Test-Path -LiteralPath $target) -and (Get-FileHash -LiteralPath $target).Hash -eq $expected) { break }
        Start-Sleep -Milliseconds 200
    }
    if ($i -eq 100) { throw "Wrong updated file $($file.Name)" }
}
if ((Get-FileHash $settings).Hash -ne $hash -or (Get-Content "$dir\app\notes.txt") -ne 'keep' -or
    (Test-Path "$dir\app\Uninstall.exe")) { throw 'Settings, extra files or portable mode changed.' }
"PASS 0.3.8 to $version via the update link. All $($files.Count) files match. Preferences and portable mode preserved."
