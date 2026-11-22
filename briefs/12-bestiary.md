# Brief 12 — the bestiary: design all 100 creatures

Implement task **3.6**. **claude-opus-5.5.** You are the creature designer for this game. The founder
rejected the first sheet — "the ghosts are very much the same" — because it was 9 bodies in colour
swaps. You are going to design, one by one, **100 distinct creatures**, and your designs are the spec
that Blender and Unity will implement. Nothing is built this turn; everything is designed.

## What to write

### 1. `design/bestiary.md` — the book

100 numbered entries, grouped in tens by a theme of your choosing (the drowned, the hanged, the
plague-dead, the dismembered, the buried...). Each entry, in this shape:

```
### 017 — Rotten Piet
**Appearance:** A drowned monk whose hood has rotted open on one side, showing a skull
grown through with kelp. Three of his ribs protrude through the front of his habit; the
fourth is missing and the gap weeps black fluid down to his knees. One arm ends at the
elbow in a stump of splintered bone.
**Colour:** Drowned-man blue-grey, the bone sickly yellow, the weeping black.
**Movement:** He lurches in a two-count - a gather, then a heave - and the stump swings
like a pendulum. Every third heave, he stops and shakes kelp water off his skull.
**Death:** He collapses like wet laundry; the ribs fold inward.
```

Rules for the entries:
- **No two creatures share a design.** Different silhouettes, different features, different damage,
  different palettes. If two entries could be described in one sentence each and sound alike, one
  gets redesigned.
- **Gross and alive:** blood that runs, wounds that weep, bones that show through, decay with
  texture, damage that moves with the body. Gothic, not gore-porn; unsettling, never dull.
- **Every entry names its movement** - a gait, a limp, a lurch, a tremor, a tell. And its death:
  each of the 100 dies differently. These become the Unity gait parameters later.
- Keep the 5 existing mini-boss names (Grave Gus, Bone Baron, Banshee Bill, Mummy Moose, Gravy
  Sheryl) as entries 091-095 - redesign their appearances to match their names, gross and grand.
- 30-80 words per entry. The whole file will be long; that is the point.

### 2. `data/bestiary.json` — the machine-readable spec

One record per creature, the compiled form of the markdown:

```json
{
  "id": 17, "name": "Rotten Piet",
  "archetype": "monk",           // your taxonomy; expect 25-40 archetypes, NOT 9
  "features": ["rotten_hood_open_side", "skull_with_kelp", "3_protruding_ribs",
               "missing_4th_rib", "weeping_black_gap", "elbow_stump_splintered"],
  "palette": {"body": "#5a6a78", "bone": "#d8c87a", "fluid": "#111111"},
  "movement": {"gait": "two_count_lurch", "tell": "every_third_heave_shakes_skull"},
  "death": "collapses_like_wet_laundry_ribs_fold_in",
  "size": 1.0, "hp": 2, "speed": 0.8
}
```

- The `features` vocabulary is yours to invent - expect 150-300 distinct feature tokens across the
  book. Each token must be *buildable in Blender* as geometry or material: a wound, a protrusion, a
  missing part, an overgrowth, a drip, a stain, an extra part. No abstract features ("scary
  presence"); every feature is something a modeller could point at.
- **Uniqueness validator** in `scripts/check-bestiary.mjs`: no duplicate names; no two records with
  the same archetype AND the same feature set; no two with identical palettes (allow near-matches);
  wire it into `npm run check` if that harness still runs from the repo root, else standalone.

## What NOT to do

- Do not build anything in Blender. Do not touch Unity. Do not reuse the 9-body registry as the
  taxonomy - it is dead; the archetypes are yours.
- Do not write "variant of" anything. There are no variants, only creatures.

## Acceptance

```
node scripts/check-bestiary.mjs
```

Exits 0: 100 records, 100 unique names, no duplicate designs, every record has appearance-grade
features, a palette, a movement and a death. The markdown and JSON agree on names and ids.

## Report

Your ten theme names, the count of distinct feature tokens, the count of archetypes, your 3 most
disgusting entries quoted in full, and your 3 favourites. The founder judges the book before anything
is built from it. Do not commit.
