# Brief 28 — the local AI: the ghost argues with you (STT → local LLM → TTS)

**claude-opus-5.5.** The founder's directive (23 Nov 2026), verbatim:

> remember to implement a small local ai model so the ghost can argue with you? meaning speech to
> text then it reply with llm then text to speech

This is the flagship demo moment of the entry, and the completion of the chimera: haiku wrote the
ghosts' souls (the grumble corpus), **a local LLM carries them** — the ghost you hold up to your
face hears you, thinks, and argues back, entirely on the device. No network, no API keys, no cloud:
the AI is inside the game. Write this into `.kiro/steering/product.md` when it lands.

## The loop

Hold a ghost up (grab exists from brief 26; gaze from brief 26 makes it look at your eyes):

1. **You speak.** Mic opens while a ghost is held; energy-based VAD (silence ~1 s) ends the phrase.
2. **Speech → text.** On-device transcription.
3. **Text → reply.** A small local LLM, in the creature's own voice, streaming.
4. **Reply → speech.** Creepy spoken output; the reply text also streams into the existing
   grumble bubble (KillJuice.MakeText) token by token, so the argument reads even with audio
   muted.

Latency budget, phrase in to first spoken reply: under ~3 s on device — **the thinking beat counts
inside it**: on hearing your phrase the ghost LEANS IN, eyes dart, sucks air through its teeth
(0.5 s of character, not a loading bar), then snaps the reply. Ghost replies are short
(1–2 sentences, ~40 tokens max) — it argues, it does not lecture.

## The ghost hears three ways (voice never gates the fun — noisy rooms and shy players)

The mic is ONE input, never the gate. A held ghost always has a conversation going, fed by:

1. **Your words** — the STT → LLM loop above.
2. **Your voice's energy** — VAD already measures loudness and duration at zero latency, no STT
   needed: a shout makes it cower mid-word; a long rant makes it roll its eyes and wait you out;
   silence makes it fill the void — it monologues, mocks your silence, and if you hold TWO ghosts
   at once they argue with each other. The shy player gets a full comedy routine uncut.
3. **Your hands** — it feels being held: shake it (fast held motion) and it scolds; dangle it
   upside down and it protests; squeeze toward the squish threshold (brief 26) and it yelps and
   backpedals mid-sentence.

**Fast-path interjections:** common shouts ("yes", "no", "liar", "shut up", its own name,
laughter) are answered instantly from the grumble corpus without the LLM round trip — the loop
always feels snappy even when the model is thinking.

**Interruption is a feature, not a bug:** a squeeze-pop mid-word cuts the TTS instantly (the
squish squeak overrides the voice). Killing the ghost as the punchline is the intended move —
the rudest possible interruption. Brief 29 makes it the core loop.

## Tier 1 (the spec): all three stages on-device, native

Three C/C++ libraries, built for Android arm64-v8a with Unity's NDK, loaded as native plugins,
called from C# via P/Invoke (IL2CPP-safe). All models bundled in the APK (~650 MB total — Quest 3
sideload handles this; no first-run downloads, the demo never depends on a network):

- **STT: whisper.cpp, `tiny.en` quantized (~75 MB).** 16 kHz mono AudioRecord feed, phrase-by-
  phrase (the VAD frames the utterance, whisper transcribes it in one shot).
- **LLM: llama.cpp, `Qwen2.5-0.5B-Instruct` Q4_K_M (~400 MB),** temperature high-ish, max tokens
  ~40. Runs on a background thread (never the main thread); stream tokens to the bubble.
- **TTS: piper (~30 MB low-quality English voice + onnxruntime).** Pitch/formant-shift the output
  per creature (pitch from size, timbre from archetype — same mapping as brief 27's voice table)
  so one voice model serves all 100.

**The persona (this is where the bestiary pays off):** the system prompt is built per creature
from its `data/bestiary.json` record — name, theme, appearance, the gross details, how it died,
its disposition — plus 3–5 lines of the haiku grumble corpus as style examples. The Drowned argues
about water; the Hanged about ropes; the Plague-Dead about the crowd it travels with. In character,
one creature to the next. Keep the prompt assembly under ~500 tokens: the 0.5B is small; give it
short, vivid instructions, not essays. If 0.5B quality disappoints on device, try 1.5B Q4 (~900 MB)
and report the latency/size trade-off.

**Room awareness (the ghost knows whose room it is):** `RoomScene` already reads the scene's
furniture labels — feed them into the persona prompt as facts: what the ghost is standing on
("the player's couch"), what furniture surrounds it (table, bed, kitchen counter), whether it
is watching the player sit or walk. The ghost complains about the REAL room — the crumbs on the
couch, how long you've sat there, the state of your kitchen — improvised from scene facts. A ghost
perched on your actual couch complaining about your actual living room is MR presence no flat
game can copy. Seated play is first-class: the whole loop (argue, roast, grab, squash) must fully
work sitting on the couch with ghosts perched next to you.

**Mic permission:** request `RECORD_AUDIO` at runtime on launch (Unity's Permission API); if
denied, the game runs without arguing (everything else must keep working).

## Fallback tiers (only if a tier-1 piece is genuinely blocked)

- **Tier 2 (audio out):** if piper integration stalls, speak with brief 27's procedural voice
  synced to the reply text (syllable-timed, pitch-warped babble) + the streaming bubble. Loses
  intelligible words, keeps the conversation.
- **Tier 3 (last resort, founder sign-off required):** whisper + llama + piper on the entrant's PC
  over local Wi-Fi, Quest streams mic. Local, but the headset no longer demos alone — do not do
  this without reporting first.

## Timebox (the submission rules this)

Internal ship is 2 Dec. If tier 1 is not passing on-device by **30 Nov**, take the highest tier
that works and report. The horror layer (brief 27) and the core play (brief 26) must not be
threatened by this brief. Also: keep the models OUT of git (`.gitignore` the model files; the build
script fetches them by pinned hash from their official sources, recorded in
THIRD_PARTY_NOTICES.md — Apache-2.0/MIT, all redistribution-safe).

## Verify

**The founder keeps the headset quiet (hard rule):** after every on-device verification — every
soak, every screenshot, every launch — force-stop the app (`am force-stop
com.intentionalstudio.goliath`) and restore the proximity sensor before you finish. Never leave
a soak running unattended; the founder hears its pops from across the room.

Off-head there is no voice, and the founder does not test until the whole chain (31 → 27 → 28 →
29) is installed: prove the loop end-to-end yourself with a scripted utterance (inject a fixed
phrase through the STT stage, then the real LLM and TTS), and let the founder's end-of-chain
session supply the live spoken exchange. `powershell.exe -ExecutionPolicy Bypass -File
unity/build-and-install.ps1`, launch, then in logcat: `[GOLIATH ear]` (VAD phrase +
transcript), `[GOLIATH brain]` (reply + token count + latency), `[GOLIATH voice]` (brief 27's
tag, now for TTS). The final report must include: a scripted end-to-end transcript, the ghost's
reply, and the measured phrase-to-reply latency on device. One brief per turn — then stop.
