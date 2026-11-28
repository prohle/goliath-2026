# Brief 58 v2 report: the dead-black boot, hand-level anchors, the conversation gates

**Status: built but NOT installed.** The APK built cleanly at 20:01 ("Result Succeeded, 0 error(s)", 1381.8 MB, `My project\Builds\goliath.apk`). At about 19:40 the Quest (2G97C5ZJ2V049W) dropped off USB, and it was still gone at 20:14: no adb device and no USB device on the PC. So nothing was installed and none of the new build's boot screenshots exist. The headset still has 57's build.

Before the headset disappeared I had woken it (proximity override, `guardian_pause 1`) to photograph 57's build. I could not restore either setting. Once it is back:
- `adb shell setprop debug.oculus.guardian_pause 0`
- `adb shell am broadcast -a com.oculus.vrpowermanager.automation_disable`

`unity/verify-boot.ps1 -Install` does both at its end.

**The one command that finishes this brief** (headset awake, nobody's session on it):

```
powershell.exe -ExecutionPolicy Bypass -File unity/verify-boot.ps1 -Install -Vad
```

It does the one clean install. Then it cold-boots WORLD (the cathedral path) and ROOM in turn. For each boot it takes a metacam still, pulls it, and measures the pixels: a black frame fails. It also pulls the new on-device boot log and runs the VAD soak on the device. Last, it restores the guardian and the proximity sensor.

## P0. The dead-black boot: the game was not dead; the headset was
I measured this; I did not assume it. The headset was running the founder's session (pid 4414, started from the Library at 19:13:39).

- **The black frame is system-wide, not GOLIATH's.**
  - `shell-191225.jpg` is a metacam shot of the **system shell** at 19:12:25, 74 s *before* GOLIATH launched. It is 0/255 black, the same 13 KB file as `pitchblack.jpg` (19:14:03).
  - The tracking cameras were faulting the whole time. The log has 615 `SyncBossFW {RGBT}: RGB stall` warnings at about 3 per second from 18:58 on, and `XrCameraHal ... stopStreaming() failed` errors (`p0-rgb-stall.txt`).
  - With the headset awake, the OS showed **"Finding position in room — your headset can't detect your movement"** over everything (`live-4414-awake.jpg`). That is tracking loss.
- **The same 57 process rendered once the system let it.** I paused the guardian dialog, and GOLIATH took focus. The metacam still shows the cathedral, the HUD ("ERADICATE THE DEAD — 10 remain, wave 3 · 14 kills") and the troop (`live-4414-focused.jpg`, luma 0–255, mean 34).
  - Its log at the same moment: 90.0 fps (0/450 frames over budget), mix peak −18.3 dB, the Director and the troop running (`p0-live-4414.log`).
- **"Zero log lines" was logcat overflowing.** The main buffer is 256 KiB, and every Unity info line carried a 5-line stack trace. A session's boot lines were pushed out within minutes: this pid's oldest surviving line was from 19:19:52, six minutes in.
- **Conclusion:** none of 57's changes (the sting, GoliathMusic, the mode-save path, the HUD) caused the black. The headset's tracking was lost, so the OS showed its tracking-loss state.
  - **Founder to-do:** reboot the headset (it clears the camera stall). If "Finding position" appears, look around a lit room, or press "Continue without tracking".

**Hardening in this build (so the next black screen explains itself):**
- `BootLog.cs`:
  - Info lines no longer carry stack traces, about 5× less logcat.
  - Every launch writes `files/goliath-boot.log` (all lines for 120 s, then the boot, recenter, mode, objective and heal lines; the previous launch is kept as `.prev`). The runner pulls it with `adb pull /sdcard/Android/data/com.intentionalstudio.goliath/files/goliath-boot.log`.
  - For the first 75 s, a state line every 5 s: focus, user present, head tracked, play frame, mode, camera clear, passthrough.
  - `head TRACKING LOST` / `headset OFF`/`ON` lines when they happen.
- `GoliathAudio.cs`: one unconditional audio rebuild about 1.5 s after every boot. This closes 57's known issue 1, the stream muted by `PLAY_AUDIO ignore` with no trigger to heal it, which is my best candidate for the −inf mix. A sting cut by the rebuild rings again.
- `GoliathMusic.cs`: the sting is tamed by 3.5 dB (gain 0.36 → 0.24).

## 1–2. Hand-level anchors, pinned to the tracking space
- **`PlayFrame.cs` (new, self-registering)** stores the reference forward and the eye in tracking-space coordinates. It derives them once, from the first trustworthy head pose: head tracked, the user present, focused, the eye at least 0.9 m over the floor origin, held for 0.5 s.
  - A take-off, turn or re-don never moves it.
  - Only an OS recenter (`OVRDisplay.RecenteredPose`) re-derives it. Then the gear, both racks and the black hole are carried to the same place around the player.
  - Each derivation logs `[GOLIATH recenter]` with the forward, the eye height, the hand height and both anchors.
  - **Root cause of "they are on the floor":** the cog was anchored 1.5 s after load from whatever the head pose was then. The pose was pre-tracking or low; b54's own log put the rack at y 0.26.
- **Hand height** is 0.45 m under the derived eye, never below 0.7 m over the floor.
- **LEFT:** the cog is 36 cm ahead, 30 cm left and 6 cm over hand height. The garlic rack hangs 11 cm under it and follows the gear when it is moved.
- **RIGHT:** the cross rack is 34 cm ahead, 34 cm right and 5 cm under hand height.
  - The black hole is a level swirl in mid-air, 50 cm ahead, 18 cm right and 15 cm under hand height.
  - Its capture rule is unchanged (the rendered disc's plane), so a ghost let go over it falls in. Its rim pinch-drag still moves it.
- The racks are two shelves now, one per side. A pick-up still restocks its slot. The gear's rim drag still moves the gear and the garlic.
- **Reference forward:** the Director's front arc (`PlanDirected`), the troop lane (`PlanTroop`), the behind check and the cathedral's nave now use the play frame's forward, not the raw gaze. The HUD stays head-locked.
- **Not proven on device:** the layout photo and a take-off/re-don check. Both need the headset.

## 3. The conversation
- **The VAD gate was the bug.** The gate's absolute floor was RMS 0.006 (−44 dBFS), but the founder's speech peaked near −58.9 dBFS on this mic, so no phrase could ever open. The older soak passed because it fed speech at −10 dBFS.
  - The new gate opens at 2× the noise floor over 2 frames and holds at 1.4× inside a phrase, never under −80 dBFS.
  - The noise floor now creeps up under a steady sound, so a fan cannot hold a phrase open forever.
  - The shout threshold is relative to the player's own speech level.
  - The echo gate is 0.004, since the Quest's capture already drops the device's own playback.
  - Whisper now gets each phrase normalised to a 0.5 peak.
- **VAD soak, off-device: 10/10.** `python3 scripts/check-vad.py` is a line-for-line port of `GhostArgue.Vad`. It uses ten recorded speech phrases (the b43 WAVs) levelled to a −58.9 dBFS peak over a −80 dBFS floor (`vad-soak.txt`):
  - the new gate closes **10/10**;
  - the 57 gate closes **0/10**;
  - 60 s of the floor alone gives 0 false phrases.
- **The on-device soak is ready but has not run.** `-e goliath_vad 1` feeds the same ten phrases at the same level through the real VAD and whisper, and needs no held ghost. `verify-boot.ps1 -Vad` runs it.
- **Not done:** the conversation-loop WAV and the tier-3 PC fallback (whisper + llama + kokoro over Wi-Fi). The on-device chain stays the only path. The Devpost wording does not need to change.

## 4. The close-out list
| item | status |
|---|---|
| The intro's stray floor black hole | **Fixed:** the standing hole and both racks are hidden while the opening plays. |
| Odd-bodied grasps 20/20 | Not touched. |
| One pinch = one ghost | Not touched. |
| Ward contact effects, smug legibility | Not touched. |
| Flick = damage + stagger | Not re-verified. 57 measured 10/10. |
| Bubble 20/20, the troop guaranteed | Not re-verified. 57's forced return is unchanged. Before the headset dropped, the live 57 session was marching a troop. |

## Files
- **New:** `PlayFrame.cs`, `scripts/check-vad.py`, `unity/verify-boot.ps1`.
- **Changed:** `BootLog.cs`, `GoliathAudio.cs`, `GoliathMusic.cs`, `GhostGear.cs`, `Wards.cs`, `Grave.cs`, `GhostFactory.cs`, `WaveManager.cs`, `CombatDirector.cs`, `WorldMode.cs`, `StoryMode.cs` (`-e goliath_mode room|world`), `GhostArgue.cs`, `FrameStats.cs` (`-e goliath_vad 1`).
- The `unity/Assets` mirrors are synced. `check-unity-cs.mjs` flags only its old WaveManager false positive.
- The runner's commit 188c90b already holds most of this pass; the final VAD constants in `GhostArgue.cs` are uncommitted.
