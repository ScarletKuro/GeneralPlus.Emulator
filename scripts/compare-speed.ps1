#requires -Version 7.2
<#
.SYNOPSIS
Compares emulation speed of the working tree against a git revision on every
game image in a directory, and checks that both emulate identically.

.DESCRIPTION
Builds tool/GeneralPlus.Replay from the working tree and from -Baseline (a
git revision, checked out in a temporary worktree), then runs both on each
*.bin below -RomDirectory (except the boot ROM): in independent mode, and in
reference-BIOS mode when -Boot is given. Runs are sequential and alternate
between the builds; each build's time is its fastest of -Rounds runs, over
emulated seconds 1 to N-1 (the first second includes start-up and JIT).

Prints host milliseconds per game and mode, the relative change and whether
the trace fingerprints match. Exits 2 if any trace differs: a performance
change must not change emulation. Close other heavy programs first; single
runs vary by 10% or more on a busy machine, which -Rounds evens out.
#>
param(
    [Parameter(Mandatory)][string]$RomDirectory,
    [string]$Baseline = 'HEAD',
    [string]$Boot,
    [int]$Seconds = 12,
    [int]$Rounds = 2
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$output = Join-Path $repository 'artifacts/speed'
$worktree = Join-Path $output 'baseline-source'

# The trace tool and the option that writes its trace file. Revisions before
# GeneralPlus.Replay absorbed it had a separate GeneralPlus.GameTrace tool.
function Build-Trace([string]$source, [string]$name) {
    $artifacts = Join-Path $output $name
    $tool = (Test-Path (Join-Path $source 'tool/GeneralPlus.GameTrace/GeneralPlus.GameTrace.csproj')) ? 'GeneralPlus.GameTrace' : 'GeneralPlus.Replay'
    # Only the tool is the function's result; build messages go to the console.
    & dotnet build (Join-Path $source "tool/$tool/$tool.csproj") -c Release --artifacts-path $artifacts --nologo -v quiet | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Building the $name trace tool failed." }
    [pscustomobject]@{
        Path = Join-Path $artifacts "bin/$tool/release/$tool.dll"
        TraceOption = ($tool -eq 'GeneralPlus.GameTrace') ? '--output' : '--trace'
        TraceFile = Join-Path $output "$name.trace"
    }
}

# One run: host milliseconds over seconds 1..N-1, and the deterministic fingerprints.
function Invoke-Trace($tool, $job) {
    $arguments = @($tool.Path, '--rom', $job.Rom, '--seconds', $Seconds, $tool.TraceOption, $tool.TraceFile)
    if ($job.Mode -eq 'reference') {
        $arguments += @('--boot', $bootPath)
    }
    & dotnet @arguments *> $null
    if ($LASTEXITCODE -eq 4) {
        return $null
    }
    if ($LASTEXITCODE -ne 0) { throw "Tracing $($job.Name) ($($job.Mode)) failed with exit code $LASTEXITCODE." }
    $lines = @(Get-Content $tool.TraceFile)
    $total = 0
    $fingerprints = foreach ($line in $lines) {
        $parts = $line -split ' host_ms='
        if ($line -notmatch '^second=0 ') {
            $total += [long]$parts[1]
        }
        $parts[0]
    }
    [pscustomobject]@{ HostMs = $total; Fingerprint = ($fingerprints -join "`n") }
}

New-Item -ItemType Directory -Force $output | Out-Null
if (Test-Path $worktree) {
    & git -C $repository worktree remove --force $worktree
}
& git -C $repository worktree add --detach $worktree $Baseline | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Could not check out $Baseline." }
try {
    $baseTool = Build-Trace $worktree 'baseline'
    $newTool = Build-Trace $repository 'working-tree'
}
finally {
    & git -C $repository worktree remove --force $worktree
}

$bootPath = if ($Boot) { (Resolve-Path $Boot).Path } else { $null }
$root = (Resolve-Path $RomDirectory).Path
$jobs = foreach ($rom in Get-ChildItem $root -Filter '*.bin' -Recurse -File | Sort-Object FullName) {
    if ($bootPath -and $rom.FullName -eq $bootPath) {
        continue
    }
    $name = [IO.Path]::GetRelativePath($root, $rom.FullName)
    [pscustomobject]@{ Rom = $rom.FullName; Name = $name; Mode = 'independent' }
    if ($bootPath) {
        [pscustomobject]@{ Rom = $rom.FullName; Name = $name; Mode = 'reference' }
    }
}

$results = foreach ($job in $jobs) {
    $base = $null
    $new = $null
    $unsupported = $false
    for ($round = 0; $round -lt $Rounds; $round++) {
        # Alternate which build goes first, so drift in host speed cancels out.
        $order = if ($round % 2 -eq 0) { @('base', 'new') } else { @('new', 'base') }
        foreach ($build in $order) {
            $run = Invoke-Trace ($build -eq 'base' ? $baseTool : $newTool) $job
            if ($null -eq $run) {
                $unsupported = $true
                break
            }
            if ($build -eq 'base') {
                $base = ($null -eq $base -or $run.HostMs -lt $base.HostMs) ? $run : $base
            }
            else {
                $new = ($null -eq $new -or $run.HostMs -lt $new.HostMs) ? $run : $new
            }
        }
        if ($unsupported) {
            break
        }
    }
    if ($unsupported) {
        [pscustomobject]@{ Game = $job.Name; Mode = $job.Mode; BaseMs = $null; NewMs = $null; Change = ''; Trace = 'unsupported' }
        continue
    }
    $change = $base.HostMs -gt 0 ? '{0:+0.0;-0.0}%' -f (100.0 * ($new.HostMs - $base.HostMs) / $base.HostMs) : 'n/a'
    $trace = $base.Fingerprint -eq $new.Fingerprint ? 'same' : 'DIFFERENT'
    $row = [pscustomobject]@{ Game = $job.Name; Mode = $job.Mode; BaseMs = $base.HostMs; NewMs = $new.HostMs; Change = $change; Trace = $trace }
    Write-Host ("{0} {1}: {2} -> {3} ms ({4}), traces {5}" -f $row.Game, $row.Mode, $row.BaseMs, $row.NewMs, $row.Change, $row.Trace)
    $row
}

$results | Format-Table -AutoSize | Out-Host
$measured = @($results | Where-Object { $null -ne $_.BaseMs })
if ($measured.Count -ne 0) {
    $baseTotal = ($measured | Measure-Object BaseMs -Sum).Sum
    $newTotal = ($measured | Measure-Object NewMs -Sum).Sum
    Write-Host ("Total: {0} -> {1} ms ({2:+0.0;-0.0}%) against {3}, fastest of {4} rounds." -f $baseTotal, $newTotal, (100.0 * ($newTotal - $baseTotal) / $baseTotal), $Baseline, $Rounds)
}
if (@($results | Where-Object { $_.Trace -eq 'DIFFERENT' }).Count -ne 0) {
    Write-Host 'Traces differ: the change alters emulation.'
    exit 2
}
