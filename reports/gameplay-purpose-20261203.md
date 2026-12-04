# Gameplay changes for Kiroween review

Codex assisted with this update on December 3, 2026. Existing Kiro development history and the ten-night campaign remain the basis of the game.

- Campaign HUD shows assaults completed and the current encounter banishment count.
- Encounter timeouts do not award campaign progress.
- Duels complete only after their actual champion dies.
- Failed champion spawning retries instead of granting a night victory.
- Held limb reactions reduce motion on the seized side and strengthen the opposite limb.

The active source is My project/Assets/Scripts. The older unity/Assets/Scripts copy differs and was not overwritten.

Verification: Unity Android-target batch compilation completed with exit 0 and no C# errors in goliath-compile.log. This is not a Quest gameplay or performance pass. Test a timed-out assault, a defeated champion, a failed spawn retry, and wrist/ankle holds on both sides before submission. Rig-less creatures still use whole-body reactions.

Development references read: Unity craft-game-floors, playable-loop and unity-cli skills.
