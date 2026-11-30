#requires -Version 7.2
param([switch]$DesktopMenus)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
Push-Location $repository
try {
    $artifacts = Join-Path $repository 'artifacts'
    & dotnet build GeneralPlus.Emulator.slnx -c Release --warnaserror --artifacts-path $artifacts
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    & dotnet test --project tests/GeneralPlus.Core.Tests/GeneralPlus.Core.Tests.csproj --configuration Release --no-build --artifacts-path $artifacts --report-trx --results-directory (Join-Path $artifacts 'core-tests')
    if ($LASTEXITCODE -ne 0) { throw 'Core unit tests failed.' }
    & dotnet (Join-Path $artifacts 'bin/GeneralPlus.Tests/release/GeneralPlus.Tests.dll')
    if ($LASTEXITCODE -ne 0) { throw 'Core regression checks failed.' }
    if ($IsWindows) {
        $desktop = Join-Path $artifacts 'bin/GeneralPlus.Desktop.Tests/release/GeneralPlus.Desktop.Tests.dll'
        foreach ($check in @('--startup-tests', '--input-configuration-tests', '--audio-stream-tests', '--emulation-loop-tests')) {
            & dotnet $desktop $check
            if ($LASTEXITCODE -ne 0) { throw "Desktop checks failed: $check" }
        }
        if ($DesktopMenus) {
            & dotnet $desktop (Join-Path $artifacts ('menu-' + [Guid]::NewGuid().ToString('N')))
            if ($LASTEXITCODE -ne 0) { throw 'Desktop menu checks failed.' }
        }
    }
}
finally {
    Pop-Location
}
