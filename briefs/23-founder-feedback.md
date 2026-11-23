# Brief 23 — the founder's on-device feedback: six fixes

**claude-opus-5.5.** The founder tested the coloured build on the Quest 3. Six changes, all
from their words:

> "Make them 3 times bigger, their movement 2 times slower, they should use their limbs to move
> — make it interesting, not just gliding. The image is very not crisp and unclear. I can't pick
> him up. Don't show flick count at the bottom."

## 1. Scale: 5 cm → 15 cm (three times bigger)

- GhostFactory's spawn scale: 0.05 → **0.15** (15 cm — a soda can, visible from across the room).
- Every distance constant that was tuned for 5 cm gets × 3: flick capsule radius, fist radius,
  grab pinch distance, grab proximity, life-loss distance, spawn edge offset.
- The camera near-clip stays at 0.01 m (15 cm ghosts don't need it tighter).

## 2. Speed: half

- All movement speeds get × 0.5: march, crawl, pull, drift. A 15 cm ghost crossing a 3 m room
  should take 20-30 seconds — deliberate, visible, ominous.

## 3. Movement: limbs, not gliding

This is the craft change. The founder sees them slide across the floor like hokey-puck ghosts.
They want to see **legs carrying a body, arms reaching, a walk**.

- **Walkers:** each ghost's legs must visibly alternate — left foot forward, weight shift, right
  foot forward. At 15 cm and half speed, the step cycle is ~1.5 s. The leg is a simple two-bone
  chain (hip pivot, knee bend); procedural walk = sin on the hip rotation + counter-phase on the
  opposite arm swing. The Quaternius study showed 16 keys per cycle — replicate that feel in code.
- **Crawlers:** the existing two-beat drag cycle, but at half speed and 3x scale so the arms
  visibly reach and pull.
- **The body must bob** — the torso rises and falls with each step (a 5 mm bob is invisible;
  at 15 cm it should be ~1-2 cm).
- Do NOT slide on the floor — if the walk cycle is off, the foot will visibly skate. Fix the foot
  timing: plant, hold, swing, plant. The foot stays on the ground during the hold phase.

## 4. Image clarity: crisp, not blurry

The founder says the image is "not crisp and unclear." In Unity on Quest 3, this is likely one or
more of:
- **Render scale below 1.0** — set `OVRManager.eyeTextureWidth/Height` explicitly, or ensure the URP
  render scale is 1.0 (check the pipeline asset — if `renderScale` is below 1, bump it to 1.0).
- **MSAA** — confirm 4x is on (the assembly sets it; Verify should check it).
- **Texture filtering on the creatures** — if the vertex colours are written per-vertex, a 15 cm
  creature with 15k triangles should be sharp; if the render scale is the problem, fix that.
- **Foveated rendering level** — `OVRManager.foveatedRenderingLevel = High` at 15 cm might be
  blurring the periphery. Try `Medium` or `Low` and say what the trade-off is.
- **Anti-aliasing on the camera** — confirm the camera's post-processing is OFF (passthrough
  requires it) and MSAA is on.

Write what you changed and what the founder should see differently.

## 5. Grab: it doesn't work

The founder cannot pick up a ghost. The pinch detection (thumb-index within 2 cm of each other,
ghost centre within 3 cm of midpoint) failed on-device. Debug it:

- At 15 cm scale, the grab proximity should be **5 cm** (not 3 cm) — scale the grab sphere.
- The pinch distance should be **4 cm** (not 2 cm) — Quest hand tracking jitter means 2 cm is too
  tight; the pinch fires unreliably.
- **Add a grab indicator**: when a live ghost is within grab range, it gets a subtle emissive pulse
  (a 300 ms glow) so the player knows it's grabbable.
- **Debug logging**: on-device, log every pinch event with the distances involved (pinch gap,
  ghost distance, timestamp) to the Unity console so we can see what happened if it still fails.
- Verify: are the hand's fingertip bones being read? `OVRHand.GetBonePosition` for the thumb tip
  and index tip — log them once per second for the first 5 seconds.

## 6b. The ghost hands: mostly transparent, so the real hand shows through

The founder: "the ghost hand should have the boundary and transparent so that user can see their
real hand for most of it."

The Quest's default hand rendering shows opaque ghostly hands that block the passthrough view of
the player's real hands. Change:

- The `OVRHandPrefab`'s `SkinnedMeshRenderer` material: set its **opacity to 0.15-0.25** (barely
  visible — a faint outline/wireframe effect, not a solid mesh).
- Keep the **hand boundary/silhouette visible**: if the material supports it, use a rim/edge shader
  or a gradient that's more opaque at the edges and nearly transparent at the centre, so the player
  sees a ghostly hand outline around their real hand through passthrough.
- The pinch indicator (the emissive pulse on a grabbable ghost) should be **bright** — brighter than
  the hands — because the hands are barely visible, the target must be the most visible thing.
- If the OVRHandPrefab material can't be made transparent easily (it uses a shader that might not
  support it), the alternative is to **disable the skinned mesh entirely** (the assembly script
  already knows how to untick it) and rely on the ghost outline: create a simple wireframe shell
  around the hand bones — a thin, low-opacity mesh per bone. Say which approach you took.

## 6. HUD: remove the flick count

- The corner HUD shows a flick counter — remove it. The HUD shows: **score**, **wave**, **lives**
  (the three hearts/vignette indicator). Nothing else. No flick count, no idle count, no debug
  text.
- The "Flick." prompt at the bottom also goes — the game has taught itself by now; the founder
  knows how to play. Remove the instruction text after the first flick.

## Acceptance

The pipeline builds and installs (the PM runs it). The founder's test checklist:
1. Ghosts are 3x bigger, visibly coloured.
2. They walk with a leg cycle — not sliding.
3. They move at half speed.
4. The image is sharper.
5. Pinching near a ghost picks it up (the pulse shows it's grabbable).
6. No flick count, no "Flick." text.

## Report

The new distance/speed table, the walk-cycle parameter set (step time, hip angle, knee angle, bob
amplitude), what you changed for image clarity, what you changed for grab detection, and the new HUD
layout. Do not commit.
