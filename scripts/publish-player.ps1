#requires -Version 7.2
<#
.SYNOPSIS
Builds the desktop app (GeneralPlus.Player) for this system and packs it for download.

.DESCRIPTION
The default build is one self-contained file that runs game code through the
JIT recompiler. -NativeAot builds the smaller ahead-of-time version, which
interprets game code. Neither needs .NET installed.

Windows gets a .zip, Linux a .tar.gz and macOS a .zip with GeneralPlus.app, signed
ad hoc (without an Apple developer identity). Each holds the device profiles in a
folder beside the app, where they can be edited. The archives are named GeneralPlus-jit-* or
GeneralPlus-nativeaot-*. Each system builds its own:
Native AOT cannot compile for another one. -SmokeTest starts the packed app
with an empty data folder and fails if it does not keep running; on a Linux
machine without a display, run the script under xvfb-run.

.EXAMPLE
./scripts/publish-player.ps1 -Output artifacts/player -Version 3.5.0

.EXAMPLE
./scripts/publish-player.ps1 -Output artifacts/player -NativeAot -SmokeTest
#>
param(
    # Where the archive goes; an archive of the same name is replaced.
    [Parameter(Mandatory)][string]$Output,
    [string]$Version = '0.0.0-local',
    [switch]$NativeAot,
    [switch]$SmokeTest
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$runtime = if ($IsWindows) { 'win-x64' } elseif ($IsMacOS) { 'osx-arm64' } else { 'linux-x64' }
$name = "GeneralPlus-$($NativeAot ? 'nativeaot' : 'jit')-$Version-$runtime"

New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path
$work = Join-Path $Output ('build-' + [Guid]::NewGuid().ToString('N'))
$published = Join-Path $work 'publish'

[string[]]$options = if ($NativeAot) {
    @('-p:PublishAot=true')
}
else {
    # Precompiled code saves the JIT most of its work while the first game starts.
    @('-p:PublishSingleFile=true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:PublishReadyToRun=true')
}
& dotnet publish (Join-Path $repository 'src/GeneralPlus.Player') -c Release -r $runtime --self-contained --warnaserror `
    --artifacts-path (Join-Path $work 'artifacts') -o $published "-p:Version=$Version" @options | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Publishing the desktop app failed.' }
# Debug symbols and API documentation, larger than the app itself.
Get-ChildItem $published | Where-Object { $_.Extension -in '.pdb', '.xml', '.dbg', '.dSYM' } |
    Remove-Item -Recurse -Force -Confirm:$false

if ($IsMacOS) {
    # The device profiles go beside the app: changing files inside breaks its signature.
    $folder = Join-Path $work $name
    $app = Join-Path $folder 'GeneralPlus.app'
    $contents = Join-Path $app 'Contents'
    New-Item -ItemType Directory (Join-Path $contents 'Resources') | Out-Null
    Move-Item $published (Join-Path $contents 'MacOS')
    Get-ChildItem (Join-Path $contents 'MacOS') -Filter '*.md' | Move-Item -Destination (Join-Path $contents 'Resources')
    Move-Item (Join-Path $contents 'MacOS/LICENSE') (Join-Path $contents 'Resources')
    Move-Item (Join-Path $contents 'MacOS/profiles') $folder
    $assets = Join-Path $repository 'src/GeneralPlus.Player/Assets'
    # Apple takes numbers only: no pre-release part or build metadata.
    (Get-Content (Join-Path $assets 'Info.plist') -Raw).Replace('$VERSION', ($Version -split '[-+]')[0]) |
        Set-Content (Join-Path $contents 'Info.plist')
    $icons = New-Item -ItemType Directory (Join-Path $work 'icon.iconset')
    foreach ($size in 16, 32, 128, 256, 512) {
        & sips -z $size $size (Join-Path $assets 'icon.png') --out (Join-Path $icons "icon_${size}x$size.png") | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Resizing the icon failed.' }
    }
    & iconutil -c icns $icons -o (Join-Path $contents 'Resources/icon.icns')
    if ($LASTEXITCODE -ne 0) { throw 'Creating the icon failed.' }
    # Apple silicon runs signed code only; an ad hoc signature is enough for that.
    & codesign --force --deep --sign - $app
    if ($LASTEXITCODE -ne 0) { throw 'Signing the app failed.' }
    $executable = Join-Path $contents 'MacOS/GeneralPlus'
    $archive = Join-Path $Output "$name.zip"
    & ditto -c -k --keepParent $folder $archive
}
else {
    $folder = Join-Path $work $name
    Move-Item $published $folder
    $executable = Join-Path $folder ($IsWindows ? 'GeneralPlus.exe' : 'GeneralPlus')
    if ($IsWindows) {
        $archive = Join-Path $Output "$name.zip"
        Compress-Archive -LiteralPath $folder -DestinationPath $archive -Force
    }
    else {
        # tar keeps the executable bit.
        $archive = Join-Path $Output "$name.tar.gz"
        & tar -czf $archive -C $work $name
    }
}
if (-not (Test-Path -LiteralPath $archive)) { throw 'Packing the desktop app failed.' }
if (-not (Test-Path (Join-Path $folder 'profiles/gpl951xx/*.json'))) { throw 'The device profiles are missing beside the app.' }

if ($SmokeTest) {
    $data = Join-Path $work 'data'
    $process = Start-Process $executable -ArgumentList '--data', "`"$data`"" -PassThru
    if ($process.WaitForExit(10000)) { throw "The app closed after starting, with exit code $($process.ExitCode)." }
    $process.Kill()
    $process.WaitForExit()
    # Made once the window is up.
    if (-not (Test-Path (Join-Path $data 'player.lock'))) { throw 'The app started but opened no window.' }
    Write-Host 'The packed app starts.'
}
Remove-Item -LiteralPath $work -Recurse -Force -Confirm:$false
Get-Item -LiteralPath $archive | Select-Object Name, @{ n = 'MB'; e = { [Math]::Round($_.Length / 1MB, 1) } } | Out-Host
