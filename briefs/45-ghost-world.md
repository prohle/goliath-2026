# Brief 45 — the ghost world: a full-VR mode beside the MR mode; a real pair of hands

**claude-opus-5.5.** The founder, 25 Nov, verbatim:

> i realize now that we dont have to use mixed reality, let also have a mode where there is a
> ghost world (can you build that), ask opus to check the games and telltales inside quest 3
> headset
> and can we create a pair of hands for users like the real pair of hands

Runs after brief 44. This adds a SECOND mode — and the hands both modes need.

## 1. The ghost world (VR mode)

- **A mode switch on the gear:** "ROOM" (MR passthrough, today's game) and "WORLD" — a full
  virtual environment, no passthrough. The same ghosts, Director, verbs, spells, grave, wards
  and conversation play inside a BUILT place:
- **The world:** a haunted cathedral of the dead — a vast dim stone hall receding into fog,
  columbarium niches (the bestiary's ten themes could each own a wall), guttering candles,
  drifting motes, a vaulted ceiling the Hanged drop from, stone platforms for the furniture
  strata, arches the crawlers scale. **Procedural build, no licensed assets** — the Blender
  pipeline's parts library way: stone slabs, arches, columns, fog planes, candle flames. Dark
  and fog for depth contrast; the ghosts read BEST against it (this solves the definition
  complaint's lighting half for free).
- **Terrain is authored here — no scan, ever.** The ghost world is the terrain we control
  completely: no anchors, no depth API, no floor debates. Every habitat (walls, ceiling,
  platforms, fog-level flyers) just works. `[GOLIATH room]` in world mode logs the authored
  surface set.
- The Director (44) sectors map to the world's geometry; spawns emerge from the niches and the
  fog. The black-hole grave sits on the flagstones. The far approach = down the nave.
- Boot default: MR mode (the founder's room) with WORLD one pinch away on the gear.

## 2. A real pair of hands

> can we create a pair of hands for users like the real pair of hands

- **Realistic hand models, skinned to the OVRSkeleton 1:1** — the standard VR hand pair:
  build procedurally in Blender (palm, five digits with three joints each, ~2-4k tris per
  hand, neutral skin tone, matte) or adapt a CC0 hand model if one is in the reference packs
  (check licences; Quaternius-style CC0 only). Natural rest pose, fingers curling to the
  tracked curl values.
- **In WORLD mode: the hands are fully rendered** (opaque, lit — they are the player's
  presence in the virtual world).
- **In ROOM mode: the ghost hand wins** — the near-invisible white-rimmed wrap (44) stays
  over the real hands seen through passthrough; the realistic pair is the fallback if the
  founder prefers it there too (one gear toggle: REAL / GHOST / OFF for hand rendering).
- The hands render ABOVE the glove never; the grab/slap/spell gestures are unchanged (the
  tracked skeleton drives both visuals).

## 3. Survey the headset (the founder: "check the games and telltales inside quest 3 headset")

- List the installed third-party apps from the device (`adb shell pm list packages -3`) and
  the Oculus TV/app sources available; note horror/MR titles present as craft references
  (their presence checks only — no assets, no decompiling, licenses respected).
- In your report: a short list of what's on the headset worth studying (atmosphere, hand
  rendering, trailer shots) and what GOLIATH does that none of them do (the chasms: real-room
  haunting + talking-back ghosts + the giant's hands).

## 4. The founder's rules (26 Nov, mid-test)

- **The gear is world furniture, not a head ornament.** "the gear should never be moved along
  with the pov of the user, the user can move it if need, and it should work when the user
  push on it like a button" — the cog and its panel are SPATIALLY ANCHORED in the world: they
  stay where they are when the player turns their head or walks (no head-lock, no following).
  The player can GRAB and MOVE the whole gear wherever they like (a held-grip drag; it stays
  where dropped). And it activates by **pushing it like a button** — a press/push-down on the
  cog (a firm poke with a fingertip, with a press-in animation and a click sound), not a
  pinch. Size and press-target follow the accuracy doctrine: push exactly where it renders,
  generously.
- **The black hole is within arm's reach.** "the black hold should be within reach of the
  user hand, not further away" — the swirling grave disc spawns inside the founder's
  full-arm-reach envelope (the same measure as the floor-ghost rule), never across the room.
  If the player relocates, the grave can be moved too (grab and drag, like the gear).
- **The 1-minute story opening.** "we should have pretext story why the user is hear make it a
  short movie of 1 minutes to make the experimence immersive" — an in-engine opening
  cinematic, ~60 seconds, skippable with any gesture:
  - Play it in the ghost world: the camera drifts through the dark cathedral — candles
    guttering awake one by one, the ten theme niches passing by, fog rolling, a distant bell.
    A low narrator voice (the TTS/piper stack, a deep gravel voice, written by you — six to
    ten lines: why the dead have risen, why YOU are the one who stands between them and the
    living, why your room is the last gate). End on the title — **GOLIATH** — and dissolve
    into the player's actual room (MR mode) with the first tear opening.
  - The narration lines land in `design/intro-script.md` first for the founder's review.
  - The intro runs once on first launch, then from the gear ("story" button) and on demand.
  - No pre-rendered video files: it is the engine's own camera, lighting and voice — the same
    pipeline, no asset licensing, and it demos the ghost world for free.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Deliverables: a screenshot of the ghost world hall with ghosts in it (the fog contrast is the
definition money-shot), a screenshot of the realistic hands in WORLD mode, the mode-switch
demo, and the headset app survey list. One brief per turn — then stop; brief 41 (definition
renders) follows.
