# Brief 39 — the glove is not a ghost: held-body compositing, hand collision, and the room-data read

**claude-opus-5.5.** The founder played the 34 checkpoint build and reports, verbatim:

> the ghosts should have collision so they can't passthrough my ghost hands, i also still only
> see them if i look down. they are still transparent when i pick them up, still now
> conversation

Hard evidence from their session's logcat (13:48, pid 30489):

- `[GOLIATH opaque] invariant t=24.5: 148 ghost checks, 1594 slots over the last 20 s: clean, 0
  since launch` — and the per-grab dump shows every Lit body slot: queue=2000, alpha=1.000, no
  transparent keywords. **The bodies are provably opaque in material state.**
- The OS side logged `Located 17 / 17 anchors` for the founder's space (guardian rigid scene) —
  the room data EXISTS at system level, yet the game spawns floor-only.

## 1. Held ghosts: the GLOVE is the transparency (and the collision is the same bug)

The founder holds a ghost AT the hand — inside the ghost-hand glove's mesh. The glove is an
alpha-blended transparent shell rendered without depth rejection over the held body: every glove
pixel between the eye and the ghost blends the room through it. Material state clean + "still
transparent when I pick them up" = the glove is the veil. Fix the compositing:

- **The held ghost occludes the glove.** Correct depth behavior: the glove writes/tests depth
  so the ghost's opaque body renders in FRONT of glove pixels behind it — a hand holds a solid
  thing, and the fingers behind it disappear behind the body, not over it.
- **The glove yields near a hold:** within ~2 cm of a held ghost's bounds, the glove's alpha
  fades toward near-invisible so the grip reads clean (the real hand shows through passthrough
  anyway — the ghost body fills the grip visually).
- **Contact dents (the founder's collision ask):** a fingertip or palm pressing against a ghost
  dents it — the bounds deform toward the contact point (reuse 29's pressure-deformation
  machinery; cheap: nearest-contact-point squash on the held or free body, released with a
  small wobble). Hands never clip through visually: pressure = dent, and the first contact of
  skin plays a soft squash "boop" (audio, since hand tracking has no rumble).
- Screenshot proof: a held ghost with the glove BEHIND its silhouette, solid against a window.

## 2. The palm is a platform; the fist holds a bunch (the founder: "i shoul be able to grasp
them, whole a bunch of the on my hands in front of me, they can stand on my hand")

- **Palm-up open hand = walkable terrain.** A flat, still, palm-up hand becomes a surface in
  the ghost world: ghosts within reach can step onto it and STAND on it, walk its length, and
  ride it as it moves (anchor them to the palm frame, like the climb latch but standing).
  Tilt the hand and they stumble and slide off the edge; hold it still and you are a god with
  worshippers on your palm. Use the hand-tracking palm transform as the ground plane (the
  existing scene-mesh walk system gets one more surface source). The gaze stays on you while
  they stand on your hand — the shot.
- **Multi-grasp:** one pinch near a cluster grabs the nearest 2-3 free ghosts into one handful
  (they cluster at the grip, wriggling against each other — render them packed, not
  overlapping: two beside the pinch, one on top). A scoop — an open palm swept levelly
  through a floor cluster — collects everyone it passes up onto the palm.
- **The whole handful is one object for the verbs:** throw = scatter them in an arc; drop =
  they tumble; fist close = they all squish (one burst pop per 34's rule); power-brew does not
  work while holding (empty your hands first). Released one at a time by pointing/opening
  selectively is NOT required — keep it simple: handful in, handful out.
- Acceptance: a soak screenshot of 2-3 ghosts standing on a still open palm, and a handful
  mid-throw scattering. Log palm-mounts and multi-grabs (`[GOLIATH palm]`).

The system found the founder's 17 anchors; the game did not use them. In your build the scan
offer + audit is live — READ ITS LOG on a fresh launch: the `[GOLIATH room] anchors N` line.

- If N = 0 while the OS locates 17: the Scene query path is wrong — audit which API the fetch
  uses (OVRSpatialAnchor/SceneAnchor query vs OVRScene rooms), which container/uuid it queries,
  and what the permission state actually is at fetch time (log the grant result per launch).
  Compare against the guardian's rigid-scene source. Do not ship the fallback quietly: the
  HUD keeps saying "no room scan — floor only" AND the log states the divergence in one line.
- If N > 0 and spawns are still floor-only: the spawn selection is ignoring wall/ceiling/
  furniture anchors — chase the selection, not the fetch.
- The founder's acceptance is literal: look up → see ghosts on the ceiling; look left/right →
  wall emergence and climbers; look ahead → the far approach. Any direction that only ever
  shows floor is failure.

## 3. Conversation (the founder: "still now conversation")

That is brief 28, the next dispatch after 34 — the on-device STT → LLM → TTS loop. It is not
expected in this build; do not start it here. When it lands, the founder lifts a ghost, speaks,
and it argues back — speech already gated to lift-only per the founder's rule.

## 4. The purple sphere and the no-alpha mandate (the founder: "i also still the purple sphere
when i look down, it looks like a default view of the quest 3... we need solid monsters, not
transparent, no alpha")

- **The purple orb is a SYSTEM artifact we trigger.** The founder recognises it as Quest
  default UI: the OS's Space Setup / spatial-capture marker (our scan offer requests the
  system room capture, and a pending or unresolved request leaves the OS orb rendered in the
  view, notably when looking down at the floor origin). Kill it: never leave a space-setup
  request pending at play — the request fires only when the founder pinches "scan", and after
  the flow completes or is cancelled, confirm NO system marker remains (verify by screenshot
  with the app idle: if the orb persists, find the request we are not closing — the anchor,
  the capture session, or the permission prompt — and close it). Our own markers (spawn,
  showcase, gaze) stay renderless as 34's purge already orders.
- **"No alpha" is the law for living monsters.** Not "mostly opaque" — NO alpha:
  - Every slot of a living monster renders with an opaque, alpha-free path: body (already),
    AND the eye/void/glow slots (currently URP/Unlit transparent queue 3000 with
    _SURFACE_TYPE_TRANSPARENT — they become opaque emissive or alpha-cutout: zero blend factor
    on any living-monster pixel).
  - The dither fade exists ONLY during death (the dying state); a living ghost never has a
    blend, a dither, or a fade, in any slot, anywhere.
  - The transparent GLOVE may keep its alpha (it is the player's hand, not a monster) — but
    per section 1 it must never blend OVER a monster: depth-correct, and yielding near a
    hold.
  - Extend the `[GOLIATH opaque]` invariant to assert alpha-free on ALL slots (fail + fix any
    blend keyword on any living slot).
- Acceptance: the founder, in one session, looking down: no purple sphere; a monster in view:
  solid everywhere including its eyes; a held monster: solid against the window with the glove
  behind its silhouette.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action of the brief.
The `[GOLIATH room]` line from a fresh launch, the held-glove screenshot, the dent demo, and
the compositing proof go in the report. One brief per turn — fix, prove, report, stop.
