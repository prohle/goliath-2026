# Product steering — GOLIATH

> Kiroween 2026, category **Costume Contest**. A second entry beside Laundry (Resurrection); the two
> are substantially different, as the rules require.

## What this is

You are the giant. Endless ghost armies crawl out of your real room and march on you. You kill them
by flicking your finger. Two artifacts:

- **Quest 3 (the truth):** MR passthrough, hand tracking, the flick is your actual finger. Demoed by
  in-game recordings.
- **Web (the door):** three.js, same loop, mouse/touch flick. The URL judges play in ten seconds.

## The pitch

> Your room is under siege by the ghost army of the dead — and you are the giant. Flick.

## What it must never do

- **Never ship a dead end.** The web build must be playable in one click, no install, no tutorial.
- **Every enemy is one ability, one look, one funny death, drawn from a fixed parameter space.** The
  roster is a seeded registry of 100 variants (haiku-generated, reproducible); abilities come from a
  fixed pool of eight; HP runs 1-5. A 101st bespoke enemy is a spec error. Projectiles are flickable.
- **Two verbs only:** the flick (1 damage, skill) and the fist smash (instant kill in a radius,
  3 s cooldown, panic). No third verb ever.
- **Never build menus, levels or story.** One start button, endless waves, one score.
- **Never let the flick feel weak.** A kill squashes, shakes, thuds, and scores within 50 ms of the
  flick ending. If juice is missing, the game is not done.
- **Never claim the web build is the MR build.** The video shows the Quest footage; the URL is labelled
  as the playable equivalent.
- **No third-party assets without a redistribution-compatible licence recorded in THIRD_PARTY_NOTICES.**

## Voice

One sentence of setup, then noise: "Flick." No lore text on screen beyond the score and the wave.
