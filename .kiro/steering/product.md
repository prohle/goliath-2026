# Product steering — GOLIATH

> Kiroween 2026, category **Frankenstein**. Chosen over Costume Contest on 2026-11-22: the entry's
> true story is a chimera - haiku wrote the ghosts' souls, Opus their bodies, Blender sculpted them,
> WebAudio their moans, the browser's speech their arguing, the Quest 3 the player's finger.

## What this is

You are the giant. Endless ghost armies crawl out of your real room and march on you. You kill them
by flicking your finger. The chimera is the entry: many models, many engines, one ghost. Two artifacts:

- **Quest 3 (the truth):** MR passthrough, hand tracking, the flick is your actual finger. Demoed by
  in-game recordings.
- **Web (the door):** three.js, same loop, mouse/touch flick. The URL judges play in ten seconds.

## The pitch

> Your room is under siege by the ghost army of the dead — and you are the giant. Flick.

## What it must never do

- **Never ship a dead end.** The web build must be playable in one click, no install, no tutorial.
- **Every one of the 100 is an individually designed creature** - the bestiary comes first: each has
  its own appearance, its own colours, its own movement, its own gross detail. No two may share a
  design. The bestiary is the spec; the build implements it, never the reverse.
- **Gross beats cute.** Blood, exposed bone, wounds, decay - gothic and alive. The comedy stays in
  the grumbles and the deaths, not in the design.
- **Three verbs only:** the flick (1 damage, fast stroke), the fist smash (instant kill in a radius,
  3 s cooldown), and the lift (a slow drag on a ghost grabs it; it dangles and argues; release drops
  it for 1 damage). No fourth verb ever.
- **Three repel items, no more:** garlic, cross, grave - each an AoE knockback with its own cooldown,
  dropped at the cursor. They push, they never kill.
- **Ghosts argue when lifted.** Their lines are a frozen haiku corpus, spoken through the browser's
  own speech synthesis - no audio files, no licences, no live model in the game.
- **Never build menus, levels or story.** One start button, endless waves, one score.
- **Never let the flick feel weak.** A kill squashes, shakes, thuds, and scores within 50 ms of the
  flick ending. If juice is missing, the game is not done.
- **Never claim the web build is the MR build.** The video shows the Quest footage; the URL is labelled
  as the playable equivalent.
- **No third-party assets without a redistribution-compatible licence recorded in THIRD_PARTY_NOTICES.**

## Voice

One sentence of setup, then noise: "Flick." No lore text on screen beyond the score and the wave.
