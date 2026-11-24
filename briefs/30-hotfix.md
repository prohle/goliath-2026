# Brief 30 — HOTFIX: the ghosts are invisible; bring back the ghost hand; prove what you ship

**claude-opus-5.5.** The founder played the 19:11 build for 10 minutes (19:11:32–19:21:05) and
reports, verbatim:

> i dont see any ghosts or creatures at all, no sound either.
> bring back the transparent ghost hand with boundary before, i dont understand why i have circle
> around my wrist and hand for.

This outranks the queue. Fix this before brief 27. The no-sound part is expected (brief 27 owns
audio) — do not build audio here.

## The facts (runner-verified tonight)

- The rig IS in the scene (GUIDs checked) and the game layer IS running: a launch with
  `-e goliath_soak 8` logs `[GOLIATH fps] … live 3` at a steady 90.0 fps, 0 dropped.
- The founder, wearing the headset, saw NO ghosts for 10 minutes. Hand rings rendered (unlit),
  passthrough rendered. So the app runs and UI-class meshes draw — but ghost bodies do not
  visibly exist to a human in the room.
- Your soak verified performance only — nobody ever LOOKED at a frame. The Ready-state lure
  path (3 ghosts walk up and stand watching) has never been visually verified on device.
- Suspects, in the order I'd check (add what you find):
  1. **The riser clip plane leaking.** `GhostVertexColour.shader` clips `positionWS.y - _ClipY`;
    the Repaint default is -1000 (off), but a burrow/rise/dismiss path may leave `_ClipY` set for
    normal walking ghosts — or set it for ALL slots. A wrong FloorY (scene vs tracking space)
    then erases every ghost. Audit every Paint call and the per-state clip values.
  2. **Spawn placement.** Log each spawn's world position + the FloorY the app believes in at
    that moment. If lures/wave spawns land inside walls or under the real floor of the founder's
    room, they exist (live 3) but are entombed. Also log which spawn source fired (mesh edge /
    ring fallback) in the founder's kind of room.
  3. **Visibility at 11 cm.** The lure ghosts walk up and stand at the player's feet. If that is
    all that's wrong, it's still wrong: the founder could not find them in 10 minutes. The lures
    must spawn where the player is LOOKING (0.7–1.2 m ahead of the gaze direction, at floor
    level), walk up to ~0.3 m, and be unmistakable — they wave at you. Yes, really: in the
    Ready state the three lures wave to get your attention, then stand watching.
  4. **A Paint regression** (alpha 0 / wrong role / missing slot colours) rendering ghosts
    fully transparent or black-on-dark. Verify slot colours are actually set per renderer.
- The HUD prompt "Grab one." — the founder never mentioned it. Confirm it actually renders
  (font asset built, position at hudDepth, visible size) — the founder should not have to read
  docs to start the game.

## The acceptance rule (no build ships without this)

**Self-verify with your own eyes via device screenshots:**

1. `adb shell am broadcast -a com.oculus.vrpowermanager.prox_close` (wake), launch WITHOUT the
   soak extra (the founder's path: Ready state, 3 lures).
2. Wait for the lures to walk up (~10 s), then
   `adb exec-out screencap -p > shot.png` and **read the image**. You have image input — use it.
3. The frame MUST show: three ghost figures, unmistakable, and the "Grab one." prompt. If the
   screenshot doesn't show ghosts, the build is not done — keep fixing.
4. Repeat once with `-e goliath_soak 8` and a wave alive: multiple creatures visible mid-room.
5. Include both screenshot paths in your report.

## The ghost hand (the founder's words: "transparent ghost hand with boundary")

- **Remove the wrist and fingertip circles** (the founder: "i dont understand why i have circle
  around my wrist and hand for").
- **Bring back the hand itself:** the OVRHandPrefab skinned hand mesh, rendered as a transparent
  ghost glove with `GhostHand.shader` — the real hand shows through passthrough, and the ghost
  hand reads as a hand, with a visible boundary: a faint rim/edge glow on the silhouette so the
  hand shape is unmistakable at a glance (the "boundary" the founder asked for). Slightly
  translucent (≈50–60%), cold pale colour, emission low. Performance budget: the skinned hand is
  small; keep it cheap, no per-bone allocations per frame.
- Keep the grab/gear pinch logic exactly as it is — this is a visual change only.

## Also (your own flag, fix while here)

- The 1.25× eye texture scale never takes effect (logs 1.25 at startup, reads 1.00 later,
  1680×1760). Make it stick or drop the claim — the founder wants "super good quality" and this
  is the sharpness knob.

## Out of scope

No audio (brief 27). No trap/bubble work (brief 27, re-specced). No new features. Do not touch
the 100 creature GLBs. One brief per turn — fix, prove, report, stop.
