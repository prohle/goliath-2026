# Brief 46 report: the renderer stall and the mic

Installed once with `unity/build-and-install.ps1` (Unity exit 0, 4 min, clean install, 17:09). The soak ran on that build: `-e goliath_soak 8` (Director play, 4 alive), 17:14:59 to 17:30:40 (15 min 41 s). The headset was off-head with `prox_close` every 30 s and `guardian_pause 1`. Afterwards the app was force-stopped, `automation_disable` was sent and `guardian_pause` was set back to 0. GOLIATH is not running now. Evidence is in `soak.txt`: every `[GOLIATH fps]`, `[GOLIATH ear]` and `[GOLIATH orb]` line plus every app-side boundary line, from launch to end.

## 1. The boundary call is removed

- `GoliathAssembly.cs` now sets `shouldBoundaryVisibilityBeSuppressed = false`. The scene override is set to 0 too.
- `RoomScene.Awake` forces the flag to false at runtime. A stale scene that still carries the brief-39 flag can no longer make the call.
- Soak result: 0 `xrRequestBoundaryVisibilityMETA` lines and 0 `XRCMD` failures from the app. The orb line reads `wanted suppressed False, OVRManager says False`.
- The purple boundary orb may now come back. Nobody wore the headset, so I could not see whether it does. The system logged its own "Boundary is visible" event at launch, which is normal system state and not a request from us.

## 2. The stall mechanism (from the SDK source, not reproduced)

`OVRManager.UpdateBoundary()` (Meta XR core SDK, `OVRManager.cs` line 3979) runs every frame. While the wanted state differs from the actual state, it calls `OVRPlugin.RequestBoundaryVisibility` again. It stops only on `Success` or on the not-allowed warning. `XR_ERROR_RUNTIME_FAILURE` is neither, so after the 16:46:28 failure the app made a failing runtime call and wrote an XRCMD error on the main thread every frame, for the rest of the session.

That fits the founder's 16:48:51 line: 30 ms of app CPU per frame and nothing reaching the GPU. I did not run the old build to reproduce the stall, because the install-once rule rules out a second install. With the flag false the loop exits on its first comparison and never calls the runtime.

## 3. The 15-minute soak

| | result |
|---|---|
| `[GOLIATH fps]` windows (5 s each) | 187 |
| windows with gpu 0.00 ms | **0** (lowest gpu time 1.33 ms) |
| windows under 85 fps | **1**: the launch window (69.7 fps, 0 ghosts alive, models loading, one 533 ms hitch) |
| after the launch window | mean 89.95 fps, lowest 88.2 fps, 4 alive in every window but one |

The one dip is the first 5 s after launch, while whisper, the LLM and piper load. Strictly, the "never under 85 from launch" criterion is missed by that load hitch. No dip happened during play.

## 4. The mic

- I found no dead capture in this build. Over 186 `mic live` windows the peak ranged from −103.1 to −17.2 dBFS, and 64 windows were above −60 dBFS. The loud windows came from the headset's own ghost audio in the room and from PC speech played at 7 timestamps; the loudest was −35.5 dBFS at 17:22:05. The noise floor sat at −80 dBFS. One window (17:19:10, −103.1 dBFS) was flagged DEAD and recovered in the next window without a reopen.
- **Likely cause of the founder's −120 line:** the first `mic live` line after the mic opens was logged on the same frame as the open, so it always read "0 samples, peak −120.0 dBFS". The brief-44 log shows exactly this at 13:45:38, followed by real peaks. I cannot prove the founder's whole session was only this, because I don't have their log.
- **Fixes in `GhostArgue.cs`:**
  - The first line now covers a full 5 s window.
  - Every 5 s line now logs `RECORD_AUDIO granted/NOT granted`, `recording`, the reopen count and `live/DEAD`.
  - If two windows in a row (10 s) read digital silence with the permission granted, the capture is closed and reopened, at most 20 times.
  - The mic is also reopened when the app regains focus or resumes.
  - A permission revoked while the mic is open now closes it.
- The clean install wipes `RECORD_AUDIO`. `deploy.ps1` pre-grants only `USE_SCENE`, so the soak granted the mic with `pm grant`. On the founder's first launch the system dialog will ask.

## Notes

- While the soak was running, the founder's commit `32480e3` ("Brief 48") picked up this brief's source changes, so they are already in HEAD. I made no commit of my own.
- `com.intentionalstudio.kiln` was running in the background on the headset. I left it alone.
- Already broken before this brief, not touched: `scripts/check-unity-cs.mjs` reports WaveManager.cs as unbalanced and Bestiary.cs as differing from `unity/Assets`.
