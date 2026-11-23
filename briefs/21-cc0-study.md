# Brief 21 — the CC0 study: 52 characters, the zombie, the craft

**claude-opus-5.5.** A second Quaternius pack is on disk, **CC0 — public domain, zero restrictions**.
52 .blend source files, fully rigged, animated, with topology you can open in headless Blender and
study at the vertex level. This is the study that raises our entire creature pipeline.

## The reference (CC0, on disk)

`/mnt/c/Users/leyen/Downloads/Ultimate Animated Character Pack - Nov 2019-20261123T064916Z-1-001/Ultimate Animated Character Pack - Nov 2019/`

- `Blends/` — 52 .blend source files (the real topology, editable, inspectable)
- `glTF/` — same models exported (what Unity would import)
- `Preview.png` — the final look

## What to study — in priority order

### 1. Zombie_Male.blend and Zombie_Female.blend (most relevant — our creatures)

Open both in headless Blender (`bpy`). For each, report:
- Triangle count, vertex count, bone count
- **How the skin reads as dead**: vertex colour, material node setup, UV mapping for decay tones
- **How wounds/gore are done**: are they geometry (boolean holes), vertex-colour darkening, texture
  masks, or separate "gore" meshes? Which reads best?
- **How the jaw works**: is it a separate bone? How far does it open?
- **How the eyes read**: are they emissive? What makes a low-poly eye look dead vs alive?
- The rig: how many bones, where are the spine/neck/arm/hand joints, and how much does the walk
  cycle deform the body? Report the bone names and hierarchy.
- The animation: what actions are baked in the .blend? List them.

### 2. BaseCharacter.blend (the shared topology)

This is the mesh all 51 variants come from:
- Triangle/vertex count of the base
- **Edge-flow mapping**: screenshot the wireframe, then write out the loop counts around the eyes,
  mouth, hands, knees. Where did they spend their vertices?
- **How much variety**: pick three characters (Zombie_Male, Knight_Golden_Male, Witch). For each,
  what percentage of vertices changed vs the base? Is variety from mesh edits, texture/material
  changes, attached accessories, or proportion scaling?
- **UV layout**: how many UV islands, how are they packed?

### 3. The accessory system

Chef_Hat.blend, VikingHelmet.blend, Cowboy_Hair.blend are separate files:
- How do they attach to the base character? (bone name, socket transform, parent?)
- Triangle count of each accessory
- How does a hat/helmet/hair piece work with the character's head topology?

### 4. Animation approach

- Are the walk cycles procedural or keyframed?
- If keyframed: how many frames, what's the timing?
- How much root motion vs in-place animation?
- **What we need for our 100 creatures at 5 cm**: what is the minimum rig + animation set that
  makes a low-poly character read as alive? What did they decide to leave out?

## Write the study

`design/creature-craft-study.md` — a second section after the Fantasy Races study, covering the
CC0 pack. Specifically:

- The topology lesson: where vertices go, where they don't, why
- The material lesson: how dead/decayed reads at low poly
- The rig lesson: bone count, hierarchy, what animates and what doesn't
- The gore lesson: how to do bleeding/bones/goo so it reads as CRAFT, not noise
- The variety lesson: 51 characters from one mesh — what percentage is geometry vs material vs prop

## Apply it — upgrade three of our creatures

From the study's lessons, rebuild **three** bestiary creatures in our pipeline at the new quality
bar:

- One of the Drowned (a waterlogged one)
- One of the Dismembered (a bone-and-gore one)
- The Last Giant (#100 — the game's signature creature)

For each:
- Apply the topology lesson: vertex loops where the eye goes
- Apply the material lesson: value contrast, not flat colour; crease darkening in vertex colours
- Apply the gore lesson: bleeding, exposed bone, goo — done with the reference's craft, not just
  painted red
- Under 20k triangles each
- Render each solo to `tools/out/craft-v2-<id>.png`, copy the best one to the repo root as
  `CRAFT-V2.png`

## Rules

- The reference folders are read-only. Open the .blend files, inspect, screenshot, close — never
  write, never copy a file.
- Our creatures are built in OUR pipeline (blender/parts.py, craft.py). The learning is craft
  principles, not mesh reuse. (CC0 would ALLOW mesh reuse — we are choosing to make our own.)
- The three upgraded creatures must be recognisably the same bestiary character, not a new creature.

## Report

The zombie study in one paragraph, the base character topology in one, the accessory system in
one, the animation lesson in one. Then the three upgraded creatures with their before/after
triangle counts and what you changed. End with: "the single change to `parts.py` that would raise
all 100 at once." Do not commit.
