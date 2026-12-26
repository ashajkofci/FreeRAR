[CmdletBinding()]
param([switch]$Interop, [switch]$PortableOnly)

$ErrorActionPreference = 'Stop'
$priorFlags = $env:RUSTFLAGS
Push-Location -LiteralPath $PSScriptRoot
try {
    $env:RUSTFLAGS = '-C target-feature=+crt-static'
    cargo build --manifest-path engine/Cargo.toml --release --locked
    if ($LASTEXITCODE) { throw 'RAR engine build failed.' }
    & pwsh -NoProfile -File ./shell/Build.ps1
    if ($LASTEXITCODE) { throw 'Explorer extension build failed.' }
    dotnet restore FreeRAR.sln --locked-mode --source https://api.nuget.org/v3/index.json
    if ($LASTEXITCODE) { throw 'Package restore failed.' }
    dotnet build FreeRAR.sln -c Release --no-restore -warnaserror
    if ($LASTEXITCODE) { throw 'Compilation failed.' }

    $testArgs = @()
    if ($Interop) { $testArgs += '--interop' }
    & .\tests\bin\Release\net48\FreeRAR.Tests.exe @testArgs
    if ($LASTEXITCODE) { throw 'FreeRAR tests failed.' }

    $bin = Join-Path $PSScriptRoot 'src\bin\Release\net48'
    $version = ([xml](Get-Content -LiteralPath 'Directory.Build.props' -Raw)).Project.PropertyGroup.Version
    $artifacts = New-Item -ItemType Directory -Path 'artifacts' -Force
    $zip = Join-Path $artifacts.FullName "FreeRAR-$version-windows.zip"
    $files = @('FreeRAR.exe', 'FreeRAR.exe.config', 'freerar-engine.exe', 'FreeRAR.Sfx.exe', 'FreeRAR.Shell.dll')
    $locked = (Get-Content -LiteralPath 'src\packages.lock.json' -Raw | ConvertFrom-Json).dependencies.'.NETFramework,Version=v4.8'
    $files += $locked.PSObject.Properties.Name | ForEach-Object {
        if ($_ -eq 'SharpZipLib') { 'ICSharpCode.SharpZipLib.dll' } else { "$_.dll" }
    }
    $paths = @($files | ForEach-Object { (Get-Item -LiteralPath (Join-Path $bin $_)).FullName })
    $paths += (Get-Item -LiteralPath 'LICENSE','README.md','NOTICE.md','FEATURES.md','THIRD-PARTY-NOTICES.txt').FullName
    Compress-Archive -LiteralPath $paths -DestinationPath $zip -CompressionLevel Optimal -Force
    Get-FileHash -LiteralPath $zip -Algorithm SHA256 | Format-List
    if (!$PortableOnly) {
        $compiler = if ($env:MAKENSIS) { $env:MAKENSIS } else { (Get-Command makensis.exe).Source }
        $paths | ForEach-Object { 'File "' + $_ + '"' } | Set-Content artifacts/install-files.nsh -Encoding UTF8
        $paths | ForEach-Object { 'Delete "$INSTDIR\' + [IO.Path]::GetFileName($_) + '"' } | Set-Content artifacts/remove-files.nsh -Encoding UTF8
        & $compiler /V2 "/DVERSION=$version" installer/FreeRAR.nsi
        if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
        Get-FileHash -LiteralPath "artifacts\FreeRAR-$version-setup.exe" | Format-List
    }
}
finally {
    $env:RUSTFLAGS = $priorFlags
    Pop-Location
}
