#requires -Version 7.2
<#
.SYNOPSIS
Checks generated WebAssembly against the interpreter under Node.js.

.DESCRIPTION
Publishes tool/GeneralPlus.CompilationCheck once (WebAssembly AOT, a few
minutes) and runs its regression programs. With -RomDirectory, it also runs
every *.bin below it (except -Boot) compiled and interpreted side by side for
-Frames frames from independent boot, comparing machine time, audio and the
full checkpoint after every frame. Needs Node.js on the path.
#>
param(
    [string]$RomDirectory,
    [string]$Boot,
    [int]$Frames = 600,
    [int]$ThrottleLimit = 4,
    [switch]$NoPublish
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $repository 'artifacts/compilation-check'
if (-not $NoPublish) {
    & dotnet publish (Join-Path $repository 'tool/GeneralPlus.CompilationCheck/GeneralPlus.CompilationCheck.csproj') -c Release --artifacts-path $artifacts --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw 'Compilation check publish failed.' }
}
$main = Join-Path $artifacts 'publish/GeneralPlus.CompilationCheck/release/wwwroot/main.mjs'

& node --experimental-wasm-exnref $main regressions
if ($LASTEXITCODE -ne 0) { throw 'Compiled-code regression programs failed.' }

if (-not $RomDirectory) {
    return
}
$bootPath = if ($Boot) { (Resolve-Path $Boot).Path } else { $null }
$root = (Resolve-Path $RomDirectory).Path
$roms = Get-ChildItem $root -Filter '*.bin' -Recurse -File | Where-Object { $_.FullName -ne $bootPath }
$results = $roms | ForEach-Object -ThrottleLimit $ThrottleLimit -Parallel {
    $output = & node --experimental-wasm-exnref $using:main verify $_.FullName --frames $using:Frames 2>&1
    $status = switch ($LASTEXITCODE) {
        0 { 'ok' }
        2 { 'MISMATCH' }
        default { 'FAILED' }
    }
    [pscustomobject]@{
        Game = [IO.Path]::GetRelativePath($using:root, $_.FullName)
        Status = $status
        Detail = ($output | Select-Object -Last 1) -as [string]
    }
}
$results | Sort-Object Game | Format-Table -AutoSize | Out-Host
$failures = @($results | Where-Object { $_.Status -ne 'ok' })
if ($failures.Count -ne 0) {
    throw "$($failures.Count) game(s) differ or failed under compiled execution."
}
