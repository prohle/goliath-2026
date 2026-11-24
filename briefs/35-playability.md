# Brief 35 — playability fixes: kills that land, quality that shows, a room that loads, weapons you can find

**claude-opus-5.5.** The founder tested the 08:15 build (brief 27: voices, bubble, wards, grave,
all of 31 under it) and reports verbatim:

> when i lift them up, the ghost resolution become very low to invisible. None of the ghost is
> of high quality at all. and they are not yet arriving in difficulty level and they dont come
> out from crack or raise up from hole. They should never be transparent. when i slap them with
> both hand, they are not dead, when i slap them down by hand they are not squish dead, and
> also, there still no weapon or choice of how to destroy them (e.g. hole for me to put them
> in, throw, flick them) squash them in my palms.

Their session's logcat rotated away before it could be read — your fresh soaks + logs are the
ground truth. This brief outranks the AI (28) and runs NOW.

## 1. Kills must land (the founder's slaps bounce off)

Brief 31's strike-arc overcorrected: the founder's deliberate slaps don't kill.

- **Downward slap = dead.** Loosen the gate: a palm moving down over ~1.5 m/s THROUGH a ghost's
  body kills it. The 150 ms above-the-crown pre-arc requirement is GONE. What stays safe: the
  reach, the hover, the grab, the carry, the slow pat. Speed + contact = kill; stillness = safe.
- **Two-hand clap kill (new, the founder asked for it): "squash them in my palms."** Both palms
  converge on a ghost from opposite sides within ~1.5× its body radius and close within ~200 ms
  of each other → squashed dead between the hands, with the full juice.
- **Two-hand slap = dead.** Either hand slapping down onto a ghost at slap speed kills it.
- The squish (fist crush on a held ghost) and the throw already work — leave them.
- Refusals stay logged (`[GOLIATH smash]` refuse lines with the measured speed/geometry) so the
  founder's NEXT session tunes any remaining misses from real data.

## 2. Quality that shows (resolution + opacity)

- **Held-close ghosts "resolution very low to invisible":** audit what changes when a ghost is
  within ~30 cm of the eyes — check for foveated-rendering periphery, render-scale resets,
  motion-vector smear on the struggling body, and any material fade. **Kill foveated rendering
  entirely** (`FoveatedRenderingLevel.None`): the GPU is using ~1-3 ms of an 11 ms budget —
  spend it on sharpness; the founder has complained about quality three times now.
- **"They should never be transparent":** the founder STILL sees through them after 31's opaque
  fix. Audit ALL model classes, not just creature glbs: the 9 base bodies, the soldier fallback,
  every slot (body/eye/void/glow) and every queue assignment in `GoliathAssembly` (31 found the
  assembly forcing the transparent queue once — check it did not regress in 27's rebuild, and
  check the eye/glow slots' blend modes don't bleed into body slots).
- Verify on THIS build's launch log that the eye texture scale actually reads 1.25 (2100×2200)
  — print it per launch, not once.
- **Acceptance photos:** a held ghost at 15 cm — sharp, fully opaque, occluding the room behind
  it; a mid-room ghost — same. Use the metacam rule.

## 3. The room must load and show (levels, cracks, holes)

The founder scanned the room last night — yet reports no different-level spawns, no
cracks, no risers. Either the anchors are not loading into the session, or the features are too
subtle at 11 cm.

- **Loud room line every launch:** `[GOLIATH room] anchors N, floor Y, walls N, furniture N,
  source mesh|ring` — first line of every session. If N = 0 after the founder's completed scan,
  THAT is the bug: chase it (scene permission per launch, fetch API vs the Space Setup data,
  profile mismatch) — do not paper over it with the ring fallback.
- **Risers must be unmissable:** the mound bulges with a dirt-burst and a sound; at least 25%
  of spawns in the first three waves rise from the floor so the founder SEES the mechanic
  early. Cracks: risers can also emerge from wall-seam "cracks" (a dark seam decal + the ghost
  pulling itself out) where walls exist.
- **Levels:** with anchors loaded, prove the strata in screenshots: a ghost on the table, one
  on a wall, The Hanged on the ceiling rope, a riser mid-emerge — one image each.
- **Difficulty that's felt:** waves ramp 4%/wave in speed — invisible. Make it visible: wave 1-2
  gentle, then each wave adds noticeably: more climbers, more leapers from furniture, faster
  approach, and from wave 5 the smug share rises (29's rule when it lands). Log the wave's
  actual mix per wave start.

## 4. Weapons you can find (they shipped at 08:15 — the founder found none)

- The wards (garlic, cross) and the grave DID ship (brief 27 verified the grave off-head) — but
  the founder saw no weapon and no choice of destruction. Discoverability is the bug: spawn
  them IN THE FOUNDER'S INITIAL VIEW, softly glowing, and say where they are on the HUD for the
  first 20 seconds ("garlic + cross on the table · the grave is open by the couch"). Loud
  spawn lines (`[GOLIATH ward]`, `[GOLIATH grave]`).
- If the wards/grave failed to spawn in a no-anchor room (they need surfaces), make the
  no-anchor fallback explicit: wards on the floor ring edge, the grave on open floor by
  raycast — they must exist even with no scan.
- The founder's kill menu, stated on the HUD once: **throw · slap down · clap between palms ·
  fist crush · grave · bubble · (squash above)** — every verb present in THIS build, findable
  in one look.

## Verify

Hard rule: the founder keeps the headset quiet — after every on-device verification, force-stop
the app and restore the proximity sensor. The founder may test between builds: if the app is in
live non-soak use, wait — do not force-stop their session.

`powershell.exe -ExecutionPolicy Bypass -File unity/build-and-install.ps1`, then fresh soaks +
screenshots (held-close ghost sharp and opaque; ghost on table/wall/ceiling; riser mid-emerge;
weapons in view) and the `[GOLIATH room]` line in every launch. Report what the founder's four
complaints actually were in your evidence. One brief per turn — then stop; brief 28 (the AI)
follows you.
