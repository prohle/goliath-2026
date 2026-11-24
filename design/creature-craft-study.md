# Creature craft study (brief 20)

What makes the Quaternius characters read as high quality, measured instead of guessed, and what
GOLIATH's creature pipeline lacks next to them. We use none of their meshes or textures. They were
opened read-only and measured.

- Measurement script: `blender/study_reference.py` (opens or imports each file, prints one JSON
  line, never saves). Raw output: `tools/out/study/measure.jsonl`. It covers 4 Fantasy Races
  characters, 52 Blends characters and 9 Cube World enemies.
- Textures were read with PIL (k-means 6 colours, luminance percentiles, normal tilt, roughness).
- Study renders (gitignored): `tools/out/study/orc-contact.png` and `zombie-contact.png`. Each
  shows full, three-quarter, face wireframe and body wireframe views.
- The upgraded creature: `blender/craft.py` → `CRAFT-TEST.png`, `tools/out/craft-before-after.png`
  and `tools/out/craft-test.glb`.

## 1. Topology and silhouette

| | Elf F | Elf M | Orc F | Orc M | 52-pack base | Cube World enemies |
|---|---|---|---|---|---|---|
| total tris | 13,070 | 13,233 | 13,487 | 12,784 | 2,104 | 1,472–6,862 |
| body tris | 9,898 | 9,710 | 10,006 | 10,046 | 2,104 | one mesh |
| eye mesh tris (pair) | 768 | 768 | 768 | 768 | painted, flat | — |
| hair/beard/horn tris | 1,714 | 2,675 | 2,633 | 1,890 | merged in | — |

**Where the vertices go.** These are body-mesh vertices by dominant bone weight.

| region | share of body verts | density (verts/m²) |
|---|---|---|
| hands | 27 % (1,546 of 5,764) | 15,600–21,200 |
| head | 24 % (1,393–1,565) | 9,900–11,600 |
| feet | 5 % | 4,500–5,300 |
| arms | 13 % | 1,700–3,100 |
| torso | 8–9 % | 1,200–1,900 |
| legs | 12 % | 950–1,140 |

The head and hands hold **51–53 % of the body's vertices on about 10 % of its surface**. Hands are
10–20 times as dense as the torso, and the head is 6–10 times. The legs are the sparsest part. The
face wireframe (`orc-facewire.png`) has concentric loops round each eye and round the mouth, a
dense ring round each nostril, and long thin triangles across the cheeks and skull where nothing
moves. The torso wireframe is an even, coarse grid. **The abs, pecs and collarbones in the render
are not geometry.** They come from the normal map: 48–57 % of skin texels tilt more than 3°, the
99th percentile tilts 28–45°, and hair tilts 17.5° on average.

The exported meshes are triangulated, so the valence histogram is mostly 6-poles (2,500 per body).
The 52-pack .blend files are still in quads: 935 of the base's 1,064 vertices are valence 4.

**Silhouette.** At game distance the high-end read comes from:

- a few big, hard-edged, chunky secondary shapes: shard-like hair, beard and brow plates (377–681
  sharp edges per hair mesh);
- a heavy brow shelf that throws a shadow band across the eyes;
- eyes as separate wet meshes.

The body underneath is a smooth, plain, T-posed figure. Hands get real fingers with three bones
each.

## 2. Materials and colour

- **Fantasy Races:** one 2048² base colour, normal and roughness texture set per body. There are
  no flat colours and no emissive. Skin is one hue family:
  - The k-means palette is a main tone (38–50 %), two or three mid tones, and a cavity tone at
    about half the luminance (Elf `#ca8b67` against `#634123`). The occlusion and cavity shading
    is **painted into the albedo**.
  - The value range inside the skin is narrow (median luminance 0.57, p95 0.59). Contrast comes
    from the cavity paint plus the baked normal map, not from bright highlights.
  - Roughness is nearly flat (0.77–0.81).
  - Variation is a texture swap that keeps the value structure: three base colours per race (green,
    red-brown, teal for the orcs). The hue moves and the cavity map stays.
  - Hair texture covers the widest hue range (sd 58–85°), so the accents carry the colour.
