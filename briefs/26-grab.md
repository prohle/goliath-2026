# Brief 26 — the founder's V25 playtest: grab, scale, individuals, gaze, gear, 90 Hz

**claude-opus-5.5.** The founder played V25 on the Quest 3 (23 Nov 2026). Their words, verbatim:

> i cant pick them up, and resize the ghost to be 1/4 as big, but ensure super good quality, they
> have to look to find the player eyes. for example if i look down to the ground, the ghost on the
> ground should look up
> when i try to pick one up, all of them disappear, they should be unrelated individual, coming from
> different corner
> i can't pick them up right now, dont kill them unless i throw them or squash or squish them or
> pull them apart
> allow the user to have a gear to adjust their size, and their speed attacking
> tell opus that, ensure super high quality, high frame rate 90hz real
> some of them can rise from the ground

This brief is the core play overhaul. Brief 27 (queued) covers the voices, the trap circle, the
garlic/cross and the grave — do not start them here.

## 1. Why picking one up makes them all vanish (diagnosis — verified in code)

Three chains combine, and all three trace to one design error: **every ghost marches at the head and
stops at `reachM` (0.45 m)**, so the whole horde ends up in a tight ring around the player. Then:

- **A (the wipe).** Each arrival calls `GhostReached` → a life; the third life → `GameOver` →
  `factory.KillAll()` — every ghost on screen is destroyed in one frame. To the founder, leaning in
  to grab one, the board evaporates "when I try to pick one up".
- **B (the misread).** A reach toward a ghost moves the index tip over
  `FlickRecognizer.minSpeedMps` (1.5 m/s) with 6–45 cm displacement → a flick is classified →
  `FlickSweep` kills every ghost the projected segment crosses. Because they are all clustered in
  the ring around the player, one misread reach kills ALL of them at once.
  `GhostGrab`'s grace (`Grace`) only starts once the pinch point is inside the 15 cm grab radius and
  pinching-or-slow — the approach stroke classifies BEFORE the hand arrives, and FlickRecognizer's
  Update can run before GhostGrab's in the same frame (undefined script order).
- **C (the restart).** In `Ready` state any flick calls `StartGame` → `KillAll` again.

### The fix (the founder's new rules, replacing the old three-verb doctrine)

1. **The bare air flick is no longer a kill. Remove the flick-kill entirely.** `FlickSweep` kills
   nothing (keep the arc trail as decoration if it is free). The game starts on the first successful
   **grab** instead of the first flick; the "Flick." prompt becomes "Grab one."
2. **A grab never kills.** Pinch, hold, carry, and a plain release (under throw speed) are all
   harmless. Ghosts die ONLY by:
   - **throw** — release over `throwSpeedMps`: 1 damage on landing + the impact sweep (exists);
   - **squash** — the downward palm push (HandSmash, exists);
   - **squish** — new: crush it in the pinch (grab held + the pinch squeezes hard: thumb-index
     distance collapses past a squeeze threshold while held → it pops; design the exact gesture so a
     normal hold never triggers it — e.g. only when the tips close under ~1 cm and the ghost is
     held, with the grab radius as the gate);
   - **pull apart** — new: two hands hold the same ghost (both pinch points in its grab radius),
     the hands move apart beyond ~1.5× its height → it stretches (scale X/Y under tension, the
     bodies have no halves — stretch, then pop into the kill juice). Both hands must already be
     holding it; a hand arriving alone never tears.
3. **Proximity pinch.** When the thumb-index gap closes under ~2 cm within grab radius, it is a
   grab even if `OVRHand.GetFingerPinchStrength` reads low (hand tracking at close range and odd
   angles is noisy). Log both signals; keep the strength channel as an OR.
4. **Game over must never look like a mass delete.** On the third life lost the horde STAYS
   (frozen, waves stop spawning); a centre message says "GAME OVER — grab a ghost to restart";
   grabbing any ghost restarts with a fresh board. Ghosts reaching the player keep costing a life
   (they attack — the founder calls it "their speed attacking") but the wipe is gone.

## 2. Quarter size

