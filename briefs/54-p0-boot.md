# Brief 54 — P0 HOTFIX (the reserve): the app boots to red floaters and nothing else

**claude-opus-5.5.** The founder put on the headset this morning on the brief-53 build and
reports: "right now, i only see some red floater on the air, no way to play anything or
control anything."

Live forensics from the running process (pid 7071, 09:57):
- **ZERO Unity log lines** — no `[GOLIATH]` anything, no boot lines, nothing from the engine.
  The process lives and its native layer talks to system services, but Unity never produced a
  single Debug.Log — the engine did not reach its first scene log.
- `SlamAnchorServer` connection reports **disconnected** (`IsConnected is false`) in the app's
  RIPC lines.
- No FATAL, no crash — a silent dead boot with some red particle effect rendering.

This is the P0 video-blocker the reserve exists for. Fix nothing else. Budget is the
hotfix reserve — be surgical.

## The hunt

1. **Reproduce off-head:** launch, capture the first 60 s of logcat + a metacam screenshot at
   10 s, 30 s, 60 s. Confirm the zero-Unity-logs signature.
2. **Find the silent death:** with zero logs, the engine is dying before the first scene's
   Awake — candidates, in order: an IL2CPP/native init hang in the new Kokoro/sherpa load
   path (53's swap — if the model load blocks the main thread at boot, the engine never
   reaches the scene: check whether the AI banks load at startup now); the intro state (53's
   cinematic) blocking on something before the HUD; an XR/metal init failure after the
   lighting changes; a permission wait that never resolves (scene/mic were pre-granted —
   verify they actually held on this install).
3. **Fix it so the boot is loud again:** the engine must log its boot sequence, the
   `[GOLIATH room]`/fps lines must flow within seconds of launch, and the founder must land
   in the playable scene — hands tracked, HUD up, objective line showing, no red-floater
   limbo. Whatever subsystem caused the silent hang loads LAZILY or fails gracefully — the
   boot never waits on models, scans or microphones.
4. **The red floaters:** identify what renders them (an orphaned particle system that starts
   outside the scene flow?) and make sure nothing visual plays before the scene is live.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the boot logcat showing the full loud boot within seconds, a screenshot of the
playable scene from the metacam at launch, and the one-sentence root cause. The founder's
morning verdict ("no way to play anything") is the failure; the acceptance is them playing
within 30 seconds of launch. One brief per turn — fix, prove, report, stop.
