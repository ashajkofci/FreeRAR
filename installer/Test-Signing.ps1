# Verify only against the ephemeral build certificate. Do not install a root.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Setup,
    [Parameter(Mandatory)][string] $Shared,
    [Parameter(Mandatory)][string] $Personal
)

$ErrorActionPreference = 'Stop'
$artifacts = (Resolve-Path "$PSScriptRoot\..\artifacts").Path
$signed = Join-Path $artifacts 'signed'
$cert = Join-Path $signed 'FreeRAR.pem'
$check = (New-Item -ItemType Directory -Path "$artifacts\signature-check" -Force).FullName
$verifier = "$check\osslsigncode.zip"
Invoke-WebRequest 'https://github.com/mtrojnar/osslsigncode/releases/download/2.16/osslsigncode-2.16-windows-amd64.zip' -OutFile $verifier
if ((Get-FileHash -LiteralPath $verifier).Hash -ne '125903750deb7b633c57a81fe3c6ae945a271c30e382b9413a2af4e4d6248ee3') {
    throw 'Unexpected signature verifier download.'
}
Expand-Archive -LiteralPath $verifier -DestinationPath $check -Force
$verify = "$check\osslsigncode-2.16-windows-amd64\osslsigncode.exe"
$zip = $Setup -replace '-setup\.exe$', '-windows.zip'
Expand-Archive -LiteralPath $zip -DestinationPath "$check\portable" -Force

function Assert-FreeRARSignature([string] $Path) {
    $details = & $verify verify -CAfile $cert -in $Path 2>&1
    if ($LASTEXITCODE) { throw "Invalid Authenticode signature on $Path. $details" }
    Write-Host "Verified Authenticode signature on $Path"
}

Assert-FreeRARSignature $Setup
$files = @('FreeRAR.exe', 'freerar-engine.exe', 'FreeRAR.Shell.dll')
$hashes = foreach ($name in $files + 'Uninstall.exe') {
    $hash = (Get-FileHash -LiteralPath "$Shared\$name").Hash
    if ((Get-FileHash -LiteralPath "$Personal\$name").Hash -ne $hash) { throw "Installed copies differ: $name" }
    if ($name -in $files -and (Get-FileHash -LiteralPath "$check\portable\$name").Hash -ne $hash) {
        throw "Portable binary differs from setup: $name"
    }
    Assert-FreeRARSignature "$Shared\$name"
    "$($hash.ToLowerInvariant())  $name"
}
Assert-FreeRARSignature "$signed\FreeRAR.Welcome.exe"
$welcome = (Get-FileHash -LiteralPath "$signed\FreeRAR.Welcome.exe").Hash.ToLowerInvariant()
$hashes + "$welcome  FreeRAR.Welcome.exe" | Set-Content "$artifacts\SignedBinaries.sha256" -Encoding ascii
'PASS embedded signatures, both installations and portable binaries'
