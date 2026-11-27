# Brief 51 report: the clarity pack

## Status
- **Built, not installed.** The batch build passed (Unity exit 0, "Result Succeeded, 0 error(s)", APK 1239 MB at `My project/Builds/goliath.apk`, 21:18).
- **No install and no soak.** The Quest (2G97C5ZJ2V049W) was not on adb all session. The only device was a Pixel 10 Pro XL phone running Roblox, and nothing was installed on it. Every on-device item below (photos, WAV, SFX table) is still owed.
- **To finish the brief:**
  1. `.\unity\build-and-install.ps1`
  2. `adb shell am start -n com.intentionalstudio.goliath/com.unity3d.player.UnityPlayerGameActivity -e goliath_b51 1 -e goliath_rec 60`
  3. Pull the log, the WAV and screenshots at the `SOAK SHOT` lines, then restore quiet as usual (force-stop, prox restore).

## A build blocker found first
HEAD's `WorldMode.cs` (brief 49 work in progress, committed in d00ef23) calls `Defaults`, `Configure`, `SettingName`, `BuildSetting` and `SettingCount`. The file that defines them was never committed, so the project did not compile. `WorldSettings.cs` is now a placeholder with the cathedral only (`SettingCount = 0`). Brief 49 should replace that file.

## What changed, per item
1. **Approach.** Ghosts without a token no longer stalk at 4 m.
   - `CombatDirector.ApproachRingM` is 0.55 m: they come in to that ring, inside the 0.75 m arm reach, and sidle there slowly.
   - Ghosts on a wall, ceiling, rope, the floor, or a top more than 1.2 m away leave it after their own delay (1.2-4 s of life). They float in at chest height, 0.42 m under the eyes (`Ghost.ComeToYou`, logged `[GOLIATH approach]`).
   - Brooms close to 0.75 m, under the eye line.
   - Tokens still gate every attack.
   - Brief 42's "floor is lava" stays true: floor ghosts rise off the floor rather than walking in on it.
2. **Desync.** Each ghost gets a spawn-seeded `tempo` (0.8-1.2x). It drives every animation clock: the struggle/flail, the climb haul, the crawl, the hover bob, sway and roll, the drift, and the broom bob. The gait and haul start at random phases.
   - Root cause: those clocks started at 0, and the 1.81 s spawn gap was a whole number of beats.
3. **The gear stays put.**
   - It is anchored once, 1.5 s after launch, at the player's left: 24 cm ahead, 40 cm left, 45 cm under the eyes.
   - Brief 48's look-away recall and glide are deleted. Only the player's rim drag moves it.
4. **Wards.**
   - **Rack:** a bone rack hangs under the gear and follows it. Taking a ward refills its slot at once. At most 6 used wards lie about; the oldest crumbles.
   - **Garlic:** a green ring and green wisps. Ghosts flee it with a gag sound. Thrown, it lands and stinks there for 8 s, then shrivels.
   - **Cross:** held up over the chin, it flashes white light every 2.5 s, plus a low bell strike. Every ghost within 1.6 m in a 150° arc is knocked down and cowers, frozen, for 3 s (`Ghost.Banish`). Thrown, it bursts all round where it lands and crumbles.
   - Neither ward kills.
5. **Black holes.**
   - **Drawing:** a closed loop that lies flat, with 70% of its points within 8 cm of the surface under them, opens a hole of the loop's size there (`TrapCircle.SurfaceHole` → `Grave.OpenDrawn`). Any other loop is still a bubble.
   - **Lifetime:** the hole lives 10 s, then implodes over 0.7 s (spin-up, shrink, a violet spark burst, a thump).
   - **Capture:** same capture code as the standing hole (`Grave.TakeAt`). A held ghost pushed down onto any disc is released into it (`GhostGrab.LetGoOf`).
   - **Surfaces:** only flat ones count (floor, table and other tops). A circle drawn on a wall makes a bubble.
6. **Sound.**
   - **New sounds:**
     - footfalls near the player, played only on an idle sound slot so they never cut off a kill;
     - the attack warning;
     - ward pick-up, gag, stink and bell;
     - drawn-hole open and implosion.
   - **Audit counters:** `GhostVoices` now counts every sound played or silent, by type, and every voice by kind. The soak prints the table as `[GOLIATH sfx] audit`.
   - The expected-vs-heard table needs the device run.
7. **Clarity.**
   - **Objective line**, top-left: "SURVIVE — wave N, X kills". `GameManager.StoryObjective` is the hook for brief 49's "ERADICATE THE DEAD — N remain".
   - **Coaching:** six lines, each shown once ever (saved in PlayerPrefs), at the bottom: grab, throw into the hole, draw a circle, tornado, galaxy, the ward rack. `-e goliath_coach reset` clears them.
   - **Attack warning:** a flying ghost about to bite hisses and draws breath, then rears back for 0.9 s before it comes (`[GOLIATH tell]`).
   - **Gear help card:** sits above the panel with the brief's verb list.
   - **Likely fix for the blank menu labels** (brief 48 photos): the text drew before the transparent buttons, which painted over it. Labels now draw after them. Not seen on device yet.

## Soak checks (`-e goliath_b51 1`, all PASSED/FAILED lines)
- **Desync:** min tempo gap and min gait-phase gap across the live ghosts, plus `SHOT desync`.
- **Approach:** a census every 5 s for 40 s of free ghosts inside arm reach.
- **Objective:** `SHOT objective`.
- **Wards:** the restock, the garlic stink and the cross bursts with stunned ghosts. Shots: `SHOT rack`, `SHOT stink`.
- **Drawn hole:** draw → open → swallow → self-implosion at 10-11.2 s. Shots: `SHOT drawnhole`, `drawnswallow`, `drawncollapse`.
- **Coaching:** count of lines shown.
- **SFX audit:** the table.

## Not done or unproven
- **Threat signals:** the rusher's hunch, the archer's draw and the smug shimmer already existed. Nothing new: the archer's bow does not glow, and no crouch was added because leaps are off (brief 48 NoJump).
- **Arm reach:** the hovering approach ring is 0.55 m flat at 0.42 m under the eyes (0.69 m from the eye). The founder must judge whether that is comfortable reach.
- **Crawlers:** a crawler that floats in keeps its crawl animation in the air.
- **Mirror check:** `node scripts/check-unity-cs.mjs` still flags `WaveManager.cs` (unbalanced brackets). That file is untouched and identical to HEAD, and it compiles in Unity, so the checker misreads it.

## Sounds worth sourcing externally (founder offer)
1. A church bell strike, low, dry: the cross burst. The synth chime is thin.
2. A wind bed loop, 30-60 s, seamless: under everything.
3. Distant whispers loop, unintelligible: the room's haunting.
4. A crow caw, 2-3 variants: wave starts.
5. A wet gag/retch, 3 variants: ghosts fleeing garlic.
6. A deep implosion "whump" with a suck-in tail: the drawn black hole's collapse.
7. A heavy stone grind: the black hole opening.

Licence each in THIRD_PARTY_NOTICES (CC0 or CC-BY preferred).
