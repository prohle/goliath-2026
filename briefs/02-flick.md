# Brief 02 — the flick

Implement task **1.2** only. This is the make-or-break mechanic of the entire game.

## What to build

### Stroke capture

`src/flick.ts` — pure functions, no DOM:

- `sampleStroke(points: Vec2[], dt: number)` — classify a pointer stroke from the last 100 ms of
  samples.
- A **flick** = a stroke with average speed above `FLICK_MIN_SPEED` and total length below
  `FLICK_MAX_LEN`. A slow drag never classifies. Tunables exported as constants; sensible defaults
  (speed > 1.2 px/ms, length < 180 px) — you may adjust after testing, but record the values you ship.
- `sweepCapsule(stroke, ghosts)` — the kill test: every ghost whose position lies within the swept
  segment's capsule (radius = ghost size + margin) dies.

### Wiring in `src/main.ts`

- Pointer events feed the sampler. On a classified flick, kills happen **on the same frame** — within
  50 ms of stroke end, no button-up dependency.
- The killed ghost plays a brief arc trail from stroke start to end (`FLICK_TRAIL_MS = 80`), so the
  player sees what they did.
- Ghosts respawn 1 s after death so the mechanic can be tested continuously. This is a 1.2-only
  scaffold; waves are 2.1.

## Acceptance

```
npm run check
```

Exits 0, and the check gains: a flick-classifies test (fast short stroke), a drag-does-not test (slow
long stroke), and a sweep-kills test (three ghosts placed along the stroke, all die; one placed far
off the stroke, lives).

Then `npm run dev`: flick kills the walking ghost, every time. Report whether it does.

## Report

The shipped constants (speed threshold, length cap, radius), the three test results, and one sentence
on how the flick feels from the numbers (e.g., "a 150 px flick in 60 ms classifies; anything slower
does not"). Do not commit; the PM reviews first.
