# Brief 53 report: the win brief

## Status
- **Built, not installed.** The Unity batch build passed: "Result Succeeded, 0 error(s)", APK 1381.7 MB at `My project/Builds/goliath.apk`.
- **The Quest was not on adb this session.** `adb devices` listed only `57171FDCQ00BFR`, which is a Pixel 10 Pro XL phone. Nothing was installed on it, and the founder's headset was never touched.
  - Because the device was missing, `build-and-install.ps1` could not run: it stops at its device check. I ran its two middle steps by hand instead: `fetch-ai.ps1`, then Unity `GoliathAssembly.FullPipeline` with the script's own arguments.
- **Still owed from the device:** the troop screenshot, the five Director log lines, on-device Kokoro latency, the intro and Baron captures, the graded screenshots and the 15-minute soak at 90 Hz. Nothing here has been seen or measured on the headset.
- **To finish the brief (one install, as the final action):**
  1. `.\unity\build-and-install.ps1`
  2. `adb shell am start -n com.intentionalstudio.goliath/com.unity3d.player.UnityPlayerGameActivity -e goliath_b53 1 -e goliath_rec 60`
     - `goliath_b53 1` runs the story unattended. It logs `[GOLIATH b53] SOAK SHOT` at intro-black, intro-hall, intro-column, intro-title, troop, baron and baron-death. After the Baron dies it carries on as the endless show, so the soak continues.
  3. Pull logcat. Grep it for `[GOLIATH director] state`, `[GOLIATH troop]`, `[GOLIATH voice]`, `[GOLIATH light]` and `[GOLIATH story]`.
  4. Screencap at each SOAK SHOT line, then restore quiet: force-stop and restore the proximity sensor.

## 1. The troop and the scenes (never random)
- **Scenes replace the old cycle.** Every encounter after the opening Tease is now a scene: troop, swarm, volley, smug duel, breather or ambush. The story adds the Baron duel. The old Tease, Crossfire, Climax, Breather timer cycle is gone.
- **Each scene sets its own numbers:** its token phase, its cap, how many ghosts it spawns and a time limit. After each scene there is a 5 s quiet beat, then the next pick. Tokens, lanes and tears are unchanged.
- **The troop** (`Troop.cs`, plus `CombatDirector.PlanTroop` and `TroopTick`):
  - **Route:** the Director casts rays at floor, knee and chest height along 7 bearings in the front arc. It picks the longest clear straight line; dead ahead wins a near tie. If no line is long enough, the scene becomes a swarm.
  - **Entry:** one tall tear opens at the far end. 8-12 ghosts file out of it, two abreast, rank after rank. All are walkers, from one theme where enough are free.
  - **March:** 0.3 m/s to a halt 1.3 m from the player. Every gait is pulled into the troop's step, each with its own ±0.08-cycle offset, so they march in step without moving identically (brief 51's desync stays).
  - **Sound:** a drum thump on every step, alternating pitch, and a bone clatter on the off-beat.
  - **Banners:** the front rank carries two: a bone pole and a crossbar with a torn red rag that sways.
  - **Breaking up:** at the halt the drums stop. The ranks break front first, 1.3 s apart, and come in as ordinary ghosts; tokens still gate attacks. A trooper you grab, stun or kill leaves the column, and the rest keep marching.
- **Population.** The founder's constant 4 still holds for the lure and the Tease. A troop allows its own count + 2. A swarm allows 6.
  - **Risk:** a 12-ghost troop at 90 Hz is unmeasured. If the soak shows dips, lower `troopMax` in `CombatDirector`'s inspector fields.

