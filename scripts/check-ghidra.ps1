#requires -Version 7.2
<#
.SYNOPSIS
Compares the Ghidra processor module with the emulated CPU, opcode by opcode, and checks an export.

.DESCRIPTION
Compiles tool/GeneralPlus.Ghidra, lets tool/GeneralPlus.GhidraCheck record what the CPU
does for every base opcode and every extended opcode from three sets of registers, and
repeats each in Ghidra's own emulator: registers, flags, memory writes and the next
address must be the same. Then loads the export of a small program that replaces its
functions, and looks in the decompiled code for calls to the right versions. Takes a
minute or two.

The module is used from artifacts/ghidra, with separate Ghidra settings. The Ghidra
installation is not changed; it must not contain the module already.

.PARAMETER Ghidra
The folder of an unpacked Ghidra release. Defaults to GHIDRA_INSTALL_DIR.

.PARAMETER JavaHome
The JDK that release needs. Defaults to JAVA_HOME.
#>
param(
    [string]$Ghidra = $env:GHIDRA_INSTALL_DIR,
    [string]$JavaHome = $env:JAVA_HOME,
    [int]$ThrottleLimit = [Math]::Clamp([Environment]::ProcessorCount / 2, 1, 8)
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
foreach ($needed in @(@('Ghidra', $Ghidra, 'support/analyzeHeadless'), @('JavaHome', $JavaHome, 'bin'))) {
    if (-not $needed[1] -or -not (Test-Path (Join-Path $needed[1] $needed[2]))) {
        throw "Pass -$($needed[0]): '$($needed[1])' is not such a folder."
    }
}

# Ghidra would test an installed copy instead of the one in this repository.
$installed = Get-ChildItem (Join-Path $Ghidra 'Ghidra') -Recurse -Filter unsp2.ldefs | Select-Object -First 1
if ($installed) {
    throw "This Ghidra already contains the module: $($installed.FullName). Use a Ghidra without it."
}

$run = Join-Path $repository "artifacts/ghidra/$(Get-Date -Format yyyyMMdd-HHmmss)"
$module = Join-Path $run 'GeneralPlusUnSP'
New-Item -ItemType Directory -Force $run | Out-Null
Copy-Item -Recurse (Join-Path $repository 'tool/GeneralPlus.Ghidra') $module

$env:JAVA_HOME = $JavaHome
$java = Join-Path $JavaHome 'bin/java'
$launcher = Join-Path $Ghidra 'Ghidra/Framework/Utility/lib/Utility.jar'
$options = '-Djava.system.class.loader=ghidra.GhidraClassLoader', '-cp', $launcher, 'ghidra.Ghidra'
$specification = Join-Path $module 'data/languages/unsp2.slaspec'
$compiled = [IO.Path]::ChangeExtension($specification, '.sla')
$output = $null | & $java @options ghidra.pcodeCPort.slgh_compile.SleighCompileLauncher $specification 2>&1
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $compiled)) {
    $output | Select-String 'ERROR' | Out-Host
    throw 'The processor specification does not compile.'
}

$project = Join-Path $repository 'tool/GeneralPlus.GhidraCheck'
dotnet build $project -c Release -v quiet | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw 'GeneralPlus.GhidraCheck does not build.'
}

$program = Join-Path $project 'bin/Release/net11.0/GeneralPlus.GhidraCheck.dll'
$jobs = foreach ($set in 0..2) {
    foreach ($part in 0..2) {
        [pscustomobject]@{ Name = "base-$set-$part"; Arguments = @($set, 'base', $part, 3) }
    }

    foreach ($part in 0..1) {
        [pscustomobject]@{ Name = "extended-$set-$part"; Arguments = @($set, 'extended', $part, 2) }
    }

    [pscustomobject]@{ Name = "edges-$set"; Arguments = @($set, 'edges', 0, 1) }
}

$results = $jobs | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
    $folder = Join-Path $using:run $_.Name
    $arguments = $_.Arguments
    $recorded = dotnet $using:program $folder @arguments
    $log = Join-Path $folder 'ghidra.log'
    $null | & $using:java "-Dghidra.external.modules=$using:module" `
        "-Dapplication.settingsdir=$(Join-Path $folder 'settings')" @using:options `
        ghidra.app.util.headless.AnalyzeHeadless $folder check -import (Join-Path $folder 'memory.bin') `
        -processor 'GeneralPlus-unSP:LE:16:2.0' -noanalysis -deleteProject `
        -scriptPath $using:project -postScript CompareOpcodes.java $folder *> $log
    $result = Select-String -Path $log -Pattern 'RESULT (\d+) (\d+) (\d+)' | Select-Object -First 1
    # The memory image is large and the same for every run.
    [IO.File]::Delete((Join-Path $folder 'memory.bin'))
    [pscustomobject]@{
        Run = $_.Name
        Recorded = [int]($recorded -replace '\D')
        Compared = $result ? [int]$result.Matches[0].Groups[1].Value : 0
        Different = $result ? [int]$result.Matches[0].Groups[2].Value : -1
        Skipped = $result ? [int]$result.Matches[0].Groups[3].Value : 0
    }
}

$results | Sort-Object Run | Format-Table | Out-Host
$failed = @($results | Where-Object { $_.Different -ne 0 -or $_.Recorded -eq 0 -or $_.Compared -ne $_.Recorded })
if ($failed.Count -ne 0) {
    foreach ($failure in $failed) {
        $report = Join-Path $run "$($failure.Run)/different.txt"
        if (Test-Path $report) {
            Get-Content $report -TotalCount 5 | Out-Host
        }
    }

    throw "The module and the CPU differ, or a run did not finish. Details: $run"
}

$folder = Join-Path $run 'calls'
dotnet $program calls $folder | Out-Host
if ($LASTEXITCODE -ne 0) {
    throw 'The program with replaced functions was not exported.'
}

$log = Join-Path $folder 'ghidra.log'
$null | & $java "-Dghidra.external.modules=$module" "-Dapplication.settingsdir=$(Join-Path $folder 'settings')" @options `
    ghidra.app.util.headless.AnalyzeHeadless $folder check -import (Join-Path $folder 'memory.bin') `
    -processor 'GeneralPlus-unSP:LE:16:2.0' -noanalysis -deleteProject -scriptPath $project `
    -postScript LoadGeneralPlusExport.java $folder -postScript CheckCalls.java $folder *> $log
$calls = Select-String -Path $log -Pattern 'CALLS (\d+) found, 0 missing' | Select-Object -First 1
if (-not $calls) {
    Select-String -Path $log -Pattern 'MISSING .*|ERROR.*' | ForEach-Object { $_.Matches[0].Value } | Out-Host
    throw "The decompiled code does not have the expected calls. Details: $log"
}

"Decompiled calls: $($calls.Matches[0].Groups[1].Value) as expected."
$total = ($results | Measure-Object Compared -Sum).Sum
$skipped = ($results | Measure-Object Skipped -Sum).Sum
"Identical: $($total - $skipped) opcodes. Not compared: $skipped (division steps, unusual uses of SR and PC, and undocumented encodings)."
