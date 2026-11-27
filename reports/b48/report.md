# Brief 48 report: the batch

## How it was run
- **Install:** once, with `unity/build-and-install.ps1` (Unity exit 0, "Build Finished, Result: Success", clean install, 20:07).
- **Soak:** `-e goliath_soak 8 -e goliath_b48 1`, 20:08:34 to 20:24:31 (16 min). `prox_close` was sent every ~24 s and `guardian_pause` was set to 1.
- **Afterwards:** force-stop, `automation_disable`, `guardian_pause 0`. GOLIATH is not running.
- **Evidence:**
  - `soak-full.txt`: the device's whole Unity log.
  - `soak.txt`: the filtered lines.
  - `*.jpg`: Quest screenshots taken at the SHOT lines.
- **Contamination:** a person's real hands were tracked during the soak. `menu.jpg` shows an arm, and the view looks down at the desk. Those hands:
  - closed the gear panel mid-soak and moved the gear,
  - grabbed one magnet target,
  - armed spells and drew loops.

  Source now has `GoliathSettings.SoakIsolate`, so the next soak runs the synthetic hands alone. That fix is not on the device yet.

## Results on the installed build
| check | result |
|---|---|
| Stability | 190 windows; gpu 0.00 ms: **0** (lowest 1.44); mean 89.7 fps. 3 windows under 85: the launch (72.7), 20:08:56 (84.4, one 122 ms hitch), 20:09:26 (81.4, during the slap soak's in-app screenshots). 4 ghosts alive in 169 of 190 windows. |
| Magnet grasp | **19/20**. The one miss was taken by the real right hand in the same frame (`XRHandRight GRAB Ghost 036 ... LENIENT`). The synthetic reaches were 30-80 cm out, pinches 10-45 cm short, up to 25 deg of aim error. Slowest into the grip: 122 ms. 0 unfilled fair pinches. |
| Mosquito slap | **20/20 PASSED** (odd runs were flat sideways swats); 21 slap kills in total. |
| Held ghost turns | Inverted (over 0.5) after a 180 deg wrist roll in **4/5** trials. The odd one read 0.20. |
| Bubble | Swish round **PASSED** (draw, seal, bubble, rise, pop). Ceiling round **FAILED**: the crawler walked out of a fixed ring. The soak's ring now follows its target, in source only. Real hands closed loops, so the drawing path is live again. |
| Tornado | **2/3 PASSED** (2 and 3 kills). Run 2 never armed; the real hand was active. |
| Galaxy | **0/3**. Every throw bloomed on the depth mesh's desk 0.2 s out. The soak now aims only at ghosts it can see, in source only. |
| Menu | **6/10** controls 20/20: cog, rescan, MR, WORLD, REAL, GHOST. OFF 12/20 and the three sliders 7/20 failed because the real fingertip closed the panel at 20:11:22.6. **Also: the panel's labels do not render** (`menu.jpg`, `world-real-hands.jpg`). |
| Ghost world | Built in 24 ms: 21,536 vertices, 4 draw calls. REAL, GHOST and OFF hands all logged. World photos: `world-*.jpg`. A black rectangle shows top-right in `world-real-hands.jpg`, not diagnosed. |
| Black hole | Shot `blackhole.jpg`. Grave soak FAILED: "no free ghost to drop in". |
| Floor rule | **FAILED on this build.** 5 of 50 Director spawns were `director floor`, through brief 44's "floor beats void" fallback and the hoppers' {top, floor} order in `WaveManager.PlanDirected`. Both are removed in source, not on the device. |
| Front lanes | Every spawn logged its lane (0, ±24, ±48 deg). Many spawns landed at 1.6-2.0 m (the small-room relaxation). |

## Room read
- **Divergence (worker's reading of the SDK, unproven):** the old fetch put Bounded2D, Bounded3D and TriangleMesh in one `FetchOptions.ComponentTypes`. The runtime most likely ANDs them, so 0 of 17 anchors match. The fetch is now one query per component type, merged by UUID.
- **At the desk:** the room came from the depth mesh (0 walls, 4 furniture, 32 edges).

## Headset apps (third-party)
com.SDI.TWD, com.facebook.arvr.quillplayer, com.intentionalstudio.goliath, com.intentionalstudio.kiln, com.kimiwork.amazonrush, com.magick.workshop.prototype, com.meta.curio.toybox, com.meta.environment.prod.theaterhome, com.meta.handseducationmodule, com.meta.mqdh.mqdhservice, com.meta.shell.env.footprint.haven2025, com.meta.shell.env.vista.calming, com.oculus.accountscenter, com.oculus.facebook, com.oculus.helpcenter, com.oculus.igvr, com.oculus.vrprivacycheckup, com.pocketsiege.game, com.whatsapp

## Contact sheets
`DEFINITION-SHEET.png` and `DEFINITION-CLOSEUP.png` at the repo root (AO, cavity and top-light baked into all 100 creatures and the 9 bodies).
