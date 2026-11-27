# Brief 56 — THE BEGINNING (the final pass): the game opens with its intro; "Grab one." learns when to leave

**claude-opus-5.5.** The founder's test verdict on the final build, verbatim:

> i dont understand why the wording grab one constantly show on user view. also, there is no
> introduction of the game, there is no navigation or clue on how to move up. where are the
> beginning?

This is the last feature dispatch before freeze. Budget: the remainder of the reserve. Two
fixes and a verification sweep.

## 1. The game opens with its beginning

The 1-minute intro (brief 53's story sliver — the cathedral drift, the narrator, the mission)
was built but never wired to the boot. **Wire it:** on launch, after passthrough/XR is up, the
intro plays FIRST — the cathedral, the narration, the mission ("the dead have risen; you are
the giant; eradicate them all") — skippable with any pinch, ~60 s at full quality. Then the
game fades into the play state (the player's room by default, the cathedral if story mode
was chosen from the menu).
- First launch: unskipped. Later launches: skippable from second one; a "story" button on the
  menu replays it.
- If the intro as-built is incomplete or broken, repair it to its brief-53 spec — this is the
  video's opening beat and the judges' "show the project working" hook; it must land.

## 2. "Grab one." — show once, then leave

The Ready-state prompt currently persists constantly in view. Fix: it appears after the intro
(or 3 s post-skip), stays until the FIRST successful grab (which starts the game, as the
design already says), then it is gone for the session. It never overlaps the intro. If the
prompt is surviving grabs, the grab-to-start signal is broken — find and fix that first (the
founder grabbing a ghost should dismiss it instantly).

## 3. Onboarding after the beginning (the founder: "no navigation or clue")

The coaching lines (brief 51) must actually fire after the intro, once each, in order:
first ghost in reach → "Pinch to grab" (replaces the static prompt); first palm-up held →
"Charge the tornado"; first circle drawn → "A black hole opens"; first ward spotted →
"Garlic and cross on the rack"; first ghost held near the face → "Talk to it — it answers."
Verify each fires exactly once per session and disappears after ~4 s. The objective line
persists ("ERADICATE THE DEAD — N remain" / endless counters).

## 4. Verification sweep (the founder's five from the previous test, re-proven)

Scene visible in BOTH modes (room passthrough + cathedral), the galaxy throws from the left,
ward momentum throws with effects on landing, the travel drift at transitions, the chime at
sane volume. If any of the five regressed, fix within this pass.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the intro's capture (it IS the first 60 s of the demo video's B-roll), the
prompt lifecycle log (appears once → dies on first grab), the five coaching lines firing,
and the five-item sweep re-proven. One brief per turn — then the build FREEZES for filming.
