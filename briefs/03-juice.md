# Brief 03 — the juice

Implement task **1.3** only. The flick kills (1.2); this task makes the kill *feel physical*. The
day-3 gate is judged from this.

## What to build

All in the web build, all per the design constants:

1. **Squash death** — the ghost's Y scale compresses to ~0.1 while XZ stretch to ~1.6 over 120 ms,
   then it pops out of existence (scale to 0 over the next 130 ms). No physics, pure transform.
2. **Particles** — 12 small quads burst from the kill point, random velocities up-and-outward, fade
   over 300 ms, then gone. One shared particle system, not 12 objects per kill.
3. **Screen shake** — 2 px, 80 ms, decaying, on every kill.
4. **The thud** — WebAudio, generated (no files): a short low sine (~70 Hz) with a fast pitch drop
   and an exponential decay, ~120 ms. Multi-kill (>= 3 in one flick) plays it a fifth lower and louder.
5. **Score pop** — the score counter in the corner bumps scale 1.0 -> 1.35 -> 1.0 over 150 ms on each
   kill, and "+10" (or "+30 BANISHED" for a multi-kill) floats up from the kill point and fades.

## Acceptance

```
npm run check
```

Exits 0, gaining: a squash-timing test (the transform sequence over the two phases), a particle-count
test (12 spawn, none remain after 400 ms), and an audio-context test (the thud fires on kill, the
multi-kill variant differs in frequency).

Then `npm run dev`: kill the ghost repeatedly; the PM judges feel from a screen recording.

## Report

The five effects with their shipped constants, the three test results, and one sentence on what the
kill now looks like end to end. Do not commit; the PM reviews first.
