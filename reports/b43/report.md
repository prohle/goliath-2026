# Brief 43 report

Installed once (build-and-install.ps1, 21:11, Unity exit 0, 0 errors). Soak: `-e goliath_b43 1 -e goliath_rec 45`, then force-stop, `automation_disable`, `debug.oculus.guardian_pause` back to 0. Log excerpt: `soak.txt`.

## 1. Sound
- On this build the mix is not silent. Launch line: `[GOLIATH audio] t=4.54: master 0.70 duck off (listener volume 1.00, game paused False, proximity sensor worn, trigger idle, timeScale 1.00)`. The per-second meter peaked between -7 and +1.6 dB while held ghosts screamed. No `SILENT MIX` alarm fired.
- WAVs: `goliath-ear-20261125-212915.wav` (45 s, 41 of 45 seconds over -20 dBFS, peak +2.4 dB) and `goliath-ear-20261125-213001.wav` (45 s, all 45 seconds over -20 dBFS).
- Fixed (likely mute causes, none reproduced): the pause duck needs the sensor off for 1 s with the head still and no hand tracked; any mute outside a pause is forced off and logged; AskMic waits in real time (a paused world used to hold the scaled wait forever). Bisect extras: `-e goliath_duck off`, `-e goliath_master 1.0`.
- Mic: `launch: RECORD_AUDIO checkSelfPermission 0 (GRANTED) ...`, then `mic open attempt 1: OPEN (Android audio input, 16000 Hz ...)`. Every attempt and failure is now logged, with a null-safe retry (this was brief 40's NRE).
- NOT proven: `[GOLIATH ear]` phrases from a played recording. The mic soak failed ("no held ghost started a conversation"). Two root causes were found on device and fixed in source only (compile-checked, **not on the headset**):
  1. Every lift queued a 6-7 s persona read, even after the ghost was let go. Twenty quick grabs meant minutes of backlog before the ghost in the hand could answer. Stale reads are now skipped (`LocalAI.CancelPrefix`).
  2. SmugRoast opened the same microphone with its own `Microphone.Start`, so each restarted the device under the other: GhostArgue's clip went stale and its `Microphone.End` silenced SmugRoast. GhostArgue now owns the mic and SmugRoast reads `GhostArgue.SharedMic`.

## 2. The held ghost
`SOAK hold PASSED`: largest rotation step held still 0.24 deg/frame; scale off its rest 0.00%; calm panic 0.00; carry swing 5.5 deg, settled in 0.7 s; panic 0.86 when squeezed toward the squish, 0.00 after release. Shots: `held-limp.jpg`, `held-sway.jpg`, `held-talk.jpg`, `held-panic.jpg`.

## 3. Face-height grasp
Cause: the eye ray rejected a ghost more than 12 cm nearer the eye than the fingers. A ghost on the glass, or a near-field overshoot, was never a candidate. New sight rule: within 55 cm of the eye, a ghost is taken when it sits within 14 deg of the pinch as seen from the eye, at any finger depth. Soak: 16/20. All 4 failures coincide with the founder's real hands grabbing the same ghost in the same second (11 real-hand grabs during the soak).

## 4. RESTART
`SOAK restart PASSED` (pinch on the button, no ghost grasped). Shot: `held-button.jpg`.

## 5. Glove
6% centre, a crisp dark 90% rim (smoothstep band), no glow. It is visible on the real hand in `held-limp.jpg`.
