# Shared by the scripts that run every game below a directory: which *.bin
# files are bootable game images. Dot-source it, then call Get-GameImage.

# Card slots describe their images by header texts (profiles' cardSlot
# signatures); such files are cards inserted into a slot, not games.
function Get-CardSignature([string]$Repository) {
    return @(Get-ChildItem (Join-Path $Repository 'profiles/*/*.json') |
        ForEach-Object { (Get-Content $_.FullName -Raw | ConvertFrom-Json).cardSlot } |
        Where-Object { $_ } |
        ForEach-Object { , @($_.signatures) })
}

function Test-CardImage([string]$Path, [object[]]$CardSignatures) {
    if ($CardSignatures.Count -eq 0) {
        return $false
    }
    $stream = [IO.File]::OpenRead($Path)
    try {
        $header = [byte[]]::new([Math]::Min(4096, $stream.Length))
        $read = $stream.Read($header, 0, $header.Length)
    }
    finally {
        $stream.Dispose()
    }
    foreach ($signatures in $CardSignatures) {
        $matching = $signatures | Where-Object {
            $_.offset + $_.text.Length -le $read -and
            [Text.Encoding]::ASCII.GetString($header, $_.offset, $_.text.Length) -eq $_.text
        }
        if (@($matching).Count -eq $signatures.Count) {
            return $true
        }
    }
    return $false
}

<#
.SYNOPSIS
The game images below a directory: every *.bin, sorted by path, except the
boot ROM given as -Boot and card images.
#>
function Get-GameImage {
    param(
        [Parameter(Mandatory)][string]$Root,
        [string]$BootPath,
        [Parameter(Mandatory)][string]$Repository
    )
    # @() keeps a single profile's signature group a group: function output unrolls it.
    $cardSignatures = @(Get-CardSignature $Repository)
    Get-ChildItem $Root -Filter '*.bin' -Recurse -File |
        Sort-Object FullName |
        Where-Object { $_.FullName -ne $BootPath -and -not (Test-CardImage $_.FullName $cardSignatures) }
}
