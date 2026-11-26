# Brief 46 — HOTFIX: the renderer must never stall (kill the boundary call); the mic must not read −120 dBFS

**claude-opus-5.5.** The founder played brief 44's final build and reports: "the games also
just die not sure why." The forensic sequence from their session (pid 29058, 26 Nov):

- 16:46:28 — `E OVRPlugin: [XRCMD][failure] [XR_ERROR_RUNTIME_FAILURE]:
  xrRequestBoundaryVisibilityMETA(...)` — the boundary-visibility suppression (brief 39's
  purple-orb fix).
- 16:48:51 — `[GOLIATH fps] 33.1 fps, mean 30.25 ms ... app cpu 30.24 ms, gpu 0.00 ms, gpu
  util 0%` — the CPU grinds, **the GPU presents nothing**: the compositor stalls and the game
  dies on screen while the process lives.

That is the game-killer. This is a surgical stability hotfix — nothing else.

## 1. Remove the boundary-visibility call (or make it unconditionally safe)

- The purple orb was a cosmetic annoyance; a stalled renderer is fatal. **Remove the
  `xrRequestBoundaryVisibilityMETA` suppression entirely**, OR keep it only behind a
  runtime-capability check AND a once-per-session try that silently gives up on the FIRST
  failure — never retries, never errors into the frame loop.
- If removal brings the purple boundary orb back: accept it (log it, note it in the report)
  and we decide cosmetically later. Never trade a rendering stall for an orb.

## 2. Find the stall mechanism

- Confirm the causal chain: does the boundary call's failure leave the XR session in a state
  where the compositor stops accepting frames? Reproduce in a soak: launch, wait through the
  call, watch `[GOLIATH fps]` for the gpu 0.00 signature over 10+ minutes. Fix whatever holds
  the frame loop after the failure (a stuck async call, a compositor layer left requesting
  visibility, a session-state change we don't handle).
- **Acceptance: a 15-minute soak with zero gpu-0 frames and zero fps dips below 85**, logged
  from launch to end, plus the boundary line absent or clean.

## 3. The mic reads −120 dBFS

The same session's `[GOLIATH ear] mic live: ... peak -120.0 dBFS` — the capture is dead
silence (43's fixes were to land here; they did not hold). Root-cause: the AudioRecord
routing/init, or the permission being granted-but-inactive after the reinstall (log the
permission AND the recorded peak every 5 s). The argue loop cannot work on a dead mic. Accept:
a soak with a played sound into the room shows real peaks (>−60 dBFS) in `[GOLIATH ear]`.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore after every check;
never force-stop their live session); install exactly ONCE, as the FINAL action — this build
IS the install, nothing ships after your verification except the report.
Deliverables: the 15-minute soak log (gpu never 0, fps never under 85), the mic peak lines, and
the boundary line's absence. One brief per turn — fix, prove, report, stop.
