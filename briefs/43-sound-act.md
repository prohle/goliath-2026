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

## 2. The held ghost acts like a cat grasped at the neck (the founder's rule, verbatim)

> the ghost... must act like a cat being grasp at the neck, right now, it immediately flicks,
> very bad experience.

The reference is the scruff reflex: a cat picked up by the neck goes LIMP and placid. That is
the held ghost. Today's struggle is random-axis sine jitter that reads as "flicking" — kill the
jitter entirely and replace it with the scruff response:

- **On grab:** one startle beat (a small flinch, ≤0.2 s), then the ghost goes limp — it hangs
  with WEIGHT from the pinch point: limbs dangling soft, body curled slightly, a slow
  pendulum settle as the grip moves (natural lag and sway from carry motion, the same ease a
  hung cloth has — never stiff, never twitching).
- **Held at rest:** stillness with life only — a slow breath bob, the head lifting to look at
  the player (gaze), occasional ear-twitch equivalents (a finger curl, a leg re-tuck). No
  per-frame noise, no flick, no scale change (size stays true — deformation is reserved for
  the deliberate squeeze only).
- **Talking:** it argues from the limp hold — head turns, small emphatic lifts of a hand, a
  shake of the head at your worst points. Conversational gesturing from a settled body.
- **Panic is earned, not default:** the thrash returns ONLY when squeezed toward the squish
  threshold (then full pedaling panic), or roasted through smug composure. A calm hold never
  escalates on its own.
- Acceptance: held, the ghost visibly hangs limp with a slow sway — "a cat grasped at the
  neck." Any flick reads as failure. Screenshot a held limp ghost mid-sway.

## 3. The grasp, recalculated for face-height (the founder: "grasping is still not accurate
for a ghost that in front of the player face, i cant grasp it, recalculate grasp ability")

Brief 40's assist was tuned on floor-height synthetic reaches; the founder STILL cannot grasp a
ghost directly in front of their face. Diagnose from their session's `[GOLIATH reach]`/grab
logs (they are rich — pinches logged with nearest-ghost offsets), find why near-field,
face-height captures fail (pinch-geometry inversion at <50 cm; the ray-from-palm degenerate
when the hand is already beside the target; flyer/percher capture paths), and recalculate the
capture cone so a face-height ghost in front of the player is graspable first-try, every try.
Add a synthetic soak case: 20 reaches at 15-30 cm from the head at eye height — all capture.

## 4. The restart button (the founder: "dont force people to grasp a ghost to restart")

Game over shows a pinch-able **RESTART** button in the HUD ("pinch to restart"), always —
no ghost-grasp required to start a new run. The grab-restart path can stay as an alternative.

## 5. The glove: transparent with a dark premium rim

The founder's visual direction: "the ghost hand should be transparent with rim in dark premium
so user can see their real hand mostly go through." Re-tune the glove material: near-fully
transparent body (the real hand dominates), a crisp dark rim outline on the silhouette
(premium, subtle glow-free) — an elegant dark-edged ghost of the hand, not a pale glove.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Deliverables: the WAV path with voice peaks, the mic-open log lines, the mix-probe log line
at launch, and the held-acting screenshots. One brief per turn — fix, prove, report, stop.
