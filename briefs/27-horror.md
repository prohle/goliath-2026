# Brief 27 — the horror layer: voices, the trap circle, garlic and cross, the grave

**claude-opus-5.5.** The founder's directives (23 Nov 2026, on V25), verbatim:

> some of them can rise from the ground, allow user to pick up garlic or cross, or a whole to put
> them in and glide dirt on top to grave them.
> in addition, none of them has made noise yet, they have to be creepy

Risers are done in brief 26. This brief is the remaining horror layer. The product steering said
"no audio files, no licences" — that rule was about the frozen web build's speech synthesis. On the
Quest there is NO speech synthesis, so the voices are synthesised on-device in code (the same
doctrine as the web's WebAudio moans: oscillators and noise, generated at runtime, nothing
licensed, nothing recorded).

## 1. Creepy voices (the defect: none of them has made noise yet)

Every ghost speaks, non-verbally, positionally. Port the web's WebAudio moan doctrine to C# —
runtime synthesis into `AudioClip`s, zero asset files:

- **Per-creature voice** derived from the bestiary record: pitch from size (small = higher),
  timbre layers from archetype (wet gurgle for The Drowned, dry rattle for The Hanged, hollow
  boom for The Grand Dead, whisper hiss for The Starved...). The archetype→timbre map lives in
  code, one table.
- **States:** idle mutter (rare, when standing), march moan (looping, slow), spotted-you intake
  (when it first locks eyes — pairs with brief 26's gaze snap), held scream (argues while dangling),
  trapped rattle, squished/tear/impact burst, death gurgle, repelled shriek (task 2).
- **Pleas (the founder asked: "or help!!! something like that"):** lost-soul cries — "help!!",
  begging, whimpering, sobbing, names called into the dark — played ambiently by free ghosts
  across the room, directionally: you HEAR a cry from the corner and turn to find the crier.
  These are not rare: the room must feel inhabited by voices the moment the first wave walks.
  Smug ghosts (brief 29) never plead; the broken ones do.
- **Positional:** 3D audio, distance rolloff, per-room scale; hard cap on concurrent voices (a
  budget: sort by distance, only the nearest N play, ~8) — 100 ghosts cannot all talk at once.
- **Creepy, not cute.** Slow, wrong, airy. If a voice reads as comic, it is a bug. The haiku
  grumble bubbles stay (text); the voice is the sound of the thing that would say them.

Log voice spawns to logcat (`[GOLIATH voice]`) so silence on device is diagnosable.

## 2. The bubble trap (the founder's clarified spec, 23 Nov)

> i can use my hand gesture to draw a circle around some ghosts and they will be trap in their
> like a bubble and they can bang on the shell flying up (and pop when reaching ceiling) or
> i swish them.
> if i use the index fingure to draw a gesture i can create a bubble that flying up that capture
> the gosth in there. ensure the circle look magical and truly signal the drawing is complete.

- Draw a closed loop around one or more ghosts with the index fingertip (closed path ~5–40 cm
  across, drawn within ~2 s, around at least one live free ghost). A slow deliberate stroke never
  reads as anything else now that the air flick is dead.
- **The trail is a spell being cast:** while drawing, the fingertip leaves a magical glowing
  trail — bright arcane pale-gold light, a soft sparkle of drifting motes off the line, a faint
  shimmer pulse travelling along the drawn arc. This is NOT the flick trail: it is clearly
  something enchanted forming.
- **Completion must be unmistakable ("truly signal the drawing is complete"):** the instant the
  loop closes, the circle SEALS — a bright flash chases around the full circumference (a
  chase-light sweep, ~0.2 s), the ring solidifies into a glowing seal that holds and brightens
  for a beat, with a small chime-like shimmer cue. Only then does the bubble form. The founder
  must never wonder whether their circle counted.
- **The bubble snaps shut:** the seal blooms into a translucent sphere shell materialised around
  everything inside the loop (one bubble, however many ghosts — a bubble with three angry ghosts
  inside is a good screenshot). Pale, glassy, iridescent, wobbling.
- **They are trapped and they know it:** the ghosts inside bang on the shell from within — run
  into the walls, press their faces against it, muffled rattling and banging (their trapped
  voice from your voice table), the shell deforms slightly at each impact and bobs from the hits.
- **It flies up:** after ~1.5 s the bubble breaks free of the floor and floats upward — slow at
  first, then rising — with the ghosts tumbling inside, banging, panicking.
- **It pops at the ceiling:** contact with the ceiling (the room's real ceiling height, from the
  scene bounds) bursts the bubble — full kill juice for every ghost inside (the pop is a proper
  bang: particles, spatial sound, a small shake).
- **Or the founder swishes it:** a fast hand stroke through a rising bubble pops it early, same
  kill. Batting the bubble around mid-flight also works — treat the shell as a light physical
  body the hand can hit (impulse on fast-hand contact, pop if the hit is hard).
- A bubble that reaches open sky (no ceiling in the room bounds — a doorway, a stairwell) keeps
  rising; pop it with a swish before it escapes, or it pops at ~2.5 m and rains the kill juice
  down. Never a silent despawn.

## 3. Garlic and cross (held wards)

- Two physical props spawn on a real surface near the player at game start: a garlic bulb and a
  cross. Simple procedural meshes (brief 3.5 style, no new assets), unmistakable at a glance.
- Pinch-grab a prop like a ghost (it does not struggle, does not grumble, does not die). Holding it
  is the point: every free ghost inside the ward radius reacts — turns and FLEES the prop
  (repelled: run away, arms up, shriek), radius per prop (garlic ~0.8 m, cross ~1.2 m — tune on
  device). They push, they never kill: a cornered ghost cowers at the room edge until the ward
  leaves.
- Keep the founder's arsenal honest: garlic/cross push, the trap circle holds, the grave kills.

## 4. The grave

"A whole to put them in and glide dirt on top to grave them."

- A grave spawns near the player at game start: a dark rectangular pit in the floor (a hole mesh
  with a dirt rim; a small headstone silhouette for the read), placed on open floor by raycast.
- Drop a held ghost over the pit → it falls in (below the rim, out of sight, muffled gurgle).
- Then **glide dirt on top**: one slow horizontal palm pass over the pit → a dirt layer slides
  across (a procedural mesh sweep, brief 3.5 style), the mound closes → buried → scored kill (the
  full kill juice, bigger shake — this is the signature kill).
- A ghost dropped beside the grave just lands; the grave only swallows what is dropped INTO it.

## Verify

**The founder keeps the headset quiet (hard rule):** after every on-device verification — every
soak, every screenshot, every launch — force-stop the app (`am force-stop
com.intentionalstudio.goliath`) and restore the proximity sensor before you finish. Never leave
a soak running unattended; the founder hears its pops from across the room.

The founder does not test until the whole chain (31 → 27 → 28 → 29) is installed: your on-device
verification is screenshots + soaks, self-served off-head. Same as brief 26:
`powershell.exe -ExecutionPolicy Bypass -File unity/build-and-install.ps1`, then
launch + logcat per unity/DEPLOY.md. Grep `[GOLIATH voice]`, `[GOLIATH trap]`, `[GOLIATH ward]`,
`[GOLIATH grave]`, and `[GOLIATH fps]` still holding 90 with the new systems live. Report the
frame cost of each addition and anything that reads cute instead of creepy. One brief per turn —
then stop.
