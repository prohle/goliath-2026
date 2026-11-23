# Brief 25 — surface mesh navigation: the ghosts know the real terrain

**claude-opus-5.5.** The founder's directive: "leverage machine learning or a small local AI model
to calculate and identify terrain surface mesh so the ghost interacts accurately (climbing, running,
crawling)." The Quest 3 already has the sensor — the Scene Mesh gives the **actual reconstructed
triangle mesh** of the room, not just boxes. Use it.

## The upgrade: from boxes to the real mesh

`RoomScene.cs` currently turns scene planes into axis-aligned boxes — a table is a box, a couch is
a box, a wall is a flat slab. That means a ghost climbs a table as a vertical wall. The founder
wants accurate terrain.

### 1. The Scene Mesh as navigation geometry

- At startup, request the **Scene Mesh** via `OVRSceneManager` → `OVRSceneMesh` (or
  `OVRSceneAnchor` with the mesh payload). The Quest 3 provides the reconstructed room as a triangle
  mesh with actual surface geometry — curved couch arms, sloped table edges, door frames.

- Convert the mesh to Unity physics: for each scene mesh anchor, create a `MeshCollider` on a
  static `GameObject` in a dedicated `RoomMesh` physics layer. The mesh colliders ARE the
  terrain — no boxes, no approximations.

- If the Scene Mesh is not available, fall back to the current box approach. State which is active.

### 2. Surface classification (the "AI" — no model needed, it's geometry)

For each mesh triangle, classify:
- **Walkable**: normal points up (dot(normal, up) > 0.7), angle < 45° — the ghost walks here
- **Climbable**: normal nearly horizontal (0.0 < dot < 0.7), height difference < 1.2 m — the ghost
  climbs this face
- **Obstacle**: any other — the ghost goes around

Store this as a per-triangle classification in the navigation mesh. This IS the "AI model" — it's
deterministic geometry classification, it runs on-device with zero ML overhead, and it's more
accurate than any trained classifier for this task because the input is the actual mesh, not a
camera image.

### 3. Ghost locomotion on the real mesh

**Walkers:**
- Raycast down every 200 ms → the hit triangle's classification determines the state.
- On a walkable surface: walk.
- On a climbable face ahead (raycast forward at knee height): enter **climb state** — rotate the
  ghost's up-vector to the face normal, walk up. At the top edge (no more climbable face ahead,
  walkable above), transition to walk.
- At a walkable edge with a drop: step off, fall under gravity, land, walk.

**Crawlers:**
- Same raycasts, lower height, slower cycle. They crawl on any surface with dot(normal, up) > 0.3
  (steeper than walkers — they can handle 60° inclines).

**Sprinters (fast-dodge ability):**
- Same as walkers but with short bursts: 1 s at 2× speed, 0.5 s pause, repeat. They weave: a
  20° left-right sinusoid on the heading.

### 4. Spawn from the real edges

Use the mesh, not the boxes:
- Find **boundary edges** — mesh edges where a walkable triangle meets a non-walkable triangle
  (floor-to-wall, table-top-to-leg, couch-top-to-floor).
- Spawn ghosts at those boundary edges, materialising out of the surface.
- The ghost's initial orientation is the walkable triangle's normal.

### 5. The small-model layer (where ML actually earns its credits)

For **surface material identification** (so a ghost on a couch cushions differently than on a
table):
- The Scene Mesh carries per-triangle classification from the Quest's own scene understanding
  (OVRSceneAnchor's classification: `OVRAnchor.Classification` — wall, floor, ceiling, couch,
  table, bed, etc.)
- Use this to vary behaviour: on **couch** → the ghost sinks slightly into the cushion (scale y
  by 0.9) and moves 20% slower; on **table** → faster; on **floor** → normal speed; on **bed** →
  the ghost bounces slightly with each step.
- This is the Quest's on-device ML (the scene classification) — the "small local AI model" the
  founder asked for. Zero cost, zero latency, already running.

## Rules

- No external ML model, no ONNX file, no neural network — the Quest's Scene Mesh classification
  IS the AI. It's on-device, real-time, and purpose-built.
- All navigation is raycasts against MeshColliders — Unity's physics engine handles the
  bookkeeping.
- Every ghost must never fall through the floor. If a raycast returns nothing (edge case), the
  ghost falls to y=0 and continues on the floor.
- The fallback (no scene mesh) is the current box approach with floor-plane walking. State clearly
  what the founder sees differently between the two modes.

## Acceptance

The pipeline builds and installs. The founder's test:
1. Ghosts walk on **actual surfaces** — up a couch arm, across a cushion, down the other side.
2. They climb **real table legs**, not invisible boxes.
3. They step off **real edges**, fall, land.
4. They spawn from **real boundary edges** — where the floor meets the wall, where a table top
   meets the leg.
5. On a couch, they slow down (the classification). On a table, they don't.
6. At 45 cm, at the current speed, this is visible and deliberate.

## Report

The surface classification table (how many triangles of each type in a typical room), the
locomotion state machine, the spawn-edge algorithm, what changes between scene-mesh mode and
box fallback mode, and what the founder sees differently on the device. Do not commit.
