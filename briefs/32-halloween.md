# Brief 32 — the Halloween pass: the witch on her broom, the jack-o'-lantern

**claude-opus-5.5.** The founder, 23 Nov 2026, verbatim:

> dont forget the pumkin and the flying witches on brooms.

This is a Kiroween entry; it gets its mascots. TWO new creatures, built like the rest —
procedural in headless Blender, vertex colours, in the bestiary, full kill-verb compatibility.
Runs after brief 29. Scope is hard-capped: ONE witch design, ONE pumpkin design (a second and
third pumpkin variant from the same script is fine if nearly free). No other new creatures.

## 1. The witch (flying, on her broom)

- **Build (blender/, the parts library way):** a hunched cloaked figure riding a broomstick —
  cone cloak, pointed hat, hooked nose, wisps of hair, hands forward on the stick, the broom's
  bristles ragged. All lathes/solids from the existing parts philosophy, ~15-20k tris, vertex
  colours (black-green cloak, grey-green skin, the hat black). She reads at a glance at 11 cm
  and at 45 cm via the gear.
- **Flight (new locomotion class — keep it simple, no pathfinding):** cruise at 1.4-1.8 m,
  great sweeping arcs across the room, banking on turns; a **swoop attack** — she dives at the
  player's head, the attack lands as a hit (life cost + a cackle-shriek in her voice), then she
  peels off low over the furniture and climbs. She never walks.
- **Spawn:** rare — roughly one witch every 2-3 waves. A **coven fly-by** event: rarely (say
  once per game), THREE witches cross the room in formation, cackling — pure video gold, nearly
  free once flight exists.
- **Voice (brief 27's table):** a shrieking cackle; brief 28 gives her the sharpest tongue of
  the bestiary (she mocks you).
- **Kill verbs, all of them:** grab her mid-flight (the magnetic assist aims at her body),
  squish her, squash her when she swoops low, throw her, trap her in the bubble mid-air (a witch
  tumbling inside a bubble is the screenshot), roast her if smug (she is often smug — brief 29).
  On death the broom clatters to the floor as a short-lived physical prop.
- **Wards:** garlic and cross repel her hard — she veers off her swoop, shrieking.

## 2. The jack-o'-lantern (the pumpkin)

- **Build:** a ridged squat sphere, deeply carved triangle eyes and a jagged grin, inner glow
  through the carvings (the eye/glow slot), stubby stem. Vertex colours: deep orange skin,
  candle-yellow glow.
- **Behaviour:** hops — floor and furniture tops (brief 31's furniture spawns), a wobbling
  candle-lit bounce, hollow rattle voice. It is a creature, not a decoration: it watches you
  (gaze through the carved eyes — creepy).
- **Kill verbs:** squash it — pumpkin GUTS: the gross payload (brief 27) in pumpkin colours —
  orange stringy goo and seeds burst out, and the candle's flame-wisp escapes upward (a small
  orange particle soul rising out of the wreckage — the best death in the game). Throw it — it
  rolls and wobbles like a bowling pumpkin. Bubble it, bury it, squish it.
- **Spawn:** a modest floor hopper share (~5%), sometimes in small clusters of 2-3 near
  furniture.

## 3. The bat flocks (the founder: "sometimes we should have bats flying by")

- **Ambient fauna, not enemies:** every 1-3 minutes, a flock of 5-9 bats streams across the
  room between two random wall-high points, wings flapping in a two-beat cycle, a flutter of
  high squeaks in the voice layer. They bank around real furniture (the scene mesh) and are
  gone in ~4 seconds. Procedural build: a tiny body + two membrane wings, flat-shaded,
  ~300 tris each; one shared mesh, per-bat phase offsets.
- **They can be swatted for fun:** a slap or clap that intersects a bat bursts it into a small
  puff of feathers-and-squeak (+2 score, counts toward style combos). No other interaction:
  they cannot be grabbed, trapped or brewed at.
- **One set-piece flock** (brief 37's rhythm): rarely (~once per session), a big flock of 20+
  streams through in a wave, squeaking — the room goes quiet for it.

## Integration checklist

- Bestiary entries + `data/bestiary.json` records (excuses/call-outs too, brief 29: the witch's
  excuse is the lie about her coven; the pumpkin's is that it is "just a vegetable").
- Spawn rules, gaze, voices, the LLM personas, smug rolls, the wards, the gear size — all the
  systems treat both like any other creature. No special cases beyond flight itself.
- `[GOLIATH witch]` and `[GOLIATH pumpkin]` log lines (spawn, swoop, cackle, kill).
- Screenshot proof on device: a witch mid-air in the room, a pumpkin on a table, both in the
  report (the brief 30 metacam rule).

## Out of scope

**The founder keeps the headset quiet (hard rule):** after every on-device verification — every
soak, every screenshot, every launch — force-stop the app (`am force-stop
com.intentionalstudio.goliath`) and restore the proximity sensor before you finish. Never leave
a soak running unattended; the founder hears its pops from across the room.

No other creatures. No pumpkin carving minigame. No witch dialogue trees (brief 28's LLM handles
her tongue). One brief per turn — build, prove with screenshots + logs, report, stop.
