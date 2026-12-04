# Seated tool reach — 2026-12-04

Codex change: starter garlic and cross now wait for the stable play frame and the end of startup. Their old initial placement could run while Rack was deliberately unavailable during the intro, then Home cleared InRack and permanently placed the tools on floor/furniture. That startup fallback is removed.

Racks now own their fixed positions independently of the gear: 26 cm forward, 27 cm left/right, 2 cm above the reference hand level. They are revealed only at their valid anchors. Restocking retains the same anchor. The black hole moves from 50 cm forward / 5 cm below hand level to 38 cm forward / 2 cm above it, and also waits for a valid frame rather than choosing a fallback floor location.

GhostGear and PlayFrame are unchanged. No head-follow or automatic continuous repositioning was introduced. Device test: after startup, grab both tools without leaning; turn the head and confirm the racks remain still; use either tool and check its replacement stays reachable. Gear must retain its prior placement.