- **52-pack and Cube World:** no textures, no UVs. They use 2 to 10 flat-colour materials per
  character (mean 6.6). The face is a separate `Face` material: eyes and brows are floating flat
  shapes. The Zombie is made of colour-coded geometry: `Bones #9e947e`, `Brain #a67382`,
  `Guts #84320c` and `Skin #394e34`. Every cut limb ends in a flesh-red ring around a cream bone
  core. **The gore reads because cross-sections get their own value and hue**, not because the mesh
  is detailed.
- **Skin, cloth, metal and leather** are separated by hue and value at this poly count, almost
  never by roughness or metalness. Leather and cloth are just a darker, browner flat colour.

## 3. Proportions and identity

- **Fantasy Races:** about 6.6–6.8 heads (crown to the neck bone). Legs are 54–58 % of height. The
  female and male bodies share one rig layout with different bone positions (shoulder width 0.26
  against 0.37). Race identity comes from about 1,300–2,600 tris of head pieces (hair, horns, ears,
  tusks) plus the texture. The body mesh is shared in proportion and loop layout.
- **52-pack:** chibi, about 3 heads (the head starts at 2.03 of 3.08 m). **The base body is 47 % of
  a finished character's triangles on average** (median 33 %, 59 % for male outfits, 29 % for
  female ones with long hair). The rest is accessories merged into the body mesh: hats, hair,
  armour, collars. Variety is about two parts accessory to one part colour, with almost no
  proportion change.
- **Cute against menacing:** the Cube World Giant is about 4 heads, while the Wizard and the
  52-pack are 2–3. Shrinking the head relative to the body is the cheapest "menacing" lever. Bulk
  in the shoulders and forearms (orc against elf) is the next.

## 4. Animation

- **Fantasy Races:** a 65-bone UE-style humanoid rig (pelvis, three spine bones, neck, head, full
  fingers with leaf bones, ball of foot). T-pose (upper arm at 0° below horizontal). No baked
  actions. It is meant for retargeted animation. There are no face bones: expression is the sculpt.
- **52-pack:** 23 bones with IK pole targets and **17 baked actions** (Idle, Walk, Run, Death,
  Punch and others). **Cube World enemies:** 7 bones and 7 actions. The bob and lean of their walks
  is a keyed root and torso translation on a tiny rig. It reads because the silhouette is chunky
  and the head is big, not because of bone count.

## 5. Gap analysis against our pipeline

Measured against `blender/parts.py`, `blender/build_creatures.py`, `DROWNED.png` and the 100
exported glbs in `unity/Assets/Art/Creatures/`.

### Gap 1: on Quest our creatures have no colour at all

**1,055 of the 1,383 materials** in the 100 exported glbs have no `baseColorFactor`. Every skin,
cloth, raw and fluid material is a procedural node tree (noise mottle, voronoi cracks, bump), and
the glTF exporter drops it. glTF's default base colour is white. The meshes carry `POSITION` and
`NORMAL` only: no UVs, no vertex colours, no textures. On the headset every creature is a white
body with coloured eyes. The reference puts every tone into data that ships (a texture or a flat
material colour).

**Lesson:** colour must live in the mesh or a texture, never only in a render-time shader.

### Gap 2: detail is spread evenly, then decimated blindly

