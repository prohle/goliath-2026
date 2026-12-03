# Brief 78 — the silent intro death + the settings panel over the player's face (3 Dec 2026, EST)

The founder, 3 Dec: "when the game starts, there is no intro, in the past, the user can speak and the ghosts replied, what happened?"

## What the b77/b78 session logs proved

- Boot logged "the boot opens on the intro", then **~35 ms later a NullReferenceException in `StoryMode.Start`** — the `BeginLater` coroutine never started. No intro beats, no narrator, `CombatDirector.Hold` stayed true all session: the director logged "the intro/story holds every spawn" forever. Empty world, nothing to grasp, no one to talk to.
- **ROOT CAUSE (found via the b78 trace):** `Can't add component 'AudioEchoFilter' to Game because such a component is already added` — brief 73's `AddComponent<AudioEchoFilter>()` in `StoryMode.Start` collides with brief 70's identical line in `NightsManager.Start` (both narrators live on the shared "Game" object). The failed AddComponent returns null; the very next line (`echo.delay = …`) NREs and Start dies before the intro coroutine is ever launched. Broken since b73 (2 Dec) — every boot since had no intro.
- The mic was **live while worn** (peak −60 to −17 dBFS). RECORD_AUDIO is foreground-only on Horizon OS: headset off → digital silence. Those off-head dead windows tripped brief 76's privacy prompt, which **opened the Settings panel in front of the user** the moment they put the headset on (12:12:28). That panel was part of the "no intro" screen they saw.

## Fixes

1. **Get-or-add the echo in BOTH narrators** (`StoryMode` + `NightsManager`): whichever starts first creates the `AudioEchoFilter`; the second reuses it. Start completes, `BeginLater` launches, the intro plays.
2. **Opening watchdog, outcome-based** (`StoryMode`): the first b78 attempt tracked the coroutine's liveness flag — blind, because the NRE threw before it. The watchdog now tracks the OUTCOME: if the opening is owed (`openingDue`), the player is present (head trackable, unpaused), and no beat has started, Update calls `Begin()` directly (3 s cooldown; `Begin` no-ops if a beat already began). Insurance against ANY future silent death of the opening.
3. **Dead-mic detection never counts pause silence** (`GhostArgue`): a window is only "dead" when the game is unpaused AND focused. The privacy-settings prompt now can only fire while someone is actually playing with a genuinely dead mic.

## Verification

Deploy + fresh boot: the log must show NO `Can't add component 'AudioEchoFilter'`, no NRE, and `BeginLater running` followed by `THE OPENING begins` once the player is present.

## Addendum (3 Dec, 14:0x EST): sound + framing

- **No narration/music**: the saved mix was MUSIC 0% + VOICES 0% with MASTER 100% (zeroed by stray gear-slider grazes in earlier sessions) — total silence by "saved settings". `GoliathAudio.Load` now refuses that state once at boot (Music 60%, Voices 70% restored); a deliberate mute via MASTER 0 stays respected.
- **POV off-center**: the cathedral's root was placed on the room's derived play frame (brief 58) — a player not sitting in the room's middle sees the nave off-axis. `WorldMode.FacePlayerOnce` (set by StoryMode at the opening's start) makes that one placement center on the player's own eye and gaze instead. Gameplay keeps the play-frame pinning.
