# Brief 62 — THE ENDGAME COLLECTOR (final credits; strictly capped)

**claude-sonnet-4.5.** The founder's latest findings, verbatim:

> the are too many random sounds, and the hands are disappearing, and not show at all time
> their dialog is repeated, they should be unique, it is so boring, and they cant answer,
> the speed of answering is so slow... they mostly repeat the same text

Runs after 61. **Budget cap: ~30 credits. Small, surgical, ship.** If an item exceeds the
cap, cut it and report what was cut.

## 1. The SFX conductor (too many random sounds)

Cap simultaneous ambient/random SFX: 1-2 at a time, nearest-first, per-event cooldowns
(a ghost doesn't drip/scuff more than once per few seconds), the horde's collective noise
floor tamed. The room breathes; it doesn't chatter.

## 2. The hands render at all times (never disappearing)

The rendered hands/glove vanish intermittently. They render whenever tracking is live —
no confidence-gated hiding, no popping; a graceful fade only when tracking is truly lost,
and back instantly on recovery. Verify with a wear-cycle capture.

## 3. NO HARD CODED DIALOGUE — the LLM IS the dialogue (the founder: "all ghosts have the
same text, what is the point, there is nothing random, surprise, where is the llm in the
game? do not hard code")

The founder is right: identical text across all ghosts = the pre-written grumble corpus, not
generation. The law:

- **Every conversational reply comes from the LLM at runtime, per creature** — persona built
  from its bestiary record (name, theme, history, disposition, the room facts), temperature
  and repetition/frequency/presence penalties tuned so no two replies match, and a re-roll
  if a reply duplicates the ghost's last 3.
- **The haiku corpus becomes EMERGENCY-ONLY fallback** — used solely when the LLM call
  fails, and every fallback LOGS IT: `[GOLIATH brain] LLM FAILED <reason> → corpus line`.
  Silent degradation to canned text is the bug the founder just caught; it never happens
  quietly again.
- **"Where is the LLM" must be answerable from the logs:** every generation logs tokens +
  latency + the persona id; the founder's session shows per-creature, per-reply evidence.
- **If Qwen cannot generate reliably on-device within this budget** (the log tells you —
  that's why it fell back), then say so and enable brief 28's tier-3 as the primary
  conversational path for the film: the same whisper+Qwen+Kokoro on the PC over local
  Wi-Fi, honestly worded in Devpost ("fully local — no cloud"), because canned lines are no
  pitch and a working live LLM argument is the whole point. The runner will take that
  wording change.

## 4. "They can't answer" (some ghosts silent)

If some held ghosts still give no reply, pull their session lines: is it the same voice
gate (61's fix), or per-creature (a persona build failure, a smug ghost, a missing
record)? Name the ghosts that failed and fix their path.

(Speed is 61's 0.5B swap, already in flight — verify only: phrase → first word under 2 s.)

## Verify

HARDWARE HARD RULES bind. Install ONCE, FINAL. Deliverables: a wear-cycle hands capture,
the SFX-conductor line (events fired vs played), 5 consecutive unique replies from one
ghost, and the latency table. Then FREEZE — no more dispatches; the runner's free fixes and
the film take it from here.
