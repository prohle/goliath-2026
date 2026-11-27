# Brief 54 report: the silent dead boot

## Root cause
The brief-53 APK was launched into a sleeping headset. Unity received APP_CMD_STOP before it loaded its first scene, and the process stayed there: zero [GOLIATH] lines and no XR session, so SlamAnchorServer was never connected. When the headset was put on, the system's tracking and guardian dialogs took focus, and the founder found that stopped pre-scene process instead of the game.

## Evidence
- **Pid 7071 never loaded the scene.**
  - When it was force-stopped at 10:02 (`dumpsys activity exit-info`), it was a background process (procState 16) with an RSS of 347 MB. A booted GOLIATH process measures 3.1 GB.
  - Its scene never ran. `LocalAI.Start` copies Kokoro out of the APK on the first scene frame, and `files/ai/kokoro` did not exist until my first launch at 10:06. `files/il2cpp` dates from 09:36, which shows the engine itself did start just after the 09:35 install.
- **Reproduced off-head** (`repro-asleep-launch.log`). I put the headset to sleep and launched the app:
  - Unity logged only engine init, then `HasFocus = 0`, `APP_CMD_TERM_WINDOW`, `APP_CMD_STOP`, and **zero [GOLIATH] lines**.
  - On wake, it created an XR session. Then "Finding position in room" took focus, and the app went back to STOP with no scene.
- **An awake launch of the same 53 APK booted cleanly.** The scene was live 5 s after the XR init, at 90 fps.
  - The 53 build's own first launch is a second problem: it auto-played the ~45-60 s story intro. In that intro the passthrough is hidden, the objective line is empty, and nothing can be controlled.
- **None of the brief's other candidates caused this.**
  - Kokoro, whisper and Qwen load on worker threads, after the scene is up. They took 2.4 s, 0.1 s and 2.3 s.
  - The XR and Vulkan init succeeded.
  - USE_SCENE and RECORD_AUDIO had stayed granted.
- **The red floaters are not confirmed.** That session's frames and logs are gone. The likeliest source is the intro's distant cathedral flames seen through black fog: they are the only red emitters that play before the HUD. This fix removes the intro from launch.

## The fix
- **`unity/deploy.ps1`** no longer launches into a sleeping headset; it prints "start GOLIATH from the Library" instead.
  - When the headset is awake, it waits up to 20 s for `[GOLIATH boot] scene live`.
  - If that line never comes, it force-stops the process, so no pre-scene process is left behind.
- **`BootLog.cs` (new, self-registering)** writes `[GOLIATH boot]` lines at four points: "engine up" before the scene loads, "scene live", "first frame", and every pause or focus change. A stalled boot now shows up in logcat.
- **`StoryMode.cs`:** the intro no longer plays on the first launch. The first launch lands in the playable room with the HUD and "SURVIVE — grab one to begin".
  - The intro is still available from the gear's STORY button or with `-e goliath_story 1`.
  - This is my call. The acceptance asks for "playing within 30 s of launch", and the intro is 45-60 s with no control.
- The `unity/Assets` mirrors are synced. `check-unity-cs.mjs` flags only its known `WaveManager.cs` false positive.

## Verify
- **Build:** `build-and-install.ps1` reported "Result Succeeded, 0 error(s)", APK 1381.7 MB. It was installed once, as the final action: a clean install with the permissions pre-granted.
- **Boot log** (`boot-new-build.log`, pid 14212):
  - `[GOLIATH boot] engine up at t=4.52 s`
  - `scene live at t=4.60 s`
  - `[GOLIATH objective] SURVIVE — grab one to begin`
  - `first frame at t=4.80 s`
  - room read at 5.1 s, HUD guide at 7.6 s
  - AI tier 1 at 14.8 s, after copying 1272 MB out of the APK (this install's one-time copy)
  - `[GOLIATH fps] 90.0` with 0/450 frames over budget in every window from 10 s to 2:30.
- **Screenshot: not captured.** At 10:24:54, 2.5 minutes after launch, another app took the foreground (`com.DefaultCompany.HomeDanger`, someone else's live session) and GOLIATH went to the background. My metacam shot captured that app, so I deleted it from the device.
- **Quiet:** GOLIATH is force-stopped, so the founder's next launch from the Library is a cold start. I did **not** restore the proximity sensor, because HomeDanger's session is live on the headset and I left it alone. Run `adb shell am broadcast -a com.oculus.vrpowermanager.automation_disable` once that session is finished.

## Founder to-do
Put the headset on, then start GOLIATH from Library > Unknown Sources. The HUD and objective line should be up within about 5 s.
