# Intro choices — 2026-12-04

Implemented by Codex in the active Unity project (`My project`).

- Separate right-side Resume Night, Restart from Night 1, and Skip Intro targets.
- Deliberate 0.4-second fingertip dwell; moving between targets resets the dwell.
- Existing two-hand pinch remains an intro-only skip gesture.
- Resume is offered only when a saved night exists and starts play after the intro exit transition.
- Restart resets only campaign night, Blood Night, and assault checkpoint keys; settings remain intact.
- Cleared assaults persist within their matching night. A pending champion remains due after resume.
- Headset removal/re-wear uses the existing live pause/resume path, preserving the active encounter in memory.

Limitation: a process restart resumes the last cleared-assault checkpoint, not serialized individual enemy positions and health. Mid-encounter disk restoration is not implemented by this change.

Device acceptance: select each choice using either index fingertip; ensure sliding between rows cannot complete another row's dwell. Clear an assault, relaunch, Resume and check the cleared count. Restart should return to Night 1 with zero cleared assaults and preserve sound/mode settings. Skip must not award progress. Removing/re-wearing during a fight must resume the same living enemies.
