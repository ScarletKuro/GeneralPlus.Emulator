param(
    [string] $ReferenceSource = (Join-Path $PSScriptRoot '..\..\retro_emulator\reference\generalplus_gpl951xx.cpp'),
    [string] $ProfileDirectory = (Join-Path $PSScriptRoot '..\profiles\gpl951xx'),
    [string] $CsvPath
)

$ErrorActionPreference = 'Stop'

function Read-ProfileFingerprints([string] $Directory) {
    $fingerprints = @{}
    if (Test-Path -LiteralPath $Directory) {
        foreach ($file in Get-ChildItem -LiteralPath $Directory -Filter '*.json' -File) {
            $profile = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
            foreach ($hash in $profile.romSha1) {
                if ($fingerprints.ContainsKey($hash)) {
                    throw "Duplicate ROM fingerprint in $Directory`: $hash"
                }
                $fingerprints[$hash] = $profile.id
            }
        }
    }
    return ,$fingerprints
}

$shipped = Read-ProfileFingerprints $ProfileDirectory
$drafts = Read-ProfileFingerprints (Join-Path $ProfileDirectory 'drafts')
$source = Get-Content -LiteralPath $ReferenceSource -Raw
$romHashes = @{}
foreach ($rom in [regex]::Matches($source, 'ROM_START\(\s*(\w+)\s*\)([\s\S]*?)ROM_END')) {
    # Exclude secondary EEPROM regions from full flash-image fingerprints.
    $spi = [regex]::Match($rom.Groups[2].Value, 'ROM_REGION[^\r\n]*"spi"[^\r\n]*([\s\S]*?)(?=ROM_REGION|$)')
    $hashes = @([regex]::Matches($spi.Groups[1].Value, 'SHA1\(([a-fA-F0-9]{40})\)') |
        ForEach-Object { $_.Groups[1].Value.ToUpperInvariant() })
    if ($hashes.Count -ne 1) {
        throw "Expected one complete flash-image SHA1 for $($rom.Groups[1].Value); review the ROM layout."
    }
    $romHashes[$rom.Groups[1].Value] = $hashes[0]
}

$rows = @(foreach ($entry in [regex]::Matches($source, '(?m)^CONS\((.+)\)\s*$')) {
    $fields = [regex]::Split($entry.Groups[1].Value, ',(?=(?:[^"]*"[^"]*")*[^"]*$)') |
        ForEach-Object { $_.Trim() }
    $id = $fields[1]
    $hash = $romHashes[$id]
    if (-not $hash) {
        throw "No flash fingerprint for $id"
    }
    $status = if ($shipped.ContainsKey($hash)) { 'Shipped' }
        elseif ($drafts.ContainsKey($hash)) { 'Draft' }
        else { 'Missing' }
    [pscustomobject]@{
        MameSet = $id
        Name = $fields[9] -replace '^u8', '' -replace '^"|"$', ''
        Sha1 = $hash
        Status = $status
        Profile = $shipped[$hash]
        DraftProfile = $drafts[$hash]
    }
})

if ($CsvPath) {
    $rows | Export-Csv -LiteralPath $CsvPath -Encoding utf8
}
$rows
