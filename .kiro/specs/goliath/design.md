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

## The registry (100 variants, seeded)

Every ghost is drawn from a parameter space, not modelled by hand:

| dimension | range |
|---|---|
| body | 9 silhouettes (hood, blob, skull, tall, squat, spindly, crowned, horned, **crawler**) - the
  crawler is a half-torso that drags itself forward on clawing arms, no legs |
| palette | 12 hues (pale green to violet to bone white), emissive strength 0.2-1.0, opacity 0.5-0.9 |
| size | 0.5-2.2 world units (the 2.2 ones are mini-bosses) |
| ability | one of 8: march, arrow, fireball, fast-dodge, splitter (dies into 2 minis), healer (heals neighbours), tank (armoured, HP 5), bomber (explodes on reach) |
| hp | 1-5, shown as a bar above the ghost |
| speed | 0.6-1.4 x base, inversely correlated with hp |
| name | a funny two-word name (Grave Gus, Bone Baron) |

`web/src/registry.ts` holds the 100 entries, generated once by the cheap model (claude-haiku-5.5)
with a fixed seed, reviewed by the PM, then frozen - the file is committed, not generated at runtime.
One flick deals 1 damage; HP is the life bar. Arrows and fireballs remain flickable.

## The horror pass

Three bounded upgrades, web first, Unity inherits them from this design:

- **The crawler:** the ninth silhouette. A half torso, no legs, arms clawing the ground ahead and
  dragging the body behind in a two-beat cycle (reach, pull). Slower than a walker, lower to the
  ground (half the height, so the flick must aim lower), hp 2. Funny: it gets mud on its chin.
- **The drips:** every ghost gains a slow drip from its base - crimson-hued variants drip blood-red,
  everything else drips ectoplasm-green. A drip is one quad stretching downward, detaching, falling,
  splashing as a 3-particle burst on the ground. Max 2 live drips per ghost, rate once per 2-4 s.
  Vertices wobble subtly (a shader offset) so the whole body feels liquid.
- **The bone scatter:** skull-body ghosts die differently - they burst into 6 bone pieces (small
  capsule and wedge meshes) that tumble to the ground with real little bounces, sit for 3 s, then
  sink. A flick or a click on a bone **collects it: +5 each**, a tick sound, a small "+5" float.
  Collecting is optional - the wave does not wait for it, uncollected bones sink and vanish. Six bones
  is the cap per skeleton death; a skeleton that dies to the fist scatters too.

## The fist

The panic verb: smash everything in a radius, instantly, regardless of HP.

- Web: right-click (or double-tap) = ground-pound at that point; 3 s cooldown shown as a small fist
  icon in the corner; radius ~2 world units; everything inside dies with the funny death.
- Quest: the player's real fist, driven downward - same radius, same cooldown.
- The fist never replaces the flick: 3 s cooldown, no score bonus (base 10 per ghost, no BANISHED),
  so it is for being overwhelmed, not for playing well.

## Waves## Waves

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
