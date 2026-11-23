# Brief 22 — the colour fix: every creature gets its palette on the headset

**claude-opus-5.5.** The CC0 study found it: 1,055 of 1,383 materials carry no vertex colour, so every
creature renders white on the Quest. The founder auto-approved the fix. This is the change that makes
all 100 creatures visible in colour on the headset. It is the highest-value line of code in the repo.

## What to build

### 1. The `@part` decorator change (the fix)

In `blender/parts.py`, the `@part` decorator wraps every part function. After the part's mesh is
built, add:

```python
def part(fn):
    def wrapper(ctx, *args, **kwargs):
        fn(ctx, *args, **kwargs)
        for obj in ctx.new_meshes_since_last_part():   # whatever tracks new meshes
            ensure_vertex_colour(obj, ctx.current_material_tone)
    return wrapper
```

`ensure_vertex_colour(obj, tone)`:
- Creates a `Col` vertex colour layer if the mesh lacks one
- Fills every vertex with the part's material tone (from the bestiary palette)
- Sets **cut edges** (vertices on open boundaries / wound rims) to a contrasting tone
  (darker red for bleeding, bone-yellow for breaks, black for void)

### 2. The crease darkening pass

After all parts are merged (in `build_creatures.py` / `craft_v2.py`), one pass:
- For each vertex, compute ambient occlusion from the surrounding geometry (a simple ray-count AO,
  or cheaper: darken by how many other meshes overlap the vertex's normal direction)
- Multiply the vertex colour by `max(0.4, ao)` — the creases and inner corners go dark automatically
- This is what the Quaternius reference does that makes their characters read as 3D at low poly

### 3. The export confirmation

For each creature glb, check in the export code that:
- The vertex colour layer is named `Col` (Unity reads this by default via URP vertex colours)
- `Ghost.cs` / `GhostFactory.cs` on the Unity side reads the glb's vertex colours into the material
  (the URP Lit shader needs a vertex-colour multiply node or the mesh's `colors32` array — write the
  C# line that does this, or confirm `M_Ghost` already handles it)
- One test creature exported and inspected in code: vertex colour count > 0, RGB values match the
  bestiary palette

## 4. Rebuild all 100

Run `build_creatures.py` for all 100 (the existing build). With the decorator fix, every creature
should now carry its palette. Export all 100 glbs. Render `ALL-COLOURED.png` — a contact sheet where
every creature has its actual bestiary colour visible.

## Acceptance

```
"...blender.exe" -b --python blender/build_creatures.py
```

All 100 creatures export with vertex colours. A spot-check in code confirms: creature #17 (Rotten
Piet) has blue-grey, yellow-bone and black in its vertex colour array — not uniform white.

`ALL-COLOURED.png` at the repo root. 100 glbs re-exported.

## Rules

- This is the parts library's fix — do not touch the Unity C# unless the vertex colour path needs a
  bridge. Say what you changed if you do.
- The three craft-v2 creatures already have vertex colours — they are the reference for what "good"
  looks like. Compare them against the remaining 97.
- The bestiary's palettes are in `data/bestiary.json` — use them, do not invent new ones.

## Report

The number of creatures before vs after the fix that have vertex colours, one creature's RGB sample,
and whether the Unity side needed a C# change. Do not commit.
