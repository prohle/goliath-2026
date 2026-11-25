# Brief 40 — the hands are always right: the lenient grasp; nobody lives under the floor; pause off-head; the glass peel

**claude-opus-5.5.** The founder, 25 Nov, verbatim:

> the main problem with this game is that the grasp of the player (perceive the location of the
> ghost is not accurate) we need to be lenient. If the user see a ghost and try to grasp it in
> the right direction and they make a move, ensure put the ghost in their grasp.
> also ensure the ghost at the bottom of the floor to not allowed.

The founder names the grasp THE main problem. Direction + intent must equal capture. Runs after
brief 28 completes.

## 1. The lenient grasp (the founder's rule, absolute)

If the player sees a ghost, reaches toward it, and pinches — **the ghost goes into their
grasp.** No fair attempt ever misses.

- **Reach-intent capture:** track the reach vector (the hand's travel direction); when a pinch
  closes, the candidate is the ghost nearest the RAY from the palm through the pinch point
  (directional), not merely nearest to the fingertips (positional). A ghost grabbed "in the
  right direction" within a generous assist cone (≥30 cm of the ray, wider for slow, careful
  reaches) snaps into the hand.
- **The snap is a promise:** on trigger, the ghost lerps to the grip in ≤120 ms — visibly
  flying into the hand, so the assist reads as magic, not as the player missing. Its position
  becomes the hand's (existing hold logic from there).
- **Tuning, data-first:** the existing pinch logs already record nearest-ghost distance at every
  pinch start; extend them with the ray-hit candidate + its offset, so the founder's next
  session shows exactly which attempts would capture under the new rule. Calibrate the cone so
  100% of their fair attempts capture and log any that still miss with full geometry
  (`[GOLIATH miss]`).
- Keep the existing exact-hit path (inside the grab radius = instant, no lerp needed); the
  lenient path is everything beyond it. The squish/pull-apart/fist logic is untouched — only
  the capture rule changes.
- **Acceptance, in the founder's words:** see a ghost, reach, pinch, and "ensure put the ghost
  in their grasp" — every time. Their next session's log shows zero unfilled fair attempts.
- **Full arm reach — FLOOR GHOSTS ONLY (the founder: "the requirement is that they have reach
  all they can (full arm reach)... this rule only applied to the monsters/ghosts on the
  floor").** Every ghost ON THE FLOOR a player must physically interact with — grasp, slap,
  squash, palm-stand — ends up inside the player's full-arm-reach envelope (measure from the
  head: ~0.7-0.85 m; retune the floor walkers' standoff `reachM` to the arm, not the old
  ghost-height rule). Floor lures and risers sit inside it; hop-back recoils stay inside it; a
  floor ghost idling outside the envelope walks in until reachable. **Elevated ghosts are
  exempt by design:** wall crawlers, ceiling hangers, furniture perchers, flyers and archers
  live outside arm's reach — the player reaches them with spells, bubbles, throws, arrows
  caught mid-flight, or waits for them to leap/drop into the envelope. Log floor-standoff
  distances at each wave.

## 2. No ghost under the floor

- No ghost's standing/resting position may place its body below the floor plane: clamp every
  position update so feet ≥ floor (walkers, climbers topping out, thrown-ghost landings,
  lure spots, the mob's hop-backs). The founder has twice watched ghosts standing sunk
  beneath the surface — never again.
- Riser emergence stays by design (the below-floor part is clip-hidden inside the mound), but
  the moment its clip phase ends, the feet must be exactly ON the surface — audit the
  transition frame.
- A thrown ghost that lands short of the floor probe (a seam, a mesh hole) clamps to the
  floor Y rather than sinking.
- Log any clamp that fires more than once on the same ghost in 5 s (`[GOLIATH clamp]`) —
  repeated clamping means the anchor still drifts (brief 41's feet-offset audit is next in the
  chain; note it, do not chase it here).

## 3. Pause when the headset comes off

Proximity off → **all monsters freeze** (no march, no climb, no attack, no spawn), audio ducks
to silence, resume exactly on wear. Log pause/resume. The founder found the horde mobbing the
headset's glass wherever it lay — at play, the world waits for the player.

## 4. The glass crawl and the peel

A climber that tops out at head height **climbs onto the headset's front glass**: anchored to
the HMD's tracked pose (the lens-plane frame — exact coordinates), crawling across the field of
view like a bug on the lens. Worn, it blocks part of the view — a jump-scare you counter: pinch
near it and drag to **peel it off the glass** (sticky stretch, tacky sound, it becomes a held
ghost). At pause it freezes mid-crawl; picking the headset up shows it stuck to the lens,
peelable with the free hand. Cap 1-2 concurrent. Log latch/peel (`[GOLIATH glass]`). The
anchor derives from the HMD transform, never a world-space guess.

(The bubble trap is CONFIRMED WORKING by the founder — no changes to it. Add stage logging
only if absent.)

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Soak: 20 synthetic reaches at 8-15 cm offsets in the ghost's direction — all 20 capture; a
floor-clamp audit pass; the pause on proximity; screenshots of a glass crawler and a mid-peel.
One brief per turn — fix, prove, report, stop.
