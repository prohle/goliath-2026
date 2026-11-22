# Brief 06 — the life bar and the fist

Implement tasks **2.5 and 2.6**. Two tasks, one brief, because the second is small and they share the
damage path. Do 2.5 first, verify, then 2.6.

## 2.5 — HP and the life bar

- **HP wiring:** a ghost's `hp` comes from its registry entry (already frozen in `web/src/registry.ts`).
  One flick = **1 damage**. At 0 HP, the existing death (squash, particles, thud, score) plays.
  A flick that hits a ghost with hp > 1 shows a **hit flash** (a brief white emissive pulse, 80 ms) and
  the ghost flinches (a small backward knock, 0.1 units, decaying) instead of dying.
- **The bar:** a small quad above every living ghost, showing hp/maxHp as a filled fraction.
  It scales with the ghost's size (never larger than the ghost is wide), faces the camera, and
  **hides when full** — a horde of full bars is noise; you only need the bar once damage has landed.
  Bars render as one instanced mesh (colour per-instance: green > 50%, amber 25-50%, red < 25%).
- **Registry picking:** waves now draw variants from the registry in a **seeded** order (a fixed
  mulberry32 with the wave number as seed, so wave 7 is always the same 14 ghosts). Mini-bosses
  (hp 5) appear only every 5th wave, one each, announced by a bigger thud and a 300 ms slow-zoom
  on the HUD counter.
- The score stays 10 per kill; damage alone scores nothing.

## 2.6 — the fist smash

- **Input:** right-click (and a two-finger tap on touch). `contextmenu` is prevented. A double-click
  is NOT the trigger - accidental double-clicks would waste the cooldown.
- **Effect:** everything within `FIST_RADIUS = 2.0` world units of the click point dies **instantly,
  regardless of HP**, playing each ghost's death. Big shake (6 px, 200 ms), a deeper thud (half an
  octave below the multi-kill thud), and a quick radial shockwave ring drawn on the ground (240 ms fade).
- **Cooldown:** 3 s, shown as a small fist icon in the corner HUD that fills as it recharges; the icon
  greys during cooldown and the right-click does nothing (a 60 ms red flash on the icon if clicked
  while cooling).
- **No score bonus:** base 10 per ghost, no BANISHED bonus, no multiplier - the fist is for being
  overwhelmed, not for playing well. The multi-kill BANISHED still applies to flicks only.
- Ghosts killed by the fist do **not** count as "flick hits" for any future stat.

## Acceptance

```
npm run check
```

Exits 0, gaining:
- an HP test: a hp-3 ghost takes 2 flicks (2 flinches, bar at 1/3) and dies on the third;
- a bar test: the bar is hidden at full hp, visible after damage, colour thresholds correct;
- a seeded-wave test: wave 7's variant list is identical across two calls, and mini-bosses appear only
  on waves 5, 10, 15...;
- a fist test: 5 ghosts in radius die instantly including a hp-5; a ghost outside the radius lives;
  a second fist within 3 s does nothing.

## Report

The damage path changes, the bar's instancing approach, the seeded wave order (first 5 of wave 7),
and how the fist reads on screen end to end. Do not commit.
