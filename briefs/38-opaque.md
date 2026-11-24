# Brief 38 — MANDATORY: living monsters are opaque and look real; only death fades them

**claude-opus-5.5.** The founder, twice-verbatim:

> mandatory requirement is not met: the monster should be of great quality (look like real) and
> should not become transparent during play if not being destroyed or killed, i lift it up and
> it is transparent right now.
> they should never be transparent.

This has now been reported on three consecutive builds (23 Nov "i still see through them", 24 Nov
morning, and now — still transparent when lifted). Two prior fixes did not hold. This brief runs
IMMEDIATELY after the running 36 lands, before 34. It is root-cause work with a reproduction,
not another audit.

## 1. The invariant (enforce it in code, forever)

- **A live ghost renders 100% opaque. The ONLY transparency in its life is death's dither
  fade.** Enforce at runtime: every frame (cheap: on state changes + every 2 s) each live
  ghost's renderers are checked — queue must be Opaque/Geometry (alpha-clip dither is fine,
  alpha-blend is NOT), surface type Opaque, alpha in the property block = 1. Any violation
  logs `[GOLIATH opaque] VIOLATION <ghost> <slot> queue=X alpha=Y` AND self-corrects
  (restore opaque) — so the founder can never see it even if a path regresses. This check ships
  in the final build, not just dev.
- The grab/hold path is the prime suspect (the founder sees it ON LIFT): instrument the paint
  state at grab, during hold (every 0.5 s, alongside the hold telemetry), and at release.

## 2. The reproduction (do this FIRST, then fix what it shows)

- Use the existing soak hold test (`-e goliath_soak 1 -e goliath_hold 25 -e goliath_near 0.15`)
  to hold a ghost at ~15 cm. Every second: screenshot (metacam) + dump per-slot material state
  (queue, surface type, renderQueue, the property block's alpha, shader keywords, the active
  material variant) to logcat `[GOLIATH opaque]`.
- Read the frames: find the exact moment and slot where alpha or queue diverges. Suspects, in
  order: the death-dither path leaking into live paint states; a slot's blend mode (eye/glow
  additive bleeding onto body slots); the grab path swapping material variants; the assembly
  step re-forcing the transparent queue in the built scene (31 caught this once — verify it
  again on THIS build's shipped scene, not the source); the ghost glove's transparency
  rendering in FRONT of the held body and compositing it to glass (render order/doc).
- Fix what the dump shows. If nothing diverges in the material state but the SCREENSHOT still
  reads transparent at 15 cm, then it is compositing/foveation: verify 35's foveation-off is
  actually live in the launch log (it must print), and capture through-the-lens comparison shots
  at 30 cm and 2 m.
- **Photo acceptance:** a held ghost at 15 cm, fully opaque, solid against a bright window —
  and the same ghost mid-room. Both in the report. If either reads translucent to a human eye,
  the brief is not done.

## 3. "Look like real" (the quality bar, the other half of the mandate)

Opaque but waxy still fails "great quality (look like real)". Give the flesh a real, lit,
physical read:

- **Matte, grounded shading:** no glassy emission read on living bodies (emission is for the
  eyes/glow slots and the grab-glow only). Tune the vertex-colour shader: lambert + a soft
  fresnel-darkened rim (flesh curves away darker, not brighter), roughness feel, no shiny
  specular pop.
- **Light them like the room:** add a soft directional head-lamp (bound to the main camera, no
  shadows) so creatures carry real light response as you move — grounding them in the
  passthrough room. Cheap, one light.
- Per-theme material sanity: drowned skin glistens slightly, burned is charred matte, frozen
  has a faint sheen — subtle, via the shader's existing knobs, not per-creature materials.
- Verify at 11 cm held-close AND at 2-3 m mid-room: detail reads, no mush, no glass.

## Verify

Hard rule: the founder keeps the headset quiet — force-stop + restore the proximity sensor
after every on-device check; never force-stop a session the founder is playing.
Photos (15 cm held, mid-room, bright-window), the per-second material dump lines, the launch
foveation line, and the invariant check's clean log. Report the root cause you found in one
sentence — the founder has been told "fixed" twice before; this time name the thing.

One brief per turn — fix, prove, report, stop.
