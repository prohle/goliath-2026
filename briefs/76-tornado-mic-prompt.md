# Brief 76 — a thrown tornado grows; the mic prompt opens Settings (2 Dec 2026, EST)

Founder reports (2 Dec):

1. "the size of the tornado thrown is the same size grown on the player's hand" — the thrown vortex
   should dwarf the palm-grown one; it barely outgrows it.
2. "prompt the settings microphone to turn on for the game, it was working like that before" — the
   dead-mic note should not leave the user hunting for the switch; the game should take them there.
3. "I still dont see the intro" — b74's presence gate is on the device; the founder's session logs
   were lost to logcat rotation, so the b75 build adds the spawn-gate diagnostics to make the next
   session self-describing. No code change this brief.

## Changes (My project only)

- `Assets/Scripts/Spells.cs` — the thrown tornado grows into a room-scale vortex: flight height
  0.9–2.3 m → 1.2–2.6 m, top radius 25–60 cm → 35–90 cm, suck radius 0.8–1.7 m → 1.0–2.2 m (still
  charge-scaled; the palm funnel is unchanged so the grow-on-throw contrast is dramatic).
- `Assets/Scripts/GhostArgue.cs` — on the FIRST dead-mic detection (granted permission + pure
  digital silence, ~20 s), the game opens the headset's Privacy settings itself via
  `android.settings.PRIVACY_SETTINGS` (once per session, logged, with a HUD telegraph explaining
  the Microphone switch). Later detections remind only. Try/catch warns if the page does not
  resolve; the telegraph carries the manual path.

## Verification plan

- Launch from the headset: charge a tornado on the palm, throw it — the flight funnel visibly
  towers over the palm-grown one; the launch log prints the new funnel cm and suck radius cm.
- With the mic privacy switch off: after ~20 s of dead air the game opens the Privacy settings
  (log: "opening the headset's Privacy settings...") and shows the telegraph.
- Intro/spawn: watch for "THE OPENING begins", the blood card log, the lure sector/fallback line,
  or a "spawn GATE" line naming the blocker.

## Status

Code complete. Built + deployed + verified: PENDING.
