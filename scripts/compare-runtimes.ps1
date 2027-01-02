#requires -Version 7.2
<#
.SYNOPSIS
Compares the speed of the working tree against a git revision under
WebAssembly AOT (Node.js), with and without compiled guest code, and Native
AOT, on any number of games.

.DESCRIPTION
Publishes tool/GeneralPlus.RuntimeBench.Wasm (WebAssembly AOT with the web
app's optimization flags) and tool/GeneralPlus.RuntimeBench (Native AOT)
against the working tree's core and against -Baseline's core (a git
revision, checked out in a temporary worktree). The benchmark sources always
come from the working tree, so the baseline only needs a core with the same
public API. Games and saves are read at run time, so each build is published
once for every game, and one WebAssembly build serves both WebAssembly
runtimes.

Baseline builds are kept in artifacts/runtimes/baselines, one folder per
runtime, baseline commit, benchmark sources and toolchain (SDK, workloads and
native runtime identifier), and reused by later comparisons against the same
commit with the same toolchain. Delete that folder at any time to
reclaim the space; the next comparison publishes the baseline again.

-Runtime selects WasmCompiled (guest code compiled to WebAssembly, as the
browser runs it), Wasm (interpreted) and Native; all three by default.

The games are -Rom (with -Save, one save or empty string per ROM, to resume
gameplay, or -Script, one input scenario or empty string per ROM, to play once
per benchmark call and time only its last -Seconds, rewinding to them for every
run; scenarios/benchmarks has one per device profile) and every game image below -RomDirectory (every *.bin except -Boot
and card images), from independent boot. Each run emulates a number of
seconds, from a fresh machine unless a scenario plays: -Seconds, raised per game until a calibration
run of the baseline takes at least
-MinimumMs of host time (never with a scenario, whose length is fixed), so light games are timed long enough for host
hiccups not to dominate. Each build runs -Runs times per round, and builds
alternate over -Rounds rounds, swapping which goes first, so drift in host
speed cancels out. -Quick sets 2 rounds of 2 runs of 4 emulated seconds and a
750 ms minimum, about a quarter of the defaults' time, for routine checks;
parameters given explicitly still apply.

Interference only makes runs slower, so each build's time is its fastest
run. Noise is the larger of the two builds' spreads, from the fastest run to
the median one; a change within it is marked as noise. Prints these per game
and runtime as each finishes and again in a table, a total per runtime, and checks that both builds reach the same
state. Exits 2 if any state differs: a performance change must not change
emulation.

Needs Node.js 22 or later on PATH for WebAssembly. Desktop JIT speed is
scripts/compare-speed.ps1's job; browser frame times are checked with
scripts/run-web.ps1.

.EXAMPLE
./scripts/compare-runtimes.ps1 -Rom D:\Games\game.bin -Save D:\Saves\game.sav -Baseline HEAD~1

.EXAMPLE
./scripts/compare-runtimes.ps1 -Rom D:\Games\game.bin -Script scenarios/benchmarks/arcade-tetris.json -Quick

.EXAMPLE
./scripts/compare-runtimes.ps1 -RomDirectory D:\Games -Boot D:\Games\gpl951.bin -Runtime WasmCompiled -Quick
#>
param(
    [string[]]$Rom = @(),
    [string[]]$Save = @(),
    [string[]]$Script = @(),
    [string]$RomDirectory,
    [string]$Boot,
    [string]$Baseline = 'HEAD',
    [int]$Seconds = 8,
    [int]$Runs = 3,
    [int]$Rounds = 3,
    [int]$MinimumMs = 1500,
    # A benchmark that runs longer is taken to hang: it is stopped and the comparison fails.
    [int]$MaxRunMinutes = 10,
    [ValidateSet('WasmCompiled', 'Wasm', 'Native')][string[]]$Runtime = @('WasmCompiled', 'Wasm', 'Native'),
    [switch]$Quick
)
$ErrorActionPreference = 'Stop'
if ($Quick) {
    if (-not $PSBoundParameters.ContainsKey('Seconds')) { $Seconds = 4 }
    if (-not $PSBoundParameters.ContainsKey('Runs')) { $Runs = 2 }
    if (-not $PSBoundParameters.ContainsKey('Rounds')) { $Rounds = 2 }
    if (-not $PSBoundParameters.ContainsKey('MinimumMs')) { $MinimumMs = 750 }
}
$repository = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'GameImages.ps1')
$output = Join-Path $repository 'artifacts/runtimes'
$baselines = Join-Path $output 'baselines'
$worktree = Join-Path $output 'baseline-source'
$rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
$wasmNeeded = $Runtime -contains 'Wasm' -or $Runtime -contains 'WasmCompiled'
if ($wasmNeeded -and -not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw 'Node.js is needed on PATH to run the WebAssembly benchmark.'
}
if ($Save.Count -gt 0 -and $Save.Count -ne $Rom.Count) {
    throw '-Save needs one entry per -Rom (an empty string for none).'
}
if ($Script.Count -gt 0 -and $Script.Count -ne $Rom.Count) {
    throw '-Script needs one entry per -Rom (an empty string for none).'
}

