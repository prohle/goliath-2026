# Brief 43 — the silent build: audio and the argue loop, end to end; the held ghost acts

**claude-opus-5.5.** The founder, live on brief 40's final build, verbatim:

> the voice lost, i cant hear any sound, or talk to any of them.
> when i lift the ghost up, its size can't be deform, and its shape does not look erratic,
> right now they blink and flex randomly, making no sense, they have to act like they disagree
> politely or struggle and not just jagging around like morphing.

Live-session evidence (pid 24825, 12:55): zero `[GOLIATH ear]` lines (the VAD/mic loop never
produces a phrase), zero `[GOLIATH voice]` events, and AudioTrack reports millions of frames
delivered — **the mixer streams but renders silence.** This is a regression on 40's build: 28
shipped working voices and a working argue loop (WAV recordings in `shots/b36`, 27's levels in
place). Runs directly after brief 42.

## 1. Sound, end to end (find the mute)

- **Audit the whole mix chain on this build:** Unity's master volume, AudioListener state, 39's
  master 0.7 change, 40's NEW pause-duck (the proximity duck may engage without a logged pause —
  check its trigger state every launch and log it: `[GOLIATH audio] master X duck Y`), and the
  per-bus levels. Something renders the stream silent — find it by measurement: probe the final
  mix (an OnAudioFilterRead meter on the listener) and log peak dB per second in the soak.
- **The mic loop:** brief 40's own report flagged `NullReferenceException` in
  `GhostArgue.Listen` ("the mic failed to open once and retried") — on the founder's device it
  appears to fail permanently: zero `[GOLIATH ear]` lines a whole session. Root-cause the mic
  open (permission state logged at launch — the exact grant, not an assumption; the
  AudioRecord init order; the NRE), and log every mic-open attempt + result.
- **Acceptance, in 36's style:** the soak records actual device audio
  (`-e goliath_rec 45`) and the report contains a WAV path with measurable voice peaks; the
  log shows `[GOLIATH ear]` phrases captured from a played recording into the mic, and the
  founder's next session has working voice + conversation again. If the mix probe can't
  find the silence, bisect: revert 39's level change and 40's duck separately.

## 2. The held ghost acts (no morphing)

The founder's exact rule: lifted, "its size can't be deform, and its shape does not look
erratic" — today's struggle is random-axis sine jitter + rotation jitter that reads as
"blinking and flexing randomly, jagging around like morphing." Replace the noise with ACTING:

- **No scale deformation while held** (size/shape stays true; deformation is reserved for the
  deliberate squeeze, brief 29's system).
- **Struggle is performed, not jittered:** using the walk rig where present — legs kick and
  pedal (the Flail system), the body twists away from the grip and arches, the arms push
  against the pinch, the head shakes "no" or turns to look at the player while it argues, the
  whole body does slow determined squirm cycles (1-2 Hz, deliberate) instead of 4 Hz random
  jitter. Rig-less bodies: a slow pendulum writhe + lean-away, not wobble.
- **"Disagree politely" mode:** when the AI/persona is talking (arguing), the struggle CALMS
  to conversational gesturing — head shakes, shrug-like lifts, hands up — the bubble and voice
  carrying the argument while the body gestures agreement/disagreement, not a seizure.
- Smug ghosts held: smug composure (arms crossed stillness, slight smug tilt), struggling only
  after they're roasted (brief 29's crack).
- The randomness budget: pose variation between cycles yes, per-frame noise no. Log nothing
  new here — the acceptance is a screenshot of a held ghost mid-ACT (a leg kick + head turn
  reading clearly) and the founder's verdict.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Deliverables: the WAV path with voice peaks, the mic-open log lines, the mix-probe log line
at launch, and the held-acting screenshots. One brief per turn — fix, prove, report, stop.
