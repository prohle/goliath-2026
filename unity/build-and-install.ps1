# unity/build-and-install.ps1 - batch assemble + APK build + install on the Quest, no editor clicks.
# From the repo root (Windows PowerShell):  .\unity\build-and-install.ps1
# From WSL:  powershell.exe -ExecutionPolicy Bypass -File unity/build-and-install.ps1
# Steps: device check (fail fast), fetch-ai.ps1 (brief 28 models), Unity batch GoliathAssembly.FullPipeline, output checks, deploy.ps1.
# Close the Unity editor on "My project" first: batch mode refuses a project that is already open.

param(
    [string]$Device = "2G97C5ZJ2V049W",
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe",
    [ValidateSet("1.5b", "0.5b")] [string]$Brain = "1.5b" # brief 28: the local LLM bundled (unity/fetch-ai.ps1)
)

$ErrorActionPreference = "Stop"
$adb = "C:\Users\leyen\AppData\Local\Android\platform-tools\adb.exe" # same as deploy.ps1
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo "My project"
$apk = Join-Path $project "Builds\goliath.apk"          # GoliathAssembly.DefaultApkPath, passed as -buildPath too
$batchLog = Join-Path $repo "goliath-batch.log"
$assemblyLog = Join-Path $project "Library\goliath-assembly.log"
$assemblyDone = Join-Path $project "Library\goliath-assembly.done"
$buildLog = Join-Path $project "Library\goliath-build.log"

if (-not (Test-Path $Unity)) { throw "Unity not found: $Unity (pass -Unity <path to Unity.exe>)" }
if (-not (Test-Path $adb)) { throw "adb not found: $adb" }
if (-not (Test-Path (Join-Path $project "Assets\Editor\GoliathAssembly.cs"))) {
    throw "My project\Assets\Editor\GoliathAssembly.cs missing: copy it from unity\Assets\Editor first."
}
if (Test-Path (Join-Path $project "Temp\UnityLockfile")) {
    try { [IO.File]::Open((Join-Path $project "Temp\UnityLockfile"), 'Open', 'ReadWrite', 'None').Close() }
    catch { throw "Unity has 'My project' open. Close the editor, then run this again." }
}

# Fail before a ten-minute build, not after it. deploy.ps1 checks again.
Write-Host "== device =="

$state = $null
& $adb devices 2>&1 | Out-Null
Start-Sleep 2
try { $state = (& $adb -s $Device get-state 2>&1 | Out-String).Trim() } catch { $state = $null }
if ($state -ne "device") { throw "Quest $Device not in 'device' state (got '$state'). Wake/unlock the headset, accept USB debugging, and ensure Developer Mode is on. If 'unauthorized', accept the prompt inside the headset." }
Write-Host "OK: $Device is in 'device' state."

# Brief 28: the local AI's models and runtimes, by pinned hash (cached; a no-op when they are already in place)
& (Join-Path $PSScriptRoot "fetch-ai.ps1") -Brain $Brain

Write-Host "== Unity batch: assemble + build (several minutes; full log in $batchLog) =="
# Unity.exe is a GUI binary: '&' would return at once, so Start-Process -Wait for the real exit code.
$unityArgs = @(
    "-batchmode", "-quit", "-buildTarget", "Android",
    "-projectPath", "`"$project`"",
    "-executeMethod", "GoliathAssembly.FullPipeline",
    "-buildPath", "`"$apk`"",
    "-logFile", "`"$batchLog`""
)
$started = Get-Date
$proc = Start-Process -FilePath $Unity -ArgumentList $unityArgs -Wait -PassThru -NoNewWindow
$minutes = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)
Write-Host "Unity exited $($proc.ExitCode) after $minutes min."

if (Test-Path $assemblyLog) { Write-Host "== assembly log =="; Get-Content $assemblyLog }
if (Test-Path $buildLog) { Write-Host "== build log =="; Get-Content $buildLog }

if ($proc.ExitCode -ne 0) {
    Write-Host "Last lines of $batchLog :"
    if (Test-Path $batchLog) { Get-Content $batchLog -Tail 40 }
    throw "Unity batch run failed (exit $($proc.ExitCode)). Errors: Select-String -Path '$batchLog' -Pattern 'error|Exception|FAIL'"
}
if (-not (Test-Path $assemblyDone)) { throw "Assembly did not finish: $assemblyDone missing. See $assemblyLog" }
if (-not (Test-Path $apk)) { throw "Build reported success but the APK is missing: $apk. See $buildLog" }
if ((Get-Item $apk).LastWriteTime -lt $started) { throw "APK is older than this run: $apk" }

Write-Host "== deploy =="
& (Join-Path $PSScriptRoot "deploy.ps1") -Apk $apk -Device $Device
Write-Host "build-and-install complete: $apk on $Device."