# The workloads: a name, the game and an optional save and scenario.
$workloads = @(for ($index = 0; $index -lt $Rom.Count; $index++) {
    $savePath = $Save.Count -gt 0 -and $Save[$index] ? (Resolve-Path $Save[$index]).Path : $null
    $scriptPath = $Script.Count -gt 0 -and $Script[$index] ? (Resolve-Path $Script[$index]).Path : $null
    $romPath = (Resolve-Path $Rom[$index]).Path
    [pscustomobject]@{
        Name = [IO.Path]::GetFileName($romPath) + ($savePath ? " + $([IO.Path]::GetFileName($savePath))" : '') + ($scriptPath ? " + $([IO.Path]::GetFileName($scriptPath))" : '')
        Rom = $romPath
        Save = $savePath
        Script = $scriptPath
    }
})
if ($RomDirectory) {
    $root = (Resolve-Path $RomDirectory).Path
    $bootPath = $Boot ? (Resolve-Path $Boot).Path : $null
    $workloads += @(Get-GameImage -Root $root -BootPath $bootPath -Repository $repository | ForEach-Object {
        [pscustomobject]@{ Name = [IO.Path]::GetRelativePath($root, $_.FullName); Rom = $_.FullName; Save = $null; Script = $null }
    })
}
if ($workloads.Count -eq 0) {
    throw 'No games: give -Rom or -RomDirectory.'
}

# The published builds: one WebAssembly build serves both WebAssembly runtimes.
$builds = @($Runtime | ForEach-Object { $_ -eq 'Native' ? 'Native' : 'Wasm' } | Select-Object -Unique)

# The toolchain that builds both sides: a baseline built by another SDK or
# workload version would attribute compiler differences to the change.
$toolchain = @(
    "sdk $((& dotnet --version).Trim())",
    "rid $rid"
) + @(& dotnet workload list | Where-Object { $_ -match '^Workload version:' -or $_ -match '^\S+\s+\d\S*/\S+' } |
    ForEach-Object { ($_ -split '\s{2,}')[0..1] -join ' ' })

# Identifies a baseline build: the baseline commit, the benchmark sources,
# which come from the working tree, and the toolchain.
function Get-BaselineKey([string]$build) {
    $commit = (& git -C $repository rev-parse --verify "$Baseline^{commit}").Trim()
    if ($LASTEXITCODE -ne 0) { throw "Unknown revision $Baseline." }
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $identity = [Text.Encoding]::UTF8.GetBytes($toolchain -join "`n")
    $sha.TransformBlock($identity, 0, $identity.Length, $null, 0) | Out-Null
    $files = Get-ChildItem (Join-Path $repository 'tool/GeneralPlus.RuntimeBench'), (Join-Path $repository 'tool/GeneralPlus.RuntimeBench.Wasm') -Recurse -File |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } |
        Sort-Object { [IO.Path]::GetRelativePath($repository, $_.FullName) }
    foreach ($file in $files) {
        $name = [Text.Encoding]::UTF8.GetBytes([IO.Path]::GetRelativePath($repository, $file.FullName))
        $sha.TransformBlock($name, 0, $name.Length, $null, 0) | Out-Null
        $content = [IO.File]::ReadAllBytes($file.FullName)
        $sha.TransformBlock($content, 0, $content.Length, $null, 0) | Out-Null
    }
    $sha.TransformFinalBlock([byte[]]@(), 0, 0) | Out-Null
    $sources = [Convert]::ToHexString($sha.Hash).Substring(0, 8).ToLowerInvariant()
    "$build-$($commit.Substring(0, 12))-$sources"
}

# How to run a build published to $artifacts.
function Get-Benchmark([string]$build, [string]$artifacts) {
    $project = $build -eq 'Wasm' ? 'GeneralPlus.RuntimeBench.Wasm' : 'GeneralPlus.RuntimeBench'
    if ($build -eq 'Wasm') {
        [pscustomobject]@{
            Directory = Join-Path $artifacts "publish/$project/release/wwwroot"
            Command = 'node'
            Arguments = @('--experimental-wasm-exnref', 'main.mjs')
        }
    }
    else {
        $directory = Join-Path $artifacts "publish/$project/release_$rid"
        [pscustomobject]@{
            Directory = $directory
            Command = Join-Path $directory ($IsWindows ? "$project.exe" : $project)
            Arguments = @()
        }
    }
}

