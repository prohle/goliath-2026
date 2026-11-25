# Brief 42 — the floor is lava: no floor ghosts; the room read fixed by sensor truth

**claude-opus-5.5.** The founder, 25 Nov, verbatim:

> avoid ghost on the floor at all cost, this is so annoying as all of them just be on the floor

This flips the habitat: the floor stops being a habitat AT ALL. Ghosts live on walls, ceilings,
furniture, and in the air. Runs after brief 40 (in flight) and BEFORE 41/37 — the founder's
annoyance is that hot.

## 0. The room read must work — with a no-scan fallback (the root, finally)

Every wall/ceiling/furniture feature has been dead code because the scene anchors never load:
brief 28's report is the latest confession ("the scan returned no furniture at all, off-head").
The founder's system holds 17 anchors; our Scene fetch reads none, on any build, in any room.

- **Root-cause the Scene read to the metal:** one launch, one log line set: the permission
  state at fetch, the exact API call, its result count, and the OS-side truth (the system
  located 17 anchors). Name the divergence.
- **The fallback that cannot fail: the Depth API.** Quest 3 reconstructs the room geometry
  live from its own sensors — `OVRPlugin` depth/composition layers or the Scene API's mesh
  capture. Build the walkable world from the Depth-API mesh when Scene anchors read 0: real
  walls, real ceiling, real furniture surfaces, no permission, no scan, no asking the founder
  anything. The ghost world must NEVER collapse to the floor again: anchors preferred, depth
  mesh fallback, and both log their surface counts at launch (`[GOLIATH room]`).
- Only if BOTH paths yield nothing may a spawn touch the floor — and then the HUD says so
  loudly.

## 1. The floor is lava (the habitat flip)

- **No floor spawns, at all.** The floor ring, floor-edge spawns, and floor-standing lures are
  deleted. Lures now perch on furniture/walls in view (brief 31's perching) or drift as flyers
  at eye height.
- **Risers flee upward:** a hole/crack burst can still open (the founder liked it) but the
  ghost emerges and IMMEDIATELY sprints to the nearest wall and climbs — the floor is crossed
  for under a second, cockroach-style. Better: the crack opens IN a wall.
- **The world above the floor:** wall crawlers at every height, ceiling hangers and inverted
  crawlers, furniture perchers and leapers, flyers at face height, archers at range, glass
  crawlers on the headset. The strata from brief 31 become the WHOLE game.
- **Floor transit is rare and purposeful:** a thrown/leaping ghost that lands gets up, RUNS
  for the nearest vertical surface, and climbs — never loitering on the floor, never mobbing
  feet. Log any ghost standing on the floor > 2 s (`[GOLIATH floor]`) — it should be almost
  impossible to trigger.
- The climb-on-player behavior stays: the player's legs ARE a surface (the one vertical thing
  worth touching).
- **Acceptance:** a full soak wave where zero ghosts stand on the floor; screenshots of every
  stratum occupied; the founder looks down and sees an EMPTY floor.

## 2. Downstream tweaks the flip forces

- The palm platform and the lenient grasp (40) are untouched — they work on caught and held
  ghosts wherever they live.
- The wave pacing reweights: fewer walkers, more crawlers/flyers/perchers; the theme habitats
  (Drowned low, Hanged ceiling, Anatomised furniture) now read vertically.
- The gear's SIZE and the anchor/feet rules apply on every surface.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Deliverables: the `[GOLIATH room]` line showing anchors OR depth-mesh surfaces (a number, not
zero), the empty-floor soak wave, strata screenshots (wall/ceiling/furniture/flyer), and the
floor-transit log showing no loitering. One brief per turn — fix, prove, report, stop.
