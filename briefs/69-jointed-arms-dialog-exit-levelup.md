# Brief 69 — jointed arms, no-repeat haunting, gear EXIT, the ascension level-up cue

Date: 2 Dec 2026, ~16:30 EST. Status: code done, UNVERIFIED on device until the founder playtests.

## Why

Four founder requests from 2 Dec 2026:

1. "The ghost does not have joint in their arm or length or something, refer to
   `C:\Users\leyen\Downloads\Universal Animation Library[Source]` and
   `…\Universal Animation Library 2[Source]`" — the runtime rig's arms were single
   stick bones with no elbow. (Both libraries verified present: Quaternius CC0 packs,
   used as proportion reference only, nothing imported.)
2. "No ghost should repeat the same haunting dialog ever" — the canned grumble corpus
   lines cycled from a pool of 4–6 lines per body/moment, so repeats were constant.
3. "Ensure on the gear user can exit the game option is available" — there was no way
   to quit from in-game.
4. "Ensure level up cue is clear, faithfully copy or better:
   `C:\Users\leyen\projects\prize-hunter\kiroween-2026\_local\level-up.html`" — the
   night-clear moment was a telegraph line plus one chime. The reference is the web
   demo's "LEVEL UP: ASCENSION": a gold banner on ascensionReveal keyframes (scale
   0.84→1.03→1.0→0.95, drifting down, fading), an eyebrow line, a rank badge from its
   RANK_TIERS list, two perk pills, three shockwave rings (gold/teal/purple) across
   the floor, a choir of orbs spiralling up, and a six-note tubular-bell fanfare
   (220/329.63/415.3/493.88/659.25/830.61 Hz, staggered 120 ms).

## What changed — jointed arms (`GhostWalk.cs`)

- The rig grew from 10 to **12 bones**: per-side `ForearmA`/`ForearmB`, pivoted at the
  elbow (0.60 of the mesh height; the UAL human skeleton puts the elbow about midway
  down the hanging arm). Bone indices 0–9 are unchanged, so every existing consumer
  (`smr.bones`, `WalkRig.FootA/FootB` in `Ghost.cs`) is untouched.
- Skin weights split at the elbow band: above it the arm follows the upper-arm bone,
  below it (hand included) the forearm — soft blend, so the elbow folds instead of
  tearing. Forearm bones are children of the arm bones, so they inherit the shoulder
  swing and add their own curl.
- Every pose now poses the elbows: stride (forearm counter-flex with a constant gentle
  fold), wave (wrist-led flick), arms-up (forearms fold inward by the head), haul
  (reach extends, pull folds; the hanging arm stays bent), aim (bow forearm straight,
  string elbow bends with the draw), dangle/kitten-hold (forearms curl with the upper
  arms), flail (elbows paw in counter-phase).
- Rig-less ghosts (mesh not CPU-readable) keep the old bob-and-lean — unchanged.

## What changed — no-repeat haunting (`Ghost.cs`, `GhostArgue.cs`, `GhostGrab.cs`, `NightsManager.cs`)

- `Ghost.SaidLines`: the lines this ghost has already said.
- `GhostArgue.FreshPool/Fresh`: corpus picks exclude said lines; when a moment's
  corpus is exhausted the pool refills and logs `[GOLIATH grumble] … corpus exhausted:
  the pool refills`. Applied to every user-visible canned pick: the fast-path
  interjections (laugh/liar/shut up/yes/no/name), the broke-character fallback line,
  GhostGrab's lifted bubble and the held-line rotation (one pass through fresh lines,
  then a fresh refill). LLM replies already refuse repeats via the loop detector; the
  persona prompts already say "never repeat yourself".
- Boss canned taunts now rotate through the record's `taunts` list
  (`tauntCycle++ % length`), reset for every duelist — no random re-roll of the same
  taunt twice in a row.

## What changed — gear EXIT (`GhostGear.cs`)

- An **EXIT** cap sits at the bottom of the VOLUME board (the volume note moved up to
  make room). First press arms it — the cap reads **SURE?**; pressing again within
  3 s calls `Application.Quit()`. The window expires after 3 s and the label reverts.
  The soak test never quits (guarded by `soaking`); `cExit` is deliberately NOT in the
  soak button list.

## What changed — the ascension (`NightsManager.cs`)

`NightCleared` (nights 1–9) and `BloodNight` (the final unlock) now run `Ascension(...)`
over ~4.4 s:

- **Banner**, head-anchored like the surge pipe: eyebrow `✦ THE NIGHT BURNS BRIGHT ✦`,
  gold title (`NIGHT n CLEARED` / `BLOOD NIGHT UNLOCKED`), rank badge `RANK {I–VI} —
  {title}` from the web's own RANK_TIERS (SANCTUM ACOLYTE, VEIL-WALKER, ARCHON OF THE
  ABYSS, SERAPHIC INQUISITOR, SOVEREIGN OF SOULS, ETHEREAL HIEROPHANT — one rank per
  two nights), two perk pills naming the next unlock (night + theme, or Blood Night's
  "ALL 100 OF THE DEAD / NO THEME LOCK"). Animates on the web's ascensionReveal
  keyframes: scale 0.84→1.03→1.0→0.95, drifts down 6 cm, fades in over 0.35 s and out
  over the last 0.7 s.
- **Three shockwave rings** (gold/teal/purple) burst across the floor around the
  player, 0.3 s apart — 8 unlit orb-spheres each expanding 0.35→2.2 m and shrinking
  away (no transparent materials needed).
- **The choir**: 16 gold orbs spiral up around the player for 2.6 s (radius 0.55→0.28,
  height floor+0.15→+2.15 m).
- **The fanfare**: six `Sfx.Chime` bells at the web's exact pitch ratios, staggered
  120 ms from t=0.15 s. The web's bullet-time phase is skipped — the pause system owns
  the clock.
- Orb pool (40 spheres) built once, reused every night; banners rebuilt never. Logs
  `THE ASCENSION — …` and `the ascension fades (…)`.

## Verification plan (next playtest)

- Arms: watch ghosts stride, wave, and flail when held — elbows fold at mid-arm, no
  mesh tearing at the elbow band. Kitten-hold (b66) keeps its pedal curl.
- Dialog: hold a ghost and cycle its "held" lines — no repeat until the corpus
  refills (logcat: `corpus exhausted: the pool refills`). Shout "liar"/"shut up"/
  laugh — each fast-path answer is fresh. Boss duel: canned taunts never repeat
  within the record's list.
- Gear: pinch the cog, VOLUME board bottom → EXIT → SURE? → press again within 3 s →
  the game closes; waiting 3 s reverts to EXIT.
- Level-up: `adb shell am start … -e goliath_night 2`, clear the night (or the duel):
  the gold banner animates, three rings burst across the floor, the choir rises, six
  bells ring staggered. Logcat: `THE ASCENSION — NIGHT 2 CLEARED (rank II VEIL-WALKER)`.
