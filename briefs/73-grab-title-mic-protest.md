# Brief 73 — the name, the mic, the grab, the protest (2 Dec 2026, EST)

Founder reports (verbatim threads from 2 Dec):

1. "the game name (bloody font) is not seen at all, where is this, and the sound intro is very low" +
   "it was very big and beautiful" + "recover the name of the game during intro"
2. "i can't grasp many of the ghost and they are not talking replying to me"
3. "when i grasp them, they dont use their hand and moving their lengh protesting, the entire thing
   just glitching randomly, not good"

## Root causes found in source

- **Title.** `StoryMode.EnsureBloodQuad()` reads `tm.bounds` the same frame the title text is set
  (and at `alpha = 0`, the text block being only the blood card's ruler). Bounds read before TMP
  finishes laying out can be zero or stale → a zero-scale invisible quad, and since
  `title.text = ""` in the hold path, NOTHING shows. On b71 the broken font atlas also poisoned
  the bounds. No fallback fired because `bloodQuad` was non-null (the quad existed, it just had
  zero scale).
- **Intro volume.** `StoryMode.Say()` played narration at `PlayOneShot(c, 1f)` with no spatial
  effect — a flat, quiet voice in a horror game whose founder asked for "scary and 5 times louder"
  back in brief 65's thread.
- **Grabs + replies.** Logcat evidence: `[GOLIATH ear] mic live: ~80000 samples ... peak -120.0
  dBFS, RECORD_AUDIO granted, recording True, reopens 13, DEAD` — AudioRecord delivers pure digital
  silence despite the granted permission. That is the classic signature of the **Quest system mic
  privacy toggle being OFF** (Settings → Privacy → Microphone), which app-side reopens cannot fix.
  Consequences: STT hears nothing → ghosts never reply; the shout path for cracking **smug ghosts**
  (intangible by design, `Ghost.Smug`) is dead, leaving only the stare path — previously a tight
  7° cone for 1.6 s, too strict to carry the feature alone → "can't grasp many".
- **Protest anim.** `Ghost.Scruff()` summed a 1.1 Hz pedal, alternating half-rate push bells, and
  a nuzzle at three fractional frequencies (×1, ×0.5, ×0.25), all smoothed by an `Ease` tau of
  0.12 s that attenuated the 1.1 Hz badly. The sum read as random tremor — "glitching randomly".

## Changes (My project only)

- `Assets/Scripts/StoryMode.cs`
  - `EnsureBloodQuad()`: `tm.ForceMeshUpdate()` before reading bounds; if `bounds.size.x < 0.01 m`
    the quad is destroyed and `bloodQuad` stays null so the existing fallback shows the plain-font
    GOLIATH name instead of nothing; new diagnostic log. **The name always appears now.**
  - Narrator gains an `AudioEchoFilter` (delay 260 ms, decay 0.5, wet 0.3, dry 1) — the voice of
    the cathedral resonates.
  - `Say()` plays narration at `PlayOneShot(c, 3f)` — 3× louder intro voice.
- `Assets/Scripts/SmugRoast.cs` — stare crack softened so it can carry smug-ghost cracking while
  the mic is unreliable: cone 7° → 10°, hold 1.6 s → 1.0 s.
- `Assets/Scripts/GhostArgue.cs` — after 4 consecutive dead mic windows (~20 s of granted-but-silent
  capture), a throttled HUD telegraph (once per 30 s): "The mic hears nothing at all — flip ON
  Settings → Privacy → Microphone on the Quest, then the ghosts can hear you."
- `Assets/Scripts/Ghost.cs` — the held-ghost protest is ONE dominant slow cycle:
  `KittyPedalHz` 1.1 → 0.85; both arms shove **together** on a single bell (the alternating
  half-rate bells are gone); the nuzzle drops to a single term (the ×0.5 and ×0.25 fractional
  frequencies are deleted); amplitudes up (hip 22→30°, knee 28→36°, arm 40→55°); limb `Ease` tau
  0.12 → 0.08 so the beat survives smoothing. Panic/fidget/talk paths untouched.
  `KittyRollDeg` removed (unused).

## Verification plan

- Build 0 errors (compile-check + build-only).
- Logcat after deploy: expect `[GOLIATH b63] the blood card is BUILT ... (N.NN m wide)` with
  N.NN > 0, or the new b73 bounds warning + plain-name fallback — either way the name shows.
- ~90 fps sustained, 0 NullReference/ArgumentNull exceptions.
- If the Quest mic privacy toggle is off: the new telegraph appears within ~20 s of the ear
  detecting dead air, and repeats at most every 30 s.

## Status

Code complete. Built + deployed + verified: PENDING.
