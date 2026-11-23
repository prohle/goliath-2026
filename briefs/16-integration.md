# Brief 16 — make it run: the Quest build, assembled

**claude-opus-5.5.** The founder's demand: the VR app up and running in Unity, testable on Quest —
everything else secondary, and the 100 real bestiary creatures must be what spawns. The Unity project
exists at `My project/` (Unity 6 MR template, OpenXR + Meta already in). Get it to Play.

## 1. The manifest (file edit, Unity resolves on focus)

`My project/Packages/manifest.json` gains:

- `"com.meta.xr.sdk.core": "209.0.0"` (the OVR layer: OVRManager, OVRPassthroughLayer, OVRHand —
  the scripts import these; the project's `com.unity.xr.meta-openxr` 2.6.1 stays)
- `"com.unity.cloud.gltfast": "8.5.0"` or the latest 8.x that resolves (glb import)

## 2. Copy the game into the project

- `unity/Assets/Scripts/*.cs` (8 files) → `My project/Assets/Scripts/`
- `unity/Assets/Editor/GoliathAssembly.cs` → `My project/Assets/Editor/`
- `unity/Assets/Art/*.glb` (9 bodies) + `unity/Assets/Art/Creatures/0*.glb` (the 10 Drowned)
  → `My project/Assets/Art/` (same structure)
- `data/bestiary.json` → `My project/Assets/StreamingAssets/bestiary.json` (TextAsset load)

## 3. Wire the bestiary — the founder's "real 100 appearances"

The current C# spawns from the old 9-body registry. Replace the spawn source with
`data/bestiary.json`:

- `Bestiary.cs` (new): loads the JSON from StreamingAssets, holds the 100 records.
- `GhostFactory.cs` extended: per record, pick the model by **archetype → base body glb** mapping
  (you built 15 base families in the parts map; map each of the 31 archetypes to its family's
  closest base glb — a lookup table you write), tint `M_Ghost` by the record's palette body colour
  (material instancing or `MaterialPropertyBlock` — cheap per-ghost, no 100 materials), emissive by
  the palette, scale by `size`, set `hp` and `speed` from the record.
- `WaveManager.cs`: spawn in **bestiary order** — wave n draws creatures n..n+? cycling ids 1-100
  so the founder sees all kinds, not 100 of the same. Seeded like the web build (mulberry32).
- The crawler stays: its 12% spawn rule unchanged.
- Missing glbs (ids 11-100 are being built in parallel by another session — they land in
  `unity/Assets/Art/Creatures/`): for any id whose glb is not yet there, spawn its base body with
  palette and stats anyway — the game never blocks on missing art. A later copy pass brings the
  90 glbs into the project; write that copy as a documented one-liner in the README fast path
  (`cp -r unity/Assets/Art/Creatures "My project/Assets/Art/"` style, Windows-friendly).

## 4. The assembly script

`GoliathAssembly.cs` was written against the old layout; reconcile it with `My project/` (the XR
plug-in may already be the OpenXR+Meta route from the MR template — if the project's XR is OpenXR with
Meta features rather than the Oculus provider, adapt the script to configure whichever path exists;
the game scripts only touch OVR components, which work over either). Keep the two menu items:
**GOLIATH → Assemble Everything** and **GOLIATH → Verify**. Verify must now also check: bestiary
loaded (100 records), Meta SDK present, glTFast present.

## 5. Report for the founder — the exact clicks

From "Unity is open on My project" to "I am playing on the Quest", numbered, no gaps, including the
package resolve wait and the MCP wizard (Window → MCP for Unity → Done). State which Unity
registration the OVR prefabs come from. You cannot run the editor; the founder does — so the
click-list IS the deliverable that proves this task.

## Acceptance

- The manifest edits and file copies are on disk.
- `npm run check`-equivalent: a plain C# syntax pass over every .cs now in `My project/Assets/`
  (brace/using sanity — state the tool you used).
- The README fast path is updated with the real click-list and the glb copy one-liner.

## Report

What changed in each C# file (one line each), the archetype→glb mapping table, the founder's
click-list, and anything the MR template already did that the assembly no longer needs to. Do not
commit; the PM commits and the founder assembles.
