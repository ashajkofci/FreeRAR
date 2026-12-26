# Run after a Release build. Use a new directory for every comparison.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $WorkDir,
    [string] $FreeRAR = "$PSScriptRoot\bin\Release\net48\FreeRAR.Tests.exe",
    [string] $WinRAR = "$env:ProgramFiles\WinRAR\WinRAR.exe",
    [string] $SevenZip = "$env:ProgramFiles\7-Zip\7z.exe",
    [ValidateRange(1, 20)][int] $Runs = 3,
    [ValidateRange(0, 1200)][int] $SingleRunAboveSeconds = 0,
    [ValidateRange(1, 4096)][int] $LargeMiB = 512,
    [ValidateRange(1, 100000)][int] $SmallFiles = 10000,
    [ValidateSet('zip','rar','7z')][string[]] $Formats = @('zip','rar','7z'),
    [ValidateSet('large','small')][string[]] $Datasets = @('large','small'),
    [ValidatePattern('^[a-zA-Z0-9_-]+$')][string] $Label = 'FreeRAR',
    [switch] $OnlyFreeRAR
)
$ErrorActionPreference = 'Stop'
$FreeRAR = (Resolve-Path -LiteralPath $FreeRAR).Path
$WinRAR = (Resolve-Path -LiteralPath $WinRAR).Path
$SevenZip = (Resolve-Path -LiteralPath $SevenZip).Path
$root = (New-Item -ItemType Directory -Path $WorkDir -Force).FullName
$inputRoot = Join-Path $root 'input'
$csv = Join-Path $root 'results.csv'

function Measure-ArchiveProcess([string] $File, [string[]] $Arguments, [string] $Directory) {
    $start = [Diagnostics.ProcessStartInfo]::new($File)
    $start.WorkingDirectory = $Directory
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $process = [Diagnostics.Process]::Start($start)
    try {
        if (!$process.WaitForExit(1200000)) { $process.Kill($true); throw "Timeout running $File" }
        $timer.Stop()
        if ($process.ExitCode) { throw "$File failed with code $($process.ExitCode) for $Arguments" }
        [Math]::Round($timer.Elapsed.TotalSeconds, 4)
    }
    finally { $process.Dispose() }
}

if (!(Test-Path -LiteralPath $inputRoot)) {
    $null = Measure-ArchiveProcess $FreeRAR @('--perf','prepare',$inputRoot,$LargeMiB,$SmallFiles) $root
}
$commands = @{ FreeRAR = $FreeRAR; WinRAR = $WinRAR; '7-Zip' = $SevenZip }
$tools = if ($OnlyFreeRAR) { @('FreeRAR') } else { @('7-Zip','WinRAR','FreeRAR') }
$prior = if (Test-Path -LiteralPath $csv) { Import-Csv -LiteralPath $csv }
$slow = @{}
if ($SingleRunAboveSeconds) {
    foreach ($row in $prior) {
        if ([double]$row.Seconds -gt $SingleRunAboveSeconds) { $slow[$row.Key -replace '-[0-9]+$', ''] = $true }
    }
}
foreach ($run in 1..$Runs) {
    foreach ($dataset in $Datasets) {
        $source = Join-Path $inputRoot $dataset
        $manifest = "$source.sha256"
        $sizes = Get-Content -LiteralPath $manifest | ForEach-Object { [long]($_.Split([char]9)[1]) }
        $bytes = ($sizes | Measure-Object -Sum).Sum
        if (($dataset -eq 'large' -and $bytes -ne $LargeMiB * 1MB) -or
            ($dataset -eq 'small' -and $sizes.Count -ne $SmallFiles)) { throw 'Use a fresh benchmark directory for different inputs.' }
        foreach ($format in $Formats) {
            $reference = Join-Path $root "$dataset-reference.$format"
            $producer = if ($format -eq 'rar') { 'WinRAR' } else { '7-Zip' }
            foreach ($op in 'create','extract') {
                foreach ($tool in $tools) {
                    if ($op -eq 'create' -and (($format -eq 'rar' -and $tool -eq '7-Zip') -or
                        ($format -eq '7z' -and $tool -eq 'WinRAR'))) { continue }
                    $name = if ($tool -eq 'FreeRAR') { $Label } else { $tool }
                    $key = "$dataset-$format-$op-$name-$run"
                    if ($slow["$dataset-$format-$op-$name"]) { continue }
                    if ($prior -and $prior.Key -contains $key) { continue }
                    $id = [guid]::NewGuid().ToString('N')
                    $archive = if ($op -eq 'create') { Join-Path $root "$id.$format" } else { $reference }
                    $dest = Join-Path $root "check-$id"
                    $options = if ($op -eq 'create') {
                        switch ($tool) {
                            'FreeRAR' { '--perf','create',$archive,'data' }
                            'WinRAR' { 'a','-cfg-',"-af$format",'-m3','-s-','-ibck','-inul','-y',$archive,'data' }
                            '7-Zip' { 'a',"-t$format",'-mx=5','-mmt=on','-bso0','-bsp0',$archive,'data' }
                        }
                    } else {
                        if (!(Test-Path -LiteralPath $reference)) { throw 'Run the reference tools first.' }
                        switch ($tool) {
                            'FreeRAR' { '--perf','extract',$archive,$dest }
                            'WinRAR' { 'x','-cfg-','-ibck','-inul','-y',$archive,"$dest\" }
                            '7-Zip' { 'x','-y','-bso0','-bsp0',$archive,"-o$dest" }
                        }
                    }
                    Write-Host "Running $key"
                    $seconds = Measure-ArchiveProcess $commands[$tool] $options $source
                    if ($op -eq 'create') {
                        $null = Measure-ArchiveProcess $SevenZip @('x','-y','-bso0','-bsp0',$archive,"-o$dest") $root
                    }
                    $null = Measure-ArchiveProcess $FreeRAR @('--perf','check',$manifest,$dest) $root
                    $length = (Get-Item -LiteralPath $archive).Length
                    $resolved = (Resolve-Path -LiteralPath $dest).Path
                    if ([IO.Path]::GetDirectoryName($resolved) -ne $root -or [IO.Path]::GetFileName($resolved) -ne "check-$id") {
                        throw 'Unexpected verification directory'
                    }
                    Remove-Item -LiteralPath $resolved -Recurse
                    if ($op -eq 'create') {
                        if ($tool -eq $producer -and !(Test-Path -LiteralPath $reference)) {
                            Move-Item -LiteralPath $archive -Destination $reference
                        } else { Remove-Item -LiteralPath $archive }
                    }
                    [pscustomobject]@{ Key = $key; Dataset = $dataset; Format = $format; Operation = $op;
                        Tool = $name; Run = $run; Seconds = $seconds; InputBytes = [long]$bytes;
                        ArchiveBytes = $length; SHA256 = 'OK' } | Export-Csv -Append -LiteralPath $csv
                    Write-Host "$key $seconds s, $length bytes, hashes OK"
                    if ($SingleRunAboveSeconds -and $seconds -gt $SingleRunAboveSeconds) {
                        $slow["$dataset-$format-$op-$name"] = $true
                    }
                }
            }
        }
    }
}
