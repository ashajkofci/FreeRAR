[CmdletBinding()]
param([switch]$Interop, [switch]$PortableOnly, [switch]$Sign)

$ErrorActionPreference = 'Stop'
$priorFlags = $env:RUSTFLAGS
$certificate = $null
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
    $programs = @('FreeRAR.exe', 'freerar-engine.exe', 'FreeRAR.Shell.dll')
    $files = $programs + 'FreeRAR.exe.config'
    $locked = (Get-Content -LiteralPath 'src\packages.lock.json' -Raw | ConvertFrom-Json).dependencies.'.NETFramework,Version=v4.8'
    $files += $locked.PSObject.Properties.Name | ForEach-Object {
        if ($_ -eq 'SharpZipLib') { 'ICSharpCode.SharpZipLib.dll' } else { "$_.dll" }
    }
    $signOptions = @()
    if ($Sign) {
        # Sign staging copies only. Never sign third-party DLLs or a user's SFX.
        $tool = Get-ChildItem 'C:\Program Files (x86)\Windows Kits\10\bin\*\x64\signtool.exe' |
            Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1 -ExpandProperty FullName
        if (!$tool) { throw 'Signing requires the Windows SDK SignTool.' }
        $signed = (New-Item -ItemType Directory -Path 'artifacts\signed' -Force).FullName
        $certificate = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=FreeRAR (self-signed)' `
            -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy NonExportable -KeyAlgorithm RSA -KeyLength 3072 `
            -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(1)
        $thumbprint = $certificate.Thumbprint
        if ($thumbprint -notmatch '^[a-f0-9]{40}$') { throw 'Unexpected certificate thumbprint.' }
        $pem = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($certificate.RawData).ExportCertificatePem()
        Set-Content -LiteralPath "$signed\FreeRAR.pem" -Value $pem -Encoding ascii
        $signOptions = @("/DSIGN_TOOL=$tool", "/DSIGN_CERT=$thumbprint")
        $sources = @($programs | ForEach-Object { Join-Path $bin $_ }) + 'setup\bin\Release\net48\FreeRAR.Welcome.exe'
        Copy-Item -LiteralPath $sources -Destination $signed -Force
        $targets = $sources | ForEach-Object { Join-Path $signed ([IO.Path]::GetFileName($_)) }
        & $tool sign /fd SHA256 /sha1 $thumbprint @targets
        if ($LASTEXITCODE) { throw 'Failed to sign FreeRAR binaries.' }
    }
    $paths = @($files | ForEach-Object {
        $folder = if ($Sign -and $_ -in $programs) { $signed } else { $bin }
        (Get-Item -LiteralPath (Join-Path $folder $_)).FullName
    })
    $paths += (Get-Item -LiteralPath 'LICENSE','README.md','NOTICE.md','FEATURES.md','THIRD-PARTY-NOTICES.txt').FullName
    Compress-Archive -LiteralPath $paths -DestinationPath $zip -CompressionLevel Optimal -Force
    Get-FileHash -LiteralPath $zip -Algorithm SHA256 | Format-List
    if (!$PortableOnly) {
        $compiler = if ($env:MAKENSIS) { $env:MAKENSIS } else { (Get-Command makensis.exe).Source }
        $paths | ForEach-Object { 'File "' + $_ + '"' } | Set-Content artifacts/install-files.nsh -Encoding UTF8
        $paths | ForEach-Object { '!insertmacro ${UpdateAction} "' + [IO.Path]::GetFileName($_) + '"' } | Set-Content artifacts/update-files.nsh -Encoding UTF8
        $paths | ForEach-Object { 'Delete "$INSTDIR\' + [IO.Path]::GetFileName($_) + '"' } | Set-Content artifacts/remove-files.nsh -Encoding UTF8
        & $compiler /V2 "/DVERSION=$version" @signOptions installer/FreeRAR.nsi
        if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
        if ($Sign) {
            & $tool sign /fd SHA256 /sha1 $thumbprint "artifacts\FreeRAR-$version-setup.exe"
            if ($LASTEXITCODE) { throw 'Failed to sign the installer.' }
        }
        Get-FileHash -LiteralPath "artifacts\FreeRAR-$version-setup.exe" | Format-List
    }
}
finally {
    $env:RUSTFLAGS = $priorFlags
    Pop-Location
    if ($certificate) {
        Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -DeleteKey
    }
}
