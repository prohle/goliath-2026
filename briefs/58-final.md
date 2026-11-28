# Brief 58 — THE FINAL SPEC v2: the dead-black boot FIRST; hand-level anchors; everything else

**claude-opus-5.5.** Re-aimed mid-project by the runner. The previous 58 dispatch was halted;
this replaces it. Priority order is absolute — the credits and the ship date (2 Dec internal)
leave room for ONE working build. Fix in this order and STOP when the budget's edge nears:
P0 → the layout → the conversation → close out with evidence.

## P0. THE DEAD-BLACK BOOT (fix FIRST; nothing else matters on a black screen)

The currently-installed build (57's) boots into the silent dead state again, the same one
brief 54 cured once: **zero Unity log lines from the running process** (no boot sequence, no
`[GOLIATH]` anything) and **both eyes render absolute 0/255 black** — measured from a metacam
capture, not assumed. The founder's session: "it is pitch black."

- Whatever 57 introduced that resurrected the silent death — find it by bisecting 57's
  changes (the boot sting, GoliathMusic, the mode-save path, the HUD rework are the new
  suspects; 54's root-cause notes are in its report) — and fix it.
- **The loud-boot invariant holds forever:** the engine logs its boot within seconds, the
  HUD/objective line appears, and the scene renders in BOTH modes. Boot with the saved
  ghost-world mode (the cathedral path) AND the room mode — both must come up visible.
- **Your verification is mandatory and untrusted until photographed:** before you install,
  capture metacam screenshots of BOTH modes' boots yourself, pull them, and open them —
  confirm pixels, not logs. The founder tests nothing until the runner has seen the same.

## 1. Hand-level anchors (the founder, verbatim: "the blackhole and garlic and cross should
be within reach hand level, right now, they are on the floor")

- **LEFT, at hand height:** the gear and all its items, AND the garlic rack.
- **RIGHT, at hand height:** the cross rack AND the black hole.
- All within arm's reach, all pinned to the tracking-space frame (the orientation-pinning
  spec below): headset off, turned, re-donned — nothing moves. The player may still relocate
  items BY HAND. Nothing spawns on the floor, ever again.

## 2. Orientation pinning

The game's reference forward (HUD, Director front arc, spawn sectors, troop lane) derives
from the tracking-space frame — never the raw head pose; recenter events re-derive it on
re-don. `[GOLIATH recenter]` logs every derivation. No take-off/don cycle ever rotates the
game around the player.

## 3. The conversation must respond in real time (the founder: "it does not speak, none of
them does... they dont respond in real time")

The stack is proven loaded on-device (57's logs: Qwen loaded, mic open and hearing at
−58.9 dBFS, whisper + kokoro armed, 0 conversations closed). Open the two gates:

- **The VAD gate:** normal speech at −60 dBFS must close phrases — loosen the energy
  threshold/duration until the founder's voice transcribes (prove with a played-recording
  soak: phrases close 10/10).
- **The −inf silent mix:** the probe read digital silence while frames flowed — find the dead
  bus (57's audio-health lines are the evidence trail) and repair the chain: sting → music →
  SFX → voices all audible at sane levels (the sting was slightly hot — tame it).
- **Film insurance:** if the on-device gates cannot be made to close reliably, implement
  brief 28's tier-3 (whisper+llama+kokoro on the PC over local Wi-Fi — still no cloud) and
  SAY SO in the report; the runner updates the Devpost wording to "fully local." The
  argument beat is guaranteed on camera either way.

## 4. The close-out list (fix only what the budget allows after P0–3)

- Odd-bodied grasps (Hendrick et al.): every grasp path against the renderer's real bounds;
  20/20 on the five oddest shapes.
- One pinch = one ghost; handfuls only from a deliberate palm-scoop.
- Ward contact effects visibly fire (garlic = flee + wisps; cross = banish); smug
  ungraspability reads as design (shimmer + taunt).
- Flick = damage + stagger, never a no-op (57 scope, verify).
- The bubble draw 20/20; the troop guaranteed (57's forced-return, verify).
- The intro's stray floor black hole out of the establishing shots.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action — and only after YOUR OWN
pulled-and-opened screenshots show both modes rendering.
Deliverables: the two boot screenshots (opened, confirmed), the loud-boot log, the layout
photo (hand-level anchors in view), the VAD soak 10/10, the conversation loop WAV, and the
close-out list's statuses. One brief per turn — then the project FREEZES: what ships is what
films.
