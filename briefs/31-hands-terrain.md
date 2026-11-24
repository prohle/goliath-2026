# Brief 31 — hands and terrain: grabs that land, a safe hand, ghosts that climb the giant

**claude-opus-5.5.** The founder played the soak session (22 live ghosts, 90 fps; ghosts render
and wave after brief 30) and reports verbatim:

> i dont underestand why the ghost only on the floor, they can be on the table, on the chair, the
> terrain should be scanned and understood. the depth and height and terrain should be understood
> based on user reality.
> i cant touch them or pick them up right now.
> they should not repelent from my hand like magnet of the same sign like this, they should not
> make popcon sound either, they should climb on me from the bottom or run to attack me from the
> top.

## 0. Diagnosis you must fix first: the accidental squash (popcorn + hand-repel)

The founder's hand near the floor mob sets off the open-hand squash: a downward palm over 2 m/s
within the squash band kills ghosts it passes — every kill plays KillJuice's pop — a hand swept
through the mob plays like popcorn, and ghosts hopping back from attacks read as magnetic
repulsion. **A hand that is not deliberately killing must never kill.** The reach, hover, sweep,
and grab are all safe; only three deliberate acts kill (throw, squash, squish — and pull-apart).

### 0a. The held ghost dies after 4-5 seconds of simply holding (the founder's newest report)

> "currently when i grasp it it disappear after 4 or 5 seconds. it should not while i simply
> just grasp and lift it up."
> "squishing has to be on the body intentionally not lifting and look at."

The pinch-squeeze squish fires when the tips' gap settles under `squishGapM` (1 cm) and 4 mm
tighter than the hold's baseline — but a relaxed pinch holding an 11 cm ghost NATURALLY drifts
under 1 cm within seconds. A normal hold lives inside the kill envelope; 4-5 s in, the squish
timer pops it. Fixes:

- **A stable or settling hold never squishes.** The pinch-squeeze squish requires a sharp,
  deliberate crush: the gap closing FAST (a rate gate — e.g. ≥1 cm of closure within 200 ms),
  not a drifted state, and closing to essentially full contact (≤3 mm).
- Better: make the **fist crush the only squish trigger** while held (`squishCurlM` path —
  closing the whole hand around it is unambiguous); the pinch-squeeze path is where the
  misfires live. Keep whichever you can make misfire-proof, but the acceptance is absolute.
- **Acceptance:** soak-test a synthetic hold off-head if you can; regardless, the founder's
  end-of-chain session holds one ghost for a full minute, carries it across the room, sets it
  down — it lives. The logs (`[GOLIATH grab]` hold telemetry) must show the gap drifting
  without any squish trigger.
- Also audit `pullApartK` (1.5 ghost heights = 16.5 cm at 11 cm): confirm the second hand must
  be PINCHING the held ghost to arm the tear, never merely nearby.

### 0b. The open-hand squash and the popcorn

- At 11 cm ghosts the squash volume (feet to crown + squashAbove) is a ~16 cm shell that a normal
  hand motion clips constantly. Fix the trigger, not the tuning alone: the squash requires a
  **strike arc** — the palm tracked ABOVE the ghost's crown for ≥150 ms, then driven down fast
  (>2.5 m/s) THROUGH the ghost's height band, palm flat. A horizontal sweep, a grab reach, a
  hover, a pat, never qualify. Log every squash trigger with the arc it measured.
- Burst kills that do happen (a real fist smash, a thrown ghost) get **one** chunky pop per
  burst (cluster kills within 100 ms into a single sound event, pitch stacked by count), not a
  popcorn string.
- The attack hop-back: shorten it (a flinch, not a leap) so it never reads as repulsion from
  anything but the hit it is.
- Rate-limit the attack log lines (one per ghost per 2 s) — they currently flood logcat and
  rotate the buffer, which made the founder's session undiagnosable. Pinch and grab lines stay
  unthrottled.

## 1. Grabs must land at 11 cm

`GrabRadiusM = grabBaseM (3 cm) + grabPerHeight (0.25) × height` → **5.75 cm at 11 cm** — too
tight under hand-tracking jitter. The founder held one ghost in a whole session (t=401).

- **Magnetic assist:** a pinch closing within ~2× the grab radius snaps the nearest free ghost
  to the pinch point. The grab always feels certain; the founder should never fight the pinch.
