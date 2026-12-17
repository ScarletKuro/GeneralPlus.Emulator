#requires -Version 7.2
<#
.SYNOPSIS
Records emulation traces and host speed for every game image in a directory.

.DESCRIPTION
Runs tool/GeneralPlus.Replay for each *.bin below -RomDirectory (except the
boot ROM and expansion-card images, recognised by the header signatures of
the profiles' card slots), in reference-BIOS mode when -Boot is given and in independent
mode. Traces are written to -Output. With -Baseline, each trace must match
the fingerprints recorded there, proving a change emulates identically.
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

# Card slots describe their images by header texts; such files are cards, not games.
$cardSignatures = @(Get-ChildItem (Join-Path $repository 'profiles') -Filter '*.json' |
    ForEach-Object { (Get-Content $_.FullName -Raw | ConvertFrom-Json).cardSlot } |
    Where-Object { $_ } | ForEach-Object { , @($_.signatures) })

function Test-CardImage([string]$path) {
    if ($cardSignatures.Count -eq 0) {
        return $false
    }
    $stream = [IO.File]::OpenRead($path)
    try {
        $header = [byte[]]::new([Math]::Min(4096, $stream.Length))
        $read = $stream.Read($header, 0, $header.Length)
    }
    finally {
        $stream.Dispose()
    }
    foreach ($signatures in $cardSignatures) {
        $matches = $signatures | Where-Object {
            $_.offset + $_.text.Length -le $read -and
            [Text.Encoding]::ASCII.GetString($header, $_.offset, $_.text.Length) -eq $_.text
        }
        if (@($matches).Count -eq $signatures.Count) {
            return $true
        }
    }
    return $false
}

$jobs = foreach ($rom in Get-ChildItem $root -Filter '*.bin' -Recurse -File) {
    if ($bootPath -and $rom.FullName -eq $bootPath) {
        continue
    }
    if (Test-CardImage $rom.FullName) {
        continue
    }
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
    if ($using:Baseline) {
        $arguments += @('--expect-trace', (Join-Path $using:Baseline "$($job.Name).$($job.Mode).trace"))
    }
    if ($using:MaxHostMs) {
        $arguments += @('--max-host-ms', $using:MaxHostMs)
    }
    $message = (& dotnet @arguments 2>&1 | Select-Object -Last 1)
    $status = switch ($LASTEXITCODE) {
        0 { 'ok' }
        2 { 'MISMATCH' }
        3 { 'TOO SLOW' }
        4 { 'unsupported' }
        default { 'FAILED' }
    }
    [pscustomobject]@{ Game = $job.Name; Mode = $job.Mode; Status = $status; Detail = "$message" }
}

$results | Sort-Object Game, Mode | Format-Table -AutoSize | Out-Host
$failures = @($results | Where-Object { $_.Status -notin 'ok', 'unsupported' })
if ($failures.Count -ne 0) {
    throw "$($failures.Count) trace run(s) failed."
}
