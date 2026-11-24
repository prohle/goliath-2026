# Brief 29 — the ghost character pass: smug ghosts, the tactile squash, perching and peeking

**claude-opus-5.5.** The founder's design directives (23 Nov 2026), verbatim:

> some ghosts are intangible/armored until you win a quick argument, call out their excuse, or
> catch them in a lie. Others puff up or split if you squash them while they're smug, whereas
> roasting them shrinks them down to bite-size so you can grab them.
> Tactile squash feedback: combine hand pinch distance with scale deformation (flattening and
> bulging out the sides as you squeeze), pitch-shifted squeak/groan audio that rises with squeeze
> pressure, a satisfying pop particle + spatial sound at 100% squeeze.
> Use scene understanding so ghosts actually perch on your real furniture, peek around real walls,
> or complain about the mess in your real room.
> Replies stay 1-2 punchy sentences so the player can interrupt mid-rant by grabbing — even when
> the user walks or sits at one spot.

Brief 28 owns the argue loop (already specced: short replies, interruption cut, room-aware
persona, seated play). This brief makes arguing MATTER — the smug rule — and gives the squash its
body. It runs after 28; the voice table from brief 27 and the STT transcript from brief 28 are
inputs here.

## 1. The smug rule (why you can't just squash everything on sight)

- **~1 in 3 ghosts spawn smug; the five mini-bosses (Grave Gus, Bone Baron, Banshee Bill, Mummy
  Moose, Gravy Sheryl) are ALWAYS smug.** A smug ghost is intangible: the grab whiffs through it,
  the squash bounces off with a "boing" — and it taunts you with its **excuse**.
- **The bestiary becomes 100 riddles.** Every record in `data/bestiary.json` gains two fields,
  written by you in each creature's own voice (short, punchy, in character):
  - `excuse` — the lie it tells about how it died ("Slipped, that's all. The water did nothing."
    — a Drowned);
  - `callout` — the truth that breaks it ("You drowned.").
  Add them for all 100 + the archetypes' shared theme words (drowned, hanged, burned, starved,
  frozen, buried, plague, dismembered, anatomised). `Bestiary.cs` parses the new fields.
- **The roast breaks the smugness** (the STT transcript from brief 28 feeds this):
  - fast path: a call-out keyword or the creature's name in the player's phrase → armor cracks;
  - free path: the LLM flags a conceded exchange (persona prompt: "if the player's line lands the
    truth, concede in fewer words");
  - tone path (no words needed): a hard shout (VAD energy spike) makes it flinch and
    smug-flicker for ~2 s — crackable by grab in that window.
- **Cracked = deflated:** it shrinks to ~60% (bite-size), turns tangible, voice jumps an octave
  panicked, grabbable and squashable. It knows it has been seen through.
- **Squash a smug one anyway:** it puffs up ~1.2× for a beat (the tell) then SPLITS into two
  smaller, faster, non-smug, grabbable copies (cap: one split per ghost — the pair cannot split
  again). Impatience is punished with more chaos; patience gets the clean kill. This is the
  founder's loop, exactly: roast to break, grab to hold, squash to pop.

## 2. The tactile squash (audiovisual IS the haptic — hand tracking only, no controllers, ever)

While a ghost is held, **pressure = pinch closure**: thumb-index gap maps grab-threshold→fully
closed to 0→1.

- **Deformation, live with pressure:** volume-preserving squash — the body flattens along the
  pinch axis and bulges out the sides (non-uniform scale: compress Y, swell X/Z ~1/√compress so
  it looks squeezed, not shrunk; the eyes bug out — eye slot scales up; a panicked glow rises).
  The real fingers visibly sink into the bulge through the transparent hand rings.
- **The squeak:** a live pitched squeak/groan whose pitch tracks pressure (brief 27's per-
  creature timbre; small = higher), spatialised at the ghost. Squeeze slowly and it sings.
- **100% squeeze = the POP:** particle burst + spatial pop + the big room shake (KillJuice big
  variant), cutting any TTS mid-word (brief 28's interruption). The pop must land within one
  frame of full closure.
- Feel target: within three squeezes you do it to every ghost you see, because it feels that good.

## 3. Presence: perching and peeking (on the shipped scene-mesh navigation, brief 25)

- **Perch (~20% of walkers, plus crawlers that climb up):** instead of marching, a ghost finds a
  furniture edge — couch arm, table edge, bed foot, shelf — sits/perches on it, and WATCHES you
  (brief 26 gaze), occasionally muttering (brief 27 idle voice, brief 28 room-aware complaints
  about your actual room). Perched ghosts are grabbable where they sit (smug ones roast-first).
  A ghost perched on the couch next to the seated player is the demo shot.
- **Peek:** every ~0.5 s, raycast head→ghost against the room mask; if the ghost is occluded and
  near a wall boundary edge, it navigates to the nearest visible edge point and LEANS ITS HEAD OUT,
  holding eye contact; when you look at it directly it freezes; approach it and it retreats behind
  the wall. This is the creepiest thing a small ghost can do. Simplest viable version: the head-
  lean at the last visible point without full navigation — ship that if pathing fights back.
- **Seated play is first-class:** spawn ring, gaze and reach all work with the head low and slow;
  verify a full loop (argue → roast → grab → squash) without standing up.

## Timebox and cuts (shared with brief 28)

Internal ship 2 Dec. If 30 Nov arrives with pieces unfinished, the cut order is: peek (cut to the
head-lean), the squeak curve (cut to a two-stage squeak+pop), split (cut to puff-and-flee), free-
path roast (keep the keyword fast path always — it is the reliable rail). The smug rule itself and
the squash deformation are the core — do not cut those.

## Verify

**The founder keeps the headset quiet (hard rule):** after every on-device verification — every
soak, every screenshot, every launch — force-stop the app (`am force-stop
com.intentionalstudio.goliath`) and restore the proximity sensor before you finish. Never leave
a soak running unattended; the founder hears its pops from across the room.

The founder does not test until the whole chain (31 → 27 → 28 → 29) is installed; your on-device
verification is screenshots + soaks, self-served off-head.
`powershell.exe -ExecutionPolicy Bypass -File unity/build-and-install.ps1`, launch, logcat per
unity/DEPLOY.md. Grep `[GOLIATH smug]` (spawn smug, cracked, split), `[GOLIATH squeeze]` (pressure
events), `[GOLIATH perch]`, `[GOLIATH peek]`, and `[GOLIATH fps]` still holding 90. Report what
the squeeze telemetry shows (peak pressure, pop timing), what you cut, and anything that
reads cute instead of creepy. One brief per turn — then stop.
