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

Two different uses of AI should not be confused:

1. **Development:** Kiro specs, steering and a custom CLI agent structure the work. Codex also assisted later implementation/debugging, headset checks and submission preparation. Human headset feedback shaped the interaction and combat tuning.
2. **Gameplay:** Whisper recognizes speech, Qwen2.5 generates short character replies, and Kokoro synthesizes speech on the Quest. `LocalAI.cs` and `GhostArgue.cs` separate background work from rendering and support sentence-level playback. Stock reactions remain a separate, responsive layer.

## Why Frankenstein

The project combines tracked-hand physical comedy, procedural creature art, a Unity/Meta XR world, and local speech recognition/language generation/speech synthesis. The integration makes a small enemy something the player can physically hold and talk to, rather than a separate chat window.

## Honest boundaries

The first specs are preserved as historical evidence; later briefs and current source supersede older mechanics. The browser prototype is not equivalent to the Quest build. Response speed should be demonstrated with an uncut recording or measured logs, not inferred from a prerecorded line. Dependencies and prior project knowledge are disclosed in the README and third-party notices.
