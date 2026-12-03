# Brief 74 — no player, no intro; no player, no game (2 Dec 2026, EST)

Founder reports (2 Dec, while testing b73):

- "game should not intro or play without player"
- "i dont see my hand when the menu show up, hand sometime lost, there is no ghost right now,
  nothing is going on, where is the intro"

## Root cause (logcat + source)

The b73 deploy was launched from a PC shell while the headset lay on the desk. Logcat shows
"proximity sensor OFF for 125.3 s", "game paused True, timeScale 0.00", and CombatDirector stuck at
"encounter 0, alive 0/4". The proximity pause (brief 40) froze `Time.timeScale`, but the intro's
beat loops run on `Time.unscaledTime` — exactly so they survive a pause. Brief 56 had already
patched `StoryMode.Wait()` to hold during a pause, but every raw `t0 = Time.unscaledTime` loop was
NOT patched: the title slam (`TitleFirst`), the candle and fog builds, the dolly, the closing
title slam, and the blood holds all advanced on raw unscaled time while nobody was wearing the
headset. `TitleFirst` completed silently, then the intro froze at the first patched `Wait(6f)` with
`CombatDirector.Hold = true`. Result when the founder put the headset on: mid-intro with no title
("where is the intro"), the lure held ("no ghost right now"), nothing progressing.

Hands: "HAND_TRACKER: client does not have access (app ops or VR focus)" — hand rendering is only
granted while the app holds VR focus; when the Meta system menu is up the game loses focus and the
hands vanish. That is OS behavior, not game code.

## Changes (My project only)

`Assets/Scripts/StoryMode.cs`:

- `BeginLater()` — the opening now HOLDS at zero while `GameManager.Paused` (headset off), logged;
  it starts the moment the player puts the headset on. The intro can never play to an empty room.
- Every raw `t0`/`th0` beat loop freezes during the pause (`t0 += Time.unscaledDeltaTime`), same
  recipe brief 56 used in `Wait()`: the candle build, the fog reveal, the dolly, both title slams,
  both blood holds. A headset-off moment mid-intro holds the intro exactly where it is; it resumes
  on wear.
- The drip cycle in `Update` and the pinch-skip are untouched (cosmetic / requires tracked hands).

## Verification plan

- Launch from shell with the headset on the desk: expect `[GOLIATH intro]: the opening HOLDS: no
  player wearing the headset (proximity pause)`; no SOAK SHOT intro beats; director stays held.
- On wear: "the player is here: the opening begins", the title slam logs, beats progress, ghosts
  spawn after the intro.

## Status

Code complete. Built + deployed + verified: PENDING.