## 2. The live LLM Director (`ShowRunner.cs`)
- **Every 20 s of play,** the on-device Qwen gets a one-line state and picks the next scene. The state has: seconds since the last kill, head motion and idle state, ghosts alive, the last four kill verbs, attacks taken in 30 s, kills in 20 s, and the last scene.
- **Its own brain slot.** `libgoliath_brain.so` was relinked with three KV slots: 0 and 1 for the hands, 2 for the Director. Its persona and two worked examples are read into the cache once.
- **Structured choice only.** The reply is parsed for the first palette word; the text after the dash is the reason. The Director's existing code executes the pick.
- **It never gets in a held ghost's way.** It asks only when nobody is held and the brain thread is idle. Otherwise the same rules as the prompt decide: bored → spectacle, pressured → breather, streak → smug duel, never the same scene twice.
- **Log format:** `[GOLIATH director] state [since_kill=… head=… alive=… verbs=… hits_taken_30s=… kills_20s=… last=…] -> chose troop: <reason> (llm, … ms | rules: <why>)`.

## 3. The art essentials
- **Ghost world lighting:**
  - Baked ambient and moon light are roughly halved (`WorldSettings.Defaults`).
  - Candle pools fall off cubically at 1.6x the strength (`WorldMode.Bake`), so the space between candles is near-dark.
  - The four candle pools nearest the action now light the ghosts too, with the candles' own flicker (`GoliathPools` in the ghost shader, fed by `Cinematic.cs`).
  - The head-lamp drops to a faint cold key (0.3).
- **Real room lighting:** the head-lamp is a warm key at 1.0. A low cool fill (0.085/0.10/0.135) replaces the flat grey 0.16 ambient floor, so the shadow side of a creature is shadow.
- **The grade, ghost world only** (`Shaders/GoliathGrade.hlsl`): desaturation 0.22, black crush 0.035, a gentle S-curve, cold shadows and warm highlights.
  - It runs at the end of the ghost and world shaders, so there is no post-processing pass or extra texture.
  - Flames, shafts and motes stay ungraded so the crush does not erase the fog shafts.

## 4. Kokoro
- **What ships:**
  - **Live voices:** Kokoro-82M v1.0 int8 (`kokoro-int8-multi-lang-v1_0`, Apache-2.0, pinned SHA-256 in `fetch-ai.ps1`) runs the ghosts' live speech on-device, loaded by `voice_load_kokoro` in the rebuilt `libgoliath_voice.so`. 143 MB bundled.
  - **Fallback:** piper stays bundled and loads only if Kokoro fails, so a load failure is never silent. It is logged.
