# Brief 48 — THE BATCH: everything remaining in one turn (the founder: "we need quality and speed, not one new update request at a time")

**claude-opus-5.5.** The founder's order, 26 Nov, verbatim:

> make the itteration faster, we need quality and speed not one new update request at a time
> when user use the entire hand to slap the ghost, it will be kill too like squashed a
> mosquitoes, also, the ghosts are still coming from the floor

This is ONE turn executing the whole remaining chain — briefs 41, 45 and 47's scopes plus the
founder's latest rules — ONE build, ONE install, ONE report. The founder reviews everything at
once from your report. Runs when brief 46 (stability) reports. Work in this order:

## 0. The founder's latest rules (first, they gate everything)

- **The magnet grasp (absolute):** "as long as user has grasp with all their reach the ghosts
  should be graspable (like magnetized)" — any live, free, graspable ghost within the user's
  FULL ARM REACH that the player pinches toward is CAPTURED, magnetized: it lerps into the
  hand. The reach envelope is the magnet's range. No fair pinch within reach ever misses.
- **The mosquito slap:** "when user use the entire hand to slap the ghost, it will be kill
  too like squashed a mosquitoes" — a full-hand slap at any ghost kills it instantly,
  mosquito-squash style: the palm's sweep through the ghost's visual bounds at any real slap
  speed = dead, with the fattest, most satisfying splat in the juice layer. Deliberate
  slaps never bounce.
- **Held ghosts turn ("turn me over"):** the founder's held ghost begs to be turned over —
  make it possible: the held ghost's orientation FOLLOWS THE HAND'S TWIST — rotate the pinch
  and the ghost rotates with it, dangling however you hold it (upside down, sideways — its
  limp body hangs from the grip, its protests reacting: dangle it and it complains).
- **The grab point is the hang point:** "their appearance is not corresponding to the place i
  grasp" — grab a leg, it dangles BY THE LEG; grab an arm, the arm is the anchor; the head,
  the head. Preserve the local grab offset: the ghost hangs from the exact body part seized,
  its limp weight pivoting from that point (cat-by-the-scruff physics from wherever you took
  it).
- **No jumping at the user, ever:** "they are not allow to jump at the user" — the
  leap/lunge-at-player attacks are REMOVED. Ghosts approach, climb, bite from a climb, and
  swoop past — but nothing ever launches at the player's body or face. Any attack motion
  that jumps toward the user is a bug; log it if any path still does it.
- **Strategic front spawning (26 Nov: "we need strategic in front of user spawning"):** spawns
  are choreographed, not scattered — the Director's tear-entries open in the front arc at
  readable distances with clear approach lanes; each entrance is visible, purposeful, and
  legible (the founder should always see WHERE the next threat comes from and have a beat to
  plan). No random pop-in anywhere.
- **Pickup failures persist (26 Nov: "player should be able to pick them up"):** the founder
  STILL reports failed pickups on their build — the magnet rule above is the final word, and
  the acceptance numbers stay: 20/20 synthetic captures, and the founder's next session logs
  zero unfilled fair pinches. If the on-device result still fails, the failure line's geometry
  goes in the report verbatim.
- **The bubble regression (26 Nov: "the drawing bubble is not working any more"):** the trap
  circle WORKED two builds ago (founder-confirmed) and is broken again — hunt the regression:
  the circle-draw recognition vs the 40/44 grasp changes (the lenient pinch may be eating the
  drawing stroke), the 42 habitat changes, the Director's spawn states. Restore the full
  chain: draw → seal flash → bubble → float → ceiling pop, and lock it with a soak test that
  runs the whole cycle (the bubble test stays in every future soak).
