# Brief 14 — make it gross, then build them all

**claude-opus-5.5.** The founder said "all" — all 100 creatures, all themes. You flagged the blocker
yourself: the Drowned read as clay mannequins. That gets fixed first, verified on the Drowned, and
then the remaining 90 are built with the fixed look. Sequence matters; do not skip stage 1.

## Stage 1 — the gross pass (the make-or-break)

You cannot see renders; the founder can. So make the changes that unambiguously increase grossness,
then re-render `DROWNED.png` for judgement. Everything here applies to the shared look, so all 100
inherit it:

1. **Skin.** No smooth surfaces anywhere: per-creature displacement (a musgrave/noise bump, scaled by
   the bestiary's condition — drowned = puffy and bloated, burned = cracked and charred, starved =
   tight over bone). Skin gets subsurface-ish warmth or decay mottling per palette; not one flat tone.
2. **Darkness.** The overall value drops hard: darker palettes, deeper shadows, less ambient. These
   are dead things at night. The current render is bright enough to be a showroom.
3. **Lighting.** One hard key from above-side (moonlight), a cold weak fill, strong rim. Caustic or
   noise gobo on the key if cheap. The backdrop is near-black, with fog.
4. **Eyes.** Every creature's eyes sink: dark sockets with a pin of emissive. The eyes must be the
   brightest thing in the frame.
5. **Wet.** Blood and fluids get gloss (roughness ~0.15); the Drowned specifically get wet skin
   (roughness ~0.3) with specular only where light hits.
6. **Knotty Joss** is 263k triangles — decimate the net to under 15k. This is a Quest; say the new count.

Re-render `DROWNED.png` (same framing) and **stop**. Report; the PM shows the founder; do not build
stage 2 in this session unless the PM has already said go on the re-render — one pass, report, stop.

## Stage 2 — the other 90 (run only after the founder approves the re-render)

- Build ids 11-100 through the parts library, in theme order: The Hanged, The Plague-Dead, The
  Dismembered, The Buried Alive, The Burned, The Starved, The Anatomised, The Frozen, The Grand Dead.
- Each theme renders to `tools/out/theme-NN-<name>.png` (ids on plaques as before) and copies to the
  repo root as `<THEME>.png`.
- Parts still missing get built as you reach them; the parts map is the contract, zero unmapped at
  the end.
- Export every creature to `unity/Assets/Art/Creatures/<id>.glb`, each under 20k triangles.
- A final all-100 contact sheet at 4000px, `ALL-CREATURES.png` at the repo root.
- `scripts/check-parts.mjs` must still exit 0; add a triangle-budget check to it.

## Acceptance

Stage 1: the two Blender scripts exit 0 (Linux 4.5 route is accepted if Windows interop is still
broken — state which engine ran), `DROWNED.png` updated at the root.
Stage 2: nine theme PNGs + `ALL-CREATURES.png` at the root; 100 `.glb` exports; checks exit 0.

## Report

Stage 1: what you changed, and your honest prediction of whether it now reads as dead things at
night. Then stop for the founder's judgement.
