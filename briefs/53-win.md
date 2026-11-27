# Brief 53 — THE WIN BRIEF: the last feature build (everything that wins, nothing that doesn't)

**claude-opus-5.5.** Budget reality, the founder's words: "we have 4000 credit, we used 3400
and nothing looks polished right now, this can't win. we have to do somethings martly."
This is the LAST feature dispatch; after it, one P0-hotfix reserve remains and the project
pivots to the submission (video, Devpost, writeup). Scope is final — nothing enters this
brief after dispatch.

## 1. The marching troop; never random (the founder: "a troup of ghosts matching toward the
users (not randomly)... never random")

- **Formations:** the wave spawn system becomes choreography — signature scenes, the first of
  which is THE TROOP: a column of the dead marching in file toward the player from the far
  approach, rank after rank, limbs swinging in desynced unison (51's desync stays —
  coordinated like soldiers, not cloned), drums-and-bone cadence, banners of rags. A troop
  of 8-12 in file is the single most demo-able image in the game.
- **Every wave is a scene, chosen deliberately** (see the Director below): troop march,
  swarm rush, archer volley, smug duel, a breather. No random scatter ever again.

## 2. The live LLM Director (the founder: "an llm that is live at play time to know how to
keep the user engage")

The on-device Qwen (already running for conversations) becomes the show-runner:

- The Director feeds it a compact game-state summary every ~20 s: seconds since the player's
  last kill, the player's idle/head motion, live ghost count, recent verbs used, health
  pressure — and asks it to choose the NEXT SCENE from a fixed palette (troop / swarm /
  volley / smug duel / breather / ambush-from-the-arches) with one line of why.
- **Structured choice only** — the LLM picks from the palette and its reasoning line logs to
  logcat (`[GOLIATH director] state X -> chose Y: reason`). Execution is the existing
  deterministic Director machinery (tokens, sectors, phases stay). The LLM never generates
  free-form gameplay — it directs the show.
- Prompt: short, tuned for engagement ("bored player -> spectacle; pressured player ->
  breather; victorious streak -> smug duel"). This is the pitch: the ghosts think AND the
  game directs, on-device, offline.

## 3. The art essentials ("world-class, not childish" — the two biggest levers only)

- **Lighting drama:** ghost world — near-darkness, motivated candle/lantern pools, deep
  falloff, fog depth; real room — the head-lamp dims to a key + cool fill so creatures
  emerge shadowed, not evenly lit.
- **The cinematic grade:** slight desaturation, crushed blacks, cold shadows/warm highlights
  in post on the world mode. No other art tasks in this brief — the founder reviews the
  result on device and the existing sheets.

## 4. Kokoro (the founder: "use kokoro for high quality sound")

Swap piper for Kokoro-82M in the sherpa-onnx stage (brief 50's spec: model swap, voice packs
per theme, latency measured, A/B WAVs in the report). This plus the narrator is the voice
quality bar for the video.

## 5. The story sliver (ONE setting, the intro, ONE duel)

- The cathedral is the setting. The 1-minute intro (design/intro-script.md — already written)
  plays in-engine through it at the batch's quality bar, explaining what's going on and the
  mission: eradicate.
- **The featured duel: the Bone Baron** — his backstory in his taunts and his conversation
  persona; a boss-energy fight in the cathedral (smug, hp 5, the roast is the fight).
- The ten-settings structure is CUT from this build (the idea lives in briefs/49 for
  post-submission). Story mode = intro + cathedral + Bone Baron; endless = the Director-led
  show in the cathedral or the real room.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: a troop-march screenshot (the money shot), 5 Director decision log lines
(state -> choice -> reason), the Kokoro A/B WAVs + loop latency, the intro capture, the Bone
Baron duel capture, the graded lighting screenshots, and a 15-minute stability soak with all
systems live at 90 Hz. One brief per turn — after this, only the hotfix reserve remains.
