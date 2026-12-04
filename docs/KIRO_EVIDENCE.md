# Kiro evidence — GOLIATH

GOLIATH began on November 21, 2026. Its first commit, `223e4ed`, includes the repository, R1–R6 specification, steering, custom agent and phase plan. The initial browser concept evolved into a native Quest game with tracked hands, two environments and local voice interaction.

## Inspectable evidence

| Evidence | What it demonstrates |
|---|---|
| `.kiro/specs/goliath/requirements.md` | Original user-facing requirements and constraints |
| `.kiro/specs/goliath/design.md` | Initial architecture and implementation choices |
| `.kiro/specs/goliath/tasks.md` | Original planned work; historical checkbox state, not a final completion report |
| `.kiro/steering/product.md` | Product direction, Quest priority, gameplay constraints and local-AI evolution |
| `.kiro/steering/workflow.md` | Focused tasks, targeted changes and verification workflow |
| `.kiro/agents/goliath-builder.json` | Custom Kiro agent, steering resources, tools and Unity MCP configuration |
| `.kiro/settings/mcp.json` | Local Unity-editor MCP endpoint |
| `tools/kiro.sh` | CLI wrapper that runs focused briefs through a named Kiro agent |
| `briefs/` | Concrete implementation requests and acceptance criteria over development |
| Git history | Dated changes that connect the initial design to the submitted application |

The agent configuration includes a post-write simulation-check hook. Its presence demonstrates configuration, **not evidence that its historical `sim/check.py` target ran successfully**. The submission does not claim Kiro Crew execution, exclusive Kiro authorship, or a verified automated test that has no retained result.

## Thoughtful AI strategy

The bestiary is a concrete example of Kiro's contribution. Brief 12 and the retained design/data define 100 unique ghosts in ten themes; the procedural Blender pipeline produces the corresponding assets. `scripts/check-bestiary.mjs` checks the collection's structure and uniqueness. The submitted data has 100 unique IDs and names, and all 100 numbered creature GLBs are present. Appearance, palette, body features, gait/movement tells and death design give the cast more specificity than recolored copies.

`GhostArgue.cs` builds character context from identity, theme, appearance and death/excuse information; featured ghosts add longer backstories and secrets. It also includes immediate physical context such as being held. These are inputs to generation, not a guarantee that a small language model will always stay in character. The recorded name mismatch is documented in the build record.

The repository retains 81 focused briefs and 26 implementation reports. Brief 28 records the original native speech/LLM/TTS integration; subsequent briefs and current code document its evolution to the submitted Whisper → Qwen2.5 0.5B → Kokoro stack. The live encounter director can request a constrained scene choice from the local LLM and retains deterministic fallback logic. The video shows actual specification, agent and report excerpts rather than a newly invented development history.

Two different uses of AI should not be confused:

1. **Development:** Kiro specs, steering and a custom CLI agent structure the work. Codex also assisted later implementation/debugging, headset checks and submission preparation. Human headset feedback shaped the interaction and combat tuning.
2. **Gameplay:** Whisper recognizes speech, Qwen2.5 generates short character replies, and Kokoro synthesizes speech on the Quest. `LocalAI.cs` and `GhostArgue.cs` separate background work from rendering and support sentence-level playback. Stock reactions remain a separate, responsive layer.

## Why Frankenstein

The project combines tracked-hand physical comedy, procedural creature art, a Unity/Meta XR world, and local speech recognition/language generation/speech synthesis. The integration makes a small enemy something the player can physically hold and talk to, rather than a separate chat window.

## Honest boundaries

The first specs are preserved as historical evidence; later briefs and current source supersede older mechanics. The browser prototype is not equivalent to the Quest build. Response speed should be demonstrated with an uncut recording or measured logs, not inferred from a prerecorded line. Dependencies and prior project knowledge are disclosed in the README and third-party notices.