`ghostHeightM` 0.45 → **0.11** (11 cm). Re-tune every absolute-metre field that assumed 45 cm:
`grabRadiusM`, `reachM`, `throwHitRadiusM`, `minSpawnM`, ring radii, `fistRadiusM`,
`squashSlackM`/`squashAboveM`, `climbMaxM`, `topInsetM`, `stepDownM`, `probeAheadM`,
`bubbleGapM`, struggle amplitude. Ratios (`kneeK`, `bodyRadiusK`, `centreHeight`) are already
relative — leave them.

**Quality mandate ("ensure super good quality"):** same meshes, same vertex colours, no LOD pop.
The founder holds them near the face — check that the walk-cycle IK, the grab glow pulse and the
grumble bubble still read at ~30–40 cm eye distance; bump `bubblePx` and glow pulse if they shrink
invisibly. Near plane is already 0.01 m.

## 3. Unrelated individuals, from different corners; some rise from the ground

- **Corners.** `WaveManager.SpawnOne`/`RoomScene.TryPickSpawn` must spread consecutive spawns across
  the room: never the same edge/corner twice in a row, prefer the one farthest from the previous
  spawn. The horde arrives from everywhere, as individuals, never a column from one spot. Keep the
  seeded generator reproducible.
- **Risers.** ~15% of spawns rise from the floor instead of an edge: pick an open floor point, a
  dirt mound bulges (a small procedural mesh, brief 3.5 style — no new assets), the ghost rises out
  of the floor over ~1 s (clip through a dark ring hole, keep the existing materialise + `SpawnOn`
  tilt), then walks. Creepy, quiet, under budget.

## 4. They look for the player's eyes

Every free ghost watches the HMD (`FlickRecognizer.Head`), with creepy motion — not a smooth servo:

- WalkRig creatures: rotate the head bone toward the eye, clamped (~±50° yaw, ±60° pitch). The
  body keeps its walking heading; the head watches you — a ghost walking away turns its head back
  to keep you in view as long as the clamp allows.
- Rig-less base bodies: pitch the body toward the eye up to ~20°.
- Motion: mostly still, slow drift, occasional quick snaps (saccades). The founder's acceptance
  example is literal: **look down at the floor → the ground ghost looks up at you.**
- Held: it looks at the eye and argues (the grumble bubble already exists).

## 5. The gear (founder's live tuning tool)

An in-world, MR-native settings gizmo — no screens, no menus-as-overlay-text. Two dials the founder
can operate mid-game with a pinch:

- **ghost size** — 5–45 cm, default 11 cm; existing ghosts resize smoothly (lerp over ~0.5 s, not a
  pop), distances re-derive from the live value;
- **attack speed** — ghost march/attack rate 0–2×, default 1×.

Design latitude: a small gizmo parked on the left wrist or in a room corner, pinch to open, two
pinch-drag sliders. It must be discoverable in the first 10 seconds of a demo.

## 6. 90 Hz, real

`displayHz` is set to 90 but the founder demands it HOLDS 90 with a full wave alive. Print measured
frame stats to logcat every few seconds (`[GOLIATH fps]` from OVR metrics). If frames slip: tune
wave sizes, `capacity`, `eyeTextureScale` (1.25 → 1.0), particle counts; zero per-frame
allocations. Report the measured frame times on device in your final report — a number, not a hope.

## 7. Steering truth

Update `.kiro/steering/product.md` to match the new doctrine (kill verbs: throw/squash/squish/
pull-apart; air flick dead; the gear allowed; risers; web build frozen) so steering stops
contradicting the briefs. The runner has already updated the agent prompt and pinned the model.

## Out of scope

The 100 creature GLBs are FINAL (all individually built, vertex-coloured) — do not touch Blender.
No web work. No controllers. No new packages. Voices, trap circle, garlic/cross, grave = brief 27.

## Verify

From the repo root (device 2G97C5ZJ2V049W, close the editor first):
`powershell.exe -ExecutionPolicy Bypass -File unity/build-and-install.ps1`, then launch and
logcat per unity/DEPLOY.md. Grep for `[GOLIATH grab]` (pinch start + GRAB lines), `[GOLIATH smash]`,
`[GOLIATH fps]`, and no `[GOLIATH flick]` kill lines. Report: the grab-misread fix, the measured
fps, what you tuned, and anything you disagree with. One brief per turn — then stop.
