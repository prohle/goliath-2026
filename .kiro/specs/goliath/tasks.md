# GOLIATH — tasks

Ordered. Each task leaves the repo runnable. One task per turn. The 3-day gate is 1.4.

## Phase 1 — the gate: the flick feels good (21–24 Nov)

- [ ] 1.1 `web/` scaffold: one page, three.js from npm, a ground plane, one ghost soldier mesh walking
      in place, 60 fps. Acceptance: `npm run dev` shows it; a smoke check script exits 0.
- [ ] 1.2 The flick: pointer stroke classification (speed/length), capsule sweep kill test, the arc
      trail, kill within 50 ms of stroke end. Acceptance: flick kills the walking ghost, every time;
      a slow drag never kills.
- [ ] 1.3 The juice: squash death, 12 particles, 2 px shake, thud (WebAudio), score pop. Acceptance:
      a kill reads as physical at 60 fps; the gate is judged by the PM from a screen recording.
- [ ] **GATE, day 3: flick-kill feels good. If not, stop the project.**

## Phase 2 — the horde (24–27 Nov)

- [ ] 2.1 Waves: spawn at the screen edge, march at the player, per-ghost drift, wave scaling per the
      design constants. 100 ghosts at 60 fps.
- [ ] 2.2 Three lives, the red vignette, game over with score and restart. Score and wave counter on
      screen in the corner.
- [ ] 2.3 Sound design: thud, multi-kill, life lost - all WebAudio-generated, no files.

- [ ] 2.4 The roster, web: Bone Archer + arrow (flickable), Fire Imp + fireball (flickable),
      Grave Runner, all per the design table. Arrows and fireballs use the same sweep test as enemies.
- [ ] 2.5 The Ogre every 5th wave: 5-hit squash ladder, slow topple, ground shake. Score bonus.

## Phase 3 — the Quest build (24–29 Nov, parallel with 2.x)

- [ ] 3.1 `unity/` project scaffold: Unity 6, URP, Meta XR SDK, passthrough scene, hand tracking
      registered. Acceptance: the entrant opens the editor and sees passthrough with tracked hands.
- [ ] 3.2 The flick from the real finger: index-finger flick classification, same constants as web.
- [ ] 3.3 Ghosts spawn from the room bounds and march on the player; haptic on kill.
- [ ] 3.4 Build to the device; the entrant plays one full game standing up.

## Phase 4 — ship (29 Nov – 2 Dec)

- [ ] 4.1 Web deploy from the repo (Pages or Netlify), the URL in the README.
- [ ] 4.2 The video: Quest in-game footage first 20 s, then the web build, split screen, under 3:00.
- [ ] 4.3 README, Devpost text, submission form; `.kiro/` public; AGPL; THIRD_PARTY_NOTICES.
- [ ] 4.4 Submit by 2 Dec.

## Phase 5 — Kiro artefacts (continuous)

- [ ] 5.1 A check harness for the web build (smoke + a headless flick test).
- [ ] 5.2 Steering updates as claims settle; keep the credit accounting current.
