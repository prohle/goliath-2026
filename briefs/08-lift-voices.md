# Brief 08 — the lift, the voices, the haunting

Implement tasks **2.8 and 2.9** with **claude-opus-5.5** quality — the founder has set Opus as the
model for all GOLIATH work from here.

The corpus is frozen in `web/src/grumbles.ts` (155 lines); the registry in `web/src/registry.ts`. Read
both before writing.

## 2.9 — the lift (the comedy centrepiece)

- **Grab:** a pointer-down on a ghost followed by a **slow drag** (below flick speed) picks the ghost
  up. It dangles from the pointer: legs toward the ground, a wiggle (2 Hz, small), its life bar
  hidden while held. The flick classifier is untouched — a fast stroke on the same ghost still kills.
- **Speech bubbles:** a small canvas-drawn bubble above the held ghost, a new line every 1.5 s from
  the corpus (first `lifted`, then rotating `held`), each line shown for 1.4 s, max 12 words, sized to
  the ghost.
- **Voice:** the browser's `speechSynthesis` speaks each bubble line — free, no files. Pitch and rate
  per body type: squat = slow and deep, spindly = fast and squeaky, blob = wet and slow, crowned =
  imperious and medium. Map the 8 bodies to 8 (pitch, rate) pairs; log the pairs in the report.
- **Drop:** release = the ghost falls to the ground (fast, small bounce) and takes **1 damage** with
  the existing flinch and bar. A `dropped` line plays.
- **Throw:** a fast stroke while held = the ghost is launched along the stroke, lands, 1 damage, a
  `thrown` line. Distance from the throw; a thrown ghost that hits another ghost deals that ghost
  1 damage too (a nice trick shot, not a farmable loop - the thrown ghost cannot damage more than one).
- **Killed lines:** when any ghost dies, a `killed` line has a 30% chance to play as a bubble (never
  spoken, just shown) - do not let it fight the score pop for space; the score wins, the bubble sits
  higher.

## 2.8 — the haunting (the sound bed)

All WebAudio, generated, no files:

- **Wind bed:** filtered noise (two detuned lowpass bands), slow LFO on gain, -24 dB under the thud.
- **Whisper layer:** short filtered-noise bursts with vowel-formant banding, random pan, every 4-9 s,
  quiet; a louder one when a ghost reaches the player.
- **Moans:** a slow sine glide (200->150 Hz) with vibrato, every 15-25 s, distant (lowpass, reverb-ish
  delay), random pan.
- **Wave-start voice:** the deep taunt - a formant-shifted low voice saying the wave number is too
  complex for synthesis; instead a deep **"whoosh-thud" swell** announces each wave (and a double
  swell for mini-boss waves). No words in audio; words live in bubbles.
- Everything ducks 3 dB under the thud and the multi-kill.

## Acceptance

```
npm run check
```

Exits 0, gaining: a grab-classification test (slow drag grabs, fast stroke kills, both from the same
pointer stream); a grumble-rotation test (held lines cycle without repeat within 8); a throw-damage
test (one thrown ghost damages exactly one target); and an audio test (the wind, whisper and moan
nodes exist and duck under the thud).

`npm run dev`: grab a ghost, it argues in a bubble with a voice; drop it, it takes 1 damage and
complains; the wind never stops.

## Report

The (pitch, rate) map for the 8 bodies, how the bubble is drawn, the grab/kill disambiguation on the
same pointer stream, and how the audio bed is structured. Do not commit.
