# unity/deploy.ps1 — one command from APK to headset.
# From the repo root (Windows PowerShell):  .\unity\deploy.ps1 -Apk "My project\Builds\goliath.apk"
# From WSL:  powershell.exe -ExecutionPolicy Bypass -File unity/deploy.ps1 -Apk "My project\Builds\goliath.apk"
# Build + deploy in one go: unity/build-and-install.ps1 (it passes this same APK path).
# Procedure: unity/DEPLOY.md (adapted from the verified Kiln guide, build 557).

param(
    [Parameter(Mandatory = $true)][string]$Apk,
    [string]$Device = "2G97C5ZJ2V049W",
    [string]$Package = "com.intentionalstudio.goliath"
)

$adb = "C:\Users\leyen\AppData\Local\Android\platform-tools\adb.exe"
$activity = "$Package/com.unity3d.player.UnityPlayerGameActivity"
$ErrorActionPreference = "Stop"

if (-not (Test-Path $Apk)) { throw "APK not found: $Apk" }

Write-Host "== devices =="
& cmd /c "`"$adb`" start-server 2^>nul" | Out-Null # warm the daemon where PowerShell can't turn its stderr note fatal
& $adb devices -l
$state = (& $adb -s $Device get-state 2>$null)
if ($state -ne "device") { throw "Quest $Device not in 'device' state (got '$state'). Wake/unlock the headset, accept USB debugging, and ensure Developer Mode is on. If 'unauthorized', accept the prompt inside the headset." }
Write-Host "OK: $Device is in 'device' state."

$remote = "/data/local/tmp/goliath-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds()).apk"

Write-Host "== push =="
& $adb -s $Device push $Apk $remote
if ($LASTEXITCODE -ne 0) { throw "push failed" }

Write-Host "== clean install (uninstall, then install) =="
& $adb -s $Device uninstall $Package | Out-Null
& $adb -s $Device shell pm install -i com.android.shell $remote
if ($LASTEXITCODE -ne 0) {
    Write-Host "Install failed - trying once more with the Meta installer force-stopped (OCMS auto-restore, per the Kiln guide)."
    & $adb -s $Device shell am force-stop com.oculus.ocms
    & $adb -s $Device uninstall $Package | Out-Null
    & $adb -s $Device shell pm install -i com.android.shell $remote
    if ($LASTEXITCODE -ne 0) { throw "install failed twice" }
}

Write-Host "== verify =="
& $adb -s $Device shell dumpsys package $Package | Select-String "versionCode|versionName"

# Brief 31: a clean install resets the spatial-data permission; dev builds pre-grant it so the room scan
# is read on the first launch (the app also asks at runtime and says "no room scan" on the HUD if refused).
Write-Host "== pre-grant spatial data (USE_SCENE) =="
# Brief 28: and the mic (the ghosts hear you); a normal install asks at runtime, and denied the game runs without arguing.
foreach ($perm in @("com.oculus.permission.USE_SCENE", "horizonos.permission.USE_SCENE", "android.permission.RECORD_AUDIO")) {
    $out = (& $adb -s $Device shell pm grant $Package $perm 2>&1 | Out-String).Trim()
    if ($LASTEXITCODE -eq 0 -and -not $out) { Write-Host "granted $perm" } else { Write-Host "could not grant ${perm}: $out" }
}

Write-Host "== launch =="
# Brief 54: never launch into a sleeping headset. Started while asleep, Unity gets APP_CMD_STOP before it loads its
# first scene and the process idles there with zero [GOLIATH] logs; when the headset is put on, the system's tracking
# dialogs take focus and the founder finds that stopped pre-scene process instead of the game.
$wake = (& $adb -s $Device shell "dumpsys power | grep mWakefulness=" | Out-String).Trim()
if ($wake -notmatch "Awake") {
    Write-Host "Headset is not awake ($wake): NOT launching. Put it on and start GOLIATH from Library > Unknown Sources (a cold start)."
} else {
    & $adb -s $Device logcat -c
    & $adb -s $Device shell am start -n $activity
    $pid2 = ""; $live = $false
    for ($i = 0; $i -lt 20 -and -not $live; $i++) {
        Start-Sleep -Seconds 1
        $pid2 = (& $adb -s $Device shell pidof $Package | Out-String).Trim()
        if ($pid2) { $live = [bool](& $adb -s $Device logcat -d --pid=$pid2 -s Unity | Select-String "\[GOLIATH boot\] scene live") }
    }
    if (-not $pid2) {
        Write-Host "WARNING: no pid found - the app may have crashed on launch. Full logcat:"
        & $adb -s $Device logcat -d -s Unity | Select-Object -Last 30
        throw "app not running after launch"
    }
    if ($live) {
        Write-Host "Running, pid $pid2, scene live. Boot lines:"
        & $adb -s $Device logcat -d --pid=$pid2 -s Unity | Select-String "\[GOLIATH (boot|quality|objective|game)\]" | Select-Object -First 12
    } else {
        # A process that never reached its scene must not be left for the founder to find: stop it, so the next
        # launch from the library is a cold start.
        Write-Host "WARNING: pid $pid2 did not reach its scene within 20 s (headset off the face? a system dialog?). Force-stopping it. Last Unity lines:"
        & $adb -s $Device logcat -d --pid=$pid2 -s Unity | Select-Object -Last 20
        & $adb -s $Device shell am force-stop $Package
    }
}

& $adb -s $Device shell rm $remote | Out-Null
Write-Host "Deploy complete. Look under Library > Unknown Sources > GOLIATH if not launched."
