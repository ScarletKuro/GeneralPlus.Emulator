#requires -Version 7.2
<#
.SYNOPSIS
Checks generated code against the interpreter: WebAssembly under Node.js and
IL on the desktop JIT.

.DESCRIPTION
For each backend in -Backend, builds its compilation check once (the
WebAssembly one is published as WebAssembly AOT, a few minutes, and needs
Node.js on the path; the IL one is tool/GeneralPlus.CompilationCheck.IL) and
runs the regression and random programs. With -RomDirectory, it also runs
every game image below it (every *.bin except -Boot and card images) compiled
and interpreted side by side for -Frames frames from independent boot,
comparing machine time, audio and the full checkpoint after every frame.
#>
param(
    [string]$RomDirectory,
    [string]$Boot,
    [int]$Frames = 600,
    [int]$ThrottleLimit = 4,
    [ValidateSet('Wasm', 'IL')]
    [string[]]$Backend = @('Wasm', 'IL'),
    [switch]$NoPublish
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
. (Join-Path $PSScriptRoot 'GameImages.ps1')
$artifacts = Join-Path $repository 'artifacts/compilation-check'

# Each backend's check as a program and its leading arguments.
$checks = foreach ($name in $Backend) {
    if ($name -eq 'Wasm') {
        if (-not $NoPublish) {
            & dotnet publish (Join-Path $repository 'tool/GeneralPlus.CompilationCheck/GeneralPlus.CompilationCheck.csproj') -c Release --artifacts-path $artifacts --nologo -v quiet | Out-Host
            if ($LASTEXITCODE -ne 0) { throw 'WebAssembly compilation check publish failed.' }
        }
        [pscustomobject]@{
            Name = 'Wasm'
            Program = 'node'
            Arguments = @('--experimental-wasm-exnref', (Join-Path $artifacts 'publish/GeneralPlus.CompilationCheck/release/wwwroot/main.mjs'))
        }
    }
    else {
        if (-not $NoPublish) {
            & dotnet build (Join-Path $repository 'tool/GeneralPlus.CompilationCheck.IL/GeneralPlus.CompilationCheck.IL.csproj') -c Release --artifacts-path $artifacts --nologo -v quiet | Out-Host
            if ($LASTEXITCODE -ne 0) { throw 'IL compilation check build failed.' }
        }
        [pscustomobject]@{
            Name = 'IL'
            Program = 'dotnet'
            Arguments = @((Join-Path $artifacts 'bin/GeneralPlus.CompilationCheck.IL/release/GeneralPlus.CompilationCheck.IL.dll'))
        }
    }
}

foreach ($check in $checks) {
    Write-Host "$($check.Name):"
    $arguments = $check.Arguments
    & $check.Program @arguments regressions
    if ($LASTEXITCODE -ne 0) { throw "$($check.Name) compiled-code regression or random programs failed." }
}

if (-not $RomDirectory) {
    return
}
$bootPath = if ($Boot) { (Resolve-Path $Boot).Path } else { $null }
$root = (Resolve-Path $RomDirectory).Path
$roms = @(Get-GameImage -Root $root -BootPath $bootPath -Repository $repository)
$runs = foreach ($check in $checks) {
    foreach ($rom in $roms) {
        [pscustomobject]@{ Check = $check; Rom = $rom }
    }
}
$results = $runs | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
    $check = $_.Check
    $arguments = $check.Arguments
    $output = & $check.Program @arguments verify $_.Rom.FullName --frames $using:Frames 2>&1
    $status = switch ($LASTEXITCODE) {
        0 { 'ok' }
        2 { 'MISMATCH' }
        default { 'FAILED' }
    }
    [pscustomobject]@{
        Backend = $check.Name
        Game = [IO.Path]::GetRelativePath($using:root, $_.Rom.FullName)
        Status = $status
        Detail = ($output | Select-Object -Last 1) -as [string]
    }
}
$results | Sort-Object Backend, Game | Format-Table -AutoSize | Out-Host
$failures = @($results | Where-Object { $_.Status -ne 'ok' })
if ($failures.Count -ne 0) {
    throw "$($failures.Count) game run(s) differ or failed under compiled execution."
}
