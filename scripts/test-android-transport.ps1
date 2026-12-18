<#
.SYNOPSIS
Measures the Android Bluetooth link between two devices without a game.

.DESCRIPTION
Installs the app on both devices and, for each traffic profile, starts its link test
mode on both (the first device hosts): each side sends numbered packets of the given
size at the given rate for the given time. Prints, per device and profile, packets
sent and received, sequence numbers lost, the longest silence between arrivals and the
most data left waiting to send. A profile is RATExSIZE, for example 60x100.
#>
param(
    [string[]] $Devices = @('emulator-5554', 'emulator-5556'),
    [string[]] $Profiles = @('60x11', '60x100', '60x240', '120x240'),
    [int] $Seconds = 20,
    [string] $Output = 'artifacts/android-transport',
    [switch] $NoBuild
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$package = 'io.github.scarletkuro.generalplus'
$adb = (Get-Command adb -ErrorAction SilentlyContinue)?.Source
if (-not $adb) {
    $adb = Join-Path ${env:ProgramFiles(x86)} 'Android\android-sdk\platform-tools\adb.exe'
}
if ($Devices.Count -ne 2) {
    throw 'Give exactly two devices: the host first, then the joiner.'
}
$hostDevice, $joinDevice = $Devices
$output = New-Item -ItemType Directory -Force (Join-Path $root $Output)

# The device, then adb's arguments; positional only, so adb flags such as -d stay adb's.
function Invoke-Adb {
    $device, $rest = $args
    & $adb -s $device @rest
    if ($LASTEXITCODE -ne 0) {
        throw "adb -s $device $rest failed ($LASTEXITCODE)."
    }
}

if (-not $NoBuild) {
    dotnet build (Join-Path $root 'src/GeneralPlus.Mobile') -c Release -v q --nologo
    if ($LASTEXITCODE -ne 0) {
        throw 'The Android build failed.'
    }
}
$apk = Join-Path $root "src/GeneralPlus.Mobile/bin/Release/net11.0-android/$package-Signed.apk"
foreach ($device in $Devices) {
    Invoke-Adb $device install -r $apk | Out-Null
    # Some phones refuse these from adb; there they must already have been allowed once.
    & $adb -s $device shell svc power stayon usb 2>&1 | Out-Null
}
$activity = (Invoke-Adb $hostDevice shell cmd package resolve-activity --brief $package | Select-Object -Last 1).Trim()

foreach ($traffic in $Profiles) {
    $rate, $size = $traffic -split 'x'
    foreach ($device in $Devices) {
        Invoke-Adb $device shell am force-stop $package
        Invoke-Adb $device logcat -c
        Invoke-Adb $device shell input keyevent KEYCODE_WAKEUP
    }
    Invoke-Adb $joinDevice shell am start -n $activity --es linktest join --ei rate $rate --ei size $size | Out-Null
    Invoke-Adb $hostDevice shell am start -n $activity --es linktest host --ei rate $rate --ei size $size | Out-Null
    Start-Sleep -Seconds ($Seconds + 8)
    foreach ($device in $Devices) {
        $log = @(Invoke-Adb $device logcat -d -s GeneralPlusLink:W | Where-Object { $_ -match 'linktest|lost:|failed' })
        $log | Set-Content (Join-Path $output "$traffic-$device.log")
        $reports = @($log | ForEach-Object {
            if ($_ -match 'linktest: (\d+) sent, (\d+) received, (\d+) lost, longest gap (\d+) ms; .* (\d+) queued') {
                [pscustomobject]@{ Sent = [int]$Matches[1]; Received = [int]$Matches[2]; Lost = [int]$Matches[3]; Gap = [int]$Matches[4]; Queued = [int]$Matches[5] }
            }
        })
        $role = $device -eq $hostDevice ? 'host' : 'join'
        if ($reports.Count -eq 0) {
            Write-Host ("{0,-8} {1,-4} {2,-18} never linked" -f $traffic, $role, $device)
            continue
        }
        $sent = ($reports | Measure-Object Sent -Sum).Sum
        $received = ($reports | Measure-Object Received -Sum).Sum
        $lost = ($reports | Measure-Object Lost -Sum).Sum
        $gap = ($reports | Measure-Object Gap -Maximum).Maximum
        $queued = ($reports | Measure-Object Queued -Maximum).Maximum
        Write-Host ("{0,-8} {1,-4} {2,-18} sent {3,6}  received {4,6}  lost {5,5}  longest gap {6,6} ms  peak queue {7,7} B" -f `
            $traffic, $role, $device, $sent, $received, $lost, $gap, $queued)
    }
}
Write-Host "Logs: $output"
