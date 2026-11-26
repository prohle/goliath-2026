# Brief 44 — the Combat Director (the founder's verbatim spec) + the accuracy war + feet on ground

**claude-opus-5.5.** The founder ordered this implemented immediately, their words:

> tell kiro that immediately.
> Create a CombatDirector script with availableTokens = 1. Add a Stalking state to your ghost
> AI so ghosts without a token circle at 4 meters instead of charging. Restrict spawns to a
> 180-degree cone in front of the player's headset for now until the pacing feels good.
> right now, the ghost go through my hands, there should be collision control.
> tell opus that all grasp and things are not accurate (for example a hole for me to drop them
> in is not accurately place. i cant touch any menu.
> the ghost have to walk on flat surface, right now they walk in the air, that is wrong.

Runs directly after brief 43 (in flight). The founder's directive is continuous delivery — no
idle gaps after you.

## 1. The CombatDirector (exactly the founder's spec)

- **`CombatDirector.cs`, `availableTokens = 1`** at ship-default. Ghosts may spawn, drift and
  look menacing, but **no ghost enters its lunge/attack/bite/climb-to-bite state without a
  token** — request to the Director, granted or queued.
- **The Stalking state:** token-less ghosts circle the player at ~4 m, slowly orbiting,
  watching (gaze), dripping, muttering — menacing, never charging. On token grant, they close.
  On hit/block/banish/death the token returns; a **1.0 s global cooldown** runs before the
  Director reissues it — never back-to-back hits with no recovery frames.
- **Spawn sectors, relative to the headset's forward gaze at spawn time:**
  - Front arc (−45°..+45°): 50% of spawns — primary pressure.
  - Left/right flanks (±45°..±110°): 40%.
  - Behind (>±110°): max 10%, slow ghosts with LOUD audio cues only, never two at once.
  - **Until the pacing feels good (the founder's restriction): hard-restrict ALL spawns to the
    180° cone in front of the headset** — the behind sector is OFF entirely for now; the flank
    shares shift proportionally. Log every spawn's sector.
- **Wave pacing phases (a state machine, not timers):**
  - **Tease (0-10 s):** one ghost dead ahead, easily banished — hands warmed, tools confirmed.
  - **Crossfire (10-30 s):** 2-3 ghosts across front and flanks; tokens = 1; they take turns
    lunging while the others circle.
  - **Climax (30-50 s):** tokens = 2; an archetype mix (rusher + flanker + caster).
  - **Breather (50-60 s):** zero spawns, the room settles, 10 seconds of quiet before the next
    encounter.
- **Distance bubble + entry animation:** spawns land 5-9 m from the player where the room
  allows (clamp to room depth, never closer than 2.5 m, never in the face); **no ghost ever
  pops into visibility** — every spawn point plays a ~1.5 s tear-in-reality: a dark seam that
  splits and glows, mist curling out, a distinct low sound, THEN the ghost emerges and becomes
  active (anchored to walls/corners/furniture per brief 42's strata — the floor stays lava).

## 2. The accuracy war (everything interactive is exactly where it renders)

The founder's verdict: "all grasp and things are not accurate." This is a layer, not a list —
audit and fix the entire spatial-interaction surface with one doctrine: **what you see is what
you touch.**

- **Hands collide (the founder: "the ghost go through my hands, there should be collision
  control"):** a hand reaching at a ghost meets its bounds — the contact dents (39's system),
  the ghost's body blocks the glove's pixels, a soft squash-boop on first contact. Ghosts no
  longer phase through the hand.
- **The grave hole ("not accurately placed"):** where the hole RENDERS is where the drop
  registers — reconcile the visual pit with the capture volume (the visual bounds ARE the
  physics), same "visual bounds are the truth" rule as brief 36's hit volumes. Same audit for
  the wards and the trap circle's capture volume.
- **Menus are touchable ("i cant touch any menu"):** every UI affordance — the gear cog, its
  sliders, the restart button (43), the scan offer — uses the same generous pinch-capture rule
  as the ghost grasp (the lenient capture cone), with a press flash so the touch reads. If the
  gear needs to relocate away from the spell palms (43's two-hand spells + the wrist cog can
  collide), move the cog to a world-anchored spot in front of the player and say so in the
  log. Test each menu in the soak: a synthetic pinch 2 cm off the control still activates it.

## 3. Feet on ground (the air-walking regression, forbidden)

Brief 42's build has ghosts **walking in the air** — the founder: "that is wrong. where is the
terrain." No ghost's walking gait ever plays without a surface under its feet:

- Every walk/climb/perch state requires a verified surface beneath (scene anchor, depth-mesh
  plane, furniture top, wall, ceiling, or the player capsule). The probe misses → the ghost
  does NOT walk; it floats in the brief 42 flyer class or re-targets to a found surface.
- If the depth-mesh fallback yields no usable planes in a real room, the FLOOR returns as the
  base walking layer (the founder hates floor-only, but air-walking is worse — floor beats
  void; the strata load on top as they become available).
- `[GOLIATH room]` logs the surface budget every launch; a ghost standing on nothing logs
  `[GOLIATH floor] AIR VIOLATION` and self-corrects.

## 5. The founder's rules, 25 Nov evening (verbatim, all binding)

- **Population cap: 4.** "keep it constantly 4 ghosts at any time for now" — exactly 4 live
  ghosts max at every moment; a new spawn only replaces a kill. The phases modulate the MIX
  (archetypes, sectors, aggression), never the count.
- **Nothing blocks the view.** "the ghost should never block the user view they should be
  coming out not randomly stupid" — no ghost spawns, stands, or hovers inside the near-face
  frustum; spawns EMERGE (the 1.5 s tear) at the sector edges. **The glass-crawl-on-lens
  feature is REMOVED** (it existed to block the view — now forbidden).
- **Game over is REMOVED.** "remove the game over features, the onion is doing nothing right
  now" — no lives, no game-over state, no restart flow, no red vignette overlay. Endless toy.
- **The kill verbs, restated as acceptance:** squish, squash, tear apart — one hand or both —
  all land with smart detection. Any failed deliberate kill from the founder's next session
  is a bug with a log line.
- **The glove: white, faint, accurate.** "remove the dark rim... make it very faint nearly
  none existent... replace the dark rim around the hand to be white and it should wrap around
  the hand accurately" — near-invisible body, a very faint WHITE rim, skinned precisely to the
  real hand (the OVRHand skinned mesh IS the wrap).
- **The grave is a black hole.** "the blackhole so i can drop the ghosts it should look like
  a black hold swirling on a flat surface" — replace the dirt-pit: a swirling BLACK HOLE disc
  on a flat surface (dark vortex shader, spiral accretion swirl, event-horizon core); a
  dropped ghost spirals down into it, tumbling smaller until gone.
- **Crawlers must crawl.** "there is no crawling at all, all walking ugly" — audit why the
  crawl gait never fires and fix it; the standard walk gets a gait craft look-over.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action.
Soak evidence: the Director's token log (grants, stalk orbits, the 1 s cooldown), sector
distribution lines, the four phases' timeline, the entry-tear screenshots, the air-violation
count (must be 0), and per-control menu pinch tests. One brief per turn — then stop; brief 41
(the definition renders) follows.
