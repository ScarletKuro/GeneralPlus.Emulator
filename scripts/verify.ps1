#requires -Version 7.2
param(
    [switch]$DesktopMenus,
    # Generated WebAssembly against the interpreter under Node.js (scripts/check-compiled.ps1);
    # with -RomDirectory every game too.
    [switch]$CompiledCode,
    [int]$CompiledFrames = 600,
    # Optional local game images: trace every game and enforce real-time speed.
    [string]$RomDirectory,
    [string]$Boot,
    [string]$TraceBaseline,
    [int]$MaxHostMs = 1000
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
Push-Location $repository
try {
    $artifacts = Join-Path $repository 'artifacts'
    & dotnet build GeneralPlus.Emulator.slnx -c Release --warnaserror --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    # Solution builds skip the Android app, which needs its workload.
    if ((& dotnet workload list) -match '^\s*(maui-android|maui|android)\s') {
        & dotnet build src/GeneralPlus.Mobile/GeneralPlus.Mobile.csproj -c Release --warnaserror
        if ($LASTEXITCODE -ne 0) { throw 'Android build failed.' }
    }
    else {
        Write-Warning 'The Android app was not built: its workload is not installed (dotnet workload install maui-android).'
    }
    & dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'core-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Core unit tests failed.' }
    & dotnet test --project tests/GeneralPlus.Compilation.Tests/GeneralPlus.Compilation.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'compilation-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Compilation unit tests failed.' }
    & dotnet test --project tests/GeneralPlus.Hosting.Tests/GeneralPlus.Hosting.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'hosting-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Host tests failed.' }
    & dotnet test --project tests/GeneralPlus.Player.Tests/GeneralPlus.Player.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'player-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Desktop player tests failed.' }
    & dotnet test --project tests/GeneralPlus.Interface.Tests/GeneralPlus.Interface.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'interface-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Interface tests failed.' }
    # The frontends' own scripts (pointer handling, device motion), under Node.js's test runner.
    $scriptTests = @(Get-ChildItem tests -Recurse -Filter '*.test.mjs' |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' } | ForEach-Object FullName)
    & node --test @scriptTests
    if ($LASTEXITCODE -ne 0) { throw 'Script tests failed.' }
    & dotnet test --project tests/GeneralPlus.Devices.Tests/GeneralPlus.Devices.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'devices-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Device tests failed.' }
    & dotnet test --project tests/GeneralPlus.Diagnostics.Tests/GeneralPlus.Diagnostics.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'diagnostics-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostics and tool tests failed.' }
    if ($IsWindows) {
        $desktop = Join-Path $artifacts 'bin/GeneralPlus.Desktop.Tests/release/GeneralPlus.Desktop.Tests.dll'
        foreach ($check in @('--startup-tests', '--input-configuration-tests', '--audio-stream-tests', '--emulation-loop-tests', '--recording-tests')) {
            & dotnet $desktop $check
            if ($LASTEXITCODE -ne 0) { throw "Desktop checks failed: $check" }
        }
        if ($DesktopMenus) {
            & dotnet $desktop (Join-Path $artifacts ('menu-' + [Guid]::NewGuid().ToString('N')))
            if ($LASTEXITCODE -ne 0) { throw 'Desktop menu checks failed.' }
        }
    }
    if ($CompiledCode) {
        $compiledArguments = @{ Frames = $CompiledFrames }
        if ($RomDirectory) { $compiledArguments.RomDirectory = $RomDirectory }
        if ($Boot) { $compiledArguments.Boot = $Boot }
        & (Join-Path $PSScriptRoot 'check-compiled.ps1') @compiledArguments
    }
    if ($RomDirectory) {
        $traceArguments = @{
            RomDirectory = $RomDirectory
            Output = Join-Path $artifacts 'traces'
            MaxHostMs = $MaxHostMs
            NoBuild = $true
        }
        if ($Boot) { $traceArguments.Boot = $Boot }
        if ($TraceBaseline) { $traceArguments.Baseline = $TraceBaseline }
        & (Join-Path $PSScriptRoot 'trace-roms.ps1') @traceArguments
    }
}
finally {
    Pop-Location
}
