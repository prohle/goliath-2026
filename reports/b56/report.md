# Brief 56 report: the beginning

**Status:** built ("Result Succeeded, 0 error(s)") and installed once. After the install there were three soak launches and a force-stop, then I restored the proximity sensor (`automation_disable`). The founder's next start is a cold start, and as a first launch it plays the opening unskipped. Proof: `soak.txt` (log extracts from the three launches) and the metacam shots in this folder.

## 1. The game opens with its beginning
**Why it was missing:** brief 54 had taken the intro off the boot, and the founder's verdict reverses that call.

**What now happens on every launch (`StoryMode.cs`):**
- Once the head pose is up (2.5 s), the cathedral opening plays: the narrator, the column, the mission, the GOLIATH slam, "Grab one."
- Then `WorldMode.FadeToRoom` brings in the room over 2.4 s. The hall sinks into its fog, the world switches off, and passthrough opacity eases from 0 to 1. The brief 55 guard waits until the fade is done.
- The player lands in the room in the Ready state.

**Skipping:**
- The first launch is unskipped (new key `goliath_intro_seen_b56`).
- Later launches can skip with any pinch held 0.25 s, after the first second.
- **Bug fixed:** the old skip played every remaining narration line at once. A skip now stops the narrator and clears the captions.

**Other cases:**
- The gear's STORY button still replays the intro and stays in the cathedral for the Baron.
- If there is no head pose within 20 s, the opening is dropped and the room plays, so the boot is never dead.
- **Nothing overlaps the opening:** the lure (spawns are held from Awake), the prompt, the coaching, the scan offer and the guide all wait until it ends.
- The old soaks' extras boot without the intro. `-e goliath_intro 0` or `reset` override it.

**Proof (launch 1, first launch):**
- Logged `FIRST LAUNCH: unskipped`. The opening played in full in 60.6 s, every narration line on its Kokoro clip.
- `FADE done after 2.4 s: the real room, passthrough opacity 1.00`.
- Shots: `intro-black`, `intro-hall`, `intro-column`, `intro-title`, `intro-end`, then `room`.
- **No video:** metacam's START_RECORDING produced no file, so the capture is these stills.

## 2. "Grab one." shows once, then leaves
**Why it stayed in view:**
- The bottom prompt showed from launch until the first grab, under everything.
- The objective line also read "SURVIVE — grab one to begin".
- In the founder's own session (still in the logcat buffer), the Director was at `Ready, encounter 0` four minutes in. No grab ever registered, so the prompt never had a reason to leave.

**The grab-to-start wiring is intact:** a real pinch goes `GhostGrab.Hold0` → `GameManager.OnGrab` (line 642).

**What changed (`GameManager.cs`):**
- The prompt is armed by the opening's end: at once after a full play, 3 s after a skip.
- It dies on the first grab (or the first kill or trap) and never returns this session.
- The Ready objective now reads "SURVIVE — the dead are coming".

**Log (launch 1):**
- `"Grab one." armed … (the opening is over)` → `APPEARS` at t=70.50.
- In that run the prompt died on `a soak starts play` at t=150.56, not on a grab. Launch 3 shows the same, 6.1 s in.

**Not proven: the prompt dying on a real grab.** Every soak that grabs either starts play first or uses `SoakTake`, which skips `OnGrab`. No off-head path in this APK reaches it. The founder's first pinch will log `"Grab one." DIES on the first grab (<ghost>)`.

## 3. Coaching
The five lines are as the brief worded them. Each shows once per session for 4 s and is never shown during the opening. The old version saved them to PlayerPrefs, so after one launch they never fired again; that was part of the "no clue".

| line | trigger | fired |
|---|---|---|
| 1 "Pinch to grab" | ghost in arm's reach, before the first grab | launch 2, t=40.25 |
| 2 "Charge the tornado" | palm up (arming 0.2 s or charging) | launch 1, t=170.58, gone after 4.0 s |
| 3 "A black hole opens" | a circle opened a black hole | launch 3, t=100.57, gone after 4.0 s |
| 4 "Garlic and cross on the rack" | a racked ward within 50° of the gaze and within 3 m | **not proven** |
| 5 "Talk to it — it answers." | a held ghost within 0.42 m of the eye | launch 2, t=11.26, gone after 4.0 s |

- No line fired twice in any launch.
- **Line 4:** the headset was lying on the desk facing a chair (`room.jpg`), and the rack was never inside the cone.
- **Launch 1's own attempts at lines 1, 3 and 5 failed** because of the same pose. The Director logged `no spawn point in the FRONT/LEFT/RIGHT sector (room mesh)` for 80 s, so there was no ghost to reach or hold, and the drawn circle failed on the uneven surface. Launches 2 and 3 re-ran those triggers in the cathedral.

## 4. The five-item sweep (launch 1, the brief 55 soak inside the b56 soak)
- **Scene in both modes:** shots `mr`, `world`, `mr-after`.
- **Galaxy from the left:** `galaxy throws 10/10 PASSED`, 0° off the hand each time.
- **Ward momentum:** `ward throws 6/6 PASSED`, every landing triggered its stink or burst (`ward-garlic`, `ward-cross`).
- **Travel drift:** `drift PASSED` (`drift-mid`).
- **The chime:**
  - **Cause:** it was rendered at the same 0.9 peak as every other effect, but it is three bell strikes at 1.3–2.6 kHz, where the ear is most sensitive.
  - **Fix:** its peak is now 0.45 (−6 dB) in `GhostVoices.RenderSfx`. It played 25 times, none silent.
  - **Unmeasured:** this is a level change, not a measured loudness match. The founder's ear is the check.

## Frame rate
90.0 fps in nearly every 5 s window. Three windows dipped:
- **75.7 fps** (worst frame 403 ms): the boot, as in brief 55.
- **87.6 fps** (worst 78 ms): when the intro's column tore in.
- **79.8 fps** (one 578 ms frame, 0 ghosts live): at t≈86 in the room, near the start of the soak's `goliath_rec` WAV recording. My guess is the recording, which players never run; I have not confirmed it.

## Also noticed
- The intro column asks for 6 ghosts, but the cap of 4 refused 2, so 4 walk out.
- The floor grave sits low in the centre of the view during the whole opening (`intro-hall.jpg`).

I left both as they are.

## Files
- `StoryMode.cs`, `GameManager.cs`, `WorldMode.cs` (FadeToRoom), `Spells.cs` (PalmUpHeld), `ScanOffer.cs`, `GhostVoices.cs`, `FrameStats.cs` (`-e goliath_b56 1`).
- The `unity/Assets` mirrors are synced.
