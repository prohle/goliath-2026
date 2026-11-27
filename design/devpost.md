# Devpost description (paste-ready draft v1 — the 30-second test passes in line one)

## GOLIATH: the ghosts in your room argue back

Ghosts are crawling out of your real walls — and when you pick one up, it talks back.
**GOLIATH** is a hand-tracked Quest 3 mixed-reality game where 100 individually designed
dead things haunt your actual living room, plead, argue, and get squashed like mosquitoes
between your real fingers. No controllers, no cloud: the AI that argues with you runs
entirely on the headset.

**Who it's for:** anyone who put on a Quest 3 and wished the game came INTO their room
instead of replacing it.

**Why it matters (the problem):** MR games still feel canned — the enemies are scripted
props that don't know whose room they're in and can't hold a conversation. GOLIATH's dead
know your furniture, complain about your couch, lie about how they died — and you out-argue
the smug ones to break them. The same on-device LLM also runs the show: a live AI Director
reads how you're playing and picks the next scene (bored? here comes a marching troop of the
dead; cocky? a smug duel) — offline, on the headset.

**Built with Kiro — spec by spec (the technological story):**
- **Spec-driven from day one:** the whole game is 53 briefs (`briefs/` in the repo) dispatched
  to a Kiro agent (claude-opus-5.5) via kiro-cli — each brief with acceptance criteria,
  on-device screenshot/log proof, and "stop and report" discipline.
- **Steering that steers:** `.kiro/steering/` — product.md (the doctrine), workflow.md (credit
  frugality), and goal.md (the founder-set ship goal with the founder's checklist, binding
  every dispatch).
- **Hooks and verification loops:** build hooks run the assembly checks on every write; the
  agents self-verify on-device (screencap + logcat + WAV recordings) before anything ships.
- **Kiro across every surface:** kiro-cli chat (the builder), Kiro Crew (parallel read-only
  audits of every build against the founder's checklist), Kiro IDE configs, MCP for Unity.
- **Kiro surprised us, repeatedly** (Geethanjali asked): the agent that caught its own
  "founder is wearing the headset mid-soak" moment and adapted; the agent that root-caused a
  renderer-killing system call from one log line; the crew that flagged uncommitted work
  twice. The best surprise: we asked Kiro to build a game about AI ghosts — and it built the
  ghosts' minds with its own.

**The chimera (our Frankenstein category):** haiku wrote the ghosts' souls (the grumble
corpus), Opus designed all 100 creatures and wrote the code, Blender sculpted the bodies,
whisper + Qwen + Kokoro gave them ears, a brain, and a voice — on-device. Many models, many
engines, one ghost.

**Open source, built to outlive the hackathon:** AGPL-3.0, the full `.kiro/` directory and
brief corpus public at **github.com/prohle/goliath-2026** — a reusable case study of
spec-driven, agent-built development, plus a procedural 100-creature pipeline.

**Built with:** Kiro (kiro-cli agents, spec-driven briefs, steering, hooks, Kiro Crew,
MCP for Unity) · claude-opus-5.5 · Unity 6 + Meta XR SDK · Blender (procedural creature
pipeline) · whisper.cpp · llama.cpp (Qwen) · sherpa-onnx + Kokoro (TTS).

---
*Video: <3:00, public YouTube link. Playable: the Quest 3 build is the product; the
browser build (frozen early prototype) is linked for a 10-second taste.*
