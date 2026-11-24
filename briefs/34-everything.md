# Brief 34 — everything else: execute briefs 29, 32 and 33 in one turn, one install

**claude-opus-5.5.** The founder's order, verbatim: "tell kiro opus to do everything, install it
so i can test now." This is that turn. The three remaining specs are written and committed —
read and execute ALL THREE, in this order, in this one session:

1. `briefs/29-smug-squash.md` — the smug rule (intangible until roasted; excuses/call-outs for
   all 100; split-if-squashed-smug; the five mini-bosses always smug), the tactile squash
   (pressure deformation, the rising squeak, the one-frame pop), perching and peeking.
2. `briefs/32-halloween.md` — the witch on her broom (flight class, swoop attacks, coven
   fly-by, cackle) and the jack-o'-lantern (hopper, carved-glow gaze, pumpkin-guts death with
   the flame-soul).

(Brief 36 owns the anchor audit — brief 33 — plus exact hit volumes; it runs right after 35,
before this brief.)

Then ONE build, ONE install, ONE report covering all three.

## Rules that bind all three

- The kill-safety doctrine from brief 31 is absolute: a hand that is not deliberately killing
  never kills; a stable hold never pops. The smug rule is the only thing that makes a ghost
  immune — that is its point.
- The founder keeps the headset quiet: after every on-device verification, force-stop the app
  and restore the proximity sensor. Never leave a soak running.
- The screenshot rule (brief 30 metacam) applies to every new behaviour: a smug ghost refusing
  a grab, a squeezed ghost mid-deformation, a witch mid-air, a pumpkin on a table, a ghost's
  feet ON a table-top line. Include them all in the report.
- The founder may be testing on the headset between your builds: if you need the device for
  verification and the app is in use (a live non-soak session with hands in view), wait and
  retry — do not force-stop a session the founder is playing.
- `[GOLIATH fps]` must still read 90 with everything live; report the measured frame cost of
  each addition.

## The play-flow trio (the founder's, 24 Nov, after completing their first scan)

> 1. always offer to scan the play area/room before a play
> 2. allow user to save at any point (for example because they only want to play in a small area
>    and they dont have to scan everything)
> 3. the current laser point is forcing the user to raise their hand because the beam is downward,
>    ensure it go straight out instead.

1. **Offer the scan before every session — and detect changed play spots.** On launch, after
   passthrough is up, show an in-app pinch prompt (the game's own UI, head-anchored): "Scan the
   room? — pinch the cog to scan · grab a ghost to play as-is." Detect whether the play spot
   moved (the tracking origin now sits far from the scene's anchor, or the guardian boundary
   changed) and in that case the offer reads "You've moved — re-scan for this spot?" — the
   founder asked for exactly this. A scan exists → the offer stands anyway (rooms change;
   the founder may have moved a table). Trigger the system Space Setup flow on the scan
   choice; on return (or early exit), proceed with whatever anchors exist.
2. **Partial scans are first-class — and BRIEF scans are the advertised path.** Never require a
   full scan: after any scan (complete or early-exited), accept whatever anchors loaded, log the
   count, and play. The game only needs the floor, walls, ceiling, and a couple of furniture
   pieces — a 60-90 second partial scan unlocks the whole habitat system. Say so IN the offer:
   "Quick scan: floor + nearest furniture (~1 min) is enough — stop whenever you like." The user
   decides when the scan is good enough ("save at any point" = their choice, not ours); if they
   stop after the floor alone, the game plays with floor-ring behaviour plus whatever else made
   it in, and never nags. The scan offer after the first one should read "Re-scan? (optional)"
   so a completed room never costs another minute.
3. **No downward beams, ever.** The downward pointer the founder fought is the system UI's hand
   ray (it extends along the index finger; at natural rest it aims at the floor, forcing a raised
   hand). Our game's UI never uses pointer rays — audit every line/beam we draw (the trap
   circle draw, the gear, the glove, any future prompt affordance): everything gesture-based
   projects STRAIGHT OUT from the hand at natural rest orientation, and all our interactions
   stay direct-pinch. Keep the player's time inside system flows to the single scan request —
   every other screen is ours and pinch-direct.
