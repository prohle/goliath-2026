# Design — GOLIATH

## Two artifacts, one loop

```
web/            three.js, npm, one page          the URL the judges play
unity/          Unity 6 project, Quest 3 target  the truth, demoed in the video
```

The game logic is trivial (spawn, march, sweep-kill, score); the difficulty is feel. Both artifacts
implement the same loop and the same juice constants, kept in one JSON each side reads as
documentation.

## The flick (the whole game)

- Input: pointer position samples over the last 100 ms.
- A flick = a stroke with speed above a threshold and length below a cap. Slow drags do nothing.
- Kill test: every ghost within the swept segment's capsule (radius = ghost size + margin) dies on the
  frame the stroke is classified, not on button-up.
- The sweep renders as a short-lived arc trail so the player sees what they did.

## The ghost soldier

- One mesh, one walk cycle (bob + lean), one death (squash on Y, stretch on XZ, dissolve upward).
- Colour: pale green-white emissive, translucent. Eyes: two dark pits. Under 200 triangles.
- Spawns at the room's edge (web: the screen edge; Quest: the passthrough room bounds), marches
  straight at the player, no pathfinding, slight per-ghost drift so the horde reads as a crowd.

## The roster (five, fixed)

| enemy | look | ability | the counter | funny death |
|---|---|---|---|---|
| **Ghost Soldier** | pale translucent green, hooded | marches, melee | flick | squash + poof |
| **Bone Archer** | rattling skeleton, bow | stops at 60% range, fires a slow arrow every ~3 s | **flick the arrow out of the air** | collapses into a bouncing bone pile |
| **Fire Imp** | small, red-orange, cackles | zigzag run, lobs an arcing fireball every ~4 s | flick the fireball mid-air | pops like a balloon, spark puff, squeak |
| **Grave Runner** | tiny skeleton, huge feet | fast, weaves, low HP | flick early | tumbles head over heels with stars |
| **The Ogre** | big, slow, wobbles | 5 flick-hits to kill, appears every 5th wave | flick five times, he squashes angrier each hit | slow-motion topple, ground shake |

Rules of the roster: every body is procedural low-poly (under 400 triangles), every walk is a bob and
lean, every projectile is slow enough to see coming (~2 s travel), and every death is funny before it
is gory. Projectiles use the same capsule sweep as enemies - the flick does not need a second gesture.

## Waves

`wave n = 6 + 2n ghosts, spawn over n seconds, speed up 4% per wave.` Endless. No wave banner past
the first — the counter in the corner is enough.

## Juice constants (tune once, then freeze)

| event | effect |
|---|---|
| kill | squash 0.25 s, 12 particles, shake 2 px, thud, score pop +10 |
| multi-kill (>=3) | deeper thud, bigger shake, "+30 BANISHED" |
| life lost | red vignette 0.3 s, bass hit |
| flick | arc trail, 80 ms |

## Web stack

- three.js from npm (no CDN), one HTML page, one TS entry, no framework, no build step beyond
  esbuild/tsc. GitHub Pages deploy, same pattern as Laundry (STATIC story is not needed — a static
  `index.html` is enough).
- Audio: generated tones (WebAudio), no files, no licences.

## Unity stack

- Unity 6, URP, Meta XR SDK for passthrough + hand tracking (AHand tracking, no controllers).
- Ghost logic ported from the same constants; the flick is the pinch/forward flick of the index finger.
- The entrant runs the editor and the device; Kiro writes scripts and scene changes as text.

## What is out of scope, permanently

Second enemy types, weapons, movement, levels, story, settings menus, multiplayer, leaderboards,
accounts. Anything on this list in a brief is a spec error.
