# Requirements — GOLIATH

## R1 — The loop

The player stands still. Ghost soldiers spawn in waves, march toward the player, and die to a flick.
There is no movement, no aim button, no reload. One verb.

## R2 — The flick

- A flick is a fast, short stroke (mouse, touch, or the tracked finger).
- A flick kills every ghost inside its swept arc, within 50 ms of the stroke ending.
- A ghost that reaches the player costs one life of three, with a red flash and a bass hit.
- The kill must feel physical: squash-and-stretch death, particles, a small screen shake, a thud, and
  the score pop. Juice is a requirement, not polish.

## R3 — The web equivalent (the submission URL)

- three.js, one page, no install, no tutorial beyond "Flick."
- One click to start; endless waves; score and wave counter; three lives; a game-over screen with the
  score and one button to restart.
- 60 fps with 100 ghosts on a mid-range laptop.
- Ships at a public URL from this repo, built by CI.

## R4 — The Quest 3 build (the truth)

- Unity 6, MR passthrough, hand tracking: the flick is the player's real finger.
- Ghosts spawn from the edges of the player's real room and march across the real floor.
- Haptics on kill; the same loop, waves, three lives.
- Demoed by in-game recordings in the submission video. The judges do not run this build.

## R5 — The video

- Under 3:00, public YouTube. In-game Quest footage for the hook (the first 20 seconds), then the web
  build running, then both in split screen. No third-party music.

## R6 — Honesty

- The web build is labelled the playable equivalent, not the MR build, on the page and in the video.
- "Simulated ghosts" is a joke that is not made; ghosts are ghosts. But the page never implies the web
  build has passthrough.
- One enemy type is a stated constraint, not a hidden limitation.