- **Raise the floor:** `grabBaseM` 3 → 5 cm (radius ≥ ~7.75 cm at 11 cm).
- Nearest-to-pinch-point wins (never nearest-to-head); log the winner and runner-up distance.
- **Acceptance:** shipped blind off-head (the founder's hands cannot be simulated); the
  founder's single end-of-chain test session (10 pickups in a row, no misses) is read back from
  that session's `[GOLIATH grab]` lines, which the rate-limit change guarantees survive in
  logcat. Off-head you cannot test
  grabs — ship it, then read their session's `[GOLIATH grab]` lines.

## 2. The player is terrain: climb from the bottom, attack from the top

The founder's attack fantasy, verbatim: "they should climb on me from the bottom or run to attack
me from the top." The player is the giant — the swarm should scale the giant.

- **Climb-on-player:** when a ghost reaches the player's feet, instead of mobbing and hopping, it
  LATCHES and climbs: attach to the player's vertical axis (a capsule at the head's XZ, floor to
  eye height), climb at climbSpeedMps with the existing climb-scramble pose (climbFwd/climbNormal
  machinery), re-anchoring to the head XZ every frame so it rides the player as they move. The
  ATTACK lands when it reaches torso height (a bite: vignette flash, life cost, a squeal) and it
  drops off — or the founder plucks it off their own leg first (the grab's magnetic assist makes
  a leg-grab trivial — the best interaction in the game: pulling a Drowned off your shin).
  Multiple ghosts climb at once, spread around the capsule, like locusts on a giant. Cap the
  simultaneous latched climbers (e.g. 4) so the screen never fills with bodies.
- **Attack from the top:** ghosts on furniture (section 3) run to the surface edge facing the
  player and LEAP — a jump arc from the table height toward the player's upper body; the attack
  lands on contact, or the leaper latches on where it hits and starts climbing.
- The mob-at-the-feet pattern is dead: ghosts either climb you or come from furniture. The floor
  swarm should never again circle the founder's feet like repelled magnets.

## 3. The terrain must be the real room — the WHOLE room

The founder: "these ghosts are only found when i look down, not when i look straight up or on
the side." The floor is not the habitat; the room is: floor, furniture, walls, ceiling. Every
direction the founder looks must find a ghost.

- **Prove which spawn source fires on the founder's headset.** The "spawning from" line never
  survived their logcat (buffer rotation). After your build: relaunch, read the line fresh, and
  if it says ring fallback in a furnished room, find out why — every clean install resets the
  spatial-data permission (brief 30 confirmed this): **request the Scene permission at runtime**
  on first launch, pre-grant it in the install script (`pm grant`) for dev builds, and if denied
  say so on the HUD ("no room scan — floor only") instead of silently falling back.
- **Furniture spawns:** ~30% of wave and lure spawns land ON furniture tops at their real
  scene-mesh heights — tables, chair seats, couch arms, low shelves. They stand there watching
  (gaze), walk the surface, and use the leap attack above.
- **Walls:** crawlers spawn ON walls at varied heights and scale them (brief 25's climb system
  already classifies and climbs faces) — a ghost at eye level on the wall when the founder looks
  sideways. Wall-walkers detour around frames and art.
- **The ceiling:** The Hanged hang from the ceiling — upside down, swaying gently at head height,
  dropping on approach (their whole theme is the gallows; hanging is their truth). Crawlers can
  cross the ceiling upside down (the scene mesh's ceiling triangles: dot(normal, up) < -0.5 —
  the rig inverts like the climb state already does). Looking straight up must find ghosts.
- **Theme habitats:** use the bestiary's movement fields — The Drowned stay low and wet, The
  Hanged hang, The Anatomised perch on furniture like specimens, The Buried rise from the floor.
  The room is a diorama of ten haunted strata.
- **Proof by screenshot (the brief 30 rule, now with the metacam command):** ghosts visible ON
  furniture, ON a wall, and ON the ceiling — one image each, in your report. Plus a
  climbing-on-player state can be soaked off-head: `[GOLIATH climb]` lines with latch/climb
  height, logged.

## 4. Opaque flesh (the founder sees through the creatures)

The founder, playing the current build: "they are not of high quality i still see through them."
Creatures are OPAQUE flesh (brief 23 set opacity 1: "20% passthrough through them read as blur").
Something in the brief 26 Paint rewrite (roles/clip/eyeA/voidA) or the vertex-colour shader's
alpha path renders them translucent now.

- Audit the full alpha chain: `GhostFactory.Paint` per-slot alpha, `GhostVertexColour.shader`
  alpha output, the M_Ghost / M_GhostVC surface settings, and the grab-glow path (the glow tints
  emission, never the body alpha).
- **Acceptance (screenshot rule):** a creature mid-frame, photographed on device, must be fully
  opaque — its body fully occludes the passthrough behind it. Anything translucent is a bug.
- While there, the eye-scale fix from brief 30 must have taken effect (1.25, not 1.00) — that is
  the other half of "high quality."

## Out of scope

Audio/voices (brief 27), the AI loop (28), smug/perch-character/peek (29). One brief per turn —
fix, prove with screenshots + logs, report, stop.
