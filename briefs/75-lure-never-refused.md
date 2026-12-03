# Brief 75 — the lure that can never be refused (2 Dec 2026, EST)

Founder report (2 Dec, on b73): "there is no ghost right now, nothing is going on, where is the intro".
Logcat from the b74 play session (headset worn 21:42–21:45): the director prints
"Ready 0 s (encounter 0): tokens 0/0, queue 0; alive 0/4 (+0 tearing in, **max ever 0**), grants 0"
every 5 s — **no ghost was ever alive** through 250 s, in a window that included ~55 s of unpaused
worn play after the intro's end.

## Root-cause chain (evidence + source)

- The game only enters Playing on the first grab (`GameManager.OnGrab`); before that the director
  sits in Ready, where `SpawnTick` is responsible for the one lure — the ghost the prompt says to
  grab.
- The lure's spawn goes through the room-aware lane planner (`WaveManager.PlanDirected`) across 5
  lanes. Every lane can legitimately refuse (raycast distances, yaw-range conflicts, no wall/ceiling
  strata for the picked record). There was NO fallback: all-lanes-refused = no lure, forever, with
  the refusal logs (`[GOLIATH sector] no spawn point...`) invisible to the player — and in our case
  lost to logcat buffer rotation as well.
- `SpawnTick`'s early gates (paused / Hold / head pose / lane beat) were also silent, so a stuck
  `CombatDirector.Hold` is indistinguishable from a planner failure in the logs.

## Changes (My project only)

- `Assets/Scripts/WaveManager.cs` — new `PlanLureDeadAhead(rec, crawl, r)`: a dead-ahead "air" plan
  2.2 m out at eye height with **no room query at all**. Geometry can no longer refuse the lure.
- `Assets/Scripts/CombatDirector.cs` `SpawnTick()`:
  - If the 5-lane loop fails AND the spawn is the first lure (`Now == Ready && !LureAlive()`), the
    fallback plan tears in dead ahead, logged loudly ("THE LURE tears in DEAD AHEAD...").
  - Early-return gates now log a throttled (15 s) reason: `[GOLIATH director] spawn GATE: ...` naming
    paused / Hold / no head pose / lane beat — the next stuck session identifies itself in one line.

## Verification plan

- The founder relaunches from the headset. Expect: "the boot opens on the intro", then either the
  normal sector spawn log for the lure or the fallback line, then a tear + emerge log, then the
  prompt "Grab one." → first grab → `first grab: start` → PHASE Ready -> Tease.
- If any spawn gate holds, the 15 s gate log says which one.

## Status

Code complete. Built + deployed + verified: PENDING.
