# Use the pinned portable compiler in the build folder, without a system install.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '..\artifacts\tools'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$pkg = Join-Path $dir 'nsis.package.zip'
Invoke-WebRequest -Uri 'https://community.chocolatey.org/api/v2/package/nsis.portable/3.11.0' -OutFile $pkg
if ((Get-FileHash -LiteralPath $pkg).Hash -ne 'AF321371B90CEA3F42FD35038CE3A59C665C722A123D561A27219D788FE0B33A') {
    throw 'Unexpected NSIS package checksum.'
}
Expand-Archive -LiteralPath $pkg -DestinationPath $dir -Force
$archive = Join-Path $dir 'tools\nsis-3.11.zip'
if ((Get-FileHash -LiteralPath $archive).Hash -ne 'C7D27F780DDB6CFFB4730138CD1591E841F4B7EDB155856901CDF5F214394FA1') {
    throw 'Unexpected NSIS compiler checksum.'
}
Expand-Archive -LiteralPath $archive -DestinationPath $dir -Force
$env:MAKENSIS = (Get-Item -LiteralPath (Join-Path $dir 'nsis-3.11\makensis.exe')).FullName
