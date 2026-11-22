# Brief 04 — the horde arrives

Implement task **2.1** only. One ghost is a demo; a horde is a game.

## What to build

### Waves

- `src/waves.ts` — `wave n = 6 + 2n ghosts, spawning over n seconds, each wave's ghosts 4% faster`
  (per the design constants). No wave banner; the counter in the corner is enough.
- A wave ends when every ghost of that wave is dead; a 2-second pause; the next wave spawns. Endless.
- Spawn points: the screen edges — ghosts enter from random points along the left, right and bottom
  edges (never the top; the player looks down at the field, the horde comes from the world).
- March: each ghost walks toward the camera position with per-ghost drift (a slow sinusoid, phase
  random, amplitude ~0.15 world units) so the horde reads as a crowd, not a conga line.

### Performance

- 100 ghosts at 60 fps on a mid-range laptop. InstancedMesh or shared geometry per the three.js
  idiom; one draw call for the horde if you can, and say so either way.
- The flick's capsule sweep must still be O(stroke) against all live ghosts — a spatial hash or a
  simple distance pre-filter is fine; do not iterate 100 ghosts in JS per pointermove without one.

### Lives pressure (stub for 2.2)

- A ghost that reaches `GHOST_REACH_DIST` from the camera now **stops and idles** (bob only), it does
  not yet cost a life — 2.2 wires that. Print how many are idling at any moment in the corner HUD
  (temporary, 2.2 removes it).

## Acceptance

```
npm run check
```

Exits 0, gaining: a wave-composition test (wave 5 spawns 16 ghosts over 5 s), a spawn-edge test
(no spawn point on the top edge), a drift test (two ghosts with the same target are not at the same
position), and a perf-shape test (the sweep does not scan more than K ghosts when a spatial hash
would skip them — assert the data structure exists and is used).

`npm run dev`: waves arrive, ghosts march, flicks kill through a crowd.

## Report

The wave-1 to wave-5 composition, the fps you measure headlessly or estimate, the data structure used
for the sweep, and anything that had to change in 1.2's flick to survive 100 ghosts. Do not commit.
