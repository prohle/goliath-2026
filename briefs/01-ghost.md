# Brief 01 — the ghost, walking

Implement task **1.1** only. This is the first commit of a new repo; the scaffold you make here is the
one every later task builds on.

## `web/`

- `package.json`: `three` from npm, `typescript`, `esbuild` (or plain JS — your call; no framework
  either way), scripts `dev` (serves on 5173), `build` (writes `web/dist/`), `check` (a smoke script).
- `index.html`: one full-viewport canvas, a small corner HUD with the score placeholder and a wave
  counter placeholder, and one line of copy at the bottom: `Flick.`
- `src/main.ts`: a three.js scene — dark ground plane, dim fog, one key light, one point light.

## The ghost soldier

- One mesh, under 200 triangles: a hooded capsule body (a capsule plus a cone hood is fine), two dark
  eye pits (small dark spheres or an emissive-black material), pale green-white translucent material
  (opacity ~0.8), slight emissive.
- It stands on the ground plane and walks **in place**: a bob and a lean, procedural, no animation
  files. 60 fps.
- No second enemy, no waves, no flick yet - those are 1.2 and 2.1.

## The smoke check

`npm run check` = a Node script that builds the scene headless (or imports the pure functions) and
asserts: the mesh was constructed, the triangle count is under 200, the material is transparent, and
`build` exits 0. Keep it fast and deterministic.

## Acceptance

```
npm ci && npm run check && npm run build
```

All exit 0. `npm run dev` shows the walking ghost in a dark scene.

## Report

The scaffold layout, the triangle count, whether you chose TS or JS and why, and the check output. Do
not commit; the PM reviews first.
