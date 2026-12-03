# Brief 65 — founder polish, 1 Dec 2026 (evening playtest)

Source: the founder's playtest notes, 1 Dec 2026 (America/New_York):

> remove the simple font Goliath at the beginning only keep the bloody title. I still dont hear the voice
> of the replying monster. Also, the reading to intro the games should be scary and 5 times louder. how
> does each level scene change? how do i know which level i am in. what is the use of the garlic and cross?

## What changed

### 1. The title is the blood, only the blood (StoryMode.cs)

`TitleFirst()` (the brief-63 name-first slam) and `Title()` (the closing slam) no longer show the plain
font at all: the text block stays at alpha 0 and only measures the dripping-blood card's bounds. The
blood card fades in *with* the slam (was: 1.2 s after it) and keeps its slow downward drift through the
hold. Fallback: if the `title-blood` texture is missing, the plain slam still lands — the name is never lost.

### 2. Monster reply voice: full volume + a failure the player can see

- `GhostVoices.SpeechGain` 1.0 → 1.6: with the 0.7 voice master, replies now clamp at **full** volume
  (was 0.7 — under the music bed, easy to miss).
- `GhostArgue.VoicePiece`: when Kokoro returns nothing, the HUD says
  *"X's voice broke — it still hears you. Try again."* A silent failure is no longer silent.

(Unchanged, verified on device at lunch: whisper STT → 0.5B LLM reply ~1.5 s → Kokoro TTS → ghost's own
voice. The inaudible-reply report is treated as a volume/salience failure first; the telegraph covers
the true-failure case.)

### 3. The narrator: scarier and 5× louder (StoryMode.cs)

- Every baked narration line runs once through a ×5 `tanh` soft saturator (loud without square-wave hash),
  cached per clip.
- The narrator voice is pitched to 0.85 — deeper, slower, menacing. `Say()` returns the *pitched* duration
  so beats and captions still line up.

### 4. Every night wears its own colour (NightsManager.cs, CombatDirector.cs, GameManager.cs)

"How does each level scene change / how do I know which level I am in":

- `NightsManager.NightTint[10]`: river teal, sallow, bile, blood red, grave dirt, ember, pale bone,
  surgical ice-white, ice blue, royal violet.
- The **night card** telegraphs in the night's colour (new `GameManager.Telegraph(line, s, color)` overload;
  the default colour restores on expiry).
- The **reality tears** the horde crawls from take the night's colour (`RealityTear.Accent`, read by `Paint`).
- The **surge pipe** reads `NIGHT 3 · SURGE ███░░` in the night's colour, always on the wrist-down HUD corner.
  Blood Night runs blood red everywhere.

### 5. The rack introduces itself (NightsManager.cs)

"What is the use of the garlic and cross?" — 25 s into night 1, a telegraph:

> The rack at your hip: GARLIC makes them flee its stink — the CROSS, held high, knocks them from the air.

(Mechanics unchanged, briefs 27/51: garlic aura repels ~0.8 m, thrown it stinks for 8 s; the cross held
over the chin bursts holy light every 2.5 s in a 75° arc, thrown it bursts all round and crumbles.
Wards push and freeze; they never kill — your hands do that.)

## Verification

- Compile: clean (batch, 0 errors), all scripts.
- On-device: pending this build's deploy (the lunch build verified briefs 63/64 markers).
