# SPDX-License-Identifier: GPL-2.0-or-later
# Checks the touch interface on a phone-sized viewport, as AGENTS.md requires before
# committing touch-interface changes: for each ROM it opens the real web app (dotnet run,
# no AOT) in a headless Chromium browser and captures portrait and landscape, each with
# and without fullscreen, plus any accessory panel. It fails when a visible control leaves
# the screen or a panel does not fit. Look at the screenshots too: the check cannot judge
# whether a layout is arranged sensibly.
#
#   ./scripts/check-touch-layout.ps1 -Rom D:\Roms\game.bin, D:\Roms\other.bin -Output artifacts\touch-check
param(
    [Parameter(Mandatory)][string[]]$Rom,
    [Parameter(Mandatory)][string]$Output,
    [int]$Width = 390,
    [int]$Height = 844,
    [int]$Port = 5013,
    # Chromium-based browser; by default Playwright's Chromium, then Chrome.
    [string]$Browser
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot

if (Test-Path -LiteralPath $Output) {
    throw "Output already exists: $Output. Choose a fresh directory."
}
if (-not $Browser) {
    $candidates = @(
        (Get-ChildItem (Join-Path $env:LOCALAPPDATA 'ms-playwright') -Filter 'chrome.exe' -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -notmatch 'headless_shell' } | Select-Object -First 1 -ExpandProperty FullName),
        (Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Google\Chrome\Application\chrome.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) }
    $Browser = $candidates | Select-Object -First 1
    if (-not $Browser) {
        throw 'No Chromium-based browser found; pass -Browser.'
    }
}
foreach ($file in $Rom) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "ROM not found: $file"
    }
}
New-Item -ItemType Directory -Path $Output | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path

$url = "http://localhost:$Port/"
$log = Join-Path $Output 'web.log'
$server = Start-Process dotnet -PassThru -NoNewWindow -RedirectStandardOutput $log -RedirectStandardError (Join-Path $Output 'web-error.log') `
    -ArgumentList 'run', '--project', (Join-Path $repository 'src/GeneralPlus.Web'), '-c', 'Release', '--urls', $url
$failed = @()
try {
    $ready = $false
    for ($attempt = 0; $attempt -lt 240 -and -not $ready; $attempt++) {
        Start-Sleep -Milliseconds 1000
        if ($server.HasExited) {
            throw "The web app stopped; see $log."
        }
        try {
            Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 2 | Out-Null
            $ready = $true
        } catch {
            # Still building or starting.
        }
    }
    if (-not $ready) {
        throw "The web app did not start; see $log."
    }

    foreach ($file in $Rom) {
        $name = [IO.Path]::GetFileNameWithoutExtension($file)
        Write-Host "== $name"
        node (Join-Path $PSScriptRoot 'check-touch-layout.mjs') $Browser $url (Resolve-Path -LiteralPath $file).Path `
            (Join-Path $Output $name) $Width $Height
        if ($LASTEXITCODE -ne 0) {
            $failed += $name
        }
    }
} finally {
    # dotnet run starts the app as a child process: stop the whole tree.
    & taskkill /PID $server.Id /T /F 2>&1 | Out-Null
}

Write-Host "Screenshots: $Output"
if ($failed.Count -ne 0) {
    throw "Touch layout check failed (a control or panel does not fit, or the ROM did not load) for: $($failed -join ', ')"
}
