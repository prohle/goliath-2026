# Brief 57 report: the freeze pass

**Status:** built ("Result Succeeded, 0 error(s)") and installed once with `unity/build-and-install.ps1` (clean install, 18:39). After the install there were five soak launches. Then I force-stopped GOLIATH, set `guardian_pause` to 0 and restored the proximity sensor (`automation_disable`). GOLIATH is not running, so the founder's next start from the Library is a cold start.

The founder's paused session from 17:53 was still in memory, with the headset asleep. I pulled its logs and audio state first, then stopped it.

Proof is in this folder: `soak.txt` (log extracts), `boot-sting-ear.wav` (the first 25 s of the app's own mix), the founder's evidence (`founder-*.txt/log`), and the metacam stills.

## 1. Sound: the root cause, found on the founder's headset
**The fault is not the mix and not the device's speakers. Android itself was muting the game.**

During the founder's whole session, the game's AAudio output stream showed `mutedState:appOps` in `dumpsys audio` (`founder-dumpsys-audio.txt`).

**What happened:**
- At 17:13:50, something launched GOLIATH over adb (uid 2000) while the headset was asleep.
- Horizon OS sets an app's `PLAY_AUDIO` app-op to `ignore` while the headset sleeps.
- At 17:53:32 the founder put the headset on and the app resumed. The op went back to `allow`, but the stream muted at that moment stayed muted until the founder stopped playing.
- Unity kept mixing the whole time. That is why every ear-probe WAV was loud and the headset was silent: the mute happens after the ear probe. The mic was silenced by the same mechanism while the headset was off.

**Reproduced off-head twice:** launch while asleep, wake the headset, and the stream reads `mutedState:appOps`.

**The fix (`GoliathAudio.cs`):** after any suspension, once the op reads `allow`, the game rebuilds its audio output with `AudioSettings.Reset` and logs it as a `HEAL`. A suspension is any of:
- a resume after more than 2 s away;
- focus coming back after more than 2 s;
- a gap of more than 2 s between frames;
- the op seen as `ignore`;
- a first frame that runs late.

**Proven on device:** the muted stream (piid 1055, `appOps`) was replaced by a new one (piid 1143, `mutedState:none`) 1.5 s after the headset woke. The rebuild took 60 ms.

**Gap in this build:** if the app is launched while the headset is asleep, its first frame can run at a normal time after the wake, and none of the triggers fires. That is the founder's exact 17:13 case. In that case the first headset-off/on or universal-menu visit longer than 2 s heals it.

The fix for the gap is an unconditional rebuild about 1 s after boot. It is one line, but it needs a second install, which the brief forbids. Until then:
- Never `am start` GOLIATH on a sleeping headset. `deploy.ps1` already refuses to.
- Leave GOLIATH force-stopped, as it is now.

**The other deliverables:**
- **Boot sting:** a deep bell toll (hum 98 Hz, nominal 392 Hz, about 9 s) rings at the intro's first frame. A launch without the intro rings it 3 s in.
  - In the WAV, seconds 2–4 peak at 0 dBFS, with rms −9.6 dB.
  - **If the founder still hears nothing at the toll, the fault is on the Quest side.** Check, in this order:
    1. The volume slider in the universal menu (Quick Settings).
    2. That no Bluetooth headphones or speaker are paired and active (Settings › Devices › Bluetooth).
    3. Settings › Audio, or casting, routing sound elsewhere.
    4. That GOLIATH was started from the Library, not left running from an earlier launch.
  - The health line names the route and the system volume (it read 8/15, then 10/15, today).
- **Health line every 10 s:** for example `[GOLIATH audio] master 1.00, music 0.60, voices 0.70, active 2, route the headset's built-in speakers (os PLAY_AUDIO allow, system volume 10/15; … heals 1 …)`.
- **VOLUME section in the menu:** a second board to the right of the main one, with MASTER, MUSIC and VOICES sliders (`menu.jpg` shows "VOLUME" and "MASTER 100%").
  - MASTER is the game's own `AudioListener.volume`. The Quest system volume is read and logged, never written.
  - The values are saved between launches.
  - Menu soak: `SOAK menu PASSED 13/13 controls took 20/20 pushes`, the three volume sliders included.
- **Music bed (`GoliathMusic.cs`):** synthesised on the audio thread, so there are no files and no hitch. It has wind, a drone and sparse chimes through an echo.
  - Room: a thin draught, an A-minor drone and music-box chimes. Cathedral: a D-minor organ drone and slow bells. They crossfade over about 2 s on a mode change.
  - It ducks to 45% under any voice or the narrator.
  - Measured in the WAV: about −34 dB rms when alone, under the narration's −10 dB peaks. The quietest second of the 80 s WAV was −37.6 dB rms, so it is never silent.
  - Stills: `music-cathedral.jpg`, `music-room.jpg`.
- **Voices end to end:** **not re-proven.**
  - The `b43` mic soak played three phrases out of the speaker, and the mic heard −92 dBFS: the Quest's capture path drops the device's own playback.
  - The scripted chain (`-e goliath_argue 1`) failed twice with "no held ghost started a conversation", with and without `goliath_hold`. I stopped there, per the two-strikes rule.
  - The models load: whisper in 240 ms, Qwen 1.5B in 2.9 s (tier 1).
  - The founder's real voice on a held ghost is the remaining test.

## 2. The flick hurts
A fingertip flicked into a ghost now does 1 damage and knocks it back: it reels away from the finger, flashes, shrieks and thumps. A 1-hp ghost dies to it and is scored like any kill. A smug ghost bounces it. The first flick on the Ready board starts play. Logged as `[GOLIATH flick]`.

- **What counts as a flick:** any finger whose tip moves at 0.9 m/s or more against the palm, or 1.5 m/s or more absolute, into the ghost's body.
- **What it leaves alone:**
  - An open hand at slap speed stays a slap.
  - A closing thumb and index (under 4 cm apart) stay a pinch, so the grasp is never downgraded to a flick.
- **Soak:** `SOAK PASSED: 10/10 flicks hurt their ghost (3 of them kills)`.

## 3. The bubble outranks the grasp
- **Committed stroke:** a stroke drawn for 0.2 s, at least 6 cm long, turned at least 45° and under 1.4 m/s is COMMITTED. While it is, GhostGrab opens no pinch on that hand until the loop closes or the stroke ends. A pinch refused this way must open before that hand can grab.
- **Pinch first:** a stroke never starts on a pinch-shaped hand.

**Soak, 20 circles and 20 jabs:**

| check | result |
|---|---|
| circles committed mid-circle | 20/20 |
| circles that closed | 17/20 |
| circles that sealed | 2/20 |
| fast jabs that committed or cast | 0/20 |

**The 2/20 is the soak's fault, not the recognizer's:**
- The soak's target picker does not skip smug ghosts. 15 of the circles went round Bog Bess and Hag Grizelda, who both spawned SMUG, and smug ghosts are immune to the trap by design.
- The 3 circles that did not close were chasing a flying ghost that moved out of the circle mid-draw.
- Both circles round non-smug ghosts sealed, catching 5 ghosts between them.
- The fix to the picker is one line and comes after the freeze.

## 4. Mode pinning
The mode is now a saved setting, and the default is WORLD. Every change is logged as `[GOLIATH mode]`.
- The opening fades into the real room only when the setting is MR.
- A launch without the intro starts in the saved mode (`the launch applies the saved mode WORLD`).
- The gear's MODE row writes the setting.
- The menu soak restores the mode it found, instead of always returning to MR.

**Assumption:** WORLD is the default because the opening plays in the ghost world and nothing should leave it unasked. The player picks MR on the gear once, and it sticks.

## 5. The count and the telegraph
- **The objective line** moved from the blurry corner to top-centre. It is 1.45× larger, outlined, and reads `ERADICATE THE DEAD — 11 remain` with `wave 7 · 25 kills` under it (`troop.jpg`, `menu.jpg`).
  - The count is alive plus tearing in plus the current scene's cast still to come. It refreshes 4 times a second.
  - Story beats add ": N remain".
- **The telegraph:** every scene is announced, then its cast arrives 2.5 s later. Logged lines include "A troop of 8 marches down the nave", "Archers in the aisles — keep moving", "A lull. Two stalk you." The other scenes have their own lines ("They swarm — six at once, fast", "Ambush from the side arches!", "The Baron stirs.").

## 6. The Director brings the troop
**Cause:** in a small room, `PlanTroop` found no 2.5 m straight line and silently ran the SWARM instead, every time. The founder's own log also shows the LLM picking volley again and again.

**Fixes:**
- **The troop always comes.** Below a full 2.5 m march it uses the longest line it has (at least 1.6 m), halts closer (at least 0.8 m from the player), and its tear opens at the room's edge. In run 2, in the real office, it came anyway: "10 of The Dismembered … out of one tear 1.6 m away … halt 0.8 m".
- **The show-runner forces the troop** after two scenes without one (never over a breather).
- **The persona now names the troop as the showpiece.**

**Soak:** troops at scenes 1, 3 and 6 in run 2, and 4 troop scenes in run 1. `troop PASSED: … 9 marching now`. The LLM still prefers volley (13 logged picks, mostly volley); the forced return is what guarantees the troop.

The founder's next session should contain at least one troop; their log will show `THE TROOP` and `telegraphed "A troop of …"`.

## Frame rate
63 of 71 five-second windows held 90 fps. The dips:
- **65.7 fps (one 500 ms frame), at boot:** the cathedral is built when the saved mode is applied. This is new: it used to happen only when the player pressed WORLD.
- **88.2 fps:** the menu soak's in-app screenshot.
- The others are scene switches and the boot. Play itself held 89–90 fps.

## Known issues (frozen; for after the film)
1. **Launch-while-asleep is not healed at boot.** The fix is one line (an unconditional rebuild about 1 s after boot) and needs a second install. Mitigation: always cold-start from the Library.
2. **The bubble soak's picker targets smug ghosts.** The recognizer and its priority over the grasp measured 20/20; the seal count needs a non-smug target.
3. **The conversation chain is not re-proven by soak.** The speaker-to-mic path is dead by design, and the scripted soak never held a ghost.
4. **The b43 face reaches scored 17/20.** Three reaches were "CAPTURED … in the grip after NEVER". Brief 43's own run had 16/20, so this was not caused by this pass.
5. **The sting peaks at 0 dBFS** when it overlaps the first narration line. That is slightly hot, but there was no clipping in the WAV.

## Files
- **New:** `GoliathAudio.cs`, `GoliathMusic.cs`.
- **Changed:** `GoliathSettings.cs`, `StoryMode.cs`, `GameManager.cs`, `CombatDirector.cs`, `ShowRunner.cs`, `GhostGear.cs`, `HandTouch.cs`, `TrapCircle.cs`, `GhostGrab.cs`, `FrameStats.cs` (`-e goliath_b57 1`).
- The `unity/Assets` mirrors are synced (`check-unity-cs.mjs` clean except its old WaveManager false positive).
