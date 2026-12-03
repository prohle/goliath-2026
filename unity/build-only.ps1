# unity/build-only.ps1 - assemble + APK build with no device attached (deploy later: unity/deploy.ps1).
# Same pipeline as build-and-install.ps1 minus the device check and the deploy step.
# From the repo root (Windows PowerShell):  .\unity\build-only.ps1 -Brain 0.5b
# Close the Unity editor on "My project" first: batch mode refuses a project that is already open.
param(
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe",
    [ValidateSet("1.5b", "0.5b")] [string]$Brain = "1.5b" # brief 28: the local LLM bundled (unity/fetch-ai.ps1)
)

$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo "My project"
$apk = Join-Path $project "Builds\goliath.apk"          # GoliathAssembly.DefaultApkPath, passed as -buildPath too
$batchLog = Join-Path $repo "goliath-batch.log"
$assemblyDone = Join-Path $project "Library\goliath-assembly.done"

if (-not (Test-Path $Unity)) { throw "Unity not found: $Unity (pass -Unity <path to Unity.exe>)" }
if (-not (Test-Path (Join-Path $project "Assets\Editor\GoliathAssembly.cs"))) {
    throw "My project\Assets\Editor\GoliathAssembly.cs missing: copy it from unity\Assets\Editor first."
}
if (Test-Path (Join-Path $project "Temp\UnityLockfile")) {
    try { [IO.File]::Open((Join-Path $project "Temp\UnityLockfile"), 'Open', 'ReadWrite', 'None').Close() }
    catch { throw "Unity has 'My project' open. Close the editor, then run this again." }
}

# Brief 28: the local AI's models and runtimes, by pinned hash (cached; a no-op when they are already in place)
& (Join-Path $PSScriptRoot "fetch-ai.ps1") -Brain $Brain

Write-Host "== Unity batch: assemble + build (several minutes; full log in $batchLog) =="
$unityArgs = @(
    "-batchmode", "-quit", "-buildTarget", "Android",
    "-projectPath", "`"$project`"",
    "-executeMethod", "GoliathAssembly.FullPipeline",
    "-buildPath", "`"$apk`"",
    "-logFile", "`"$batchLog`""
)
$started = Get-Date
# Not Start-Process -Wait: when stdout is redirected, WaitForExit hangs on the OpenJDK/Gradle daemon
# that outlives Unity and inherited our handles (brief 70's build hung this way on 2 Dec 2026).
# Poll HasExited instead, then release any daemon started during this run.
$proc = Start-Process -FilePath $Unity -ArgumentList $unityArgs -PassThru -NoNewWindow
while (-not $proc.HasExited) { Start-Sleep -Seconds 5; $proc.Refresh() }
Get-Process java -ErrorAction SilentlyContinue | Where-Object { $_.StartTime -ge $started } |
    Stop-Process -Force -ErrorAction SilentlyContinue
$minutes = [math]::Round(((Get-Date) - $started).TotalMinutes, 1)
$code = $proc.ExitCode
# ExitCode can come back null even after a clean batch exit (handle lost during the poll): trust the APK checks
if ($null -eq $code) { Write-Host "ExitCode unread after the batch exit; trusting the APK freshness checks."; $code = 0 }
Write-Host "Unity exited $code after $minutes min."

if ($code -ne 0) {
    if (Test-Path $batchLog) { Get-Content $batchLog -Tail 40 }
    throw "Unity batch run failed (exit $code). Errors: Select-String -Path '$batchLog' -Pattern 'error|Exception|FAIL'"
}
if (-not (Test-Path $assemblyDone)) { throw "Assembly did not finish: $assemblyDone missing." }
if (-not (Test-Path $apk)) { throw "Build reported success but the APK is missing: $apk" }
if ((Get-Item $apk).LastWriteTime -lt $started) { throw "APK is older than this run: $apk" }
Write-Host "build-only complete: $apk (deploy with unity\deploy.ps1 -Apk `"$apk`" -Device 2G97C5ZJ2V049W)"
