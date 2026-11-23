# Brief 20 — study the Quaternius models, then raise our game

**claude-opus-5.5.** The founder says: "no one stops us from being high end on our own — we choose
to make it beautiful." The reference is a properly-licensed asset pack on disk. Study it, learn what
makes it read as high quality, then apply every lesson to our creatures. **Do not copy, do not use,
do not adapt any of these meshes — learn and out-do them.**

## The reference (read-only, on disk)

`/mnt/c/Users/leyen/Downloads/Characters - Fantasy Races Kit[Standard]/Characters - Fantasy Races Kit[Standard]/`

Licence: Quaternius Asset License v1.0 — free commercial use, modification allowed. We are allowed to
use them; we are choosing to make something better. The files:

- `Exports/` — FBX/OBJ/glTF of the character models
- `Textures/` — the palette/gradient textures
- `Preview.png` — what the final result looks like

Also on disk for structural study only (do NOT use, copyrighted):
- `/mnt/c/Users/leyen/Downloads/Cube World - Aug 2023-20261123T062812Z-1-001/` — how they get
  variety from a shared base (52 characters from one BaseCharacter) and their accessory system.
- `/mnt/c/Users/leyen/Downloads/Blends-20261123T062722Z-1-001/Blends/` — the .blend files showing
  topology and rig structure.

## What to study (write it all down)

### 1. Topology and silhouette
Open the Quaternius models in Blender headless. For each character:
- Triangle count
- How many vertices on the face (how much expression is possible at low poly)
- Edge flow: where loops concentrate (eyes, mouth, hands — where detail earns its cost)
- Silhouette: what makes a 2000-triangle character read as "high-end" at game distance

### 2. Materials and colour
- Read the textures (PIL in headless Python)
- How many colours per character? Is it a gradient ramp, a palette, flat colours with rim?
- What makes the palette "read" — is it value contrast, hue separation, emissive pops?
- How do they handle skin vs cloth vs metal vs leather at this poly count?

### 3. Proportions and character identity
- What ratio of head:body:limb do they use? How does it differ between a "cute" character and a
  "menacing" one?
- How much variety comes from geometry vs texture vs proportion change?
- The Cube World pack gets 52 characters from one base — what percentage is the body vs the
  accessories?

### 4. Animation approach
- Are these rigged? If so, how many bones?
- Are there animations baked, or are they T-pose / A-pose for procedural?
- How do they handle the "bob and lean" walk at this quality level?

### 5. The gap analysis — write it honestly
Compare each finding to our current creature pipeline (`blender/parts.py`,
`blender/build_creatures.py`, the DROWNED.png renders). Where are we weaker? Name the three
biggest gaps between our creatures and these.

## What to do with what you learn — upgrade our creatures

Then, with the founder's mandate ("bleeding, bones, goo, slime, interesting, high quality"),
apply the lessons to the GOLIATH creature pipeline. This turn: write the findings to
`design/creature-craft-study.md` and make **one upgraded creature** — take the bestiary's most
visual creature (your pick from the 100) and rebuild it at the new quality bar, applying:

- proper edge-flow topology (loops where the eye goes)
- a multi-tone material with value contrast (not a flat single colour)
- emissive accents that pop (the eyes, a wound, a magical element)
- the gross details the founder demands: bleeding, exposed bones, goo, slime — but done with the
  craft these reference models show
- render it solo to `tools/out/craft-test.png` and copy to the repo root as `CRAFT-TEST.png`

## Rules

- The Quaternius and Cube World folders are **read-only**. Never write to them, never copy a file.
- The upgraded creature uses OUR procedural pipeline (blender/parts.py), not a modified Quaternius
  mesh. The learning is about craft principles, not mesh reuse.
- State the triangle count of the upgraded creature — it must stay under 20k for Quest.
- Say in your report what you would change about our entire creature system if you had a free hand.

## Report

The three biggest gaps you found, the topology/material lesson from each, the upgraded creature's
before/after triangle count, and your top-3 changes to the parts library that would raise every
creature at once. Do not commit.
