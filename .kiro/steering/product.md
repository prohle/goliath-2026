# Product steering — GOLIATH

> **Read `.kiro/steering/goal.md` FIRST — it is the founder's binding goal for every turn:
> ship by 2 Dec 2026, passing the founder's checklist, in batches with proof.**

> Kiroween 2026, category **Frankenstein**. Chosen over Costume Contest on 2026-11-22: the entry's
> true story is a chimera - haiku wrote the ghosts' souls, Opus their bodies, Blender sculpted them,
> WebAudio their moans, the browser's speech their arguing, the Quest 3 the player's finger - and
> (brief 28, founder 2026-11-23) a local LLM carries their souls: the ghost you hold hears you, thinks
> and argues back, entirely on the headset.

## What this is

You are the giant. Endless ghost armies crawl out of your real room (and up through its floor) and
march on you. You pick them up and kill them with your hands. The chimera is the entry: many models,
many engines, one ghost. Two artifacts:

- **Quest 3 (the truth):** MR passthrough, hand tracking, no controllers. All new work is here.
  Demoed by in-game recordings. Must hold a real 90 Hz with a full wave alive (measured, logged).
- **Web (the door):** three.js, mouse/touch flick. **Frozen** (founder, 2026-11-22): no further web
  work; it stays the playable URL at its current state and keeps its own older rules.

## The pitch

> Your room is under siege by the ghost army of the dead — and you are the giant. Grab one.

## What it must never do

- **Never ship a dead end.** The web build must be playable in one click, no install, no tutorial.
- **Every one of the 100 is an individually designed creature** - the bestiary comes first: each has
  its own appearance, its own colours, its own movement, its own gross detail. No two may share a
  design. The bestiary is the spec; the build implements it, never the reverse.
- **Gross beats cute.** Blood, exposed bone, wounds, decay - gothic and alive. The comedy stays in
  the grumbles and the deaths, not in the design.
- **A grab never kills** (founder, brief 26). Pinch, hold, carry and a plain release are harmless.
  On the Quest, ghosts die only by: **throw** (released fast: 1 damage on landing), **squash** (an
  open hand pushed down onto it), **squish** (crushed in the hand that holds it), **pull-apart** (two
  hands hold it and tear), the **fist smash** (a fist pounded on the ground, radius, 3 s cooldown),
  and, from brief 27, the trap and the burial (brief 44: the grave is a swirling black hole on the floor; a
  ghost dropped onto the rendered disc spirals in and dies). **The bare air flick is not a kill** - it draws a
  trail, nothing more. No other way to kill.
- **Ghosts are individuals.** Each comes from its own corner of the room (never the same edge twice
  in a row), some rise out of the floor through a dirt mound, each hesitates on its own clock, and
  every free ghost watches the player's eyes (look down at the floor: the ghost there looks up).
- **Arriving is an attack, never a death.** A ghost that reaches the player lands its attack and hops
  back. Brief 44 (founder, 25 Nov): no lives, no game over, no restart, no vignette: an endless toy.
- **The Combat Director (brief 44, the founder's spec).** Exactly 4 ghosts alive at a time (a spawn only
  replaces a kill). One attack token (`availableTokens = 1`, two in the Climax): token-less ghosts stalk
  at about 4 m and never charge. Spawns tear in (1.5 s) 5-9 m out, never under 2.5 m, inside the 180 deg
  in front of the headset until the pacing feels good. Nothing blocks the view; no glass crawl.
- **Three repel items, no more:** garlic, cross, grave - each an AoE knockback with its own cooldown,
  dropped at the cursor. They push, they never kill.
- **Ghosts argue when lifted.** On the web: a frozen haiku corpus through the browser's speech
  synthesis. **On the Quest (brief 28): the ghost argues with you, and the AI is inside the game** -
  speech to text (whisper.cpp tiny.en), a small local LLM in the creature's own persona (llama.cpp,
  Qwen2.5 Instruct; the bestiary record, three corpus lines and the real room's furniture make the
  prompt), text to speech (piper via sherpa-onnx, one voice per creature at its own pitch). No network,
  no API keys, no cloud, no first-run download: the models ship in the APK. The mic is one input, never
  the gate: shouts, rants, silence, shaking, turning it over and squeezing all get answers, short
  shouts get instant corpus replies, and a squish mid-word is the rudest interruption. Mic denied: the
  game runs without arguing. Replies are 1-2 sentences.
- **Never build menus, levels or story.** No start button: the first grab starts. Endless waves,
  one score. The one allowed control is **the gear**: an in-world cog (brief 44: world-anchored
  low-left in front of the player, no longer on the wrist), pinch it for two sliders (ghost size 5-45 cm, default 11 cm; attack speed 0-2x). No screens, no overlays.
- **Never let a kill feel weak.** A kill squashes, shakes, thuds, and scores within 50 ms of the
  gesture. If juice is missing, the game is not done.
- **Never claim the web build is the MR build.** The video shows the Quest footage; the URL is labelled
  as the playable equivalent.
- **No third-party assets without a redistribution-compatible licence recorded in THIRD_PARTY_NOTICES.**

## Voice

One sentence of setup, then noise: "Grab one." No lore text on screen beyond the score and the wave. Ghosts are 11 cm by default and held near the face: every
detail must read at 30-40 cm.
