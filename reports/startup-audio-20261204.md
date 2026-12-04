# Startup preparation and spoken reply clarity — 2026-12-04

Implemented by Codex in the active Unity project.

- Before the normal boot intro, show Scan Space, Turn On / Test Audio, and Continue choices. The intro coroutine and watchdog both wait for this deliberate choice.
- Anchor the panel after the headset is worn. Use 0.4-second fingertip dwell, hover feedback, and release before another activation.
- Scan Space invokes the existing room setup flow; scanning remains optional.
- Audio restores audible in-game voice/master settings, requests microphone permission if needed, and plays an existing narration sample. System volume remains user-controlled.
- Show separate system microphone mute and speaker-volume guidance. The connected Quest reported `from system=true` for microphone mute during development; app permission cannot override it.
- Spoken replies use natural synthesis speed and playback pitch, bounded PCM gain with peak headroom, mostly non-spatial playback, and no trap low-pass muffling. Creature effects retain their spatial treatment when voice slots are reused.

Verification required on the worn Quest: see setup before intro; scan or continue without scanning; hear the audio sample; enable the system microphone; hold a ghost and speak; judge intelligibility and response delay. Compilation and installation alone do not verify these perceptual results.

Build verification: scripts compiled; Unity's final Gradle package task failed without a detailed cause. Re-running assembleRelease on the same generated project succeeded in 33 seconds (117 tasks). APK signing verification passed (v2). The resulting 825735927-byte APK was copied to My project/Builds/goliath.apk for installation.

## Automatic detection revision

Startup now performs audio checks without an Enable Audio button. The existing native microphone permission request runs first. Once resolved, a detected denied permission, system microphone mute, or zero speaker volume automatically opens Quest settings after a readable explanation. Settings open at most once per launch, and returning to the app refreshes microphone and volume status. Cancelling remains possible without an endless settings loop. The startup scan choice stays optional.

New startup and intro-choice text uses KillJuice.FontSizeFor (28–30 projected pixels), replacing raw 0.022–0.025 TMP font sizes. Hit regions were expanded to match. Verified that the connected Quest accepts Meta's documented VIEW intent to com.oculus.vrshell/.MainActivity with systemux://settings. Source: https://developers.meta.com/vr/documentation/android-apps/ps-system-deep-linking/
