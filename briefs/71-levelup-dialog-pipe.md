# Brief 71 — faithful level-up scene, faster dialogue, no text over the ghost, bigger steadier blood pipe

Date: 2 Dec 2026, ~17:05 EST. Status: code done, UNVERIFIED on device until the founder playtests.

## Why

Four founder requests from 2 Dec 2026 (~16:46 EST), quoting the reference
`C:\Users\leyen\projects\prize-hunter\kiroween-2026\_local\level-up.html` (read-only reference; no edits
there):

1. "You still not deploy faithfully in unity the level up scene as shown in level-up.html" — brief 69's
   port was a simplified version (orb-dot rings, one merged 4.4 s run). The web's is a three-phase
   choreography with light pillars, ring-mesh shockwaves, a 36-orb double-helix choir and its own
   bell times.
2. "The dialog should happen faster."
3. "Don't show text on top of the ghost."
4. "The blood pipe should be bigger and stable on user point of view."

## What changed — the ascension (`Assets/Scripts/NightsManager.cs`)

Rebuilt `BuildAscension()` / `Ascension()` as a faithful port of level-up.html section 9 + its main
loop decay constants (brief 69's version replaced):

- **Three phases on the web's own timings**: 0.65 s `convergence` → detonation → 1.5 s `supernova` →
  4.2 s `revelation` (total 6.35 s). The web's `timeDilation` bullet-time stays out (the pause system
  owns the clock — brief 69's ruling, kept).
- **Convergence**: the web's organ chord (110, 164.81, 246.94 Hz — pitch ratios 0.5/0.749/1.123 off
  the chime) plays while the pillars ramp in. (The web's relic-shrink has no relic here; skipped.)
- **Detonation**: `burst = 1`; the three ring shockwaves fire **together** at scale `1 + idx*0.45`
  (web: `sw.scale.setScalar(1 + idx * 0.45)` — brief 69 staggered them 0.3 s apart, unfaithful); the
  banner appears; the choir spawns.
- **Light pillars — new**: two procedural open-cylinder meshes (the web's
  `CylinderGeometry(0.95, 1.35, 26, 32, 1, true)` inner gold `0xfef08a`, `(2.1, 2.75)` outer teal
  `0x2dd4bf`), height 6.5 m for a room (web: 26 m nave). Opacity = `(rest 0.16/0.10 + burst *
  0.62/0.42) * envelope`, scale = `1 + burst * 1.05/1.4`, exactly the web's main-loop formulas; the
  envelope ramps in over the convergence and out over the last 1.2 s.
- **Shockwave rings — now real ring meshes**: procedural `RingGeometry(0.9, 1.55, 64)` equivalent,
  flat at floor + 0.06 m, expanding at the web's `12.5 - idx*2` scale/s and fading at 0.58 opacity/s
  (brief 69: eight orb-dots per ring).
- **The choir — the web's exact update loop**: 36 orbs, strand = i % 2 (gold/teal), start angle
  `(i/36)*4π + strand*π`, radius `1.65 + strand*0.45`, spin 4.6 rad/s, radius +0.65 m/s, life
  −0.38/s, opacity = life (brief 69: 16 orbs, custom spiral). Verticals halved for room scale: start
  `y = 0.7 + i*0.075` (web 1.4 + i*0.15), climb 2.75–3.85 m/s (web 5.5–7.7).
- **The bells on the web's own times**: `fanfareNotes` at 0/120/240/360/500/650 ms (brief 69 used an
  even 120 ms grid starting at 150 ms), plus the 110 Hz bell at 520 ms (web's loudest, 4.4 s), plus
  the FM choir swell (440, 554.37, 659.25, 830.61, 987.77 Hz) at 120 ms.
- **The banner on the CSS `ascensionReveal` keyframes, exactly**: 0→14 % (0.616 s) scale 0.84→1.03
  with an ease-out-cubic and fade in; hold to 82 % (3.608 s) scale →1.0; 82→100 % scale →0.95 fading
  out; the downward drift maps to translate −50 %→−56 %. Content now matches the web overlay: the
  eyebrow `✦ SANCTUM CONDUIT OVERCHARGED ✦`, the big `LEVEL UP: ASCENSION`, `RANK {roman} — {title}`,
  the two perks, and the cleared-night line small at the bottom.
- **Materials**: pillars, rings and choir orbs now wear `GOLIATH/Arcane` (transparent, both faces —
  brief 27's material) via a new `SetAlpha()` helper, so they fade like the web instead of popping;
  brief 69 used opaque unlit orb paint. A `detonated` flag guards the detonation (the old burst==0
  check would have re-fired it).

## What changed — faster dialogue (`Assets/Scripts/GhostArgue.cs`)

- `endSilenceS` 1.0 → **0.65** (VAD closes the phrase sooner after the last word).
- `thinkBeatS` 0.5 → **0.25** (the first spoken word comes sooner; the think beat still plays).
- Together ≈ 0.6 s off every exchange's phrase→voice latency (the log line at
  `[GOLIATH voice]` reports both).

## What changed — no text on top of the ghost (`Assets/Scripts/GhostGrab.cs`)

- `ShowBubble()` still carries the line (the voice machinery reads it — `BubbleText()` feeds the
  lift opener to `GhostArgue`) but never activates the bubble GameObject: the held ghost is heard,
  never read. This covers every writer — the corpus rotation, the AI's streamed reply tokens, the
  "*leans in* tsss..." think-beat and the "*perks up*" hear cue (all go through `ShowBubble`).
- `BubbleText()` drops its `activeSelf` gate (the bubble never activates now; the line is read from
  the text field, not the screen).

## What changed — the blood pipe (`Assets/Scripts/NightsManager.cs`)

- Bigger: font 0.055 → **0.095**, rect 0.5×0.07 → **0.95×0.12**, anchor moved to (−0.24, −0.19, 0.95).
- Steady: no longer head-parented (raw head jitter rode it before). It chases the head-relative
  `SurgeAnchor` with a fast smooth follow in `Update` (`1 − exp(−14 dt)` lerp/slerp): view-locked,
  but de-jittered.

## Verification plan

1. Build: `compile-check.ps1` then `unity/build-and-install.ps1 -Brain 0.5b` (UPM env exports set).
2. Install verified on the device: `adb -s 2G97C5ZJ2V049W shell dumpsys package com.intentionalstudio.goliath | grep lastUpdateTime`.
3. Fast check of the ascension: `adb shell am start -n com.intentionalstudio.goliath/com.unity3d.player.UnityPlayerGameActivity -e goliath_night 1`,
   clear the night, watch: organ swell → pillars ramp → detonation (banner + three rings + helix choir + bells).
4. Dialogue: hold a ghost, say a sentence, measure last-word→first-spoken-reply in the
   `[GOLIATH voice]` logs (expect ≈ 0.6 s better than brief 70).
5. Blood pipe: bottom-left, bigger, steady while turning the head.
6. No text over a held ghost at any time.

Note: the b70 build hung after Unity exited (a lingering Gradle/OpenJDK daemon held the stdout pipe
open; the PowerShell script never printed again). The b70 APK was deployed manually and the daemon
killed; if the b71 build ends the same way, deploy manually with `adb -s 2G97C5ZJ2V049W install -r`.
