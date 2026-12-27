#requires -Version 7.2
<#
.SYNOPSIS
Packs the Ghidra module as an extension that users install into their own Ghidra.

.DESCRIPTION
Writes GeneralPlus-ghidraGHIDRAVERSION-VERSION.zip. Packing needs no Ghidra. Ghidra installs an
extension without a warning only when it names that exact Ghidra version, so before
raising -GhidraVersion run scripts/check-ghidra.ps1 with the new release.

With -Ghidra and -JavaHome the archive is also tried out: installed into new, separate Ghidra
settings, where Ghidra must find its language and scripts. That installation is not
changed; it must not contain the module already.

.EXAMPLE
./scripts/publish-ghidra.ps1 -Output artifacts/tools -Version 1.2.0
#>
param(
    # Where the archive goes; an archive of the same name is replaced.
    [Parameter(Mandatory)][string]$Output,
    [string]$Version = '0.0.0-local',
    # The Ghidra release the module was checked with.
    [string]$GhidraVersion = '12.2',
    # The folder of an unpacked Ghidra release, to try the archive.
    [string]$Ghidra,
    # The JDK that release needs.
    [string]$JavaHome
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$source = Join-Path $repository 'tool/GeneralPlus.Ghidra'
$name = "GeneralPlus-ghidra$GhidraVersion-$Version"
$online = 'https://github.com/ScarletKuro/GeneralPlus.Emulator/blob/' + ($Version -like '0.0.0-*' ? 'master' : [Uri]::EscapeDataString($Version))

New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path
$work = Join-Path $Output ('build-' + [Guid]::NewGuid().ToString('N'))
$folder = Join-Path $work 'GeneralPlusUnSP'
New-Item -ItemType Directory $folder | Out-Null

# Only what belongs to the module: Ghidra may have compiled files beside its sources.
foreach ($file in 'LICENSE', 'Module.manifest', 'README.md', 'extension.properties', 'data/languages/*.cspec',
    'data/languages/*.ldefs', 'data/languages/*.pspec', 'data/languages/*.slaspec', 'ghidra_scripts/*.java') {
    $found = @(Get-Item (Join-Path $source $file))
    $target = New-Item -ItemType Directory -Force (Join-Path $folder (Split-Path $file))
    Copy-Item $found $target
}

$properties = Join-Path $folder 'extension.properties'
$text = (Get-Content -Raw $properties).Replace('@extversion@', $GhidraVersion)
$text = $text -replace '(?m)^createdOn=', "createdOn=$([DateTime]::UtcNow.ToString('yyyy-MM-dd'))"
$text = $text -replace '(?m)^(description=.*?)(\r?)$', "`$1, GeneralPlus $Version`$2"
Set-Content -LiteralPath $properties -Value $text -NoNewline

# The guides and scripts beside the module are not in the archive.
$readme = Join-Path $folder 'README.md'
$text = (Get-Content -Raw $readme).Replace('](../../', "]($online/").Replace('](../', "]($online/tool/")
Set-Content -LiteralPath $readme -Value $text -NoNewline

$archive = Join-Path $Output "$name.zip"
# Ghidra's installer needs an entry for every folder, which Compress-Archive leaves out.
Remove-Item -LiteralPath $archive -Force -Confirm:$false -ErrorAction Ignore
$zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($item in @(Get-Item $folder) + @(Get-ChildItem $folder -Recurse | Sort-Object FullName)) {
        $entry = [IO.Path]::GetRelativePath($work, $item.FullName).Replace('\', '/')
        if ($item.PSIsContainer) {
            $zip.CreateEntry("$entry/") | Out-Null
        } else {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $item.FullName, $entry) | Out-Null
        }
    }
} finally {
    $zip.Dispose()
}

if ($Ghidra) {
    if (-not $JavaHome) { throw 'Pass -JavaHome too.' }
    if (Get-ChildItem (Join-Path $Ghidra 'Ghidra') -Recurse -Filter unsp2.ldefs | Select-Object -First 1) {
        throw "$Ghidra already contains the module. Use a Ghidra without it."
    }
    $application = Get-Content -Raw (Join-Path $Ghidra 'Ghidra/application.properties') | ConvertFrom-StringData
    if ($application.'application.version' -ne $GhidraVersion) {
        throw "The archive is for Ghidra $GhidraVersion, not $($application.'application.version')."
    }

    $env:JAVA_HOME = $JavaHome
    $options = "-Dapplication.settingsdir=$(Join-Path $work 'settings')", '-Djava.system.class.loader=ghidra.GhidraClassLoader',
        '-cp', (Join-Path $Ghidra 'Ghidra/Framework/Utility/lib/Utility.jar'), 'ghidra.Ghidra',
        'ghidra.app.util.headless.AnalyzeHeadless', $work
    # Any file will do for the import: this only has to install the archive, then find, compile and use the module.
    $import = '-import', (Join-Path $folder 'LICENSE'), '-noanalysis'
    $steps = @(
        @{ Name = 'install'; Expected = 'INSTALLED GeneralPlusUnSP'; Arguments = @('-processor', 'x86:LE:32:default',
                '-scriptPath', (Join-Path $repository 'tool/GeneralPlus.GhidraCheck'), '-postScript', 'InstallExtension.java', $archive) }
        @{ Name = 'use'; Expected = 'DeclareParameters.java> DECLARED'; Arguments = @('-processor', 'GeneralPlus-unSP:LE:16:2.0',
                '-postScript', 'DeclareParameters.java') }
    )
    foreach ($step in $steps) {
        $log = Join-Path $Output "$name.$($step.Name).log"
        $arguments = @($step.Name) + $import + $step.Arguments
        $null | & (Join-Path $JavaHome 'bin/java') @options @arguments *> $log
        if (-not (Select-String -Quiet -SimpleMatch $step.Expected $log)) {
            throw "Ghidra cannot $($step.Name) the extension; see $log."
        }
    }
    "Ghidra $GhidraVersion installed and used the extension."
}

Remove-Item -LiteralPath $work -Recurse -Force -Confirm:$false
Get-Item -LiteralPath $archive | Select-Object Name, @{ n = 'KB'; e = { [Math]::Round($_.Length / 1KB, 1) } } | Out-Host
