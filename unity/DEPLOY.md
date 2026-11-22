# GOLIATH — Quest deploy procedure

Adapted from the Kiln installation guide (the founder's own verified procedure, build 557). Sideloaded
apps appear under **Library → Unknown Sources** — no Meta developer hub app entry, no release channel,
no entitlements needed for local testing. Developer Mode must be on (it already is on this Quest).

Use **Windows PowerShell and Windows ADB** on the workstation. From WSL, invoke via
`powershell.exe -ExecutionPolicy Bypass -File unity\deploy.ps1` from the repo root, or run the steps
by hand below.

## Known identifiers

```powershell
$adb     = "C:\Users\leyen\AppData\Local\Android\platform-tools\adb.exe"
$device  = "2G97C5ZJ2V049W"                 # the Quest 3; verify before using
$package = "com.intentionalstudio.goliath"
$activity= "$package/com.unity3d.player.UnityPlayerGameActivity"
$apk     = "unity\Builds\Goliath.apk"       # set to the current build before running
```

## 1. Connect

USB first. Wake and unlock the headset; accept "Allow USB debugging" if prompted.

```powershell
& $adb devices -l
```

Proceed only when the Quest reports `device`. For `unauthorized`, accept the headset prompt.
**Always use `-s $device`** — a Pixel phone also connects to this workstation.

Wi-Fi alternative (same network, start from authorized USB):

```powershell
& $adb -s $device shell ip route
& $adb -s $device tcpip 5555
$endpoint = "CURRENT_HEADSET_IP:5555"        # read it from the route output; never assume the old IP
& $adb connect $endpoint; & $adb devices -l
```

Headset sleep/reboot can drop wireless access; reconnect USB and re-enable if the port closes.

## 2. Install (clean, every time)

A replacement install over an old build caused scene corruption on Kiln; GOLIATH inherits the rule:
**transfer first, uninstall, then install.** Stop on any failure.

```powershell
$remote = "/data/local/tmp/goliath-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds()).apk"
& $adb -s $device push $apk $remote
& $adb -s $device uninstall $package
& $adb -s $device shell pm install -i com.android.shell $remote
```

If Meta's store installer auto-restores a build between uninstall and install:

```powershell
& $adb -s $device shell am force-stop com.oculus.ocms
& $adb -s $device uninstall $package
& $adb -s $device shell pm install -i com.android.shell $remote
```

Never permanently disable the Meta installer.

## 3. Verify and launch

```powershell
& $adb -s $device shell dumpsys package $package | Select-String "versionCode|versionName"
& $adb -s $device shell am start -n $activity
$pid = (& $adb -s $device shell pidof $package).Trim()
if ($pid) { & $adb -s $device logcat -d --pid=$pid -s Unity }
```

Expect the correct versionCode and clean Unity logs — no `corrupted`, `SIGTRAP`, or managed
exceptions. Keep the headset worn while confirming actual gameplay. Clean up:

```powershell
& $adb -s $device shell rm $remote
```

If the app is missing from the headset UI: check **Unknown Sources**, Developer Mode, and the active
profile — a per-profile install is not visible to another.

## Notes carried over from Kiln

- USB/Wi-Fi sideloading grants no Meta account entitlement and no avatar-service access. GOLIATH uses
  neither; the App ID field in the Meta XR SDK stays empty for local development builds.
- Uninstall removes local app data — nothing on GOLIATH persists yet, so nothing to preserve.
- Two adb servers exist on this workstation (Windows and WSL); each holds its own device connections.
  Deploy from the Windows one; the WSL one may see the device at different times.
