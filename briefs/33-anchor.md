# Brief 33 — the anchor audit: ghosts stand ON the surface, not beneath it

**claude-opus-5.5.** The founder, playing the brief 30 build, verbatim:

> it apopear that the ghost is not stand on top of the current mixed reality surface but beneath
> it. so my grasp is not accurate because it does not sand and work on the terrain understood by
> player. this height from the flat surface has to be taken into account.

The founder aims their pinch where the ghost SHOULD be standing (on the surface, as their eyes
understand the terrain) — but the ghost renders sunk below the surface, so the pinch lands
above the body axis, outside the grab radius, and misses. Visual position, logical anchor, and
the player's terrain understanding must all be the same point. This brief runs right after 31
(if 31's own furniture screenshots did not already fix it) and is small and absolute.

## The audit

1. **Where is the mesh origin?** Every creature glb and base body must anchor FEET-FIRST: the
   model's origin at the soles of the feet, so that spawning at the surface point puts the feet
   exactly ON the plane. Audit the 100 creature glbs and 9 base bodies: compute each mesh's
   bounds minimum Y at load; anything whose bounds start below its origin is sunk at spawn.
   Either fix the export (blender/, feet at origin, re-export) or apply a per-model feet offset
   at load (bounds.min.y — cheap, uniform, no re-export needed). Log the offset per model once.
2. **What does the app believe the floor is?** Log FloorY (the scene floor plane Y) next to the
   tracking-space floor (0) at startup, and the spawn Y of the first three ghosts. If the scene
   floor reads above or below the passthrough floor the founder sees, every ghost stands in the
   wrong place — reconcile the two and log which one won.
3. **The riser clip plane** (`_ClipY`): confirm it only clips during burrow states (Ghost.cs
   Repaint default −1000), never for a walking ghost. A stuck clip line above the feet would
   look exactly like the founder's report: a ghost standing with its legs missing beneath the
   surface plane.
4. **The walk rig**: WalkLegs' IK plants feet at ground height — verify the rig's ground offset
   matches the anchor fix (a fixed rig with a shifted anchor double-sinks the feet).

## Acceptance (photographic, the brief 30 metacam rule)

- A screenshot of a ghost standing on a TABLE TOP: the soles of its feet visibly resting ON the
  surface line, its body fully above the plane — not sunk, not floating.
- The same for the floor and one wall climber (feet on the face plane).
- The per-model feet-offset table in the report (or "all anchors correct, no offsets needed").
- One `[GOLIATH anchor]` log line at spawn: model, feet offset, FloorY vs tracking floor,
  spawn Y.

The founder's grasp accuracy is the acceptance: their end-of-chain session's `[GOLIATH grab]`
lines should show pinch points landing within a couple of centimetres of grabbed ghosts' axes —
aim where it stands, and it stands on the terrain.

**The founder keeps the headset quiet (hard rule):** after every on-device verification — every
soak, every screenshot, every launch — force-stop the app (`am force-stop
com.intentionalstudio.goliath`) and restore the proximity sensor before you finish. Never leave
a soak running unattended; the founder hears its pops from across the room.

One brief per turn — fix, prove, report, stop.
