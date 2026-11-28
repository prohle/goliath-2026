# Brief 58 — THE FINAL SPEC (consolidated; everything from the founder's last sessions in ONE dispatch)

**claude-opus-5.5.** The founder's rule: no more round trips — everything remaining lands in
this one pass. Runs after brief 57 reports. Absorb whatever 57's report leaves open,
PLUS:

## 1. Orientation pinning (the founder, 27 Nov, verbatim)

> regardless of user put headset on or off, their view is pinned and orientation is always
> forward. right now after the user take it off, it turns and user is no longer part of the
> main direction movement and view

- The game's reference forward (HUD placement, the Director's front arc, spawn sectors, the
  objective UI, the troop's approach lane) derives from the TRACKING SPACE orientation — the
  stable system frame — NEVER from the raw head pose. Taking the headset off and it turning
  must not rotate the game's forward.
- On re-don (proximity on), if the system recentered, follow the recenter event and re-derive
  forward; if it did not, the frame is unchanged. Either way the wearer is always facing the
  game's "main direction" the moment the headset is on. Log every recenter/derivation
  (`[GOLIATH recenter]`).

**The fixed spatial layout (the founder's spec, verbatim: "the gear and all related items
should always anchor to the left of the person, cross on the right, and onion on the left,
the blackhole should be on the right of the player within arm length reach, all the time,
regardless so the view is not distorted when they take off the headset, do not change
spatial"):**
- **LEFT of the player:** the gear and all related items (the menu, the sliders) AND the
  garlic ("onion") rack.
- **RIGHT of the player:** the cross rack AND the black hole — always within arm's reach.
- Every anchor is fixed in the tracking-space frame (the recenter system above): taking the
  headset off, turning it, re-donning — nothing moves. Spatial layout never changes during
  play. The player can still relocate items BY HAND (the movable rule), but nothing drifts on
  its own, ever.

## 2. Whatever 57 leaves open

When 57's report lands, any unfinished item from its scope becomes this brief's item 2 —
expected candidates from the founder's evidence: the −inf silent-mix bus, the VAD phrase
gate (mic hears −58.9 dBFS but closes 0 phrases), the boot sting, the music bed, the volume
sliders, flick damage, the bubble 20/20, mode pinning, the remaining-count + telegraphs, the
Director summoning the troop. Fix each with 57's own evidence, not new guesses.

## 3. The founder's queued reports (if not already in 57's shipped work)

- Ward contact effects must visibly fire (garlic touch = flee + wisps; cross touch = banish).
- One pinch = one ghost; a handful only from a deliberate level palm-scoop through a cluster.
- Smug-ghost ungraspability must READ (louder shimmer + a taunt on a failed grab) so it never
  feels like a grab bug.
- The intro's stray floor black hole sits low in view (56's note) — move it out of the
  establishing shots.
- **Several odd-bodied creatures cannot be grasped (the founder: "there are a few of thems i
  cant grasp" — first named: the headless one, 033 Headless Hendrick):** headless, limbless,
  flat and mound-shaped bodies break every grasp path that assumes head-to-ankle proportions.
  Audit ALL of them against the RENDERER'S ACTUAL BOUNDS (36's rule, evidently not applied
  everywhere): the DistanceTo axis, the magnet assist target, the visual-bounds capture.
  Regression-test with the five oddest body shapes in the bestiary (headless, torso-only, the
  flat specimen, the ash pile, the wide mound) — 20/20 synthetic captures on EACH, and the
  founder's next session grabs every one first-try.
- **The conversation still does not respond in real time (the founder: "still i can't talk to
  them at all... they dont respond in real time"):** this is section 2's VAD gate + mix bus
  work — the loop must visibly close on the founder's device: their speech at −60 dBFS
  closes phrases, whisper transcribes, the reply streams to the bubble AND speaks. If the
  on-device gates cannot be made to close reliably, implement and report the tier-3 fallback
  (28's spec: whisper+llama+kokoro on the PC over local Wi-Fi — still no cloud; the founder
  signs off) BEFORE the film date so the argument beat is guaranteed on camera.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the recenter log, the re-derived-forward proof (a screenshot after a
take-off/turn/don cycle showing the HUD and objective correctly forward), and item-by-item
closure of section 2/3 with 57's evidence. One brief per turn — then the build FREEZES for
the film, permanently.
