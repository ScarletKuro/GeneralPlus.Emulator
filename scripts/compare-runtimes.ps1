#requires -Version 7.2
<#
.SYNOPSIS
Compares the speed of the working tree against a git revision under
WebAssembly AOT (Node.js) and Native AOT, on one game and optional save.

.DESCRIPTION
Publishes tool/GeneralPlus.RuntimeBench (Native AOT) and
tool/GeneralPlus.RuntimeBench.Wasm (WebAssembly AOT with the web app's
optimization flags) twice each: against the working tree's core and against
-Baseline's core (a git revision, checked out in a temporary worktree). The
benchmark sources always come from the working tree, so the baseline only
needs a core with the same public API. The game and save are embedded at
build time.

Each run emulates -Seconds from a fresh machine -Runs times and reports the
median. Builds alternate over -Rounds rounds, swapping which goes first, so
drift in host speed cancels out. Prints each round, the median of the round
medians and the change, and checks that both builds reach the same state.
Exits 2 if the states differ: a performance change must not change emulation.

With -Compiled, the WebAssembly runs execute guest code compiled to
WebAssembly, so the comparison covers translator changes too.

Needs Node.js 22 or later on PATH for WebAssembly. Desktop JIT speed is
scripts/compare-speed.ps1's job; browser frame times are checked with
scripts/run-web.ps1.

.EXAMPLE
./scripts/compare-runtimes.ps1 -Rom D:\Games\game.bin -Save D:\Saves\game.sav -Baseline HEAD~1
#>
param(
    [Parameter(Mandatory)][string]$Rom,
    [string]$Save,
    [string]$Baseline = 'HEAD',
    [int]$Seconds = 4,
    [int]$Runs = 5,
    [int]$Rounds = 3,
    [ValidateSet('Wasm', 'Native')][string[]]$Runtime = @('Wasm', 'Native'),
    # WebAssembly runs guest code compiled (--compiled), each build with its own translator.
    [switch]$Compiled
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$output = Join-Path $repository 'artifacts/runtimes'
$worktree = Join-Path $output 'baseline-source'
$romPath = (Resolve-Path $Rom).Path
$savePath = if ($Save) { (Resolve-Path $Save).Path } else { $null }
$rid = [System.Runtime.InteropServices.RuntimeInformation]::RuntimeIdentifier
if ($Runtime -contains 'Wasm' -and -not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw 'Node.js is needed on PATH to run the WebAssembly benchmark.'
}

# Publishes one runtime's benchmark against the core in $root; returns how to run it.
function Publish-Benchmark([string]$target, [string]$root, [string]$name) {
    $artifacts = Join-Path $output "$target-$name"
    $project = $target -eq 'Wasm' ? 'GeneralPlus.RuntimeBench.Wasm' : 'GeneralPlus.RuntimeBench'
    $arguments = @('publish', (Join-Path $repository "tool/$project/$project.csproj"), '-c', 'Release',
        '--artifacts-path', $artifacts, '--nologo', '-v', 'quiet',
        "-p:GeneralPlusRoot=$root/", "-p:BenchmarkRom=$romPath")
    if ($savePath) {
        $arguments += "-p:BenchmarkSave=$savePath"
    }
    if ($target -eq 'Native') {
        $arguments += @('-r', $rid)
    }
    # Only the run description is the function's result; build messages go to the console.
    & dotnet @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Publishing the $name $target benchmark failed." }
    if ($target -eq 'Wasm') {
        [pscustomobject]@{
            Directory = Join-Path $artifacts "publish/$project/release/wwwroot"
            Command = 'node'
            Arguments = @('--experimental-wasm-exnref', 'main.mjs') + ($Compiled ? @('--compiled') : @())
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

# One run of a published benchmark: its median milliseconds and end state.
function Invoke-Benchmark($benchmark) {
    Push-Location $benchmark.Directory
    try {
        $lines = & $benchmark.Command @($benchmark.Arguments + @('--seconds', $Seconds, '--runs', $Runs)) 2>&1
    }
    finally {
        Pop-Location
    }
    if ($LASTEXITCODE -ne 0) { throw "The benchmark failed with exit code ${LASTEXITCODE}: $($lines -join "`n")" }
    $state = ($lines | Select-String '^state=(\S+)').Matches[0].Groups[1].Value
    $median = [double]($lines | Select-String 'median_ms=(\d+)').Matches[0].Groups[1].Value
    [pscustomobject]@{ MedianMs = $median; State = $state }
}

function Get-Median([double[]]$values) {
    $sorted = @($values | Sort-Object)
    $sorted[[int][Math]::Floor($sorted.Count / 2)]
}

New-Item -ItemType Directory -Force $output | Out-Null
if (Test-Path $worktree) {
    & git -C $repository worktree remove --force $worktree
}
& git -C $repository worktree add --detach $worktree $Baseline | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Could not check out $Baseline." }
$benchmarks = @{}
try {
    foreach ($target in $Runtime) {
        $benchmarks["$target-base"] = Publish-Benchmark $target $worktree 'baseline'
        $benchmarks["$target-new"] = Publish-Benchmark $target $repository 'working-tree'
    }
}
finally {
    & git -C $repository worktree remove --force $worktree
}

$different = $false
$results = foreach ($target in $Runtime) {
    $base = @()
    $new = @()
    $states = @{}
    for ($round = 0; $round -lt $Rounds; $round++) {
        $order = if ($round % 2 -eq 0) { @('base', 'new') } else { @('new', 'base') }
        foreach ($build in $order) {
            $run = Invoke-Benchmark $benchmarks["$target-$build"]
            $states[$build] = $run.State
            if ($build -eq 'base') { $base += $run.MedianMs } else { $new += $run.MedianMs }
        }
        Write-Host ("{0} round {1}: baseline {2} ms, working tree {3} ms" -f $target, ($round + 1), $base[-1], $new[-1])
    }
    $baseMs = Get-Median $base
    $newMs = Get-Median $new
    $same = $states['base'] -eq $states['new']
    $different = $different -or -not $same
    [pscustomobject]@{
        Runtime = $target
        BaselineMs = $baseMs
        WorkingTreeMs = $newMs
        Change = '{0:+0.0;-0.0}%' -f (100.0 * ($newMs - $baseMs) / $baseMs)
        State = $same ? 'same' : 'DIFFERENT'
    }
}

$results | Format-Table -AutoSize | Out-Host
Write-Host ("Median of {0} round medians, {1} runs of {2} emulated seconds each, against {3}." -f $Rounds, $Runs, $Seconds, $Baseline)
if ($different) {
    Write-Host 'States differ: the change alters emulation.'
    exit 2
}
