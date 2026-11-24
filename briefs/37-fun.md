# Brief 37 — the fun pass: ten nights, the blood pipe, the power brew, style scoring

**claude-opus-5.5.** The founder asks THE design question, verbatim:

> how is this fun playing this never end games, also allow user to open their hand and palm up
> to brew power that the user can throw that power at the ghost, also the user should have a
> blood pipe that show if any ghost was able to attack the user), how to make it fun,
> suggestions?

The answer shipped as design: the endless loop stays, but it becomes **Ten Nights** — the
bestiary's ten death-themes as a campaign ladder — wrapped in the founder's two new mechanics.
Runs after brief 34.

## 1. Ten Nights (the campaign the bestiary already is)

- **One night = one theme = 3 waves:** Night of the Drowned → The Hanged → The Plague-Dead →
  The Dismembered → The Buried Alive → The Burned → The Starved → The Anatomised → The Frozen →
  The Grand Dead. Each night's spawns are pulled from its theme's creatures (the WaveManager
  cursor walks the theme's block, not the global list).
- **Each night ends in its mini-boss:** Bone Baron, Banshee Bill, Grave Gus, Mummy Moose, Gravy
  Sheryl (hp 5, always smug — the roast duels). Night 10: The Last Giant walks.
- **The night's verb mix is the puzzle:** The Drowned crawl and swarm (bubble them); The Hanged
  drop from the ceiling (clap them mid-air); The Starved sprint (trap-circle or throw); The
  Buried rise under your feet (power-brew the floor); The Anatomised perch (leap to be slapped).
  Log each night's designed mix; the HUD names the night on its start ("NIGHT 3 — THE
  PLAGUE-DEAD").
- **Between nights:** 20 s of quiet, the blood pipe refills a third, a grumble from the
  survivors, then the next theme's opening cry. Beat all ten = **Blood Night** (endless mode,
  the score attack) unlocks; the endless waves remain available from the gear at any time.

## 2. The blood pipe (the founder's health gauge)

- Replace the three hearts with a **glass vial of blood**, head-anchored bottom-left (the HUD
  already owns the corners). Full = safe. **Every ghost bite drains a visible gulp** (a slug of
  dark blood drops down the pipe, the vignette flashes red, the vein of the pipe bubbles).
- **Killing refills it:** every kill earns a thin red trickle back — aggression heals; hiding
  drains. A burial (the grave) earns a fat gulp. Empty = game over (the horde stays frozen,
  grab to restart, as now).
- The pipe is translucent red glass with moving blood — creepy, diegetic, and readable from
  the corner of the eye. The wave counter and score stay top-right.

## 3. The power brew (the founder's spell)

- **Palm up, hand open, still** → the brew begins: a small orb of pale fire grows in the open
  palm over ~2.5 s (hum rising, motes spiralling in, the glove glowing) — cancel by closing the
  hand early (safe, no cost).
- **Flick/throw the charged hand** → the orb flies: a fat slow arc of force that **splats on
  impact**: every ghost within ~40 cm is knocked flat and killed (the full kill juice, the
  ground-shake), survivors flee screaming. A direct hit on a smug ghost breaks its smugness.
- **Cost:** the brew drains a third of the blood pipe — it is a panic button, not a spam
  weapon. Cooldown ~5 s. The witch is weak to it (knocked off her broom).
- The orb's magic language matches the trap circle (pale-gold arcane glow) — one spell system
  visually.

## 4. Style scoring (teach the verbs through play)

- Kill bonuses per verb, stamped on the HUD over the kill: ROASTED +30 · BURIED +50 ·
  BUBBLED +20 · CLAPPED +15 · THROWN-SPLAT +10 (x2 if it kills another) · POWER-SPLAT +5/ghost.
- Combo window 3 s: chained kills multiply (x2, x3 — the HUD pops). The score counts verbs
  mastered, not just deaths.

## 5. Set-piece beats (the spectacle rhythm)

- Every third wave breaks pattern once: the coven fly-by (32), the all-ceiling drop (every
  Hanged releases at once), the eruption (twelve risers in a ring around the player), the
  furniture rush (a full wave spawns on the table and leaps together). One per night, logged in
  the night plan.

## Verify

Hard rule: the founder keeps the headset quiet — force-stop + restore the proximity sensor
after every on-device check; never force-stop a session the founder is playing.
Prove by soak + screenshot: the blood pipe at three fill levels, a brewing orb mid-charge in an
open palm, the power-splat impact, a night-start HUD, a style bonus popping. Measure frames
with a full night running at 90 Hz. One brief per turn — then stop; this closes the chain and
the founder plays the finished game.
