# Brief 18 — the build method: batch assembly, batch APK, one command to the headset

**claude-opus-5.5.** Add to `unity/Assets/Editor/GoliathAssembly.cs` (and mirror to
`My project/Assets/Editor/` if brief 16 has landed it there — put it wherever the project actually
reads it; say which): three static methods that make the whole pipeline scriptable, because the
founder wants the game on the headset with zero manual editor steps:

## 1. `GoliathAssembly.AssembleFromCommandLine()`

`public static void AssembleFromCommandLine()` — the batch-mode entry. Calls the same steps as the
Assemble Everything menu item, but:
- wrapped so every step logs to `Library/goliath-assembly.log` (a plain text log, one line per step,
  PASS/FAIL);
- no dialogs, no progress bars (`EditorUtility.DisplayDialog` forbidden — batch mode has no UI; any
  dialog hangs the run);
- returns control with `-quit` handled by the caller;
- at the end, writes `Library/goliath-assembly.done` on success so the shell can check completion
  without parsing Unity's output.

## 2. `GoliathAssembly.BuildApkFromCommandLine()`

`public static void BuildApkFromCommandLine()`:
- resolves the scene (`Assets/Scenes/Goliath.unity`);
- `BuildPipeline.BuildPlayer` with `BuildTarget.Android`, `BuildOptions.None`;
- output path from `-buildPath` custom arg if present, else `Builds/goliath.apk` under the project
  root — **this path must match `unity/deploy.ps1`'s `-Apk` parameter**, state the exact path you
  chose in the report;
- logs exit summary to `Library/goliath-build.log` (success, size, duration);
- throws with a clear message on `BuildResult.Failed` so the shell sees a non-zero exit.

## 3. `GoliathAssembly.FullPipeline()`

One method for both: assemble, then build, so one Unity invocation does the lot:
`Unity.exe -batchmode -quit -projectPath "My project" -executeMethod GoliathAssembly.FullPipeline
-logFile goliath-batch.log`.

## 4. `unity/build-and-install.ps1`

A Windows PowerShell script, callable from the repo root, that runs the whole pipeline:

```powershell
param([string]$Device = "2G97C5ZJ2V049W")
$unity = "C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe"
# run batch assembly + build (long; -logFile for the full log)
& $unity -batchmode -quit -projectPath "My project" -executeMethod GoliathAssembly.FullPipeline -logFile goliath-batch.log
# then invoke the existing deploy.ps1 against the produced APK
& "$PSScriptRoot\deploy.ps1" -Apk "<the exact Builds path>" -Device $Device
```

Write it for real, with the error checks the deploy script already has (device state, install retry
with OCMS force-stop). The PM runs it via `powershell.exe` from WSL; every path must be
Windows-style; state any assumption.

## Rules

- No new game code; only the editor script grows.
- Batch mode compiles C# on start — a single compile error kills the run before your method is
  reached, so keep the script's dependencies inside `UnityEditor` + `UnityEngine` + the OVR layer.
- Do not touch `blender/`, `unity/Assets/Art/Creatures/`, or anything brief 17 is writing.
- If brief 16 has not yet copied the scripts into `My project/Assets/`, write the methods into
  `unity/Assets/Editor/GoliathAssembly.cs` and say so; the PM copies it in.

## Acceptance

- The methods and the PowerShell script exist; a plain-text syntax pass over both (state the tool).
- The APK path in the build method matches deploy.ps1's expectation — quote both in the report.

## Report

The exact Unity invocation, the exact ps1 command the PM runs from WSL, the APK path, and any step
that still requires a human (your honest list — ideally empty). Do not commit.
