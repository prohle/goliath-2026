# Brief 57 — THE FREEZE PASS: sound that survives contact with the founder's headset; the flick hurts; the bubble always draws

**claude-opus-5.5.** The founder's freeze-candidate verdict, verbatim:

> 1. No sound, no background music, no background music configuration (loudness)
> 2. ghost does not talk, when i flick them with any finger, they dont get hurt or disappear,
> sometime bubble drawing does not work

The last dispatch before the film. Four fixes. Nothing else.

## 1. Sound, root-caused ON THE FOUNDER'S DEVICE for good

The pattern: every agent WAV proves the game renders audio; the founder's headset hears
NOTHING, on every build. Attack both ends:

- **The boot sting:** the moment the intro begins, play a loud, unmissable sting (a deep bell
  toll) — if the founder still hears nothing at intro start, the failure is the DEVICE's
  output/routing, not our mix, and we treat it as such (the report must say so explicitly and
  list the Quest-side checks: system volume in the universal menu, the audio output device).
- **The audio-health line:** every 10 s, `[GOLIATH audio] master X, music Y, voices Z,
  active N, route <device>` — one log line that says whether the game thinks it is making
  sound.
- **Volume configuration (the founder's ask):** the settings menu gains a VOLUME section —
  MASTER, MUSIC, VOICES sliders (pinch-drag, world-anchored, readable) — and the game's master
  respects the Quest's system volume (never overrides it).
- **Background music (the founder's ask):** a low procedural horror bed — wind, a distant
  drone, sparse chimes — distinct per mode (cathedral vs room), mixed under the voices, tied
  to the MUSIC slider. The room should never be acoustically dead.
- **The voices ride the fix:** once output is proven (boot sting audible), the conversation
  flow (ear → brain → voice) gets re-proven end-to-end with the WAV evidence.

## 2. The flick hurts (the founder: "they dont get hurt or disappear")

The finger flick is back as a DAMAGE verb: a single-finger flick on any ghost = 1 damage +
a knockback stagger (it reels, flashes, grumbles angrily) — visibly hurt, every single time.
It does not instant-kill (the deliberate verbs keep that) but it NEVER no-ops. A flick on a
1-hp ghost may well finish it — the founder's call is honored either way.

## 3. The bubble always draws (the founder: "sometime bubble drawing does not work")

The stroke recognizer intermittently loses to the lenient grasp (mid-circle, a "pinch" eats
the draw). Fix the priority properly: while a deliberate slow circle is in progress (the
stroke is curved, slow, closing), the grab is suppressed until the stroke closes or fails;
conversely a fast pinch never becomes a draw. 20 synthetic circles: 20/20 seals.

## 4. Mode pinning (the founder: "do not transition to real world unless it is set so")

The game stays in whatever mode it is in — ghost world or real room — until the player changes
it explicitly from the menu. NO automatic transitions to the real world, ever. The mode is a
setting; log every change.

## 5. The player knows how many are left and what to expect

- **The remaining count, always:** the objective line shows the live count — "ERADICATE THE
  DEAD — 7 remain" — updating on every kill. (The founder reports not knowing how many are
  left: if the counter isn't on screen, that is the bug; if it is, it isn't being seen —
  make it prominent and legible.)
- **What to expect, telegraphed:** when the Director chooses the next scene, a short line
  announces it 2-3 seconds before it arrives — "A troop marches from the nave" · "They swarm
  the walls" · "The Baron stirs." The player always has a beat to plan movement: threat,
  direction, and scale readable before contact.

## 6. The LLM Director must actually summon the troop (the founder: "the llm does not bring
about any troup")

The founder played a full session and NO TROOP EVER CAME — the marquee spectacle never fired.
Pull the `[GOLIATH director]` lines from their session log: is the LLM choosing, and what
does it choose? Fix the chain: the palette's troop option must be reachable and weighted to
appear (the troop is the showpiece — in the first two Director cycles of any session it
should be a strong candidate), the choice must execute, and the troop must march into view.
Acceptance: a soak where the Director's logged choices include the troop and the troop
renders, plus the founder's next session containing at least one troop.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the boot sting (its presence in the WAV), the audio-health lines, the three
volume sliders on device, the music bed audible in both modes, the flick-damage log 10/10,
and the bubble 20/20. One brief per turn — then the build FREEZES and we film, whatever
remains goes in the known-issues note.
