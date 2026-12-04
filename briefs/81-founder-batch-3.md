# Brief 81 — founder batch (3 Dec 2026, ~20:19 EST)

Four complaints against the b80 build (deployed 19:47, pid 8253, evidence `_local/b81-session.txt`).

## 1. "The voice of the ghost is not clear"

Root cause: `GhostVoices.Speech()` routed the clean TTS clip through the full synthetic-cry
costume — the creature's throat lowpass (as deep as 850 Hz for The Buried Alive), highpass,
rattle distortion (up to 0.62) and the chorus wobble. On synthetic cries that is the character;
on TTS speech it smears every consonant into mud.

Fix (`GhostVoices.Speech`): after `Play` dresses the slot, Speech now strips the costume for
TTS: lowpass off (SigLowpassHz 22000 so Update's Muffle keeps it off unless truly
trapped/entombed), highpass off, rattle off, wobble off. The ghost character is kept in the
echo — the resonance the founder asked for ("resonating") — tightened to delay 190 ms,
decay 0.4, wet 0.22 so it never doubles the words. Pitch playback stays per-creature.

## 2. "The hand still disappeared"

The b80 yield-box fix worked (log: "a 7 cm box at the pinch with a tight lip") but the hand
still vanished. Real cause found: `RealHands.Update` drove the skin's visibility from
`OVRHand.IsDataValid` with zero hysteresis — and IsDataValid drops out exactly when fingers
occlude each other mid-hold (a wrap around a ghost hides the markers). A lost frame became a
lost hand.

Fix: 1.6 s tracking grace (`HideGraceS`). The skin stays drawn through dropouts (the pose
freezes at the last valid frame — correct for a held grip); only a genuinely lost hand
(hand behind the back, headset off) hides after the grace.

## 3. "The level up scene has to happen in front of the user… more glowing, glistering, light effect"

The ascension's centerpiece (the brief-79 relic: octahedron core, 3 gyro rings, 6 shards) was
hung 2.25 m overhead where nobody looks. The web reference floats its relic at the camera's
target height.

Fix (`NightsManager.Ascension`):
- Relic rides 1.7 m ahead of the gaze at eye height (`front` anchor, captured at the cue's
  start), bobbing as before; pillars, rings and the 36-orb double-helix choir still encircle
  the giant (the web's choreography — the scene comes to the user).
- A real point light is born at the detonation (intensity = burst × 7, range 5 m, gold) at
  the relic — the only realtime light in the room, gone with the burst.
- The glister: gold/teal sparks emitted off the relic while burst > 0.22 (TrapCircle's
  Motes, 3 per 55 ms).
- Pillar opacities brightened (0.22/0.15 resting, +0.72/+0.50 burst).

## 4. "Night 1 cleared without me knowing why — too simple to the effect of super boring"

Log evidence (`_local/b81-session.txt`): "SCENE 2 SMUGDUEL over after 3 s (0 kills)",
"SCENE 4 BARON over after 3 s (0 kills)" → the boss duel never formed, the 60 s watchdog
cleared the night anyway.

Two compounding bugs in `CombatDirector.SceneOver`, both fixed:
- **Quota was per-encounter, not per-scene.** `encounterKills` carries across scenes within
  an encounter, so a fresh duel's quota of 1 was already satisfied by the previous troop's
  kills at the 3 s mark. Now snapshotted per scene (`sceneKills0` at `StartScene`).
- **All-dead race in the cast-spawn gap.** `sceneSpawned` increments when the spawn is
  planned (line ~910), but the ghost lands in `sceneGhosts` only after its 1.5 s tear
  (line ~939). In that gap the all-dead loop saw an empty list = "all dead". Now:
  - SmugDuel/Baron end only when the duelist has stepped out AND died.
  - `pending > 0` (a cast ghost still inside its tear) counts as alive.
  - An empty `sceneGhosts` never counts as "cleared".

## Verification plan

- Boot log: no NRE; the four `[GOLIATH *]` lines present.
- Next SmugDuel/Baron scene must NOT log "over after 3 s (0 kills)"; duelist line
  ("steps out alone, smug") must appear before scene end.
- Speech: `[GOLIATH voice]` Speech slots with lowpass off; founder hears clear replies.
- Ascension: log "THE ASCENSION — …" + "the ascension fades (pillars + rings + choir)";
  relic/light/sparks in front at eye height.
- Hands: no mid-hold skin flicker; skin hides only after 1.6 s of no tracking.

## Status

Code edited 3 Dec 2026 EST. Compile check, build, deploy and device verification follow in
this file's session notes; commit + push after green deploy.
