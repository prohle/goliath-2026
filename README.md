# GOLIATH

> Your room is under siege by the ghost army of the dead — and you are the giant. Flick.

Kiroween 2026 entry, category **Frankenstein**. Built with Kiro.

You stand in your real room (Quest 3 passthrough). Endless ghost armies crawl out of your walls and
march on you. You kill them with a flick of your finger. The flick is your real index finger, tracked.

## The chimera

The category is the build story, and the build story is true:

- **haiku** wrote the ghosts' souls — the 100-creature bestiary's grumbles (155 lines of argument)
  and the first registry;
- **Opus 5.5** designed each of the 100 creatures individually — appearance, colours, movement,
  death — in `design/bestiary.md`, then built their bodies procedurally in headless Blender;
- **Blender** rendered them and exported 18+ glTF bodies;
- **Unity 6 + Meta XR SDK 209** runs them on the Quest 3 in mixed reality, hand-tracked;
- **the browser's own speechSynthesis** taught the lifted ghosts to argue;
- **WebAudio** is the wind, the whispers and the thud — no audio files anywhere;
- **Kiro CLI + Crew + IDE** drove the whole build against the spec in `.kiro/`.

## What is in this repository

| path | what it is |
|---|---|
| `.kiro/` | the spec-driven build: requirements, design, tasks, steering, the agent |
| `design/bestiary.md` | 100 individually designed creatures — the visual spec |
| `data/bestiary.json` | the machine-readable bestiary |
| `blender/` | the procedural creature builder (runs headless: `blender -b --python`) |
| `My project/` | the Unity 6 Quest 3 project (URP, Meta XR SDK, glTFast) |
| `unity/` | the C# game layer (8 scripts), the glTF creature exports, the deploy script |
| `unity/README-ASSEMBLY.md` | the click-by-click editor assembly recipe |
| `unity/DEPLOY.md` | the one-command APK-to-Quest procedure |
| `web/` | the three.js equivalent — the playable web build |
| `tools/out/ghost-sheet.png` etc. | rendered contact sheets of the creatures |

## Run the web build (no install)

```
cd web && npm ci && npm run dev     # http://localhost:5173
```

Flick = a fast stroke. Fist = right-click (3 s cooldown). Waves are endless.

## Assemble and run the Quest build

Open `My project/` in Unity 6000.6.2f1 and follow the 11-step fast path at the top of
`unity/README-ASSEMBLY.md`: wait for the package resolve, dismiss the MCP for Unity window, then
**GOLIATH → Assemble Everything**, **GOLIATH → Verify**, and **Build And Run** to the Quest 3.
Reinstall later with `unity/deploy.ps1 -Apk "My project\Builds\goliath.apk"`. Sideloaded builds
appear on the headset under Library → Unknown Sources; no store upload is needed for testing.

All 100 bestiary creatures spawn, in order. Those whose glb is not in the project yet spawn as their
archetype's base body. When more glbs land in `unity/Assets/Art/Creatures/`, copy them in from the
repo root and run **GOLIATH → Assemble Everything** again:

```
Copy-Item -Force unity\Assets\Art\Creatures\*.glb "My project\Assets\Art\Creatures\"   # PowerShell
cp unity/Assets/Art/Creatures/*.glb "My project/Assets/Art/Creatures/"                     # Git Bash / WSL
```

## The rules of the game

- **Three verbs only:** flick (1 damage, a fast stroke), fist (instant kill in a radius, 3 s
  cooldown), lift (grab a ghost — it dangles and argues; drop it for 1 damage).
- **100 creatures, no duplicates:** every one is individually designed in the bestiary —
  appearance, colours, movement, death. The five mini-bosses (Grave Gus, Bone Baron, Banshee Bill,
  Mummy Moose, Gravy Sheryl) have hp 5.
- **Gross beats cute.** Blood runs, bones show through, decay moves. Comedy lives in the grumbles.

## Prior work

All GOLIATH work was created during the Kiroween 2026 submission period (from 21 November 2026).
Nothing pre-existing is reused. The Quest deploy procedure and the Meta XR SDK version pin were
adapted from the entrant's own notes for a separate, earlier Quest project (Kiln) — procedures and
configuration knowledge only; no Kiln code, assets or data are in this repository.

## Third-party

Meta XR SDK, MCP for Unity (MIT), glTFast (Apache-2.0), three.js (MIT), esbuild, TypeScript, and
Unity 6 packages. Full list in `THIRD_PARTY_NOTICES.md`. Blender is used as a build tool.

## Licence

AGPL-3.0. See `LICENSE`.