The Figure builds every part at uniform density: a 24×16 UV-sphere head, 12-sided tube limbs and a
28×23 torso lathe. One subdivision is applied everywhere. The build lands at 36k–75k tris, and
`EXPORT_TRIS` then collapse-decimates 2–4× to 18.4k (#73: 40,812 → 18,430; #3: 74,594 → 18,427).
Collapse decimation removes the smallest features first: lips, eyelids, finger joints, the face.
That is the opposite of the reference, which spends half its vertices on the head and hands. On the
DROWNED sheet every face is an egg with two pin-light eyes and a slot mouth. The hands are five
sticks on a blob, the feet are spheres, and the limbs are tubes with no knee, elbow or muscle
landmark.

**Lesson:** build to the budget by region (the head and hands dense, the legs and back sparse) and
put loops where the eye goes. Never decimate after the fact.

### Gap 3: no value structure, so forms do not read

Our skins are a single hue pushed down to 42 % value (`DARK`), with noise mottle that has no
relation to the form. Nothing darkens in the crevices, nothing pale marks a joint, and the cloth is
a near-black shell. The reference's albedo carries a cavity tone at half luminance in every crease.
The Zombie gives every cut its own colour. Our gross details are often right in the geometry (the
split forearms, the gill slits) but vanish because they share the value of the skin around them.

**Lesson:** a three-value structure in every material (dark crease, mid body, pale landmark), with
cavity taken from the real geometry, and a contrasting colour on every cut edge.

Smaller gaps:

- No rig and no baked animation. The reference ships 23–65 bones and 7–17 actions.
- No secondary silhouette shapes. Our hair is thin strands, while theirs is chunky plates that cast
  shadow.
- Eyes are emissive pins in a void socket, with no eyeball shape to catch light.

## 6. The upgraded creature: #73 The Flayed Man

Chosen because he is the most anatomy-dependent design in the bestiary. A man with no skin lives
or dies on muscle form, tendon contrast, the lidless face and hands, and the skin coat. That tests
all three gaps at once. `blender/craft.py` builds him with our procedural pipeline (the same
`ghost_bodies` and `render_drowned` helpers). The vocabulary is new and could join `parts.py`:

- **`muscle(a, b, w, d, out)`**: a fusiform belly from origin to insertion with a flattened back.
  It runs into white tendon at both ends, has a lit crown and dark flanks, and its UVs run along
  the fibres. About 120 muscles sit over a near-black core, so every gap is a shadow line.
- **`torus(...)`**: literal edge loops. The orbicularis rings round the lidless eyes and the bared
  teeth.
- **Head core lathed round the face axis**: rings are concentric round the nose and spaced by φ^1.35,
  so they crowd the face and thin over the back of the skull.
- **Vertex colour layer `Col`** with ray-cast occlusion (14 rays, 3 cm) baked into it. It exports
  as glTF `COLOR_0`, verified in the glb.
- **`slab(...)`**: a two-sided sheet with stitched rims, so every edge and hole of the skin coat
  has thickness and a raw-red cut colour.
- **Gross details from the design entry:**
  - exposed bone at the clavicles, sternum, tibial crest, patellae, malleoli, knuckles, zygomatic
    arch and jaw edge;
  - tendons on the hands;
  - bloodshot lidless eyes with a cold emissive iris;
  - his skin over the left forearm, with the empty face hanging upside down, serum drooling from
    its holes, and the hair hanging from the scalp;
  - blood rivulets ray-cast onto the body surface, drips off the fingertips and a puddle.

| | before (current pipeline) | after (craft.py) |
|---|---|---|
| build tris | 40,812 | **18,824** |
| exported tris | 18,430 (collapse-decimated) | **18,824** (not decimated) |
| colour on Quest | none: white | vertex colours (`COLOR_0`) |
| head + hands share of verts | uniform | 34 % (head 2,576, hands 848 of 9,939) |

Triangle share in the new build: head 26 %, torso 20 %, legs 13 %, coat 12 %, arms 11 %, hands 8 %,
fluids 5 %, feet 3 %.

**Honest verdict on the render.**

What works:

- The muscle forms, the white tendon ends and the bare bone read clearly.
- The body has real value structure.
- It is a large step up from the "before" figure, which is a glossy red mannequin in trousers.

What is still weak:

- The skin coat reads as a white towel. Its stripes are shading artefacts of the coarse sheet grid.
- The hanging face is too small to read at full-body distance.
- The dark torso core shows through in places as black patches rather than thin grooves.
- The face reads as a mask more than as a flayed face.
- The puddle catches the floor glow and looks pale.

These were left as they are. The workflow rule says to stop and report rather than keep tuning.

## 7. If we had a free hand: changes to the whole creature system

1. **Bake, do not just shade.** Build a high-detail version (subdivide, displace, the current
   procedural shaders), then bake albedo, normal and AO maps onto a budgeted low-poly cage with
   UVs. This is the reference's whole trick: muscles in the normal map, cavity in the albedo. Until
   then, at minimum, write every material's tone into the vertex colour layer, as `craft.py` does.
2. **A region budget in the Figure.** Give it a tri allowance per region (head 25 %, hands 15 %,
   the rest spread) and build each part at its allowance. Remove the post-hoc collapse decimation.
3. **An anatomical base and a value system in `parts.py`.** Replace the tube limbs and egg head
   with landmark-driven forms (knee, elbow, ankle, collarbone, brow shelf, eyeball). Give every
   gross part a cut-edge colour and a pale or dark landmark tone, with occlusion from the geometry.
4. Beyond these: a shared rig across bases (about 25 bones like the 52-pack, so 3.8 movement
   mapping has something to drive), and chunky secondary silhouette pieces (hair plates, brow
   shelves, hoods with real thickness) instead of thin strands.

---

# Part 2: the CC0 Ultimate Animated Character Pack (brief 21)

The second Quaternius pack (Nov 2019, CC0 1.0, `License.txt` in the pack). 52 .blend files were
opened read-only in headless Blender and measured; nothing was saved, copied or reused.

- Deep measurement script: `blender/study_cc0.py`. Raw output: `tools/out/study/cc0.jsonl`
  (BaseCharacter, Zombie_Male, Zombie_Female, Knight_Golden_Male, Witch, Chef_Hat, VikingHelmet,
  Cowboy_Hair). Brief 20's `measure.jsonl` covers all 52 at the summary level.
- Node and modifier dump: `tools/out/study/nodes.py` (scratch, gitignored).
- Wireframe renders: `tools/out/study/base-bodywire.png`, `base-facewire.png`, plus brief 20's
  `zombie-contact.png`.

## 7. The zombie

| | Zombie_Male | Zombie_Female | BaseCharacter |
|---|---|---|---|
| tris / verts | 4,046 / 2,103 | 9,750 / 5,023 (hair 5,864 tris) | 2,104 / 1,064 |
| quads | 2,008 of 2,038 faces | 4,812 of 4,938 | 1,042 of 1,062 |
| bones | 23 | 23 | 23 |
| UV layers, vertex colours, textures | none | none | none |
| open boundary edges (the cuts) | 96 | 192 | 0 |

**Dead skin** is one flat material, `Skin` `#3c4f37` (linear luminance 0.067): a dark,
desaturated green. There are no vertex colours, no UVs and no texture. The "dead" read comes from
hue and value alone: the skin sits darker than the clothes (`Pants` `#9a9171`, lum 0.29) and the
bone (`#9c937d`, 0.30), so the gore is the brightest thing on the body.

**Gore** is colour-coded geometry, in two kinds:

- **Cut rings welded into the skin.** `Guts` (`#833614`) is 9 islands, 204 tris, and every one shares
  vertices with the skin (12 of 16 welded per ring). Each cut limb ends in a 16-vertex ring of
  `Guts` faces round an open hole. The skull top is a 41-vertex `Guts` rim round the opening.
- **Floating pieces pushed through the holes.** `Bones` is 8 islands, 1,216 tris, 0 welded verts.
  The shin bones are 130-vertex cylinders, the forearm bones 36-vertex. The two shin bones are each
  duplicated in place (4 islands at 2 positions), which looks like an authoring accident. `Brain` is
  2 floating 42-vertex lobes sitting in the open skull.

There are no booleans, no texture masks and no vertex-colour darkening. What reads best is the
cut ring: a flat-colour ring of a different hue at every opening, with a pale core standing out of
it. The `Bones` material also carries an unused Cycles output (Pointiness → ColorRamp → green
emission mixed with transparency). The glTF only gets the plain Principled colour.

**The jaw and mouth.** There is no jaw bone and no mouth geometry. The face is the `Face` material:
4 floating 42-vertex capsules (two eyes, two brows), none welded to the head.

**Dead against alive eyes.** The capsules are the same shape and position on the base character and
on the zombie (centres at x = ±0.245, z = 2.541). Only the colour changes: base `#fffff7`
(luminance 0.996) against zombie `#2b2b2a` (0.02). Emission is 0 on both. At this poly count a dead
eye is a dark, matte eye. The zombie's brows are re-tilted (0.21 wide against 0.225) to make the
sad slant.

**The rig.** 23 bones, all flagged deform, including the IK targets:

```
Bone (root, never keyed)
├── Foot.L / Foot.R           IK targets; they also deform the feet
├── PoleTarget.L / .R         knee poles, 0.96 m in front
└── Body
    ├── Hips → Abdomen → Torso
    │                   ├── Neck → Head
    │                   └── Shoulder.L/R → UpperArm → LowerArm → Fist
    └── UpperLeg.L/R → LowerLeg   (IK, chain 2, to Foot with pole)
```

The zombie has no fingers, toes, jaw, face or twist bones. 1,227 of its 2,103 verts (58 %) follow a
single bone. Over the Walk cycle the deformation sits at the joints:

- max edge stretch is 0.1 % on the head, 14 % on the fists, 81 % at the shoulders and 92–98 % at
  the tops of the thighs;
- on the zombie the hips stretch by 306 %, where the trousers meet the skin.

The head and hands move rigidly. The fist travels 65 % of body height.

**Actions** (identical in every file): Death, Defeat, Idle, Jump, PickUp, Punch, RecieveHit, Roll,
Run, Run_Carry, Shoot_OneHanded, SitDown, StandUp, SwordSlash, Victory, Walk, Walk_Carry.

## 8. BaseCharacter: the shared topology

**Size:** 1,064 verts and 2,104 tris, almost all quads. It is 6 shells: the body, a separate head
shell (130 verts, not welded to the neck) and the 4 face capsules.

**Where the vertices go** (by dominant bone):

| region | verts | share |
|---|---|---|
| Head | 299 | 28 % |
| Fist.L + Fist.R | 240 | 23 % |
| legs (4 bones) | 178 | 17 % |
| arms + shoulders | 210 | 20 % |
| torso, neck and hips (6 bones) | 137 | 13 % |

Head and hands again hold **51 %** of the vertices, the same split as the Fantasy Races study.

**Edge flow** (`base-bodywire.png`, `base-facewire.png`):

- **Eyes and mouth.** No loops at all. The head is a 14-ring box-sphere. The eyes sit on flat
  quads as floating capsules, and there is no mouth.
- **Hands.** 120 verts per fist: a closed mitten with a thumb block, no fingers.
- **Knees and elbows.** The leg ring has 8 verts with 15 rings down the leg. Three of them cluster
  tightly at the knee (16 edges cross the knee plane), and the rest are long quads. The elbow does
  the same.

So the vertices go to the silhouette of the head, the mitten hands, and support loops at the joints
that bend. None go to facial detail.

**How much variety.** Each variant was diffed against the base, vertex by vertex: identical within
1 mm, moved within 5 cm, or new.

| | variant verts identical to base | base verts kept / moved | new verts (by material) | bone positions changed |
|---|---|---|---|---|
| Zombie_Male | 35 % | 69 % / 26 % | Bones 664, Skin 227, Guts 149, Brain 84, Face 84 | 0 |
| Knight_Golden_Male | 47 % | 66 % / 22 % | Armor 370, Armor_Dark 218, Detail 118, Red 50 | 0 |
| Witch | 25 % | 84 % / 12 % | Hair 2,318 (64 % of her verts), Clothes 129, Belt 112 | 0 |

Variety comes from three sources:

- **Added geometry.** Gore pieces, armour plates, hair and hat. This is 52–75 % of a variant's
  vertices.
- **Local mesh edits to the base.** 12–26 % of the base verts move: cuffs, hems and the zombie's torn
  edges.
- **Flat material colour swaps.**

There is **no proportion scaling**: every one of the 23 bone heads is in the same place in all
four files.

**UV layout:** none. There are no UV layers and therefore no islands. Colour is per-face material
assignment, 2–9 flat materials per character.

## 9. The accessory system

`Chef_Hat`, `VikingHelmet` and `Cowboy_Hair` are not accessory files. Each is a full character:
one `Body` mesh, the same 23-bone rig and the 17 actions. There are no sockets, no bone-parented
objects (every object's `parent_type` is OBJECT) and no transforms to apply. The headwear is merged
into the body mesh as floating shells (0 welded verts), weighted 100 % to `Head`.

| file | piece | tris | verts | bone |
|---|---|---|---|---|
| Chef_Hat | Hat | 284 | 144 | Head |
| Chef_Hat | Moustache | 208 | 106 | Head |
| VikingHelmet | Helmet | 198 | 113 | Head |
| VikingHelmet | Horns | 128 | 68 | Head |
| VikingHelmet | Hair (30 shells) | 3,240 | 1,710 | Head |
| Cowboy_Hair | Hair (20 shells) | 4,180 | 2,163 | Head |

`HatBrown` in Cowboy_Hair is 70 tris weighted to the hips, which makes it a belt, not a hat.

A hat works with the head topology because it never touches it. The base head is a rigid box-sphere
that the walk deforms by 0.1 %. A shell weighted to the same single bone moves exactly with it, so
the head needs no edge loops for the hat and no blend weights. Chef_Hat keeps 93 % of the base
verts unchanged.

## 10. The animation lesson

- **Keyframed, not procedural.** All curves are Bezier. Walk runs 0–30 (31 frames, a loop at 30
  fps) with 16 key times over 126 curves on 18 bones. Run runs 0–21 with 18 keys. Idle runs 0–100
  with just 5 keys (a slow breath).
- **In place.** The root `Bone` is never keyed. In Walk the IK foot targets travel 1.09 m along Y
  and lift 0.27 m. `Body` only bobs and sways (0.15 m). Only Jump (1.55 m) and Roll (0.7 m) move the
  body far.
- **The minimum that reads as alive at 5 cm**, judging by what they kept:
  - a root;
  - a 3-bone spine;
  - neck and head;
  - shoulder, upper arm, forearm and **one bone per hand**;
  - two-bone IK legs with foot targets and knee poles.

  That makes 23 bones, with a walk of 16 keys per 30 frames: IK feet stepping, a body bob, counter
  arm swing and a head nod.
- **What they left out:** fingers, toes, jaw, face bones, eyes, twist bones, shape keys and root
  motion. Expression is the static mesh.

For GOLIATH's 3.8 movement mapping, this tier is enough. Per-creature character can come from
keying the same 23 bones differently (waddle, limp, parade march) rather than from more bones.

## 11. Lessons for our pipeline

- **Topology.** Spend vertices where silhouette and attention meet: head and hands at about half
  the budget. Give the joints that bend three tight support loops, and make everything else long
  quads. The reference has no face loops because its faces are decals. Ours are seen as gross
  faces, so we put the loops there instead: rings lathed round the face axis, a lid ring, a hood and
  a bag round each eye, and a lip ring.
- **Material.** Dead reads through hue and value relationships, not detail:
  - desaturated, darker skin;
  - a matte dark or milky eye;
  - the gore as the brightest, most saturated value on the body.

  Every tone must ship in data (flat colour or vertex colour), never only in a render shader.
- **Rig.** About 23 bones in one shared hierarchy across all bodies, IK legs, rigid head and hands.
  Deformation lives at the shoulders and hips.
- **Gore as craft.** A cut is a ring of its own colour welded to the skin round a hole, with a pale
  core standing proud of it. Gore pieces are separate shells pushed through openings. Two values and
  one hue jump do the work; red paint over skin does not.
- **Variety.** In this pack, 0 % comes from proportion and 12–26 % from edits to the base mesh. The
  remaining 52–75 % of a variant's vertices are added pieces in flat colours, with the head
  accessories rigid on one bone. For a bestiary that must not repeat itself, the lesson cuts both
  ways. Pieces are cheap and read well, but 51 characters from one unscaled body look like one
  family. GOLIATH needs the per-creature body shape that the reference skips.

## 12. Applied: three creatures rebuilt (craft v2)

`blender/craft_v2.py` builds on the brief-20 Sculpt buffer. It adds:

- a face-axis `Head` with eye, nose, mouth and ear loops;
- a `Gore` kit:
  - `stump`: concentric loops for a cut, from rolled skin lip through a dark sub-dermal ring, fat
    and sunk muscle to a proud bone with marrow;
  - `split`: puffy lips round a lens with fat bulging out;
  - `rivulet`: BVH-projected blood or water that runs down the surface and ends in a drop;
  - `drip` and `puddle`;
- a skin `tone` pass in world space;
- a `cavity` pass (concave vertices darken toward half value, convex ones lift);
- craft.py's ray-cast occlusion.

Every material takes its colour from `COLOR_0`. None of the builds is decimated.

Run it per creature with `tools/blender.sh blender/craft_v2.py -- --id N`. It writes
`tools/out/craft-v2-NNN.png`, `-face.png`, `-before-after.png` and `.glb`.

| | before: build → exported glb | after (glb = build) | head + hands share of tris |
|---|---|---|---|
| #001 Bloated Bram | 35,956 → 18,430, no colour | **14,404**, COLOR_0 | 43 % |
| #033 Headless Hendrick | 55,260 → 18,430, no colour | **14,778**, COLOR_0 | 46 % |
| #100 The Last Giant | 50,504 → 17,864, no colour | **17,578**, COLOR_0 | 42 % (props 23 %) |

**Verdict on the renders.**

- **Hendrick (`CRAFT-V2.png`) is the clear step up.** These read at full-body distance:
  - the neck cross-section, with the trachea and vertebra;
  - the two carotid arcs;
  - six rivulets running down the breastplate;
  - the brass-rimmed cuirass;
  - the carried head, with its moustache plates and two eyes rolled different ways.

  Weak points:
  - the plume came out as short tufts, not a falling plume;
  - the head floats a little above the cupping hand;
  - the blood puddle renders pink.
- **Bram.** The belly silhouette, the crab in the socket, the milky right eye and the tongue read.
  Weak points:
  - The forearm splits sit on the outer side of the arm and are too small to see from the front.
    The "before" build shows its splits better.
  - The skin is too bright (median linear luminance 0.29) and glossy, so it reads as plastic.
  - The cavity pass barely shows on smooth convex tubes.
- **The Last Giant.** The face, the dented crown, the beard plates, the flick hand with its red index
  stump, the shin swords with raw wound rings, and the ladders all read. Weak points:
  - The 198 arrows (150 in the back, 28 in the arms, 20 in the thighs) are out of the front
    three-quarter camera.
  - The tunic reads as a box.
  - The skin is a flat tan.

  The "before" camera happened to show the arrows better.

After the first renders I fixed only construction bugs: open shoulder tubes and undersized eyes.
The workflow rule stops further tuning, so the remaining weak points are listed instead of chased.
The study's material lesson held: the cross-section colours read. The cavity lesson needs real
concave geometry (creases, folds, the gaps between forms) before it can show at this distance.

# Part 3: the climb (brief 34, the founder: "note they have to climb sometimes")

The founder pointed at `Downloads/Ultimate Animated Character Pack - Nov 2019` as the reference for
how bodies climb. **Its `License.txt` says CC0 1.0 (Quaternius), not an Asset Store licence**: it is
the same pack as Part 2. Doctrine kept anyway: study only, no pack file enters the repo.

**The pack has no climb, hang, ledge-up or climb-down clip.** `BaseCharacter.fbx` holds 17 actions:
Death, Defeat, Idle, Jump, PickUp, Punch, RecieveHit, Roll, Run, Run_Carry, Shoot_OneHanded,
SitDown, StandUp, SwordSlash, Victory, Walk, Walk_Carry (24 fps). The nearest haul motions were
measured instead, in headless Blender (evaluated pose, world bone heads; Blender 5 needs the action
slot assigned or every frame reads the rest pose):

| clip | what it shows | measured |
|---|---|---|
| Jump | load then burst | hips drop 0.90 -> 0.69 m in 2 frames (83 ms), lean to -26 deg; then +1.1 m in 2 frames. Anticipation about twice the action. |
| PickUp | reach, hold, recover | lean ramps to -62 deg over 8 frames (330 ms), **holds 3 frames (125 ms)**, recovers over 12 (500 ms): recovery 1.5x the reach. One hand leads (right fist to 0.43 m, left stays 0.83). Hips shift 0.24 m back as the counterweight. |
| StandUp | the haul of the whole body | 7 frames (290 ms) of gathering at the bottom (lean 11 -> 16 deg), then hips 0.57 -> 0.84 m in 6 frames (250 ms), ease-out, hips travelling over the feet (0.42 -> 0.03 m forward); a 2.5 cm overshoot settles in 0.4 s. |

**Principles taken into the procedural climb (`Ghost.Haul`, `WalkLegs.Haul`, `Ghost.LegPose`):**

1. Hand over hand, one arm leads and the lead alternates every haul (PickUp's single leading hand).
2. A cycle is reach (38%: the arm goes up the face, the body creeps at 0.3x), **grip (12%: a held
   beat, zero speed: the foothold pause PickUp holds for 125 ms)**, pull (28%: an eased surge peaking
   at 4.6x, StandUp's 250 ms haul) and settle (22%: a creep). Speed averages 1, so climb times are kept.
3. The weight shifts under the hanging arm (a 6-degree roll toward it on the reach) and the torso
   pitches in toward the face on the pull (18-32 degrees), so the hips stay close to the surface.
4. The head tracks the route: on the reach it looks up the face (-35 degrees, blended by the reach),
   then returns to watching the player.
5. One haul covers about a body length at 11 cm (cycle max(0.6 s, 7 x height)); the legs' stride stays
   distance-locked, so the feet push exactly while the body rises.

Applies to every legged climb: up the player, up furniture faces, up walls. Crawlers keep their own drag.
Measurement scripts were scratch (`/tmp`), not kept; the numbers above are their output.
