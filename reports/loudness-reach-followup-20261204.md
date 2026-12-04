# Intro/gameplay loudness and tool height follow-up — 2026-12-04

User feedback: gameplay remained much quieter than the intro, and starter garlic/cross were too high.

- Spoken reply PCM now uses the intro's existing x5 tanh processing with a 0.9 peak ceiling, replacing the previous peak-only normalization.
- Creature calls and action effects receive 1.4x source gain, bounded to source volume 1. Creature calls retain directional spatial sound at 0.65 blend so distance does not make the intro/gameplay difference excessive.
- Music adds smoothly ramped 2x presence only during active gameplay outside narration, before the existing output peak clamp. Saved volume controls remain effective.
- Garlic and cross retain their close 26 cm forward/27 cm side anchors but are lowered 20 cm from the previous build. Gear, black hole, and player reference frame are unchanged.

A worn-headset listening and reach test is required; equal processing is not a claim of measured equal perceived loudness across all content.