4. **Boot-to-play must be fast (the founder: "right now, it force the user to stays a little
   long, is there a way we set that shorter?").** Nothing may gate play:
   - From app launch to the first grabbable ghost standing in view: **≤ 5 seconds** (Unity XR
     init + the lure's walk-up; tune `lureDelayS`, the materialise, and the spawn distance so
     the first ghost is there almost immediately — it can walk toward you while it
     materialises).
   - The scan offer NEVER blocks: it sits quietly beside the play field; a grab starts the game
     with it still up; it folds to the HUD corner after ~10 s of no response.
   - Never wait on the RoomScene fetch: play instantly with whatever anchors exist (floor-ring
     fallback is immediate), and reconcile the room data in the background.
   - The system scan flow only ever runs when the founder pinches to choose it.
   - Log the measured launch→first-lure time on device in your report.

## Ghosts come out of walls; some fly like Casper (the founder, 24 Nov)

> they can come out of wall too, if this ghost can fly like casper

1. **Wall emergence.** Ghosts phase OUT of walls at any height: a dark seam or ripple blooms on
   the wall face, the ghost pushes through (shoulders first, the classic), peels off and drops
   or drifts away. Wall spawns become a first-class spawn mode alongside far-approach, edges,
   cracks and risers — a room with four walls is four haunted surfaces. Log the surface and
   height of each wall emergence.
2. **Flyers (Casper locomotion).** A subset of the bestiary FLIES — the creatures whose
   movement fields say float/drift/hover (Opus picks from `design/bestiary.md`: The
   Dismembered's loose parts, the Banshee types, the Grand Dead drifters — ~15%). Flyers
   materialize in mid-air or emerge from walls, hover with a slow bob and drift (no walk
   cycle, no legs-on-ground), and approach the player by air — passing OVER furniture, level
   with the player's face at bite height. They die to every verb: slap them out of the air,
   catch them mid-drift, bubble them, throw things at them. The witch's broom flight (32) is
   separate — she rides; these drift, Casper-style.

## Speech only on lift (the founder: "only speak when i lift them up from the ground")

The ambient voice murmur is REMOVED. A free ghost is heard only in wordless SFX: the scuff of
its walk, a bow creaking, wet gurgles on death, the bite squeal — no voice, ever.

- **The only ghost that speaks is the one in your hand.** Lifted, it talks — the grumble
  bubbles and the voice together. Dropped, it falls silent mid-word.
- This reserves speech for the sacred moment and sets up brief 28's conversation (the lift is
  when the mic opens and it argues with you).
- Exceptions that stay non-verbal events: the witch's cackle (a laugh, not speech), the bats'
  squeaks, kill/bite/SFX. The founder's rule is about SPEAKING.
- The 1-3 s ambient voice pacing from 36 comes out; keep the event SFX mix loud enough to keep
  the room alive without a single spoken word.

## Order of operations

Anchor audit (33) FIRST — correct feet are what the founder's grasp depends on, and the
witch/pumpkin/smug work must not be built on a bad anchor. Then the smug rule + tactile squash
(29), then the witch and pumpkin (32). Build once at the end unless you need a compile check
mid-way; keep the single final install.

## The one-hand squish works (the founder: "i squish them in one hand... nothing happen")

Brief 35's safety gate made the squish fist-only behind a fast-closing-rate test — and the
founder's deliberate one-hand squeeze now does nothing. Fix it with RATE gating, not state
gating, so slow drifts stay safe but deliberate squeezes always pop:

- **A fist closing around a held ghost squishes at ANY speed** — closing the whole hand around
  it is unambiguous intent; drop the 0.25 s rate requirement from the fist path.
- **A pinch-squeeze squishes when it closes fast and deep:** ≥40% of the hold's own baseline
  gap closed within ≤0.4 s, landing near full contact. The 60 s hold test's slow drift
  (2.1 cm → 0.2 cm over a minute) is a rate an order of magnitude slower — it stays safe.
- Log every squish trigger (baseline, closure rate, path) and keep the hold telemetry — the
  founder's real grip data from their next session tunes the final numbers.
- Acceptance: a synthetic hold squeezes at deliberate speed and pops; the same hold drifting
  for 60 s lives. Both proven off-head before install.

## The far approach, the archers, and the clean room (the founder, 24 Nov)

> they should be in front of the users, they should approach from a far. will arrow they can
> throw at the user (some of them). Also, the player is seeing a fainted globe that should not
> be part of the virtual reality mixed.

1. **Approach from the far.** The primary spawn mode becomes the far approach: ghosts appear at
   room depth — the far side of the scanned room, inside the player's gaze cone (~75°) so they
   enter view ahead — and walk the whole room to reach you. The approach IS the spectacle:
   small figures coming from across the room, one after another, wave-shaped. Edge spawns,
   corner cracks, risers and furniture perches stay as the secondary ~30%. Lures stay close.
   Log the spawn distance distribution; screenshot a wave approaching from depth.
2. **Archers (some of them throw arrows at the user).** ~1 in 8 wave ghosts is an archer —
   pick from the bestiary's weapon-capable designs (Deserter Dunn, Hangman Horace, the hunter
   archetypes; your call from `design/bestiary.md`). The archer stops at range (room-depth),
   draws, and fires a visible thin arrow at the head in a slight arc. An arrow hit costs a
   gulp of blood (brief 37's pipe). Arrows can be **slapped out of the air or caught
   mid-flight** (catch = a held arrow prop that can be thrown back for double damage). The
   archer re-positions between shots; it dies to every verb like any ghost. A drawn bow
   telegraphs the shot (creak sound, lean-back pose) so the player can react.
3. **The faint globe must go.** The founder sees a faint sphere in the play space that is not a
   ghost, prop, or HUD. Audit EVERY always-on renderer: scene-mesh debug visualizers (the MR
   template's mesh visualizer is the prime suspect — colliders must be renderless), gaze
   markers, spawn indicators, showcase markers, aura meshes, the cog, the vignette. Rule: at
   rest, the only things visible in the room are ghosts, props, and the HUD. Screenshot an
   empty room proving it: passthrough, ghosts, props — nothing else.

## The climb craft study (the founder: "note they have to climb sometimes")

The founder points at
`C:\Users\leyen\Downloads\Ultimate Animated Character Pack - Nov 2019-20261123T064916Z-1-001`
as the reference for how bodies climb and move. Read its `License.txt` first: it is an Asset
Store pack — study-only, the same doctrine as the Quaternius CC0 craft study. **No pack files
ever enter the repo.** Read the FBX clips (climb, hang, ledge-up, climb-down) in Blender and
extract the craft principles — hand-over-hand reach-pull rhythm, weight shift per grab, hips
staying close to the wall, head tracking the route, the pause-feel for a foothold. Then
implement that timing and pose language in the procedural WalkRig climb (the scramble in Ghost's
climb state): the climb must read as a body hauling itself up, not a mesh sliding up a wall.
Record the study in `design/creature-craft-study.md` alongside the CC0 study and in
THIRD_PARTY_NOTICES.

One turn, three briefs, one install, one report. Then stop — the chain is complete and the
founder tests everything.
