# Brief 77 — ascension bullet-time + hit-stop (2 Dec 2026, EST)

The founder, 2 Dec: "did you ensure level up moment faithfully recreating `_local/level-up.html`, ensure commit and push."

## Fidelity audit of `NightsManager.Ascension` vs `kiroween-2026/_local/level-up.html`

Already 1:1 since briefs 69/71:

- Banner on the CSS `ascensionReveal` keyframes: scale 0.84 → 1.03 → 1.0 → 0.95, fade in/out, downward drift, over the 4.4 s `BannerDur`.
- Rank badge from the web's own `RANK_TIERS` (one rank per two nights), eyebrow + perk pills.
- Three shockwave rings (gold / teal / purple): start scale `1 + idx·0.45`, expand `12.5 − idx·2` /s, fade `0.58` /s.
- 36-orb double-helix choir: spin 4.6 rad/s, radius +0.65 m/s, life −0.38 /s.
- Pillars: resting alphas 0.16 / 0.10, burst additions 0.62 / 0.42, burst scale 1.05 / 1.4.
- Burst decay `−0.36` /s; phases 0.65 s convergence + 1.5 s supernova + 4.2 s revelation.
- Six-note bell fanfare on the web's times {0, .12, .24, .36, .50, .65} with pitch ratios 1 / 1.498 / 1.888 / 2.245 / 2.997 / 3.776; the 110 Hz bell at 520 ms; the FM choir swell at 120 ms; the three-voice organ swell through the convergence.

## What brief 77 added (the two feel cues the banner alone was missing)

- **Bullet-time**: the web's `state.timeDilation = 0.32` for the 0.65 s convergence — `Time.timeScale = 0.32f` at the ascension's start, skipped when the pause system already owns the clock (`GameManager.Paused`).
- **Hit-stop**: at the detonation the world freezes for 0.055 s (`Time.timeScale = 0f`), then full speed for the revelation.
- **Guaranteed restore**: the clock always returns to its captured value on the way out; a skipped/interrupted ascension can never leave the world slowed, and a mid-ascension pause keeps priority.

## Deliberate VR adaptations (deviations from the web, on purpose)

- The web's 0.68 camera shake is **skipped** — camera shake in VR is a nausea machine.
- Vertical helix speeds and choir start heights are halved for room scale.
- The web's relic shrink stays out — there is no relic in the room.
