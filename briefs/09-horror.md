# Brief 09 — the horror pass

Implement **the horror pass** from the design doc (committed: crawler, drips, bone scatter). **claude-opus-5.5**
quality — the founder has set Opus for all GOLIATH work.

The game is live at http://localhost:5174; the founder is judging it visually right now. This pass is
what turns silhouettes into creatures.

## 1. The crawler (the ninth silhouette)

- A **half torso with no legs**: the body is the existing capsule cut at ~55% height, two arms forward.
- **The drag cycle:** two beats — (a) both arms reach forward and plant, (b) the body pulls forward
  while the arms drag behind. ~0.9 s per cycle, procedural transforms, no rig. The body pitches
  forward during the pull. It is **slower than a walker (0.7× speed)** and **half the height**, so it
  scuttles under a lazy flick — the player must aim lower.
- Registry: add `crawler` to the BODIES cycle (8 becomes 9 — recheck the coverage test's minimums so
  nothing breaks; the corpus may keep `body: any` lines as-is).
- The chin-drag bob is the joke: a tiny per-ghost dust puff at the contact point, once per cycle.

## 2. The drips

- Every ghost, once every 2-4 s (per-ghost phase), grows one drip quad at its lowest point, stretches
  it downward over ~600 ms, detaches it, falls, and splashes as a 3-particle burst at the ground.
  **Max 2 live drips per ghost;** at 100 ghosts the drips must still hold 60 fps - instanced, one
  system, and say the draw-call count.
- Colour: `hue > 330 or hue < 15` (crimson band) drips blood-red; all others drip ectoplasm-green.
- The vertex wobble: a per-instance shader offset (`sin(time*2 + id) * 0.02` on x/z, `0.01` on y) so
  bodies feel liquid. If the stock three.js material fights the per-instance offset, an onBeforeCompile
  hook is fine - keep it to < 20 lines.

## 3. The bone scatter

- A **skull-body** ghost's death replaces the squash: it bursts into **6 pieces** (2 small capsules =
  bones, 2 wedges = jaw/shard, 2 tiny spheres = joint knobs), each with a random upward-outward
  velocity, **real bounces** (simple gravity + one ground bounce, restitution 0.35), then they settle.
- The pieces sit for **3 s** (fading in the last 0.8 s), then sink and vanish.
- **Collect:** a flick stroke OR a click inside a piece's 20 px radius collects it: **+5 score**, a
  bright tick (a short high sine, 90 ms), a "+5" float. The fist does NOT collect (its kills scatter
  bones but the fist itself never collects). Six pieces per skull death, capped; a multi-skull wave
  caps total live bones at 24.
- The check gains: crawl-cycle timing (two beats, 0.9 s), drip cap (2 per ghost), crimson-vs-green
  colour routing, bounce restitution, bone collect (+5, tick, fist never collects).

## Acceptance

```
npm run check
```

Exits 0 with the five new tests above, and `npm run dev` shows: crawlers scuttling low, every ghost
dripping, skull ghosts bursting into collectible bones.

## Report

The crawl cycle's transforms, the drip system's draw-call cost, the bone physics in one paragraph,
and which of the three you think reads best on screen. Do not commit.
