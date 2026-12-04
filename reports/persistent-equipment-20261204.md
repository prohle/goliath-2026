# Persistent equipment placement — 2026-12-04

Device evidence: the previous black hole appeared at (0, 0.72, 0.38) before the headset was worn, then the racks appeared later from the same invalid initial pose. PlayFrame's 12-second fallback could permanently accept an untracked/unworn headset pose.

Changes:
- Remove timeout-based acceptance of an invalid head pose. Use the rig's tracked eye; retain the existing tracked/present/focused/settle checks.
- All three starter items now use one shared fixed equipment frame, created after startup and room resolution.
- Store the equipment frame relative to the scanned room's floor anchor UUID and pose; restore it in the same scanned room on subsequent launches. No raw tracking-space coordinates are persisted.
- Without a locatable scanned floor reference, use the valid seated frame for that session; cross-session room persistence requires a room scan.
- Keep existing item offsets and gear code unchanged. Equipment no longer obtains its initial positions at different stages against changing tracking transforms.

Required device test: launch while headset is unworn, then wear it; verify correct initial layout. Restart in the same scanned room looking slightly elsewhere; check the saved equipment origin restoration log and all three positions. Scan replacement/new rooms get independent layouts.
