# Brief 61 — THE POLISH PASS (final credits): the voice speaks, matches, and is quick; mellow pickups; the grasp stragglers

**claude-opus-5.5 (now sonnet-4.5).** The founder's test of brief 60's build, verbatim:

> 1. THe voice does not match the gender of the ghost
> 2. The answer is too slow.
> 3. When i ask, why did you die? it just shows the answer in the text but no voice to say
> why. Some ghosts are not responding to the grasp.
> 5. when one is grasph, it should not glitch and move quickly, it should act melow like a
> puppy being pick up.
> the intro voice is not clear but very low and hard to feel fun

THE BREAKTHORTH TO PROTECT: the conversation loop WORKS — the founder asked "why did you
die?" and the ghost's answer appeared in its bubble. Mic → whisper → Qwen → text is LIVE.
This pass makes the last mile good. ~80 credits. Nothing else enters.

## 1. The voice speaks the answer (the bubble has words, the ear has silence)

The reply renders as text but no voice says it — the TTS playback link is dead while the
rest of the chain is alive. Trace it: reply text → Kokoro synthesis → the clip → playback →
the mix. The boot-sting and music play (verify), so the output path lives — find where the
reply's clip fails (synthesis error? level 0? the wrong channel?) and fix it. Acceptance:
the founder asks "why did you die?" and HEARS the answer in the ghost's own voice while
reading it.

## 2. Gender-matched voices

The founder reports voice gender mismatches. The bestiary knows each creature's gender (the
records and names); map it to the Kokoro packs: male creatures → am_* packs, female → af_*,
per theme. No creature speaks in the wrong gender again. Log the pack choice per first
spawn.

## 3. The answer is too slow

Swap Qwen 1.5B → **Qwen 0.5B-Instruct** (brief 28's original spec — the 1.5B was the
optional upgrade; on the Quest's CPU it crawls). The 0.5B is several× faster for short
retorts; if reply quality sags badly, keep 1.5B only for the featured/boss ghosts and 0.5B
for everyone else. Measure and log phrase-in → first-word-out; target under 2 s.

## 4. Mellow pickups (the founder: "act mellow like a puppy being picked up")

The magnet snap reads as a glitch-teleport. Ease it: a gentle 250–350 ms arc into the hand
(it floats to you, it doesn't snap), and the held state stays calm — the limp-cat sway only,
zero jitter, zero fast motion. The first 300 ms of a hold should feel like lifting a sleepy
puppy: weight, settle, calm.

## 5. The grasp stragglers

" Some ghosts are not responding to the grasp" — brief 60's audit was budget-cut; finish it
against the odd-bodied list (renderer-bounds on every grasp path). Every ghost within reach
grasps, or its geometry logs why.

## 6. The intro narration is too quiet (the runner is re-baking it free — verify only)

The runner re-normalizes the narration WAVs to RMS ~0.35 / peak 0.97 outside this brief.
You verify the re-baked lines play loud and clear at boot, above the music bed.

## Verify

HARDWARE HARD RULES bind (no proximity override, nothing left awake, restores always).
Install exactly ONCE, as the FINAL action, after your own pulled-and-opened screenshots.
Deliverables: the "why did you die?" WAV (question → spoken answer), the gender-map log, the
latency table (0.5B), a held-ghost photo mid-arc (mellow), the grasp soak 20/20 on the odd
five, and the loud intro capture. Then the project freezes FOREVER — the film uses exactly
what exists.
