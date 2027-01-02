# SPDX-License-Identifier: GPL-2.0-or-later
# Pictures of every device profile's interface in every layout: the Android app and a phone's
# browser, upright and sideways, large and small, with and without fullscreen, a computer's
# browser, and the menus and dialogs, also those for opening a ROM and choosing its profile. Open audit/index.html to look through them; it marks
# controls that do not fit or overlap, and what changed since the last audit. No game runs:
# GeneralPlus.InterfacePreview shows the real interface with an empty host behind it.
#
#   ./scripts/audit-interface.ps1                              every device
#   ./scripts/audit-interface.ps1 -Profile behero, punirunes   only these; the others stay as they were
#   ./scripts/audit-interface.ps1 -Profile opening             only opening a ROM and the profile dialogs
#   ./scripts/audit-interface.ps1 -RomDirectory D:\Roms        first take a picture of each game, for its screen
#   ./scripts/audit-interface.ps1 -Serve                       only start the preview, to use the controls by hand
param(
    [string[]]$Profile = @(),
    [string]$RomDirectory,
    [switch]$Serve,
    [string]$Output,
    [int]$Port = 5014,
    [int]$Workers = [Math]::Clamp([int]([Environment]::ProcessorCount / 3), 1, 6),
    # Chromium-based browser; by default Playwright's Chromium, then Chrome.
    [string]$Browser
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
if (-not $Output) {
    $Output = Join-Path $repository 'audit'
}
$pictures = Join-Path $Output 'pictures'
New-Item -ItemType Directory -Force -Path $pictures | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path
$pictures = (Resolve-Path -LiteralPath $pictures).Path
$profiles = Join-Path $repository 'profiles'
$url = "http://localhost:$Port/"

# A game's screen, for the shape of its picture. One that is there already is kept, also a better one put there by hand.
if ($RomDirectory) {
    & dotnet build (Join-Path $repository 'tool/GeneralPlus.Replay') -c Release -v quiet --nologo
    if ($LASTEXITCODE -ne 0) { throw 'The replay tool did not build.' }
    $replay = Join-Path $repository 'tool/GeneralPlus.Replay/bin/Release/net11.0/GeneralPlus.Replay.dll'
    $owners = @{}
    foreach ($file in Get-ChildItem -LiteralPath $profiles -Recurse -Filter *.json) {
        $device = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
        if (-not (Test-Path -LiteralPath (Join-Path $pictures "$($device.id).png")) -and ($Profile.Count -eq 0 -or $device.id -in $Profile)) {
            foreach ($hash in $device.romSha1) { $owners[$hash.ToUpperInvariant()] = $device.id }
        }
    }
    $games = @{}
    foreach ($file in Get-ChildItem -LiteralPath $RomDirectory -Recurse -File -Filter *.bin) {
        $id = $owners[(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA1).Hash]
        if ($id -and -not $games.ContainsKey($id)) { $games[$id] = $file.FullName }
    }
    $work = Join-Path ([IO.Path]::GetTempPath()) "interface-audit-$([Guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory -Path $work | Out-Null
    $games.GetEnumerator() | ForEach-Object -ThrottleLimit $Workers -Parallel {
        $id = $_.Key
        $run = Join-Path $using:work $id
        $arguments = @($using:replay, '--rom', $_.Value, '--output', $run)
        # Where there is a gameplay scenario its end shows the game; otherwise some presses after the start.
        $scenario = Join-Path $using:repository "scenarios/benchmarks/$id.json"
        $arguments += (Test-Path -LiteralPath $scenario) ? @('--script', $scenario) : @('--seconds', '20')
        & dotnet @arguments *> (Join-Path $using:work "$id.log")
        $picture = Get-ChildItem -LiteralPath $run -Filter 'step-*.png' -ErrorAction SilentlyContinue | Sort-Object Name | Select-Object -Last 1
        if ($picture) {
            Copy-Item -LiteralPath $picture.FullName -Destination (Join-Path $using:pictures "$id.png")
        } else {
            Write-Warning "No picture of ${id}: see $(Join-Path $using:work "$id.log")"
        }
    }
    Write-Host "Game pictures: $($games.Count) new"
}

$preview = Join-Path $repository 'tool/GeneralPlus.InterfacePreview'
& dotnet build $preview -c Release -v quiet --nologo
if ($LASTEXITCODE -ne 0) { throw 'The interface preview did not build.' }
$arguments = @((Join-Path $preview 'bin/Release/net11.0/GeneralPlus.InterfacePreview.dll'), '--profiles', $profiles, '--pictures', $pictures, '--urls', $url)
if ($Serve) {
    Write-Host "Open ${url}?profile=PROFILE_ID, with &app=android for the Android app's layout. Ctrl+C stops it."
    & dotnet @arguments
    return
}

if (-not $Browser) {
    $candidates = @(
        (Get-ChildItem (Join-Path $env:LOCALAPPDATA 'ms-playwright/chromium-*/chrome-win*/chrome.exe') -ErrorAction SilentlyContinue |
            Select-Object -First 1 -ExpandProperty FullName),
        (Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
    $Browser = $candidates | Select-Object -First 1
    if (-not $Browser) { throw 'No Chromium-based browser found; pass -Browser.' }
}
$log = Join-Path $Output 'preview.log'
$quoted = $arguments | ForEach-Object { "`"$_`"" }
$server = Start-Process dotnet -PassThru -NoNewWindow -ArgumentList $quoted -RedirectStandardOutput $log -RedirectStandardError (Join-Path $Output 'preview-error.log')
try {
    for ($attempt = 0; ; $attempt++) {
        if ($server.HasExited -or $attempt -ge 100) { throw "The interface preview did not start; see $log." }
        try {
            Invoke-WebRequest "${url}profiles" -UseBasicParsing -TimeoutSec 2 | Out-Null
            break
        } catch {
            Start-Sleep -Milliseconds 200
        }
    }
    & node (Join-Path $PSScriptRoot 'audit-interface.mjs') $Browser $url $Output $Workers ($Profile -join ',')
    if ($LASTEXITCODE -ne 0) { throw 'Some devices could not be shown.' }
} finally {
    if (-not $server.HasExited) { $server.Kill($true) }
}
Write-Host "Open $(Join-Path $Output 'index.html')"
