# Brief 67 — the boss's blood pipe & the bite flash

Date: 2 Dec 2026, ~14:05 EST. Status: code done, build queued (UNVERIFIED on device until the founder playtests).

## Why

The founder, 2 Dec 2026: "does the boss have blood pipe so we know how damage he is, user should
have blood pipe and life too right? can they recover? killing a ghost increase their blood pipe?"

Answers verified against the source before building:

- The player **already has** a pipe (brief 64's surge, bottom-left `NIGHT n · SURGE ▓▓▓░`): kills
  pour **+12 %** each (boss kills count — they increment `GameManager.Kills` like any kill), bites
  taken drain **15 %** each. Full pipe = SURGE vents, cracking every smug ghost on the board,
  spending to 40 %. Brief 44's law stands: the pipe is **power, not health** — no lives, no game
  over; "recovery" is built in (nothing is permanently lost; kill to refill).
- The boss had **no** damage readout: hp 5, a flick is 1 damage, a non-lethal hit only flashed and
  pulsed the body (`Ghost.Hit()`). Gap confirmed; fixed here.
- Bites landed silently except a squeal (`KillJuice.LifeLost()`, audio only). Gap confirmed; fixed
  here with feedback that respects brief 44 (drama, never a fail state).

## What changed

**Boss pipe — `NightsManager.cs`**

- New `bossPipe` TextMeshPro: the duelist's name + one `█` bar per hp (every boss is hp 5), riding
  above its head at 1.35 × ghost height, eye-facing like the boss bubble, wearing the night's tint
  and darkening as it drains. Text set only on hp change (brief 26's TMP lesson); redrawn at full
  when a new duelist steps out (`bossPipeShown = int.MinValue` in `OnSceneGhost`); hidden when the
  duel ends. Each drain is logged `[GOLIATH nights] <name>'s pipe: hp/max`.
- So every flick on the boss is seen to count, live, in the night's own colour.

**Bite flash — `KillJuice.cs`**

- `LifeLost()` (ghost bite and archer's arrow alike) now also calls `BiteFlash()`: an inside-out
  red sphere (winding flipped — unlit, so only the culling matters) parented to the head, ~45 cm
  shell, renderQueue 3200, alpha `biteFlashAlpha` 0.45 fading to 0 over `biteFlashS` 0.5 s in
  `Update`. Built lazily on the first bite; reuses `factory.UnlitMaterial` like the gore/particle
  materials (SRP-friendly).
- Brief 44 unchanged: attacks still cost nothing but surge; this is *drama per bite*, not a health
  bar or a fail state. It pairs with the pipe's drain: see the flash, hear the squeal, watch the
  pipe drop — then kill to pour it back.

## Verification plan (next playtest)

- `adb shell am start ... -e goliath_night 2` → NIGHT 2's duel: Grave Gus's pipe above his head
  reads `GRAVE GUS █████`, drains per flick, darkens, disappears with the duel. Logcat:
  `[GOLIATH nights] Grave Gus's pipe:` lines.
- Let a climber reach you: red flash ~0.5 s + squeal + surge drops 15 %.
