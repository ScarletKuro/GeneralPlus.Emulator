#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
Push-Location $repository
try {
    $extensions = @('.cs', '.csproj', '.props', '.slnx', '.md', '.ps1', '.cmd', '.json')
    $named = @('.gitignore', '.gitattributes', '.editorconfig', 'LICENSE', '.githooks/pre-commit')
    function Assert-PublicPath([string]$Path) {
        if ($Path -match '(^|/)(roms|firmware|bios|private|saves|save-backups|bin|obj|artifacts|\.vs)(/|$)') {
            throw "Private or generated path must not be committed: $Path"
        }
        if ($Path -notin $named -and [IO.Path]::GetExtension($Path) -notin $extensions) {
            throw "Unexpected public file type: $Path"
        }
    }
    $paths = @(& git -c core.quotepath=false ls-files --cached --others --exclude-standard | Sort-Object -Unique)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate repository files.' }
    $encoding = [Text.UTF8Encoding]::new($false, $true)
    function Assert-PublicText([byte[]]$Bytes, [string]$Path) {
        $text = $encoding.GetString($Bytes)
        if ($text.Contains([char]0)) { throw "Binary content in a text file: $Path" }
        if ($text -match '(?i)[a-z]:[\\/]+Users[\\/]+') {
            throw "Private absolute user path found: $Path"
        }
    }
    $checkedObjects = [Collections.Generic.HashSet[string]]::new()
    function Assert-PublicBlob([string]$Hash, [string]$Path) {
        if (-not $checkedObjects.Add($Hash)) { return }
        $start = [Diagnostics.ProcessStartInfo]::new('git')
        $start.UseShellExecute = $false
        $start.WorkingDirectory = $repository
        $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true
        $start.ArgumentList.Add('cat-file')
        $start.ArgumentList.Add('blob')
        $start.ArgumentList.Add($Hash)
        $process = [Diagnostics.Process]::Start($start)
        $bytes = [IO.MemoryStream]::new()
        try {
            $process.StandardOutput.BaseStream.CopyTo($bytes)
            $process.WaitForExit()
            if ($process.ExitCode -ne 0) { throw "Cannot inspect Git object: $Hash" }
            Assert-PublicText $bytes.ToArray() $Path
        }
        finally {
            $bytes.Dispose()
            $process.Dispose()
        }
    }
    foreach ($path in $paths) {
        Assert-PublicPath $path
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Missing repository file: $path"
        }
        $attributes = [IO.File]::GetAttributes((Join-Path $repository $path))
        if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Links to external content are not permitted: $path"
        }
        $bytes = [IO.File]::ReadAllBytes((Join-Path $repository $path))
        Assert-PublicText $bytes $path
    }
    # Inspect the actual staged blobs, even if the working file has changed.
    $staged = @(& git -c core.quotepath=false ls-files --stage)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect staged objects.' }
    foreach ($entry in $staged) {
        if ($entry -notmatch '^100(644|755) ([0-9a-f]+) 0\t(.+)$') {
            throw "Unsupported index entry: $entry"
        }
        $hash = $Matches[2]
        $path = $Matches[3]
        Assert-PublicPath $path
        Assert-PublicBlob $hash $path
    }
    # Inspect all reachable historical blobs, including deleted files.
    $history = @(& git -c core.quotepath=false rev-list --objects --all)
    if ($LASTEXITCODE -ne 0) { throw 'Cannot inspect repository history.' }
    if ($history.Count -gt 0) {
        $objects = @($history | & git cat-file '--batch-check=%(objectname) %(objecttype) %(rest)')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot classify history objects.' }
        foreach ($entry in $objects) {
            if ($entry -match '^([0-9a-f]+) blob (.+)$') {
                $hash = $Matches[1]
                $path = $Matches[2]
                Assert-PublicPath $path
                Assert-PublicBlob $hash $path
            }
        }
    }
    Write-Output "PASS: $($paths.Count) source/configuration files; no image, firmware, save, media or build artifacts in the public file set."
}
finally {
    Pop-Location
}