- **Voice packs by theme** (`LocalAI.ThemePacks`, ids checked against the model's own metadata). Within a family, the biggest creatures get the first pack:

| theme | packs (ids) |
|---|---|
| Drowned | am_onyx 17, bm_george 26, am_fenrir 14 |
| Hanged | bm_lewis 27, am_echo 12, bm_daniel 24 |
| Plague-Dead | bm_daniel 24, am_eric 13, bf_alice 20 |
| Dismembered | am_puck 18, am_liam 15, af_nova 7 |
| Buried Alive | am_adam 11, bm_fable 25, bf_isabella 22 |
| Burned | am_fenrir 14, am_michael 16, af_nova 7 |
| Starved | af_sky 10, af_nicole 6, bf_lily 23 (the breathy packs) |
| Anatomised | bm_fable 25, am_echo 12, af_sarah 9 |
| Frozen | bf_emma 21, af_river 8, bf_lily 23 |
| Grand Dead | bm_george 26, bm_lewis 27, am_onyx 17, af_heart 3 |

- **Special voices:** the narrator is af_heart (3) and the Bone Baron is bm_george (26).
- **Scripted lines are pre-rendered.** The narrator's and the Baron's lines were rendered on the PC with fp32 Kokoro (`tools/bake_narration.py` reading `data/narration.json`) into `Resources/Narration`: 23 WAVs. Full quality, no device cost.
- **Long live sentences are split.** A live sentence over 8 words is spoken in two halves at its first clause break, so the ghost starts talking sooner.
- **A/B WAVs** are in `reports/b53/ab/`: the same line through piper, Kokoro int8 and Kokoro fp32.
  - These were made **on the PC** with sherpa-onnx 1.13.8 (the device's version), 2 threads, i9-13900KF. They are not on-device recordings.

| line | piper | kokoro int8 | kokoro fp32 |
|---|---|---|---|
| baron (4.0 s audio) | 334 ms | 3096 ms | 2052 ms |
| narrator (2.0 s) | 221 ms | 1614 ms | 857 ms |
| drowned (2.9 s) | 310 ms | 810 ms | 1347 ms |

- **Latency risk.** On this desktop Kokoro took 0.3-0.8x the audio length to synthesise; piper took about 0.15x. The Quest's cores are slower, so a live reply could miss the ~3 s first-word budget.
  - The two-half split is the only mitigation in this build.
  - The 5× loop latency table (`[GOLIATH ear]` → `[GOLIATH brain]` → `[GOLIATH voice]` FIRST SPOKEN REPLY) must come from the device.
  - If it misses the budget, the hotfix is to reverse the load order in `LocalAI.Boot`, so piper runs live replies and Kokoro keeps the pre-rendered lines.

## 5. The story sliver (`StoryMode.cs`)
- **When it plays:** on first launch, from the gear's new STORY button (the RESCAN row is now half RESCAN, half STORY), or with `-e goliath_story 1`. A pinch held 0.4 s skips the intro.
- **The intro, about 60 s, in the cathedral, following `design/intro-script.md`:**
  - It opens on total fog and one altar candle.
  - The candles ignite from the altar toward the player while a 2 m eased dolly runs, and the fog draws back.
  - A tear opens down the nave and a six-ghost column files out, halts 2.5 m away and watches the player.
  - The ghosts sink into the floor.
  - GOLIATH slams in 5 m ahead, scaling 3x→1x in 0.18 s with a sub-bass thud and a candle gust. Then "Grab one."
  - Every line is narrated and captioned 2.2 m ahead.
  - The script's 6 px screen shake was left out: shaking the view in VR is a comfort problem.
- **The cathedral:**
  - The narrator tells the Baron's backstory, then: "His household comes first."
  - After the first grab, the household marches in as the troop.
  - Then the Bone Baron (092, hp 5, smug) steps out of his tear and says his entrance line.
- **The duel:**
  - He taunts every 9-13 s from his position (his three bestiary taunts).
  - He has a hit line when grabbed, and his confession when the roast cracks him.
  - Held, he argues live from a persona built from his backstory, taunts and confession, played as an aristocrat.
  - When he dies: his death line, the narrator's "Bones, Baron. Just bones.", then "The cathedral is quiet."
  - The Director then takes over as the endless show in the cathedral.
- **The other nine settings stay cut.** `WorldSettings.cs` still has only the cathedral.

## Files
- **New:** `Troop.cs`, `ShowRunner.cs`, `StoryMode.cs`, `Cinematic.cs`, `Shaders/GoliathGrade.hlsl`, `Resources/Narration/*.wav`, `data/narration.json`, `tools/bake_narration.py`.
- **Changed:** `CombatDirector`, `Ghost` (rank marching), `WaveManager`, `GameManager`, `GhostArgue`, `GhostGear`, `LocalAI`, `WorldMode`, `WorldSettings`, both GOLIATH shaders, `GoliathAssembly` (three new components), `fetch-ai.ps1`, `native/voice.c`, `native/brain.cpp`, the two rebuilt `.so` files and THIRD_PARTY_NOTICES (the Kokoro rows).
- **Mirrors:** `unity/Assets` copies are synced. `check-unity-cs.mjs` flags only its known false positive on `WaveManager.cs`.

## Not done or unproven
- Everything on the device: see Status.
- Frame rate with a 12-ghost troop plus the per-pixel candle pools on the ghosts.
- **The real-room troop marches on the floor,** then each ghost rises once its rank breaks. This bends brief 48's floor rule for the length of the march, because the brief asks for a column marching in. The founder should judge it.
- The Baron can tear in on a wall like any walker; the scene does not force his entry point.
- The world shader logs a harmless "potentially uninitialized variable (fragW)" warning: every code path returns.
