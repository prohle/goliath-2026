# Brief 36 — exactness: touch what you see (hit volumes = visual bounds; the anchor audit lands now)

**claude-opus-5.5.** The founder, on the 08:15 build, verbatim:

> there was a ghost right in front of me, but i am not able to touch it or slap it with both of
> my hands, look like it is not exact.

This is the root of weeks of "can't grab / can't slap / not exact": **the interaction geometry
is not the visual geometry.** Hit tests use radius constants from the 45 cm era — at 11 cm, the
squash target is a ~2.4 cm core inside a body that reads 5–7 cm wide; a slap that visually
lands passes through nothing. And brief 33's anchor audit (ghosts standing beneath the surface)
is still queued — the visual position and the logical position can also be offset. This brief
runs directly after 35, before the AI (28).

## 1. Every hit volume = the ghost's visual bounds

The renderer already knows the truth: `Renderer.bounds` is the world-space box of what the
founder actually sees (walk pose included). Use it.

- **Slap/squash:** the palm must cross INTO the ghost's world bounds (grown by a small slack,
  ~1 cm) at slap speed — not approach a radius constant around its axis. Vertical band: from
  the bounds' min Y to max Y — a slap on the head counts, not only mid-body.
- **Clap-between-palms (35's new gesture):** both palms converge with the bounds between them
  inside the grown bounds box.
- **Grab assist:** the snap targets the bounds' nearest point, not the axis — and the assist
  radius reads from the bounds' width (≥ half the visual width + 2 cm).
- **Throw-sweep, climb latch, ward repel, bubble encasement, fist smash radius:** all switch
  from `BodyRadiusK × height` constants to per-ghost bounds — one shared helper (e.g.
  `Ghost.VisualBounds`), computed once per frame per ghost (it moves while walking), reused by
  every system. No per-system math.
- The struggle wiggle (±3.6 cm at 4 Hz) counts: grow the held-hit bounds by the wiggle so a
  clap around a wiggling held ghost doesn't whiff.
- Log every miss-with-contact: a palm entering within 2 cm of the bounds at < slap speed, or a
  slap-speed palm entering within 2 cm of the bounds without a kill, logs a `[GOLIATH miss]`
  line with the geometry — so the founder's real hands tune whatever's left.

## 2. The anchor audit (brief 33, pulled forward — the founder has felt it twice)

Execute `briefs/33-anchor.md` in full as part of this turn: feet-first anchoring on every model
(creature glbs AND the 9 base bodies AND the soldier — the founder's in-front lures are base
bodies), the FloorY reconciliation, the clip-plane check, the `[GOLIATH anchor]` spawn line,
and the table-top photo with soles ON the surface line. (Brief 34 will no longer include 33.)

## 3. Acceptance (photographic + mechanical)

- A screenshot of a hand mid-slap through a ghost's visual body with the kill registering in
  the same frame's log (soak-simulate the palm if you can, or photograph the kill juice of a
  real hit and quote the line).
- The anchor photo: soles on a table top.
- A soak where a scripted palm sweep through a walking ghost's bounds kills it ≥ 95% of the
  time across 20 sweeps at varied heights (head-level, body-level).

## 4. The voices must be AUDIBLE (the founder hears nothing)

Brief 27 built the voice system (measured 0.017 ms cost, per-theme textures) but its report
admits it could not hear the device — and the founder confirms: **no voice talking at all.**
Either it never plays, or it plays too quietly to register.

- **Instrument the audio path:** every voice event logs its measured peak amplitude
  (`[GOLIATH voice] … peak -XdB`) — from the AudioSource meter or an OnAudioFilterRead probe.
  If peaks read silence or −60 dB, the bank/routing/spatial blend is broken: find it and fix it.
- **Mix for a real room:** a 10 cm ghost gurgling at 2 m must be clearly audible at
  conversational level — set the rolloff curve so nothing worth hearing dies before 3 m. Loud
  enough to hear over the Quest's fans and a quiet room; the voices are the game's soul.
- **A haunted room is never silent:** raise the ambient vocal rate — some ghost says something
  every few seconds (idle mutters, march moans, pleas from corners, held arguments). Not a wall
  of noise: one voice at a time, nearest-first, but never 10 seconds of silence.
- **Prove it with a recording:** capture the app's audio off-device (adb screenrecord with
  audio, or an audio-capture build hook), pull the file, and put its path in the report so a
  human can hear the ghosts before the founder has to.
- The founder expects "voice talking": brief 28 brings actual words (the TTS). Your job here is
  that the moans, cries and pleas are unmistakably PRESENT and audible in the meantime.

Hard rule: the founder keeps the headset quiet — force-stop + restore the proximity sensor
after every on-device check; never force-stop a session the founder is playing.

One brief per turn — fix, prove, report, stop. Brief 28 (the AI) follows.
