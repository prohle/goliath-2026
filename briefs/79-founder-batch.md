# Brief 79 — gear/garlic split, faster talk, relic ascension, visible hands, anatomical grabs, SKIP button (3 Dec 2026, EST)

The founder's batch: "the gear location should be separated from the garlic", "the ghost are still not talking fast enough", "the level up are not yet replicate faithfully _local/level-up.html", "when the ghost in hands, the hand are disappearing", "the holding of the ghost in hand is not at the neck or leg or hand area", "the game name should only be shown before the intro… user can restart to see the intro again and can skip the intro via a small skip button".

## Fixes

1. **Gear/garlic decoupled** (`GhostGear`): the garlic's rack slot was re-derived from the live cog every frame — moving the gear moved the garlic. The slot is now planted once (`garlicAt`) beside the cog's anchor and never re-derived; the recenter still carries it. The gear and the garlic are repositioned independently (brief 68's drag/hold/pinch).
2. **Faster dialogue** (`GhostArgue`): end-of-speech VAD 0.65 → 0.45 s, the thinking beat 0.25 → 0.15 s, reply budget 40 → 32 tokens, idle-speak wait 5–8 s → 3.5–5.5 s.
3. **The relic centerpiece** (`NightsManager`, faithful to level-up.html): the ascension finally has the web's containment relic — an octahedron core with 3 gyro rings (gold, gold, teal) and 6 crystal shards orbiting above the player. It shrinks 45% through the 0.65 s convergence (web: `1.0 - p*0.45`), snaps back at the detonation, spins at the web's own rates (core 1.2+b·4.5 rad/s Y, gyro per-axis rates, shards at 1.2+b·2.5 rad/s on an 0.83 m orbit), bobs with the burst, and fades on the pillars' env envelope. Room scale: web ×0.35, hung at 2.25 m. This was the missing centerpiece that made the cue feel empty.
4. **Hands stay visible at a hold** (`GhostGrab`): the glove-yield box was the held ghost's whole renderer bounds (+handful) — a half-hand-size ghost put the entire glove inside the no-glove zone. The yield is now a 12 cm box at the pinch midpoint only; the rest of the glove stays drawn.
5. **Anatomical grabs** (`Ghost`): the seize point snaps to the nearest grip — the neck (85%), the hand side (55%), or a leg (20%) — never anonymous mid-bulk. The cat-by-the-scruff dangle already hangs the body from the seized point.
6. **SKIP affordance + title confinement** (`StoryMode`): a small bone-white `SKIP ▸` label rides the intro from its first second (pinch anywhere still skips — now visibly). The GOLIATH name stays confined to the opening; every relaunch replays it (the founder's "restart to see the intro again").

## Verification

UNVERIFIED until a worn session: look for `[GOLIATH glove] … a 12 cm box at the pinch`, `[GOLIATH hold] … seized at 85% of its height (the head)`, the relic's shard/gyro spin during a night-clear ascension, and the `SKIP ▸` label in the opening.
