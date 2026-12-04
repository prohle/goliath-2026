# Startup stall after audio setup — 2026-12-04

Observed on Quest: intro BeginLater logged but no intro start or setup completion; passthrough and gear remained usable and a spell could be triggered. The prior process ended via two explicit EXIT GAME presses, not a crash. Its microphone permission was already granted.

Code defect: ScanOffer depended only on Camera.main, while GhostFactory/Spells already use the tracked eye from FlickRecognizer. StoryMode waited indefinitely for ScanOffer.SetupComplete. Setup now resolves the same tracked eye with Camera.main only as fallback, and retries component references if unavailable during Awake. It logs panel placement for on-device verification.

After valid audio checks while focused/worn, a visible six-second countdown continues automatically into the intro. Scanning resets the countdown. Explicit Continue and optional Scan remain. Spells do not activate during startup/intro; they become available in play.

Device acceptance: startup panel must appear, audio permission/settings flow must complete or allow explicit continuation, intro must start, then gameplay must begin. No tornado should trigger while selecting setup choices. Check existing resume/restart/skip controls afterward.

Verified on the worn Quest: 09:26:51 startup panel placed using CenterEyeAnchor; 09:26:57 setup completed automatically with audio ready; same frame THE OPENING begins; 09:27:00 world mode true with the intro active. Build passed with zero errors, installed successfully. This verifies startup progression; visual quality remains subject to player feedback.
