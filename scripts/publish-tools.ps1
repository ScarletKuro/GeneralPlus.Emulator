#requires -Version 7.2
<#
.SYNOPSIS
Builds the command-line tools meant for users and packs them for download.

.DESCRIPTION
One GeneralPlus-tools-VERSION.zip holds save migration, the guest debugger and
Replay in a shared folder. They are ordinary .NET programs: the same archive runs on
every system with the .NET 11 runtime or a later one, so any system can build it.
Each packed tool is started once to show that it runs.

.EXAMPLE
./scripts/publish-tools.ps1 -Output artifacts/tools -Version 1.2.0
#>
param(
    # Where the archive goes; an archive of the same name is replaced.
    [Parameter(Mandatory)][string]$Output,
    [string]$Version = '0.0.0-local'
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$name = "GeneralPlus-tools-$Version"
$tools = 'GeneralPlus.SaveMigration', 'GeneralPlus.Debug', 'GeneralPlus.Replay'

New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path -LiteralPath $Output).Path
$work = Join-Path $Output ('build-' + [Guid]::NewGuid().ToString('N'))
$folder = Join-Path $work $name

foreach ($tool in $tools) {
    # Without a native launcher, which would fit only the system that built it.
    & dotnet publish (Join-Path $repository "tool/$tool") -c Release --warnaserror `
        --artifacts-path (Join-Path $work 'artifacts') -o $folder `
        "-p:Version=$Version" -p:UseAppHost=false -p:RollForward=Major | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Publishing $tool failed." }
}
# Debug symbols and API documentation.
Get-ChildItem $folder -File | Where-Object { $_.Extension -in '.pdb', '.xml' } | Remove-Item -Confirm:$false
Copy-Item (Join-Path $repository 'tool/README.md'), (Join-Path $repository 'LICENSE'), (Join-Path $repository 'THIRD_PARTY_NOTICES.md') $folder

foreach ($tool in $tools) {
    & dotnet (Join-Path $folder "$tool.dll") --help | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "The packed $tool does not start." }
}
if (-not (Test-Path (Join-Path $folder 'profiles/gpl951xx/*.json'))) { throw 'The device profiles are missing beside the tools.' }

$archive = Join-Path $Output "$name.zip"
Compress-Archive -LiteralPath $folder -DestinationPath $archive -Force
Remove-Item -LiteralPath $work -Recurse -Force -Confirm:$false
Get-Item -LiteralPath $archive | Select-Object Name, @{ n = 'MB'; e = { [Math]::Round($_.Length / 1MB, 1) } } | Out-Host
