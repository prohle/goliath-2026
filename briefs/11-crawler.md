# Brief 11 — the crawler: the ninth body

Implement task **3.5, part 1: the crawler**, per the founder's description — *"half body crawling on
the ground like a zombie."* **claude-opus-5.5.** Blender first, Unity second. The founder judges
visually; every deliverable here renders.

## 1. The registry rebalance (the unfreeze, authorised)

- `web/src/registry.ts` remains the authored source; `data/registry.json` is the compiled source of
  truth for Blender and Unity. Add `crawler` as the ninth body and rebalance to roughly 11 entries
  per body across the 100 (11x8 + 12 = 100; give the extra to `crawler` and `skull`).
- Crawler variants: hp 2, speed 0.7 or below (they are slow), size 0.7-1.1, and no `arrow` or
  `fireball` ability (they cannot hold a bow; give them `march`, `fast-dodge`, `splitter`, `bomber`,
  `healer` only).
- Update the registry coverage test to nine bodies and rerun the export so `data/registry.json`
  matches. This is a PM-reviewed unfreeze, noted in the file header.

## 2. The body in Blender (`blender/ghost_bodies.py`)

The crawler is **a half torso with no legs** — the character reads from the drag cycle:

- Torso: the hooded capsule cut at ~55% height, ragged at the cut (torn cloth rim, a few hanging
  strips), spine slightly arched.
- Two arms, long, reaching forward — the whole silhouette leans into a crawl.
- The face: still the glowing eye pits, but tipped up at the camera as it pulls itself along.
- One modelling flourish of your choosing that sells "zombie crawl" (a trailing foot stump, a
  dragging hand claw, a hunched asymmetric shoulder) — you have the craft licence; spend it.
- ~2,000-3,500 triangles, consistent with the other bodies.

## 3. The poses and the preview (what the founder judges)

- `blender/render_sheet.py` gains the crawler in the grid: with 100 variants at 9 bodies the sheet
  re-renders with crawlers in their cells.
- **Also render `tools/out/crawler-preview.png`**: the crawler alone, large, in the mid-drag pose
  (arms planted, body pulled forward), on the same dark studio backdrop as the body preview. This is
  the picture the founder asked for — half body, on the ground, mid-crawl.
- A second frame in the same preview is optional: the reach pose. Two images side by side in one
  render if it is easy; otherwise one.

## 4. The glTF and the Unity side

- Export `unity/Assets/Art/crawler.glb` alongside the other eight.
- `unity/Assets/Scripts/Ghost.cs` gains a `crawler` animation branch: the two-beat cycle (arms reach
  and plant, body pulls; ~0.9 s) driven procedurally on the imported rig-less mesh — pivot the torso
  on the planted hands and slide forward on the pull beat. Keep it in the same style as the existing
  walk code; no rig, no Mecanim, pure transforms.
- `WaveManager`/`GhostFactory`: crawlers spawn from the front edge only, half the walk speed, and the
  reach distance is shorter (they are already low).

## Acceptance

```
npm run check                                   # registry: 9 bodies, coverage, crawler constraints
"...blender.exe" -b --python blender/build_bodies.py
"...blender.exe" -b --python blender/render_sheet.py
```

All exit 0; `crawler.glb` exists; `crawler-preview.png` and the re-rendered `ghost-sheet.png` exist.

## Report

The registry diff (how many entries moved to crawler), the flourish you chose, the two-beat cycle's
transform plan in Unity, and anything about the cut-torso rim that cost you time. The PM and the
founder judge the preview. Do not commit.
