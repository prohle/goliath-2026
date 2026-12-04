# Attack audio recovery and cog behavior — 2026-12-04

Evidence: headset boot log recorded the procedural bank ready at 11:02:53, followed by AudioSettings.Reset at 11:20:20 and 11:20:43. The recovery callback restarted sources but never recreated GhostVoices clips. Unity documents that script-generated audio clips are lost on audio configuration reset: https://docs.unity.cn/2023.2/Documentation/Manual/class-AudioSettings.html . The procedural music source also retained its invalidated generated silent carrier clip.

Fix: configuration callback queues rebuilding GhostVoices; its next Update stops the previous bank coroutine, releases old bank assets/source bindings and reconstructs clips, scheduling all 16 effects before voice phrases. The callback recreates the music carrier clip. User volume controls remain unchanged.

Cog: ToggleFromCog previously routed to ScanOffer.Choose while its offer was open. It now unconditionally toggles settings. Explicit RESCAN PLAY AREA remains; startup scan choice remains. Scan hint wording now directs players through settings.

Validation: compilation/build and installed version are checked; on-headset audibility after remove/re-wear remains a required player check.
