# Brief 19 — the tiny room-haunt: scene-aware ghosts at true scale

**claude-opus-5.5.** The founder tested GOLIATH on the Quest 3. The verdict:

> "Why are they so big — they should be around 5 cm, walking, looking different, coming from every
> crook and corner of the real room. The player's hand should pick up a ghost while it fights back."

This is the core game redesign. Everything about spawn, navigation, and interaction changes.

## 1. Scale: the ghosts are tiny (5 cm)

- GhostFactory's spawn scale drops from 1.0 to **0.05** (5 cm tall — large-insect scale, a swarm,
  not monsters).
- The camera's near-clip plane must go to **0.01 m** or the ghosts vanish when close.
- The flick reach distance, the fist radius, the life-loss distance all scale down proportionally.
- Every distance constant in the C# that was tuned for 1m ghosts gets a 0.05 multiplier — recompute
  them, don't just scale one number.
- Ghost speed: 5cm ghosts should cross a typical 3 m room in about 10-15 seconds — fast enough to
  feel urgent, slow enough to track. That's roughly **0.2-0.3 m/s**.

## 2. Spawn from the real room — Scene API

The Quest 3's Scene API gives the actual room geometry as planes and anchors. Use it:

- At startup, `OVRSceneManager` with `OVRScenePlane` and `OVRSceneAnchor` — request the room's
  planes (walls, floor, ceiling, furniture surfaces) and the room boundary.
- **Spawn points**: for each detected plane boundary, compute the edges where two planes meet
  (floor-to-wall, wall-to-wall corners, table-top-to-leg, couch surface edges). Store these as a
  list of `SpawnEdge` (position + direction + normal). If the Scene API gives no planes (the user
  hasn't set up their boundary), fall back to the floor-wall ring.
- **Spawn behaviour**: a ghost emerges at a random `SpawnEdge`, scales up from 0 over 200 ms
  (materialising out of the wall), then starts walking.
- Weight spawn edges by proximity to the player — 70% within 2 m, 30% anywhere — so the room feels
  surrounded without being unfair.

## 3. Walking: along surfaces, climbing edges

- The ghosts walk on **the floor plane** primarily, but their path can cross furniture surfaces:
  if the scene mesh shows a table between the ghost and the player, the ghost **climbs up the table
  leg, walks across the table top, and down the other side** (procedurally: find the closest plane
  transition, animate the climb).
- Simplification for this iteration: at minimum, the ghost walks on the **floor** toward the player,
  but **climbs over any scene plane it encounters** (the depth sensor or scene mesh provides the
  geometry). A full pathfinding graph is not needed — a raycast forward every 100 ms, and if the
  ray hits a plane, walk up the normal.

## 4. The grab: your real hand picks up a ghost, it fights back

- **Hands**: the Quest's built-in hand rendering stays **ON** (the OVRHandPrefab skinned meshes
  visible — the ghostly translucent hands that the Quest renders by default). Remove the code that
  hides the skinned mesh renderer so the player sees their tracked hands.
- **Grab detection**: when the player's thumb-tip and index-tip close to within **2 cm** of each
  other AND a ghost's centre is within **3 cm** of the midpoint → the ghost is **held**. Release =
  pinch opens beyond 3 cm.
- **While held**: the ghost **struggles** (a rapid 4 Hz wiggle in all axes, rotation jitter) and
  **argues** — a speech bubble with a line from the grumble corpus (first `lifted`, then rotating
  `held` every 1.5 s), rendered as a `TextMeshPro` label above the ghost, always facing the camera.
  The bubble is 3D-world-anchored to the held ghost.
- **Drop**: release deals 1 damage (the existing flinch). A thrown ghost (release during fast hand
  motion > 0.5 m/s) deals 1 damage to the ghost and 1 to any ghost it hits.
- The fist, the flick and the lift all still work at the new scale. The flick capsule shrinks to
  match (radius ~2 cm at 5 cm ghost size).

## 5. Sound at the new scale

- The thud gets a **high, tiny** variant — the 70 Hz bass becomes a 200+ Hz pop for a 5 cm ghost
  (smaller thing, smaller sound). A 5 cm ghost that dies should sound like a balloon pop, not a
  building falling.

## Rules

- No new packages. OVRSceneManager, OVRSceneAnchor, OVRScenePlane are all in Meta XR Core SDK 209.
- The hand prefab visibility is a one-line change in the assembly script (the recipe unticked the
  SkinnedMeshRenderer; re-tick it).
- If the Scene API is not available (no boundary set up, no scene permission), every spawn and
  navigation feature must degrade gracefully to the floor ring. Say exactly what the fallback is.
- The bestiary (100 creatures with different looks) is already wired from `Bestiary.cs` — the
  founder's "looking different" is already handled; confirm it works at the new scale.

## Acceptance

The build compiles and the APK builds (the pipeline script does this). The founder's test:

1. Ghosts are tiny (~5 cm), visibly different from each other.
2. They emerge from actual wall/floor corners, not from a ring.
3. The player sees their ghost-hands; pinching a ghost picks it up; it wiggles and argues.
4. Dropping it damages it.
5. The sound matches the scale.

## Report

The new distance/speed/radius table, how the Scene API integration works (which classes, which
  planes), what happens when the Scene API is unavailable, and the grab detection math. Do not
  commit.
