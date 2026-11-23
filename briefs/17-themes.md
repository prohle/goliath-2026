# Brief 17 — build the other 90: the nine themes

**claude-opus-5.5.** The founder's words: "we need real 100 appearances of all kinds." Ten exist
(The Drowned). You build the remaining ninety — ids 11-100, nine themes — with the parts library and
base families already committed (`blender/parts.py`, `blender/build_creatures.py`, the map in
`design/parts-map.md`). The bestiary is the contract: `data/bestiary.json`.

## The look fixes first (the founder rejected "clay mannequins")

Your own gross-pass diagnosis, now applied as defaults for all 90:

- Cut the fog volume's density ~10x (or delete the fog box; the moon and rims must not light it).
- The eye pins 2-3x larger — the eyes must be the brightest thing in every frame.
- The darker palette handling, rougher skin displacement and moodier key light from the gross pass
  stay on. Apply them to the ten Drowned in the same run so all 100 match.

## Build order (the sheet the founder judges theme by theme)

Ids 11-20 **The Hanged** → 21-30 **The Plague-Dead** → 31-40 **The Dismembered** → 41-50
**The Buried Alive** → 51-60 **The Burned** → 61-70 **The Starved** → 71-80 **The Anatomised** →
81-90 **The Frozen** → 91-100 **The Grand Dead** (the five bosses 091-095 take the extra craft
licence; 096-100 close the book — #100, The Last Giant, is the game's story in one creature: tiny
arrows in his back, siege ladders, the missing index finger).

Each theme: build its ten from their bestiary records (features via the parts library, palette,
size), render `tools/out/theme-NN-<name>.png` (labelled plaques as before) and copy it to the repo
root as `<THEME>.png`, and export `unity/Assets/Art/Creatures/<id>.glb` — **every glb under 20,000
triangles** (decimate the heavy ones; say every count you changed).

Then the whole book: `ALL-CREATURES.png` at the repo root, 4000px, all 100 with ids.

## Rules

- Zero unmapped tokens at the end (`node scripts/check-parts.mjs` exits 0) — extend the check to
  assert 100 exported glbs exist and each is under 20k triangles (read the counts; you cannot see).
- No creature is a colour-swap of another; the bestiary's features are geometry, not tint.
- Render budget: if a theme render exceeds ~10 minutes, drop resolution before dropping quality and
  say so.
- A second session is editing `My project/` — do not touch it; your lane is `blender/`,
  `unity/Assets/Art/Creatures/`, `tools/out/` and the repo-root PNGs.

## Acceptance

All ten theme PNGs + `ALL-CREATURES.png` at the repo root; 100 `.glb` files in
`unity/Assets/Art/Creatures/`; the extended check exits 0; the ten Drowned re-rendered to match.

## Report

Per theme: one line (render minutes, glb triangle range, the creature you are proudest of). Then the
final counts and the five boss names rendered. The founder judges every PNG. Do not commit.
