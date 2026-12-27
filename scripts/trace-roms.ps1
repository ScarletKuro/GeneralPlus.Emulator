#requires -Version 7.2
<#
.SYNOPSIS
Records emulation traces and host speed for every game image in a directory.

.DESCRIPTION
Runs tool/GeneralPlus.Replay for each *.bin below -RomDirectory (except the
boot ROM and expansion-card images, recognised by the header signatures of
the profiles' card slots), in reference-BIOS mode when -Boot is given and in independent
mode. Traces are written to -Output. With -Baseline, each trace must match
the fingerprints recorded there, proving a change emulates identically; a
game the baseline has but this run no longer supports, or whose image is
missing, fails too.
With -MaxHostMs, any emulated second slower than that on the host fails.

Speed figures are only meaningful with -ThrottleLimit 1 (the default);
raise it for faster trace comparisons.
#>
param(
    [Parameter(Mandatory)][string]$RomDirectory,
    [string]$Boot,
    [int]$Seconds = 20,
    [string]$Output,
    [string]$Baseline,
    [int]$MaxHostMs,
    [int]$ThrottleLimit = 1,
    [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'GameImages.ps1')
$artifacts = Join-Path $repository 'artifacts'
if (-not $Output) {
    $Output = Join-Path $artifacts 'traces'
}
if (-not $NoBuild) {
    & dotnet build (Join-Path $repository 'tool/GeneralPlus.Replay/GeneralPlus.Replay.csproj') -c Release --artifacts-path $artifacts --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Trace tool build failed.' }
}
$tool = Join-Path $artifacts 'bin/GeneralPlus.Replay/release/GeneralPlus.Replay.dll'
New-Item -ItemType Directory -Force $Output | Out-Null

$bootPath = if ($Boot) { (Resolve-Path $Boot).Path } else { $null }
$root = (Resolve-Path $RomDirectory).Path

$jobs = foreach ($rom in Get-GameImage -Root $root -BootPath $bootPath -Repository $repository) {
    # Name traces by relative path: different folders may hold equally named images.
    $relative = [IO.Path]::GetRelativePath($root, $rom.FullName)
    $name = [IO.Path]::ChangeExtension($relative, $null).TrimEnd('.') -replace '[\\/]', '__'
    if ($bootPath) {
        [pscustomobject]@{ Rom = $rom.FullName; Name = $name; Mode = 'reference' }
    }
    [pscustomobject]@{ Rom = $rom.FullName; Name = $name; Mode = 'independent' }
}

$results = $jobs | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
    $job = $_
    $trace = Join-Path $using:Output "$($job.Name).$($job.Mode).trace"
    $arguments = @($using:tool, '--rom', $job.Rom, '--seconds', $using:Seconds, '--trace', $trace)
    if ($job.Mode -eq 'reference') {
        $arguments += @('--boot', $using:bootPath)
    }
    $expected = $using:Baseline ? (Join-Path $using:Baseline "$($job.Name).$($job.Mode).trace") : $null
    $recorded = $expected -and (Test-Path -LiteralPath $expected)
    if ($recorded) {
        $arguments += @('--expect-trace', $expected)
    }
    if ($using:MaxHostMs) {
        $arguments += @('--max-host-ms', $using:MaxHostMs)
    }
    $message = (& dotnet @arguments 2>&1 | Select-Object -Last 1)
    $status = switch ($LASTEXITCODE) {
        0 { 'ok' }
        2 { 'MISMATCH' }
        3 { 'TOO SLOW' }
        4 { $recorded ? 'LOST SUPPORT' : 'unsupported' }
        default { 'FAILED' }
    }
    if ($status -eq 'ok' -and $expected -and -not $recorded) {
        $status = 'NOT IN BASELINE'
    }
    [pscustomobject]@{ Game = $job.Name; Mode = $job.Mode; Status = $status; Detail = "$message" }
}

if ($Baseline) {
    $modes = $bootPath ? 'reference', 'independent' : @('independent')
    $played = @($results | ForEach-Object { "$($_.Game).$($_.Mode).trace" })
    $results = @($results) + @(Get-ChildItem -LiteralPath $Baseline -Filter '*.trace' |
        Where-Object { $_.Name -notin $played -and [IO.Path]::GetExtension($_.BaseName).TrimStart('.') -in $modes } |
        ForEach-Object {
            [pscustomobject]@{
                Game = [IO.Path]::GetFileNameWithoutExtension($_.BaseName)
                Mode = [IO.Path]::GetExtension($_.BaseName).TrimStart('.')
                Status = 'MISSING IMAGE'
                Detail = 'The baseline has a trace of it.'
            }
        })
}

$results | Sort-Object Game, Mode | Format-Table -AutoSize | Out-Host
$failures = @($results | Where-Object { $_.Status -notin 'ok', 'unsupported' })
if ($failures.Count -ne 0) {
    throw "$($failures.Count) trace run(s) failed."
}
