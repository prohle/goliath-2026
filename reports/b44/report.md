# Brief 44 report

Installed once: `unity/build-and-install.ps1` (Unity exit 0). Soak: `-e goliath_b44 1` run twice on the installed build. After each run: force-stop, `automation_disable`, `debug.oculus.guardian_pause 0`. The headset was asleep and nobody was wearing it. Evidence: `soak.txt` (filtered) and `soak-full.txt`. Screenshots: `tear1-6.jpg`, `blackhole.jpg`, `spiral.jpg`.

Room during the soak: the depth fallback (0 anchors): 0 walls, no ceiling, 6 furniture tops.

## Results (run 2; run 1's first minute was lost to the logcat buffer)
- Phases: Ready -> Tease 13.1 s -> Crossfire 23.1 -> Climax 43.2 -> Breather 63.2 -> Tease (encounter 2) 73.2 -> Crossfire 83.2.
- Tokens: 19 grants and 18 returns, 0 timeouts. Return reasons seen: hit, death, arrow loosed, missed landing, and the Breather taking tokens back. Every reissue waited the 1.0 s cooldown. Climax held 2/2.
- Population: max alive 4/4, 0 cap refusals. PASSED.
- Sectors: 11 spawns: front 9, left 1, right 1, behind 0 (OFF). The front share was 81% against the 56% target, because the wall-less room left the flanks with no spawn points. Distances: 3.0-8.1 m. Five spawns were RELAXED to 1.6 m (tops at 1.7 m: nothing 2.5 m out in that bearing).
- Air violations: run 2: 0 (PASSED). Run 1: 4, with their log lines lost to the rotated buffer. Run 2 used `logcat -G 16M`.
- Menus: 5/5 controls activated by a pinch 2 cm off them (cog open, SIZE, SPEED, SCAN dry-run, cog close). PASSED.
- Hand collision: a slow synthetic palm made 24 blocks, the ghost moved 9.6 cm, and the palm ended 3.9 cm outside its bounds. PASSED.
- Black hole: dropped 3 cm past the take edge, the ghost landed beside it. Dropped inside the rendered edge, it was taken, spiralled in and was swallowed (a kill). PASSED.
- 89-90 fps with 4 live. Most 5 s windows had 0 slow frames; the worst window had 3 frames over 12.2 ms (one 66 ms hitch).

## Found in the soak, fixed in source only (compiled, NOT on the headset: install-once rule)
1. Floor stalkers right after a bite sat at 0.4-0.8 m for 10+ s, because the orbit speed is 0.55x a slow march. Inside the ring they now run back out at dash speed, then orbit.
2. When a flank sector has no spawn point, the other flank is tried before the front.
3. In a room with no walls and no ceiling, the floor is the last layer when no top is in the sector.
4. The same creature could be alive twice (two Legless Lennys). Records already on the board are skipped.
