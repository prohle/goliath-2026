# Brief 78 — the silent intro death + the settings panel over the player's face (3 Dec 2026, EST)

The founder, 3 Dec: "when the game starts, there is no intro, in the past, the user can speak and the ghosts replied, what happened?"

## What the b77 session logs proved

- Boot logged "the boot opens on the intro" (12:05:29.804), then **34 ms later a NullReferenceException in `StoryMode.Start`** (IL2CPP-stripped stack) — the `BeginLater` coroutine never survived its first frame. No intro beats, no narrator, `CombatDirector.Hold` stayed true all session: the director logged "the intro/story holds every spawn" forever. Empty world, nothing to grasp, no one to talk to.
- The user wore the headset 12:12:25–12:12:51 (proximity WORN, head tracked, room scanned: 17 anchors) — and still saw no intro, because the coroutine was long dead.
- The mic was **live while worn** (peak −60 to −17 dBFS). RECORD_AUDIO is foreground-only on Horizon OS: headset off → digital silence. Those off-head dead windows tripped brief 76's privacy prompt, which **opened the Settings panel in front of the user** the moment they put the headset on (12:12:28). That panel was the "no intro" screen they saw.

## Fixes

1. **Opening watchdog** (`StoryMode`): `openingDue` / `beginLaterAlive` track the `BeginLater` coroutine. If the opening is still owed, its coroutine is dead, and the head is trackable, Update restarts it (2 s cooldown against crash-on-start spam). The deliberate no-head fallback clears `openingDue`, so no restart loop.
2. **Dead-mic detection never counts pause silence** (`GhostArgue`): a window is only "dead" when the game is unpaused AND focused. The privacy-settings prompt now can only fire while someone is actually playing with a genuinely dead mic.

## Verification plan

Deploy, then a worn session should log `WATCHDOG: the opening's coroutine died` (if the NRE recurs) followed by `THE OPENING begins` — or simply the normal opening path. UNVERIFIED until the founder wears the headset.
