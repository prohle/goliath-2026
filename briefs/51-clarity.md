# Brief 51 — the clarity pack: they come to you, no lockstep, the gear stays put, wards that never run out, drawn black holes, and the player always knows what's going on

**claude-opus-5.5.** The founder, testing the batch build, verbatim:

> the ghost is not moving toward me, so i cant do anything with them, they should move toward
> the user
> they should not move at in sync at the same time, for example, right now, their hand go back
> and forth at the same time, that look very fake and not immersive experience
> the gear constantly change place, it should stay to the left of the user and not moving
> around
> the cross and garlic, there should be as many cross and garlic as needed once user use them
> (i.e. throw them) separate effect
> the blackhold also need to be within reach or show up when user draw a complete shape like a
> circle on a surface and after 10 seconds, it will auto disappear
> ensure there are sound in the games, if you need certain sound let me know
> we need game play strategy, right now, nothing is clear about what is going on

This runs NOW, ahead of the story brief (49, re-dispatched after). Ship-blockers first.

## 1. Ghosts approach the player (the game is dead without it)

The Director's stalking/token system made the horde passive — they circle at 4 m and the
founder has nothing to interact with. **Approach is the default state:** every free ghost's
base behavior is closing the distance to the player, ending inside the arm-reach envelope
(their earlier floor rule: nothing the player must touch stays out of reach). Tokens govern
ATTACKS ONLY (lunges/bites still take turns); they never gate proximity. A ghost that is
always grabbable is the game.

## 2. No lockstep — desync everything

Multiple ghosts animate in perfect sync today (arms swinging together — "very fake").
Every ghost gets a persistent random phase offset and rate jitter (spawn-seeded) on every
cycle: gait, arm swing, bob, idle fidget, struggle. No two ghosts ever share a beat. Verify
with a soak screenshot of 4+ walking ghosts mid-stride in visibly different poses.

## 3. The gear stays at the player's left

The gear drifts/relocates today. Anchor it ONCE at launch: a fixed world position at the
player's left, roughly arm height, re-anchored only if the player moves it themselves (their
earlier movable rule stands) or teleports it via its own menu. It never wanders on its own.

## 4. The wards never run out; the effects are distinct

- Garlic and cross live on a small rack/stand by the gear. Using or throwing one spawns a
  fresh one on the rack — as many as needed, forever.
- The two effects are clearly DIFFERENT: garlic = a repelling aura that drives ghosts back
  (green stink wisps, gagging retreats); the cross = a held-up banishing burst that freezes/
  knocks down everything in its arc (a white flash of holy light, ghosts cowering). Visually
  and mechanically unmistakable.

## 5. Black holes: in reach AND drawable

- The standing black hole stays within arm's reach (previous rule).
- NEW — the drawn black hole: draw a complete circle on any surface (the bubble gesture's
  stroke classifier, but ON a surface plane) → a swirling black hole opens THERE; it lasts
  **10 seconds, then auto-collapses** (a satisfying implosion). Drop ghosts in; anything
  dragged in goes. The drawn and standing holes share the same capture/accuracy rules.

## 6. Sound: verify everything; log what's missing

Full SFX audit on device: every event (footsteps, tear entries, slaps, kills, spells, holes,
menus, voices) audibly plays — record the session WAV (`-e goliath_rec 60`), list every
SFX event expected vs heard, fix the gaps. The founder has offered custom sound assets:
propose a SHORT list in your report of sounds best sourced externally (e.g. a church bell,
wind bed, distant whispers, a crow) so the founder can supply them.

## 7. Gameplay clarity — "nothing is clear about what is going on"

The player must always know WHAT is going on and WHAT to do:

- **The objective line:** a persistent, small HUD line: story mode — "ERADICATE THE DEAD —
  N remain"; endless — "SURVIVE — wave N, X kills". Never ambiguous.
- **First-minute coaching:** the first time each mechanic becomes relevant, one short line
  appears (bottom, readable): "Pinch near a ghost to grab it" · "Palm up — charge the
  tornado" · "Draw a circle on a surface to open a black hole" · "Throw them in the black
  hole". Each shows once, then never again.
- **Threat legibility:** every ghost's role reads at a glance — the rusher hunches low, the
  archer's bow glows when drawn, the smug shimmer, the leaper crouches before it leaps,
  attacks telegraph with sound first (the founder's own pacing advice). A bite from nowhere
  is a bug.
- **The kill menu:** the one-time verb list ("grab · slap · clap · squish · throw · bubble ·
  black hole · tornado · galaxy · garlic · cross") stays available on the gear's help panel.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Soak evidence: 4+ ghosts desynced mid-stride; the objective line; the coaching lines firing
once each; the drawn black hole's full cycle (draw → 10 s → collapse); the ward rack
respawning; the approach soak (every free ghost ends inside arm's reach); the SFX audit
table. One brief per turn — then the story brief (49) re-dispatches.
