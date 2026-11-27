# Brief 50 — the voice upgrade: Kokoro TTS (the founder: "use kokoro for high quality sound")

**claude-opus-5.5.** The founder, 26 Nov, verbatim:

> where is the llm, where is tts and stt, use kokoro for high quality sound
> captivating, we cant just have a half ass game

The AI loop is live on-device (brief 28: whisper tiny.en STT → Qwen 1.5B-Instruct Q4 LLM →
TTS via sherpa-onnx). The founder demands premium voice quality: swap the TTS stage to
**Kokoro-82M** — the highest-quality small TTS available, Apache-2.0, ONNX, and sherpa-onnx
already runs it, so this is a model-and-config swap inside the existing integration, not a
rewrite.

## 1. The swap

- **Kokoro v1.0 ONNX** (`kokoro-82M-v1.0.onnx`, ~310 MB; voices: the kokoro voice packs;
  espeak-ng fallback data for out-of-dictionary words) replaces the piper model in the
  sherpa-onnx TTS stage. Same thread, same streaming interface, same interruption rules.
- **Per-creature voice stays:** the bestiary-derived pitch/formant shaping layers on top of
  the chosen kokoro voice; spread the 100 creatures across the kokoro voice packs (male/
  female/aged character voices) by theme and size for MORE natural variety than pitch-shifting
  one voice — each theme's creatures share a voice-pack family (the Drowned gurgle on a
  bass pack, the Starved whisper on a breathy pack), size modulates within it.
- **Latency budget stays:** phrase-in → first spoken word under ~3 s on device. Kokoro-82M
  on the Quest 3's CPU should synthesize a short sentence in well under a second — measure
  and report; if a sentence exceeds budget, stream it in two halves (the ghost starts
  talking before the full clip is ready).
- The narrator (the intro, the setting beats) and the featured-ghost backstories get the
  best kokoro voice at full quality — this is the "no half-ass" showcase.
- Model fetching follows brief 28's rule: git-ignored, pinned SHA-256, fetched by the build
  script, recorded in THIRD_PARTY_NOTICES (Apache-2.0 — clean).

## 2. Acceptance

- A/B on-device recordings: the same ghost line in piper vs kokoro, both WAVs in the report —
  the founder judges whether kokoro clears the bar.
- The full loop measured live: `[GOLIATH ear]` phrase → `[GOLIATH brain]` reply →
  `[GOLIATH voice]` first-word latency, repeated 5×, on device.
- The conversation is LIVE with the user: mic open while held, interruption still cuts the
  voice mid-word, held ghosts still argue with each other in kokoro.

Runs after brief 49 (the story settings) — or before it if 49's dispatch is still pending and
the founder wants the voice first. Default order: 49 then 50.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the A/B WAVs, the 5× loop latency table, and the per-theme voice-pack map.
One brief per turn — then stop.
