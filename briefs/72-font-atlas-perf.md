# Brief 72 — the font broke the frame rate (1.9 fps), persisted atlas fix

Date: 2 Dec 2026, ~20:20 EST. Status: code done, UNVERIFIED on device until redeploy + playtest.

## Why

The founder, 2 Dec 2026 (~20:17 EST), on the brief-71 build: "the game is not stable and not smooth
not 90hz frame rate and it shakes a lot."

## Evidence (from the live device, logcat)

- `[GOLIATH fps]`: **1.9 fps**, mean frame 518 ms, ovr app gpu ~494 ms with **gpu util 1 %**,
  compositor dropped ~193 frames, at 2100×2200 eye scale — GPU idle but frames enormous: CPU/render-
  thread exception churn, not rendering.
- 44 × `NullReferenceException` at `TMPro.TextMeshPro.LoadFontAsset()` from `KillJuice.MakeText` ←
  `GhostGear.AddButton` ← `GhostGear.Build()` ← `GhostGear.Update()` — the gear rebuilds and throws
  **every frame**.
- 44 × `ArgumentNullException` in `TMP_Text.CreateMaterialInstance` from `GhostGear.OnTop` — the font
  asset's material is also missing.

## Root cause

Brief 70's `TMP_FontAsset.CreateFontAsset(font)` + `AssetDatabase.CreateAsset(sdf, …)` saved the font
asset but left its **atlas texture and material transient** — never added to the asset file. The batch
log's shutdown `MissingReferenceException: m_AtlasTextures of TMP_FontAsset doesn't exist anymore`
(brief 70/71, dismissed as benign) was the tell: after import the serialized font asset has no atlas
and no material, so every TMP text in the game throws at Awake. `GhostGear.Update` retries `Build()`
every frame, so the exception loop ran forever: 1.9 fps, and at 1.9 fps timewarp judder reads as
"shakes a lot".

## What changed (`Assets/Editor/GoliathAssembly.cs`, `CreepyFont()`)

- A persisted `RubikGlitch SDF.asset` whose `material` or `atlasTextures[0]` did not survive is
  **deleted and rebuilt** (the old guard "asset exists → skip" kept the broken one forever).
- The font asset is created with the full overload
  `CreateFontAsset(font, 90, 9, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true)`
  so the atlas texture and material exist up front (dynamic population: each glyph rasterises once
  from the bundled source font, cached — no per-frame rebuild at runtime).
- The atlas texture(s) and material are **persisted into the font asset file** with
  `AssetDatabase.AddObjectToAsset` (named "RubikGlitch Atlas" / "RubikGlitch Material"), then
  `SaveAssets` + `ImportAsset`.

No game-code changes: with the font asset whole, `TextMeshPro.LoadFontAsset` succeeds, the gear
builds once, and the exception loop is gone.

## Verification plan

1. Build: `compile-check.ps1` + `unity/build-only.ps1 -Brain 0.5b` (UPM env exports set).
2. Deploy to 2G97C5ZJ2V049W, launch, then read `[GOLIATH fps]` from logcat: expect ~90 fps mean
   ~11 ms, no NullReferenceException/ArgumentNullException lines, the gear building once.
3. Founder playtest: smooth 90 Hz, no shake, and the gear opens cleanly.

Housekeeping learned this session (also patched): `Start-Process -Wait` hangs when stdout is
redirected and the OpenJDK/Gradle daemon outlives Unity — both build scripts now poll `HasExited`
and release the daemon; `build-only.ps1` trusts the APK freshness checks when `ExitCode` reads null
after a clean batch exit.
