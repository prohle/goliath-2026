# Brief 64 — TEN NIGHTS: the campaign, the surge, the LLM in the show

**kimi-work (the agent), 1 Dec.** The founder, verbatim:

> the games seems to be lack of excitement or story flow, and the scene should come to the users.
> what is your thought to instill level and fun? — make goliath fun, sellable, and full of
> surprises and levels, ensure the use of llm within the games including tts and stt

Brief 37 designed Ten Nights and the blood pipe; neither was built. Brief 44 removed lives and the
game over. This brief builds the campaign under brief 44's law: **a night is never failed, only
cleared** — stakes live in the surge (power, not health), the bosses, and the unlock.

## The campaign (NightsManager, registered by GoliathAssembly)

- **One night = one theme = 3 of the Director's encounters.** `WaveManager.ThemeLock` constrains
  every pick (and the troop's theme) to the night's block of ten creatures: 1 The Drowned →
  2 The Hanged → 3 The Plague-Dead → 4 The Dismembered → 5 The Buried Alive → 6 The Burned →
  7 The Starved → 8 The Anatomised → 9 The Frozen → 10 The Grand Dead.
- **Even nights close with their mini-boss duel** (Scene.Baron, `director.Forced`): 2 GRAVE GUS,
  4 BANSHEE BILL, 6 MUMMY MOOSE, 8 GRAVY SHERYL, 10 THE BONE BARON. The duel outranks the
  ShowRunner's LLM pick (`NightsManager.RequestScene`, asked after story mode). The night clears on
  the duelist's death; a 60 s watchdog clears a duel that never formed — never a stuck campaign.
- **Between nights**: an 8 s breather card, then the next night. Progress and the unlock persist
  (`goliath_night`, `goliath_blood_night`). Night 10 cleared = **BLOOD NIGHT** unlocked: the theme
  lock lifts, all 100 march, endless — the reward for the campaign, not the whole game.
- The scene comes to the player as before (the room is the habitat); now it comes THEMED, named, and
  escalating — the HUD objective carries the card ("NIGHT 4 / 10 — THE DISMEMBERED").

## The surge (the blood pipe, brief 44-safe)

Kills pour the pipe (+12% a kill), bites taken drain it (−15%). Full = **the surge vents**: every
smug ghost on the board cracks at once, the pipe spends to 40%. Head-anchored bottom-left readout
(brief 37's corner), text set only on change (brief 26's TMP lesson). No lives, no game over:
aggression is the strategy, hiding just drains you.

## The LLM in the show (brain + voice, on-device)

- **Every night opens with a threat written at runtime** by the 0.5B brain (a hand slot, only while
  nobody holds a ghost and the brain is idle — the ShowRunner's DirectorSlot is never clobbered),
  shown on the telegraph line and SPOKEN by the narrator's voice pack (LocalAI.Speak). No brain /
  busy → the theme's written line, logged.
- **Boss taunts are generated in the boss's own persona** (name, theme, backstory; the bestiary's
  first taunt as the few-shot) every 9-13 s, spoken in ITS voice pack from where it stands, bubbled
  above it. Brain busy → the bestiary taunt, logged.
- **The crack confesses**: when the duelist's smugness breaks, it confesses its bestiary truth in
  its own words (LLM, the written confession as the fact and the fallback).
- STT/TTS for the held-ghost arguments are brief 28's pipeline, now on the fast brain (brief 63).

## Verify

`-e goliath_soak`-style room play: `[GOLIATH nights]` lines show the theme lock engage at play
start, three `encounter n/3` counts, the duel ask on even nights, the clear card, the unlock on
night 10 (set `goliath_night` via a fresh PlayerPrefs or play it). The surge line appears
bottom-left; a full pipe vents with `[GOLIATH nights] ... THE SURGE`.