- **The floor rule, restored and enforced:** "the ghosts are still coming from the floor" —
  brief 42's no-floor law keeps leaking (44's own fallback re-floored rooms without
  furniture). In MR: if surfaces (anchors OR depth mesh) read ZERO, ghosts do NOT floor-spawn
  — they pause spawning, the HUD says "no room read — switch to WORLD", and the gear offers
  the ghost world. Root-cause the room read one more time while you are in there (the
  founder's system holds 17 anchors; our fetch reads 0 — name the divergence in one line).
  The authored ghost-world terrain is the guaranteed-quality path; the MR room is the bonus
  when its data finally flows.

## 1. Brief 41's scope — the definition pass (the founder demands world-class)

The Blender bake: ambient-occlusion + cavity shadows into the vertex colours of all 100
creatures and 9 base bodies, the top-light gradient, per-theme material response (Drowned
glisten, Burned matte, Frozen frost), the fresnel-darkened rim, 4× MSAA verified. Ship the
re-rendered contact sheet in your report — the founder reviews it on the PC and their verdict
iterates the bake in the follow-up turn. Do not wait for their verdict to continue the other
work in this batch.

## 2. Brief 45's scope — the ghost world + real hands + the settings panel

The VR mode (haunted cathedral: procedural stone, arches, niches, candles, fog; authored
terrain — no scan ever; the mode switch on the gear), the realistic hand pair skinned 1:1
(OVRSkeleton, opaque in world mode; the gear's hand-render toggle REAL/GHOST/OFF), the
world-anchored push-button gear (movable), the black hole within arm's reach (movable), and
the headset app survey list. NO intro cinematic in this batch (deferred to the end).

**The settings panel (the founder, 26 Nov: "make the settings pushable like a real button so
user can configure: rescan play area, ghost size, how talkative, how fast"):** the gear opens
a panel of REAL PUSH BUTTONS — press-in travel, a click, a press flash — that control:
- **Rescan play area** (a button: runs the Space Setup flow on demand),
- **Ghost size** (the 5-45 cm slider, retained),
- **How talkative** (a slider: ghost speech frequency — from silent (0) through default to
  chatty (max): scales how often held and free ghosts speak, and how eager the AI argues),
- **How fast** (the 0-2× speed slider, retained).
All pushable with a fingertip poke; everything spatially anchored (the founder's earlier
rules); every control logs its change.

**Menu responsiveness + shadow touch (the founder, 26 Nov: "the menu is not responding, give
a shadow touch so the user knows they are already touching the menu, and currently the menu
is not responsive"):** every menu control gets (a) hover feedback — a fingertip shadow/ring
darkening on the control the instant the finger is over it, so contact is always visible
before the press; (b) a press-in travel + click + flash on push; (c) the generous
capture rule — a poke within a button's visual bounds plus 2 cm always registers. Menu
unresponsiveness is a ship-blocker: a synthetic soak presses every control 20/20, and the
founder's next session can't be the first real test.

## 3. Brief 37's spells — pulled into the batch (the founder: "there are still now power
when i up my hand on both side")

The two-hand spells, the founder's spec verbatim:

- **RIGHT palm-up open → the TORNADO.** A twister spawns above the right palm and GROWS with
  hold time (cap ~8 s: from a curl of wind to a proper narrow funnel, dust and motes
  spiralling). Hold steady to charge; tilt or close the hand to cancel safely. **Release:
  the tornado launches in the facing direction**, travels the room, and VACUUMS — every
  ghost near its path is pulled in and squished (one burst pop per cluster caught),
  dissipating at the far wall or after ~5 s.
- **LEFT palm-up open → the GALAXY.** A spiral galaxy swirls above the left palm —
  star-speckled disc, slowly turning. Closing the hand and flinging throws it: **on impact
  it blooms into a ~20-inch (50 cm) sphere of destruction** — a wave of violet galactic
  light, every ghost it touches dies. Cooldown ~8 s.
- Both: the trap-circle's magic language (pale-gold arcane + starlight); the gear's buttons
  keep priority near their panel; kills score style points; both break smugness and knock
  the witch off her broom. The settings panel's sliders do not trigger them (palm-up open
  with fingers spread and still, held ~0.5 s, distinguishes a spell from a menu press).
- Log charge/launch/impact (`[GOLIATH tornado]`, `[GOLIATH galaxy]`) with kill counts; the
  acceptance is a synthetic soak showing both spells' full cycles and the founder's first
  try working.

## 4. Brief 47's scope — the polish layer (what fits in this turn)

Effects pass on: the tear entries, black-hole swirl, kill juice (goo/bones/flame-soul), the
bubble glass, the spells' richness, HUD typography and pops, world-mode lighting drama (fog
shafts, candle flicker, rim contrast). Skip the backstory (it stays last — the next turn after
the founder's batch verdict).

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action of the whole
batch. 15-minute stability soak (46's standard: gpu never 0, fps ≥ 85) with the full feature
set live, screenshots of the polished effects on device, the contact sheet path, the ghost
world screenshots, the hands, and the magnet-slap/magnet-grasp soak counts (20/20 synthetic
captures, 20/20 slap kills). One brief per turn — this is the big one; report everything.
