# Brief 13 — the parts library, and The Drowned

Implement task **3.7, stage 1.** **claude-opus-5.5.** The founder approved the book ("do it"). Now the
book becomes geometry.

## 1. The parts taxonomy

Read `data/bestiary.json` — 100 creatures, 503 feature tokens. Decompose the tokens into a **reusable
parts library**: every token is built from one or more part functions, and the same part serves many
creatures with different parameters. Write the taxonomy to `design/parts-map.md` as a table:

```
token                              -> part(s) and parameters
"3_protruding_ribs"               -> exposed_ribs(count=3)
"missing_4th_rib_weeping_black"    -> missing_rib(index=4) + weeping_wound(fluid=#111111)
"skull_with_kelp"                  -> skull_base + overgrowth(kind=kelp, density=high)
```

Target: **150-200 part functions**, parameterised, covering all 503 tokens with zero unmapped tokens.
Any token that cannot be built as geometry or material gets redesigned in the map (never silently
dropped — list every change in the report).

Part families you will need (expect more): `exposed_bone`, `missing_part`, `wound` (crater, weeping,
bleeding), `overgrowth` (kelp, moss, fungus), `drip_system`, `stain`, `extra_part` (third arm, second
head), `deform` (caved chest, twisted spine, melted), `cloth_damage`, `fluid` (blood, bile, black
weep), `eye_variant`, `mouth_variant`, `prosthetic` (arrow, hook, splinter).

## 2. `blender/parts.py` — the library

Every part is a Python function: takes the target object, applies geometry (boolean, extrusion, added
meshes, deformation) and material (the creature's palette from the JSON), returns. Blender 5.3
headless, same invocation as before. No external assets; primitives, subdivision and booleans are your
clay. Each part function is documented with the tokens it serves.

## 3. `blender/build_creatures.py` — the assembler

- Base bodies: the 31 archetypes reduce to **base families** (hooded, skeletal, civilian figure, split,
  animal...). Build ~12-18 base meshes; every archetype maps to one base with proportions.
- Per creature: base by archetype → apply its feature parts → apply its palette → set size.
- The five bosses (091-095) may take extra craft licence; they are judged hardest.

## 4. This turn's build: **The Drowned** (ids 1-10)

Render `tools/out/theme-01-drowned.png`: the ten Drowned, large, labelled with names, dark studio
backdrop, water caustic lighting if cheap (EEVEE, one scene). Copy to the repo root as
`DROWNED.png` — the founder opens it from there.

A parts-coverage check (`scripts/check-parts.mjs`): every feature token of the 100 maps to part
functions in the taxonomy; the Drowned's tokens all exist in `parts.py`. Exit 0.

## Acceptance

```
node scripts/check-parts.mjs
"...blender.exe" -b --python blender/build_creatures.py   (builds all 100; the 90 unbuilt themes may
                                                          stub or skip - say which)
"...blender.exe" -b --python blender/render_drowned.py
```

Both exit 0; `DROWNED.png` exists at the repo root, > 3 MB, ten named creatures.

## Report

The parts count, the unmapped-token count (must be 0), any tokens you redesigned, the base-family
count, and which of the ten Drowned you are most proud of. The founder judges the render; the PM
judges the coverage. Do not commit.
