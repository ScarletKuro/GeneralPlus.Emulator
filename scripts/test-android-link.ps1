<#
.SYNOPSIS
Runs a device-to-device link exchange between two Android devices or emulators.

.DESCRIPTION
Builds and installs the Android app on both devices, opens the ROM and save on each
through launch extras (no taps), links them over Bluetooth with the first device
hosting, then starts the game's own exchange: the second device listens and the first
talks. While it runs, the link statistics both apps log every five seconds are
collected; screenshots of both screens are saved every ten seconds.

The save must leave the game on its talk/listen screen; the touches land on that
screen's upper (talk) and lower (listen) buttons. The default points suit the
gp-link-a and gp-link-b emulators (1080x2400), described in docs/DEVELOPMENT_TOOLS.md.

With -JoinSave nothing is touched: the host opens Save, which must be about to send, and
the joiner opens JoinSave, which must be waiting to receive.
#>
param(
    [Parameter(Mandatory)] [string] $Rom,
    [Parameter(Mandatory)] [string] $Save,
    [string] $JoinSave,
    [string[]] $Devices = @('emulator-5554', 'emulator-5556'),
    [int] $Seconds = 60,
    [int[]] $TalkPoint = @(270, 940),
    [int[]] $ListenPoint = @(270, 1470),
    [string] $Output = 'artifacts/android-link',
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
    # Some phones refuse grants from adb; there the permissions must already have been allowed once in the app.
    $sdk = [int](Invoke-Adb $device shell getprop ro.build.version.sdk)
    $permissions = $sdk -ge 31 ? @('BLUETOOTH_SCAN', 'BLUETOOTH_CONNECT', 'BLUETOOTH_ADVERTISE') : @('ACCESS_FINE_LOCATION')
    foreach ($permission in $permissions) {
        & $adb -s $device shell pm grant $package "android.permission.$permission" 2>&1 | Out-Null
    }
    # A screen that turns off pauses the app; keep it on while plugged in, where the phone allows it.
    & $adb -s $device shell svc power stayon usb 2>&1 | Out-Null
    Invoke-Adb $device shell input keyevent KEYCODE_WAKEUP
    # The first full-screen launch otherwise covers the top of the screen with a notice.
    & $adb -s $device shell settings put secure immersive_mode_confirmations confirmed 2>&1 | Out-Null
    $files = "/sdcard/Android/data/$package/files"
    Invoke-Adb $device shell mkdir -p $files
    Invoke-Adb $device push $Rom "$files/link.bin" | Out-Null
    $deviceSave = $JoinSave -and $device -eq $joinDevice ? $JoinSave : $Save
    Invoke-Adb $device push $deviceSave "$files/link.sav" | Out-Null
    Invoke-Adb $device shell am force-stop $package
    Invoke-Adb $device logcat -c
}
$activity = (Invoke-Adb $hostDevice shell cmd package resolve-activity --brief $package | Select-Object -Last 1).Trim()

# The joiner scans first, so the host's link opens as soon as it advertises.
Invoke-Adb $joinDevice shell am start -n $activity --es rom link.bin --es save link.sav --es link join | Out-Null
Invoke-Adb $hostDevice shell am start -n $activity --es rom link.bin --es save link.sav --es link host | Out-Null

$opened = $false
for ($attempt = 0; $attempt -lt 60 -and -not $opened; $attempt++) {
    Start-Sleep -Milliseconds 500
    $opened = @($Devices | Where-Object { (Invoke-Adb $_ logcat -d -s GeneralPlusLink:W) -match 'open:' }).Count -eq 2
}
if (-not $opened) {
    throw 'The devices did not link within 30 seconds.'
}

# A linked launch restores the save once the link is open, and the talk/listen screen
# then times out. Each device's button is pressed once that screen shows, and again if
# the screen has not moved on.
Add-Type -AssemblyName System.Drawing
function Get-Screen([string] $device) {
    Invoke-Adb $device shell screencap -p /sdcard/link.png
    $file = Join-Path $output "$device-now.png"
    Invoke-Adb $device pull /sdcard/link.png $file | Out-Null
    return [System.Drawing.Bitmap]::FromFile($file)
}

# Talk/listen: both buttons white, the gap between them coloured.
function Test-TalkListen([string] $device) {
    $screen = Get-Screen $device
    try {
        $white = { param($pixel) $pixel.R -gt 240 -and $pixel.G -gt 240 -and $pixel.B -gt 240 }
        $gap = $screen.GetPixel($TalkPoint[0], [int](($TalkPoint[1] + $ListenPoint[1]) / 2))
        $colour = [Math]::Max([Math]::Max($gap.R, $gap.G), $gap.B) - [Math]::Min([Math]::Min($gap.R, $gap.G), $gap.B)
        return (& $white $screen.GetPixel($TalkPoint[0], $TalkPoint[1])) -and (& $white $screen.GetPixel($ListenPoint[0], $ListenPoint[1])) -and $colour -gt 40
    }
    finally {
        $screen.Dispose()
    }
}

function Press-Choice([string] $device, [int[]] $point) {
    for ($wait = 0; $wait -lt 30 -and -not (Test-TalkListen $device); $wait++) {
        Start-Sleep -Milliseconds 500
    }
    for ($press = 0; $press -lt 3; $press++) {
        Invoke-Adb $device shell input swipe $point[0] $point[1] $point[0] $point[1] 600
        Start-Sleep -Milliseconds 1500
        if (-not (Test-TalkListen $device)) {
            return
        }
    }
    Write-Warning "$device stayed on the talk/listen screen."
}

if (-not $JoinSave) {
    Press-Choice $joinDevice $ListenPoint
    Press-Choice $hostDevice $TalkPoint
}

$end = [DateTime]::Now.AddSeconds($Seconds)
$shot = 0
while ([DateTime]::Now -lt $end) {
    Start-Sleep -Seconds 10
    $shot++
    foreach ($device in $Devices) {
        Invoke-Adb $device shell screencap -p /sdcard/link.png
        Invoke-Adb $device pull /sdcard/link.png (Join-Path $output "$device-$shot.png") | Out-Null
    }
}

foreach ($device in $Devices) {
    $log = Invoke-Adb $device logcat -d -s GeneralPlusLink:W
    $log | Set-Content (Join-Path $output "$device.log")
    $role = $device -eq $hostDevice ? 'host, sends' : 'joiner, receives'
    Write-Host "== $device ($role)"
    $log | Where-Object { $_ -match 'signals:|lost:|failed|refused \(' } | ForEach-Object { Write-Host $_ }
}
Write-Host "Screenshots and logs: $output"
