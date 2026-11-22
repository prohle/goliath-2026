# Brief 10 — the 100 ghosts, rendered: the Blender art pass

Implement task **3.0**. **claude-opus-5.5** — the founder wants high-end, professional creature art,
and they want to SEE the 100 registry variants tonight. This is that task.

**Blender is confirmed working headless from this shell:**
`"/mnt/c/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --python <script>` from the repo
cwd (Windows exe, run from the repo directory so relative paths resolve). Verified: 5.3.0 answers.

## 1. Shared data first

Convert `web/src/registry.ts` (frozen, 100 variants) to `data/registry.json` — a committed, shared
data file (Node 24 runs TypeScript directly). The Blender script reads the JSON. From here,
`data/registry.json` is the one source of truth for ghosts in Blender and Unity; the web build is dead
per the founder's order.

## 2. The 8 bodies, modelled with craft

`blender/build_bodies.py` — procedural Python, no assets, but **no lazy primitives either**. For each
silhouette, build with real modelling operations (subdivision + smooth shading, slight asymmetry,
scaled proportions) so each reads as a *character*:

| body | the read |
|---|---|
| hood | a deep cowl hiding the face, cloth-like folds (subdivided cone, creased), shoulders below |
| blob | a melting teardrop, bottom-heavy, surface tension wobble, no face |
| skull | a proper skull: cranium + carved eye sockets + jaw, glowing pits inside the sockets |
| tall | a stretched hood, 1.5x height, thin neck, looming |
| squat | a squashed dome, wide, ground-hugging, smug |
| spindly | thin limbs, long fingers, hunched — barely holding itself together |
| crowned | a regal hood with a small sharp crown, chest puffed |
| horned | a hood with two curved horns, aggressive lean |

Eyes: two emissive spheres (or pits for skull). Each body ~1,500-4,000 triangles — this is the
high-end pass; the 200-triangle era is over.

## 3. The contact sheet (the deliverable the founder judges)

`blender/render_sheet.py` — one scene, one render:

- 100 ghosts in a **10x10 grid**, each built from its registry variant: body template, scaled by
  `size`, material from `hue`/`emissive`/`opacity` (emissive as actual Blender emission; opacity as
  transparency — use a Principled BSDF).
- Each ghost **named**: a small text label under or above it (the two-word name). All 100 labels.
- Camera: a 3/4 hero angle covering the grid; dark studio background; two soft area lights + a rim;
  depth of field OFF (every ghost must be crisp).
- Render to `tools/out/ghost-sheet.png`, **3000x3000 or larger**, PNG. Expect minutes of render time;
  use EEVEE (fast) not Cycles, but say which you chose and why.
- The 5 hp-5 mini-bosses (Grave Gus, Bone Baron, Banshee Bill, Mummy Moose, Gravy Sheryl) sit in
  the centre cells, slightly rotated toward camera, 20% larger label.

## 4. The glTF bridge

Export each of the 8 body templates as `unity/Assets/Art/<body>.glb` (selected objects only, Y-up,
meters, named materials). Unity reads these next.

## Acceptance

```
node web/scripts/export-registry.mjs   # or however you emit the JSON
"/mnt/c/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --python blender/build_bodies.py
"/mnt/c/Program Files/Blender Foundation/Blender 5.3/blender.exe" -b --python blender/render_sheet.py
```

All exit 0; `tools/out/ghost-sheet.png` exists and is > 2 MB; 8 `.glb` files exist under
`unity/Assets/Art/`; the sheet contains 100 ghosts (spot-check by object count in the scene, since
you cannot see the render).

## Report

The render time, the engine choice, the triangle count per body, and anything a body template cost
you in craft (e.g., "the skull's sockets needed a boolean; here is what it does at close range").
The PM and the founder judge the PNG. Do not commit.