# Publishes one build against the core in $root to $artifacts.
function Publish-Benchmark([string]$build, [string]$root, [string]$artifacts) {
    $project = $build -eq 'Wasm' ? 'GeneralPlus.RuntimeBench.Wasm' : 'GeneralPlus.RuntimeBench'
    $arguments = @('publish', (Join-Path $repository "tool/$project/$project.csproj"), '-c', 'Release',
        '--artifacts-path', $artifacts, '--nologo', '-v', 'quiet', "-p:GeneralPlusRoot=$root/")
    if ($build -eq 'Native') {
        $arguments += @('-r', $rid)
    }
    & dotnet @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Publishing the $build benchmark from $root failed." }
}

# One call of a benchmark on a workload: its median and fastest run and end state.
function Invoke-Benchmark($benchmark, [bool]$compiled, $workload, [int]$emulatedSeconds, [int]$runs) {
    $arguments = $benchmark.Arguments + ($compiled ? @('--compiled') : @()) + @('--game', $workload.Rom, '--seconds', $emulatedSeconds, '--runs', $runs)
    if ($workload.Save) {
        $arguments += @('--save', $workload.Save)
    }
    if ($workload.Script) {
        $arguments += @('--script', $workload.Script)
    }
    $start = [Diagnostics.ProcessStartInfo]::new($benchmark.Command)
    $arguments | ForEach-Object { $start.ArgumentList.Add($_) }
    $start.WorkingDirectory = $benchmark.Directory
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($start)
    try {
        $standardOutput = $process.StandardOutput.ReadToEndAsync()
        $standardError = $process.StandardError.ReadToEndAsync()
        $finished = $process.WaitForExit([TimeSpan]::FromMinutes($MaxRunMinutes))
        if (-not $finished) {
            $process.Kill($true)
        }
        $process.WaitForExit()
        $text = $standardOutput.Result + $standardError.Result
        if (-not $finished) { throw "The benchmark on $($workload.Name) did not end within $MaxRunMinutes minutes (-MaxRunMinutes): $text" }
        if ($process.ExitCode -ne 0) { throw "The benchmark failed on $($workload.Name) with exit code $($process.ExitCode): $text" }
    }
    finally {
        # Also when the comparison is cancelled.
        if (-not $process.HasExited) {
            $process.Kill($true)
        }
        $process.Dispose()
    }
    $lines = $text -split '\r?\n'
    $state = ($lines | Select-String '^state=(\S+)').Matches[0].Groups[1].Value
    $median = [double]($lines | Select-String 'median_ms=(\d+)').Matches[0].Groups[1].Value
    $fastest = [double]($lines | Select-String 'min_ms=(\d+)').Matches[0].Groups[1].Value
    $blocks = $lines | Select-String '^compiled_blocks=(\d+)'
    [pscustomobject]@{
        MedianMs = $median
        FastestMs = $fastest
        State = $state
        CompiledBlocks = $blocks ? [int]$blocks.Matches[0].Groups[1].Value : 0
    }
}

function Get-Median([double[]]$values) {
    $sorted = @($values | Sort-Object)
    $sorted[[int][Math]::Floor($sorted.Count / 2)]
}

New-Item -ItemType Directory -Force $baselines | Out-Null
$benchmarks = @{}
$missing = @()
foreach ($build in $builds) {
    $cached = Join-Path $baselines (Get-BaselineKey $build)
    $benchmarks["$build-base"] = Get-Benchmark $build $cached
    if (Test-Path (Join-Path $cached 'published')) {
        Write-Host "Reusing the $build baseline in $cached"
    }
    else {
        $missing += [pscustomobject]@{ Build = $build; Artifacts = $cached }
    }
}
if ($missing.Count -gt 0) {
    if (Test-Path $worktree) {
        & git -C $repository worktree remove --force $worktree
    }
    & git -C $repository worktree add --detach $worktree $Baseline | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Could not check out $Baseline." }
    try {
        foreach ($entry in $missing) {
            Write-Host "Publishing the $($entry.Build) baseline to $($entry.Artifacts)"
            if (Test-Path $entry.Artifacts) {
                Remove-Item -LiteralPath $entry.Artifacts -Recurse -Force
            }
            Publish-Benchmark $entry.Build $worktree $entry.Artifacts
            # Marks a complete publish: an interrupted one is published again.
            New-Item -ItemType File (Join-Path $entry.Artifacts 'published') | Out-Null
        }
    }
    finally {
        & git -C $repository worktree remove --force $worktree
    }
}
foreach ($build in $builds) {
    $artifacts = Join-Path $output "$build-working-tree"
    Publish-Benchmark $build $repository $artifacts
    $benchmarks["$build-new"] = Get-Benchmark $build $artifacts
}

