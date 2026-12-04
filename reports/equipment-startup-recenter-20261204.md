# Startup equipment recenter correction — 2026-12-04

Headset log from process 11016: initial frame captured at 09:42:28, followed by another OS recenter at 09:42:29. The old Valid early return ignored that recenter. Equipment spawned at 09:43:45 using the stale frame.

Before equipment placement, startup now accepts pending OS recenter events and waits two seconds after the most recent event plus the existing tracked/worn pose settle. Equipment cannot initialize during this pending state. Once equipment is placed, later events do not reposition it. Saved equipment key advances to v2 to avoid restoring a layout recorded with the faulty initialization.

Reach offsets and gear layout are unchanged. Build and device installation are checked separately; physical placement needs headset confirmation.
