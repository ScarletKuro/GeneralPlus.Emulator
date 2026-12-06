# SPDX-License-Identifier: GPL-2.0-or-later
# Publishes the browser frontend with ahead-of-time compilation, serves it
# locally and opens it in Microsoft Edge. Press Ctrl+C to stop the server.
param(
    [int]$Port = 5080,
    [switch]$NoBuild,
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$output = Join-Path $repository 'artifacts/web'
$root = Join-Path $output 'wwwroot'

if (-not $NoBuild) {
    # The interpreter used by dotnet run is far too slow for the CPU core.
    # AOT code must match every assembly it was compiled against; reusing
    # intermediates from an earlier build can ship a mismatch that fails at
    # startup. dotnet clean keeps the trimmed assemblies and AOT objects, so
    # remove the project's Release build output and the last publish.
    $project = Join-Path $repository 'src/GeneralPlus.Web'
    foreach ($stale in (Join-Path $project 'obj/Release'), (Join-Path $project 'bin/Release'), $output) {
        if (Test-Path $stale) {
            Remove-Item -LiteralPath $stale -Recurse -Force
        }
    }
    & dotnet publish $project -c Release -o $output --nologo
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the web frontend failed.' }
}
if (-not (Test-Path (Join-Path $root 'index.html'))) {
    throw "No published web frontend at $root. Run without -NoBuild."
}

$types = @{
    '.html' = 'text/html; charset=utf-8'
    '.js' = 'text/javascript; charset=utf-8'
    '.css' = 'text/css; charset=utf-8'
    '.json' = 'application/json; charset=utf-8'
    '.txt' = 'text/plain; charset=utf-8'
    '.wasm' = 'application/wasm'
    '.png' = 'image/png'
    '.svg' = 'image/svg+xml'
    '.ico' = 'image/x-icon'
}

$prefix = "http://localhost:$Port/"
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add($prefix)
$listener.Start()
Write-Host "Serving $root at $prefix - press Ctrl+C to stop."
if (-not $NoBrowser) {
    Start-Process 'msedge' -ArgumentList '--new-window', $prefix
}

try {
    while ($listener.IsListening) {
        # Wait in short slices so Ctrl+C is handled between requests.
        $request = $listener.GetContextAsync()
        while (-not $request.Wait(250)) { }
        $context = $request.Result
        $path = [Uri]::UnescapeDataString($context.Request.Url.AbsolutePath).TrimStart('/')
        if ($path -eq '' -or $path.EndsWith('/')) {
            $path += 'index.html'
        }
        $file = [System.IO.Path]::GetFullPath((Join-Path $root $path))
        $response = $context.Response
        try {
            if ($file.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) -and (Test-Path $file -PathType Leaf)) {
                $extension = [System.IO.Path]::GetExtension($file).ToLowerInvariant()
                $response.ContentType = $types[$extension] ?? 'application/octet-stream'
                $response.Headers['Cache-Control'] = 'no-cache'
                $response.Headers['Vary'] = 'Accept-Encoding'
                # Publishing writes Brotli and gzip copies beside the larger
                # files; send one when the browser accepts it.
                $accepted = $context.Request.Headers['Accept-Encoding'] ?? ''
                foreach ($encoding in @(@{ Name = 'br'; Suffix = '.br' }, @{ Name = 'gzip'; Suffix = '.gz' })) {
                    if ($accepted -match "\b$($encoding.Name)\b" -and (Test-Path ($file + $encoding.Suffix) -PathType Leaf)) {
                        $file += $encoding.Suffix
                        $response.Headers['Content-Encoding'] = $encoding.Name
                        break
                    }
                }
                $bytes = [System.IO.File]::ReadAllBytes($file)
                $response.ContentLength64 = $bytes.Length
                $response.OutputStream.Write($bytes, 0, $bytes.Length)
            }
            else {
                $response.StatusCode = 404
            }
        }
        catch [System.Net.HttpListenerException] {
            # The browser closed the connection; nothing to answer.
        }
        finally {
            $response.Close()
        }
    }
}
finally {
    $listener.Stop()
    $listener.Close()
}