$different = $false
$results = foreach ($target in $Runtime) {
    $build = $target -eq 'Native' ? 'Native' : 'Wasm'
    $compiled = $target -eq 'WasmCompiled'
    $baseTotal = 0.0
    $newTotal = 0.0
    foreach ($workload in $workloads) {
        # Long enough that the baseline takes -MinimumMs per run. Startup
        # makes the first seconds the dearest, so lengthen until it does.
        # (PowerShell names ignore case: this is not -Seconds.)
        $timedSeconds = $Seconds
        for ($step = 0; $step -lt 3 -and $timedSeconds -lt 120 -and -not $workload.Script; $step++) {
            $calibration = Invoke-Benchmark $benchmarks["$build-base"] $compiled $workload $timedSeconds 1
            if ($calibration.FastestMs -ge $MinimumMs) {
                break
            }
            $timedSeconds = [int][Math]::Min(120, [Math]::Ceiling($timedSeconds * 1.2 * $MinimumMs / [Math]::Max(1.0, $calibration.FastestMs)))
        }
        $fastest = @{ base = [double]::MaxValue; new = [double]::MaxValue }
        $medians = @{ base = @(); new = @() }
        $states = @{}
        $compiledBlocks = @{ base = 0; new = 0 }
        for ($round = 0; $round -lt $Rounds; $round++) {
            $order = if ($round % 2 -eq 0) { @('base', 'new') } else { @('new', 'base') }
            foreach ($side in $order) {
                $run = Invoke-Benchmark $benchmarks["$build-$side"] $compiled $workload $timedSeconds $Runs
                $states[$side] = $run.State
                $compiledBlocks[$side] = [Math]::Max($compiledBlocks[$side], $run.CompiledBlocks)
                $fastest[$side] = [Math]::Min($fastest[$side], $run.FastestMs)
                $medians[$side] += $run.MedianMs
            }
        }
        $baseMs = $fastest['base']
        $newMs = $fastest['new']
        $baseTotal += $baseMs
        $newTotal += $newMs
        # How far a typical run lies above the fastest, for each build.
        $noise = [Math]::Max(((Get-Median $medians['base']) - $baseMs) / $baseMs, ((Get-Median $medians['new']) - $newMs) / $newMs)
        $change = ($newMs - $baseMs) / $baseMs
        $same = $states['base'] -eq $states['new']
        $different = $different -or -not $same
        $row = [pscustomobject]@{
            Runtime = $target
            Game = $workload.Name
            Seconds = $timedSeconds
            BaselineMs = $baseMs
            WorkingTreeMs = $newMs
            Change = '{0:+0.0;-0.0}%' -f (100.0 * $change) + ([Math]::Abs($change) -le $noise ? ' noise' : '')
            Noise = '{0:0.0}%' -f (100.0 * $noise)
            State = $same ? 'same' : 'DIFFERENT'
        }
        # A long comparison shows each game as it finishes; the table follows at the end.
        Write-Host ("{0} {1}: {2} -> {3} ms ({4}), state {5}" -f $row.Runtime, $row.Game, $row.BaselineMs, $row.WorkingTreeMs, $row.Change, $row.State)
        if ($compiled -and $compiledBlocks['base'] -eq 0 -and $compiledBlocks['new'] -eq 0) {
            Write-Host "  No guest code was compiled: these are times of the interpreter, as with Wasm."
        }
        elseif ($compiled) {
            Write-Host ("  Compiled blocks: {0} -> {1}" -f $compiledBlocks['base'], $compiledBlocks['new'])
        }
        $row
    }
    if ($workloads.Count -gt 1) {
        [pscustomobject]@{
            Runtime = $target
            Game = 'Total'
            Seconds = ''
            BaselineMs = $baseTotal
            WorkingTreeMs = $newTotal
            Change = '{0:+0.0;-0.0}%' -f (100.0 * ($newTotal - $baseTotal) / $baseTotal)
            Noise = ''
            State = ''
        }
    }
}

$results | Format-Table -AutoSize | Out-Host
Write-Host ("Fastest of {0} rounds of {1} runs per build, at least {2} emulated seconds and {3} ms per run, against {4}." -f $Rounds, $Runs, $Seconds, $MinimumMs, $Baseline)
if ($different) {
    Write-Host 'States differ: the change alters emulation.'
    exit 2
}
