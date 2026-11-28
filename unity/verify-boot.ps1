# unity/verify-boot.ps1 - brief 58: the loud-boot proof, both modes, pixels not logs.
# From WSL:  powershell.exe -ExecutionPolicy Bypass -File unity/verify-boot.ps1 [-Install] [-Vad]
#   -Install  first clean-installs My project\Builds\goliath.apk with deploy.ps1 (the ONE install)
#   -Vad      also runs -e goliath_vad 1 (ten phrases at -58.9 dBFS through the real VAD and whisper)
# For each mode (world = the cathedral path, room = MR): force-stop, cold launch with the intro off and the saved mode
# written by -e goliath_mode, wait for "[GOLIATH boot] scene live", wait 15 s, take a metacam screenshot, pull it and
# measure its pixels (a 0/255 frame FAILS), pull files/goliath-boot.log. Then force-stop, guardian back on, the
# proximity sensor restored: the headset is left quiet. Output: reports\b58\boot-<mode>.jpg/.log.
# Needs the headset AWAKE (it is woken with the proximity override) and nobody's live session on it.

param(
    [switch]$Install,
    [switch]$Vad,
    [string]$Device = "2G97C5ZJ2V049W",
    [string]$Package = "com.intentionalstudio.goliath"
)

$ErrorActionPreference = "Stop"
$adb = "C:\Users\leyen\AppData\Local\Android\platform-tools\adb.exe"
$repo = Split-Path -Parent $PSScriptRoot
$out = Join-Path $repo "reports\b58"
$activity = "$Package/com.unity3d.player.UnityPlayerGameActivity"
$ext = "/sdcard/Android/data/$Package/files"
New-Item -ItemType Directory -Force -Path $out | Out-Null
Add-Type -AssemblyName System.Drawing

function Sh([string]$c) { (& $adb -s $Device shell $c 2>&1 | Out-String).Trim() }

$state = (& $adb -s $Device get-state 2>$null)
if ($state -ne "device") { throw "Quest $Device not in 'device' state (got '$state')." }

if ($Install) {
    & (Join-Path $PSScriptRoot "deploy.ps1") -Apk (Join-Path $repo "My project\Builds\goliath.apk") -Device $Device
}

Write-Host "== wake (proximity override), guardian dialogs paused for the capture =="
Sh "am broadcast -a com.oculus.vrpowermanager.prox_close" | Out-Null
Sh "input keyevent KEYCODE_WAKEUP" | Out-Null
Sh "setprop debug.oculus.guardian_pause 1" | Out-Null
Start-Sleep 5
Write-Host (Sh "dumpsys power | grep mWakefulness=")

$fail = 0
foreach ($mode in @("world", "room")) {
    Write-Host "== boot: $mode =="
    Sh "am force-stop $Package" | Out-Null
    Start-Sleep 2
    Sh "logcat -c" | Out-Null
    $extras = "-e goliath_intro 0 -e goliath_mode $mode"
    if ($Vad -and $mode -eq "room") { $extras += " -e goliath_vad 1" }
    Sh "am start -n $activity $extras" | Out-Null
    $live = $false
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep 1
        if ((Sh "logcat -d -s Unity | grep -c 'GOLIATH boot\] scene live'") -match "^[1-9]") { $live = $true; break }
    }
    Write-Host "scene live: $live after $i s"
    Start-Sleep 15
    Sh "am startservice -n com.oculus.metacam/.capture.CaptureService -a TAKE_SCREENSHOT" | Out-Null
    Start-Sleep 5
    $shot = (Sh "ls -t /sdcard/Oculus/Screenshots | head -1")
    $jpg = Join-Path $out "boot-$mode.jpg"
    & $adb -s $Device pull "/sdcard/Oculus/Screenshots/$shot" $jpg | Out-Null
    $bmp = [System.Drawing.Bitmap]::FromFile($jpg)
    $max = 0; $sum = 0; $n = 0
    for ($y = 0; $y -lt $bmp.Height; $y += 16) { for ($x = 0; $x -lt $bmp.Width; $x += 16) {
        $p = $bmp.GetPixel($x, $y); $l = [int](($p.R + $p.G + $p.B) / 3); if ($l -gt $max) { $max = $l }; $sum += $l; $n++ } }
    $bmp.Dispose()
    $mean = [math]::Round($sum / [math]::Max($n, 1), 1)
    $ok = $live -and $max -gt 40 -and $mean -gt 4
    if (-not $ok) { $fail++ }
    Write-Host ("boot-{0}: {1} ({2}), luma max {3}, mean {4}: {5}" -f $mode, $shot, $jpg, $max, $mean, $(if ($ok) { "RENDERS" } else { "FAILED (black or no scene)" }))
    & $adb -s $Device pull "$ext/goliath-boot.log" (Join-Path $out "boot-$mode.log") | Out-Null
    & $adb -s $Device logcat -d -s Unity | Select-String "\[GOLIATH (boot|recenter|mode|objective|gear\] the cog|ward\] the RACK|grave\] the BLACK|audio\] .*HEAL|ear\] SOAK)" |
        ForEach-Object { $_.Line } | Set-Content (Join-Path $out "boot-$mode-logcat.txt")
    if ($Vad -and $mode -eq "room") {
        for ($i = 0; $i -lt 150; $i++) {
            Start-Sleep 2
            if ((Sh "logcat -d -s Unity | grep -c 'SOAK vad \(PASSED\|FAILED\)'") -match "^[1-9]") { break }
        }
        & $adb -s $Device logcat -d -s Unity | Select-String "\[GOLIATH ear\] (SOAK|VAD)" | ForEach-Object { $_.Line } | Set-Content (Join-Path $out "vad-soak-device.txt")
        Get-Content (Join-Path $out "vad-soak-device.txt") | Select-Object -Last 3
    }
}

Write-Host "== quiet: force-stop, guardian on, proximity sensor restored =="
Sh "am force-stop $Package" | Out-Null
Sh "setprop debug.oculus.guardian_pause 0" | Out-Null
Sh "am broadcast -a com.oculus.vrpowermanager.automation_disable" | Out-Null
if ($fail -gt 0) { throw "$fail boot(s) did not render: see $out" }
Write-Host "verify-boot PASSED: both modes boot loud and render."
