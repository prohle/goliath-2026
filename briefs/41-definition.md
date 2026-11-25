# Brief 41 — the definition pass: bake depth into the creatures (the founder's oldest open complaint)

**claude-opus-5.5.** The founder, morning of 25 Nov, verbatim — their sixth report of this:

> the problem is they are not high definition.

The renderer is maxed: eye scale 1.25 (2100×2200), foveation off, alpha-free materials,
Quality sharpening, 90 Hz. What remains is the ART pipeline's ceiling: **vertex-colour-only
creatures are flat paint.** No baked depth: no occlusion in the armpits, sockets, wounds and
under-jaws, no material response — every surface shades like the same smooth plastic, so the
eye reads "low definition" no matter how many pixels it gets. This brief raises the art
itself. Runs after brief 40.

## 1. Bake depth into the colours (the core fix)

- In Blender (headless, the existing pipeline): for each of the 100 creatures and 9 base
  bodies, bake **ambient occlusion + cavity shading into the vertex colours** — darkened
  contact shadows exactly where anatomy meets: eye sockets, under jaws and chins, armpits,
  groin, between fingers and ribs, inside wounds, under bellies and hats. Multiplied into the
  existing palette, not replacing it.
- Also bake a hint of directional light response into the vertex colours (a top-lit gradient)
  so even flat lighting reads form.
- Re-export the glbs (same meshes, same triangle counts, no topology change), re-render the
  contact sheet — `ALL-COLOURED.png` successor at the new bar.

## 2. The shader learns materials

- Per-theme material response (one knob per theme, not per-creature materials): the Drowned
  glisten (slightly higher sheen), the Burned charred matte, the Frozen faint frost sheen, the
  Plague-Dead waxy, the Starved dry. A simple roughness/specular per theme in the existing
  shader.
- Crisper rim: the fresnel darkens toward the silhouette (flesh curves away), no halo.
- Verify 4× MSAA is actually on in the URP asset; no blur post anywhere.

## 3. The founder reviews BEFORE Unity (cheap iteration loop)

- The contact sheet re-render lands in the repo; the founder judges 100 creatures on the PC —
  no headset round-trips. Iterate the bake parameters (strength, cavity depth) from their
  verdict until they approve the bar, THEN import to Unity and photo-verify on device
  (held-close and mid-room).
- Acceptance: the founder's words change from "not high definition" to approval — that is the
  only metric that closes this brief.

## Verify

Hard rules: the founder keeps the headset quiet (force-stop + prox restore; never force-stop
their live session); install exactly ONCE, as the FINAL action.
Deliverables: the new contact sheet (repo path), the before/after render pair for one creature
of each theme, and the on-device held-close + mid-room photos. One brief per turn — but note:
if the founder requests bake tweaks after their review, that is this brief's iteration, not a
new one. Prove, report, stop.
