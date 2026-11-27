# Brief 49 — story mode: the intro, ten settings, featured ghosts with histories

**claude-opus-5.5.** The founder, 26 Nov, verbatim:

> i dont see the beginning, this should be very high quality story that explain to the user in
> 1 minute what is going on, and what they need to do (eradicate all ghosts in this settings),
> create 10 beautiful settings that the user can't refuse such as
> "F:\unreal\projects\ElectricDreamsEnv" or "F:\unreal\projects\CitySample" or any other
> learnable from "F:\unreal\projects", make the ghost is a couple of them each with a back
> story (besides the never-end mode with never end small monsters)

Runs after the batch (48) reports. This is the story mode on top of everything the batch
ships. The goal file already binds the two-mode structure; this brief builds it.

## 1. The opening (~1 minute, very high quality)

- Explains WHAT IS GOING ON and WHAT THE PLAYER MUST DO: the dead have risen setting by
  setting; you are the giant; eradicate every ghost in each place to put them down for good.
- In-engine, through the first setting (the cathedral from 48), with the same craft bar as
  everything else: strong one-image-per-line narration (the TTS narrator), camera moves,
  candle-and-fog drama, the title **GOLIATH** landing hard. Script to `design/intro-script.md`
  for the founder BEFORE recording. Skippable; replayable from the menu.

## 2. Ten beautiful settings (study the UE5 samples, ship our own)

- **One setting per death-theme**, each a distinct authored arena the player can't refuse:
  The Drowned — a sunken shipwreck deck tilted in black water; The Hanged — a gallows field
  under a bruised sky; The Plague-Dead — a lantern-lit plague street; The Dismembered — a
  battlefield surgeon's tent; The Buried Alive — a catacomb of stacked coffins; The Burned —
  a burned-out village under drifting ash; The Starved — a famine manor's empty banquet hall;
  The Anatomised — a candlelit anatomy theatre; The Frozen — a frozen fjord ice cave; The
  Grand Dead — a colossal bone throne room (the finale, The Last Giant).
- **One procedural environment system, ten themes** (the parts-library way: stone/timber/
  ice/bone/coffin/ship parts, fog planes, candle and lantern sets, sky cards). Study
  `F:\unreal\projects` (ElectricDreamsEnv, CitySample, the rest) for craft — composition,
  lighting drama, fog and scale — STUDY ONLY, no Epic assets ship; log the study.
- Each setting loads from the menu (the readable, movable, pinch-able menu from the goal);
  settings unlock in order or all at once — founder's call at test.

## 3. Featured ghosts with back stories

- **A couple of FEATURED ghosts per setting** — the theme's mini-bosses (Bone Baron in the
  catacombs, Grave Gus in the throne room, etc., drawn from the bestiary's designed five plus
  one strong theme creature each setting): each gets a short back story, told three ways —
  in the setting's intro beat (one or two lines of narration as their arena opens), in their
  smug excuse/tell taunts in-game, and in their AI conversation when held (their persona
  prompt carries the history; they answer questions about how they died).
- Their backstories land in `data/bestiary.json` (extend the records: `backstory` lines)
  and in `design/bestiary.md`.

## 4. The mode structure

- **STORY:** pick a setting → the 1-minute-per-setting intro beat → the theme's ghosts spawn
  from the setting's authored strata (walls, wrecks, coffins, ice) → **eradicate them all**
  → the featured pair appears (taunt, boss energy) → eradicate → the next setting unlocks.
- **ENDLESS:** today's Director-driven waves in any setting or in the player's real room —
  never-ending small monsters, always available from the menu.
- All verbs, spells, holds, the Director, the menus and the AI work identically in both.

## 5. The interest layer (the runner's design answer to "how to make this interesting")

- **The SPARE choice:** some ghosts surrender mid-fight — they stop attacking, cower, plead in
  their own voice. Spare one (release it gently, do not kill) and it flees through a tear; a
  rare few return later and fight FOR the player once. Crush a surrendered one and the next
  wave whispers about you (the grumbles carry it). The choice is the content.
- **Interrogation:** holding a featured ghost, especially upside down, loosens its tongue —
  its AI persona takes questions about its history, its lie, the setting's secrets. The
  conversation becomes a mechanic.
- **The Last Giant finale inversion:** the story mode's final boss is the bestiary's
  "The Last Giant" — the ONE ghost rendered larger than the player (call it 2-3× player
  height). The whole game you were the giant; the finale is the moment something makes you
  feel small. Beatable with everything you have — the spells, the bubble, the black hole —
  but the power fantasy inverts for the last fight. The memorable ending; the clip that
  spreads.
- **Verb puzzles per arena:** each setting's spawn mix and geometry favors different powers
  (shipwreck = swarm → bubbles; theatre = leapers → claps; fjord = ice → thrown-ghost bank
  shots). Ten arenas, ten answers to "which of my powers is right here?"

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the intro script + capture, one screenshot PER SETTING (10 beautiful frames —
these are also the trailer's b-roll), the featured-ghost backstories in the report, the
eradicate-flow soak, and 90 Hz held in the heaviest setting. One brief per turn — then stop.
