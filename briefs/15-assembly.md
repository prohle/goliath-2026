# Brief 15 — the assembly script: the recipe becomes one menu click

**claude-opus-5.5.** The founder has Unity open. Batch mode is out (project lock), so the assembly
recipe (`unity/README-ASSEMBLY.md`, steps 2-6) becomes an **editor script** that does everything
programmatically inside the open editor. The founder clicks one menu item.

## Your reference implementation (read-only, on disk)

`/mnt/c/Users/leyen/projects/prize-hunter/meta-vr-2026/unity` — the founder's Kiln Quest project,
same Unity 6, same Meta SDK. Read its:

- `Packages/manifest.json` — the pinned versions to mirror: `com.meta.xr.sdk.core 209.0.0`,
  `com.unity.xr.management 4.6.1`, `com.unity.xr.openxr 1.19.0` (add glTFast
  `com.unity.cloud.gltfast` for the creatures; do not add avatars/platform — GOLIATH needs neither).
- `ProjectSettings/*.asset` — the Android player settings that made Kiln run on the Quest: mirror the
  graphics API, scripting backend, target architectures, API levels, colour space.
- Its OVR usage — how the OVRCameraRig and OVRHand were configured and referenced. Do not copy Kiln's
  game code; copy its **configuration**.

**Never write to the meta-vr-2026 repo.** Read only.

## Deliverable 1: `unity/Packages/manifest.json`

GOLIATH's manifest, written directly (it is a text file): the URP template's defaults + the pins
above + glTFast. The editor resolves it on next refresh; if Unity is already open, the script prompts
the founder to let it refresh.

## Deliverable 2: `unity/Assets/Editor/GoliathAssembly.cs`

One static class, one menu item: **GOLIATH → Assemble Everything**. Sequential, with a progress bar,
each step logged to the console, wrapped in try/catch so one failure says exactly which step and why.
It performs, in order (recipe step numbers in brackets):

1. [2] Switch build target to Android (`EditorUserBuildSettings.SwitchActiveBuildTarget`), then set
   Player Settings: Vulkan only, IL2CPP, ARM64 only, minimum API 29, linear colour space — mirror
   Kiln's values verbatim.
2. [3] XR Plug-in Management: enable the Oculus provider for Android, Quest 3 target, Multiview —
   via the settings APIs or direct settings-asset writes, whichever matches Kiln's.
3. [4] URP: find the active Android quality level's render pipeline asset and renderer; HDR off,
   MSAA 4x, opaque/depth off, post-processing off on the renderer.
4. [3.4] TextMeshPro essentials: import via the TMP API if reachable; if not, log "run
   Window → TextMeshPro → Import once" as the one manual fallback.
5. [5] Materials: create `Assets/Materials/M_Ghost` (URP/Lit, transparent alpha, front face,
   emission on) and `M_Unlit` (URP/Unlit, transparent alpha, both faces). The scripts set all colours.
6. [6] The scene: new scene (URP basic), delete Main Camera and any Global Volume, keep the
   directional light. Instantiate the **OVRCameraRig** prefab (find it under the Meta SDK's prefab
   GUIDs via `AssetDatabase` — never a hardcoded path), position at origin, and configure per the
   recipe: OVRManager (Floor Level, Hands Only, High frequency, Passthrough Required),
   **OVRPassthroughLayer** (Reconstructed, Underlay, opacity 1) added to it. Add both
   **OVRHandPrefab**s under Left/RightHandAnchor with correct Hand/Skeleton/Mesh types. The camera's
   background to solid black with alpha 0, post-processing off. Then the `Game` object at origin with
   all six scripts (`FlickRecognizer`, `FlickSweep`, `GhostFactory`, `WaveManager`, `KillJuice`,
   `GameManager`), wiring exactly two references: GhostFactory's ghost material → M_Ghost, unlit
   material → M_Unlit. Save as `Assets/Scenes/Goliath.unity`, set it as the only scene in the build.
7. Report to the console: a checklist of everything done, and anything left manual (the Meta Project
   Setup Tool's **Fix All** — invoke it via reflection if its API is reachable from the Kiln
   reference; otherwise log it as the one click left).

Also add a second menu item: **GOLIATH → Verify** — re-checks every step (platform, player settings,
scene objects, materials wired) and logs pass/fail per line. The founder runs it after assembly and
before Play.

## Deliverable 3: a short "fast path" section at the top of README-ASSEMBLY.md

Three steps only: (1) if the project shell does not exist — Hub → New project → URP → create
`goliath-quest-tmp` outside the repo, copy `Assets/`, `Packages/`, `ProjectSettings/` into `unity/`,
add `unity/` to Hub, open it; (2) wait for the package resolve (compile errors about OVRHand/TMPro
before it finishes are expected); (3) menu **GOLIATH → Assemble Everything**, then **GOLIATH →
Verify**, then Play. The old long recipe stays below as the manual reference.

## Rules

- Everything compiles against Unity 6 + Meta SDK 209.0.0 — cross-check every API name against the
  Kiln project's actual usage on disk, not memory.
- No hardcoded GUIDs anywhere; find prefabs via `AssetDatabase.FindAssets` at runtime.
- The scripts the assembly wires are the committed eight — read them for the exact field names
  (`ghostMaterial`, `unlitMaterial`, `crawlerModel`).
- Do not touch `unity/Assets/Scripts/` game code. The editor script is new code in
  `Assets/Editor/`.

## Acceptance

```
npx tsc --noEmit   # or your C# equivalent: a syntax pass over the editor script
```

The editor script parses cleanly (a plain-text syntax check is fine — state what you checked), the
manifest matches the pins, and the fast-path README section is written.

## Report

The assembly steps your script performs in one line each, the two to three things left manual,
any API you could not confirm against Kiln's project (name them), and the exact clicks the founder
does from "Unity open" to "Play". Do not commit; the PM commits so the founder can pull immediately.
