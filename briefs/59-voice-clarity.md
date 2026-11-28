# Brief 59 — crystal clear: the voices, or nothing (clarity-first DSP; Mira/Rowan/Luna as the bar)

**claude-opus-5.5.** The founder, verbatim:

> the voice is not clear at all, not crystal clear, learn from
> "C:\Users\leyen\projects\05-media", hear mira, rowan, and luna voice setting, make it count

Reference: the founder's voice project at `C:\Users\leyen\projects\05-media` — the settings
below are EXTRACTED from `assets/voice-auditions/luna/generate*.py` (read; the `.env` was
never touched). They are the law for GOLIATH's voices:

**The founder's Kokoro settings (from 05-media, verbatim values):**
- **Engine:** kokoro-onnx v1.0 (`kokoro-v1.0.onnx` + `voices-v1.bin`) — the same engine we
  already run through sherpa-onnx.
- **The ghost/narrator voice pack: `af_aoede`** (via get_voice_style); the alternate anchor
  pack: **`af_heart`**.
- **Speed 0.86** for the calm ghost register (their luna ghost takes); the take spread
  0.92–1.10 for variety (0.92 field-guide, 0.98 base, 1.10 spark) — map GOLIATH's themes
  across that range: the Grand Dead and the narrator at 0.86–0.92, standard ghosts 0.98,
  the small fast ones up to 1.10.
- **Loudness, the founder's way:** RMS-normalize each utterance to **0.12** (their ghost
  takes use 0.12, the commercial takes 0.10), peak-capped at **0.97**, PCM_16.
- **Sentence-by-sentence synthesis with real pauses:** 0.38 s between sentences, 0.85 s
  between paragraphs — the pacing is IN the generation, not post-processed.
- **NO other DSP.** Their scripts apply no filters, no pitch-warping, no reverb — that is
  the entire clarity secret. GOLIATH's signature chain (throat lowpass, body highpass,
  rattle, wobble) is REMOVED; the voice packs and the speed map ARE the character system.

## The intro narration: the founder's premium pipeline (CONFIRMED licensed)

The founder confirmed the 05-media voice pipeline is theirs to use for this. The workflow:

- The FOUNDER generates the intro narration lines through 05-media (Mira or Rowan as the
  narrator — the crystal-clear bar, by definition) and delivers the WAVs into the repo
  (`design/intro-vo/`). No API keys ever enter this repo — the founder runs their own
  pipeline.
- The game plays those WAVs for the intro and any fixed narrator beats. The LIVE conversation
  stays on-device (whisper + Qwen + Kokoro) — honestly labeled in the Devpost description:
  "the ghosts argue live, fully on-device; the narration was voiced via the founder's
  licensed voice pipeline" (also in THIRD_PARTY_NOTICES).
- Acceptance: the intro's narration is Mira/Rowan-grade crystal clear on camera — the first
  thing the judges hear in the video.

## The clarity-first rebuild (small, parameter-level)

- **Clarity beats character.** Today every voice passes through the signature chain — throat
  lowpass, body highpass, rattle, wobble — designed for creepiness, delivering mud. Invert
  the priority: the Kokoro voice pack plays CLEAN and present (flat response, no reverb
  wash, no filter loss), and only TWO light character touches remain: the per-creature pitch
  offset (size/theme) and a hint of the rattle at the tail of phrases — never on the
  consonants, never the whole line.
- **Voice-pack choice is the character system now:** assign the cleanest Kokoro packs by
  theme (the drowned on the deepest clear pack, the starved on a breathy-but-crisp one) —
  pack identity replaces DSP identity.
- **Loudness/presence:** the voices sit ABOVE the music bed and SFX in the mix, never under;
  the peaks land at consistent level (the loudness war inside one ghost conversation is
  over — level to the narrator).
- A/B evidence in the report: the same line, before and after the clarity pass, both WAVs —
  the founder judges "crystal clear or not," and their verdict is the acceptance.

## If the budget is gone when this brief is read

Then the film handles it: the conversation beat films with the grumble bubbles carrying the
words (readable on camera), the clearest takes only, and the captions. But try the
parameters first — this is hours of work, not days.
