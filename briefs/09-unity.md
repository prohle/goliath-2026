# Task: the GOLIATH Quest 3 C# layer

You are writing the Unity 6 code for GOLIATH — a Kiroween 2026 entry. The player is a giant; endless
ghost armies march on them through passthrough mixed reality; the player kills them by flicking their
real index finger. You write the C#; a human opens the Unity editor and assembles what you cannot.

The repo has the web equivalent in `web/` (three.js) for reference of the game constants: read
`web/src/*.ts` for the flick thresholds, wave scaling, juice timing, and match them exactly.

## Deliverables — all under `unity/`

### 1. `unity/README-ASSEMBLY.md` — the editor recipe

Exact, ordered, click-level instructions for a Unity 6 (URP) project targeting Quest 3 (Android):

- create the project, switch platform to Android, set the Quest player settings (foveated, 90 Hz,
  Multiview, the standard Quest manifest bits);
- install **Meta XR SDK** via the Package Manager (name the exact package name; state that the pinned
  version must be confirmed by the human — their previous project used one they know);
- enable passthrough (OVR Passthrough layer on the camera, the passthrough activation steps);
- enable hand tracking (Project Settings → XR, hands-only, no controllers);
- create the scene objects the scripts expect (list each GameObject, its components, and the exact
  reference names the scripts wire to), in a table the human can follow top to bottom;
- press Play / build to device.

Assume the human knows Unity but has never used Meta's SDK APIs by hand.

### 2. The scripts — `unity/Assets/Scripts/`

Plain C#, one class per file, no editor scripts, no packages beyond Meta XR + Unity XR. All tunables
as serialized fields with the web constants as defaults. Match the web build's numbers (read them from
the web source; do not invent new ones).

- `FlickRecognizer.cs` — reads the tracked index fingertip positions (XR Hands / OVRHand), classifies a
  flick: stroke speed above threshold, length below cap, within the last 100 ms. Exposes
  `event Action<Flick>` with the stroke's start/end points. A slow drag never fires.
- `FlickSweep.cs` — on `Flick`, capsule-test every live ghost against the swept segment and kill them
  on the same frame. Radius = ghost size + margin (match web).
- `GhostFactory.cs` + `Ghost.cs` — one ghost soldier: a low-poly body (procedurally built from Unity
  primitives if no mesh is at hand — under 200 triangles), translucent pale green-white emissive
  material, a bob-and-lean walk toward the player's head position, per-ghost drift, squash-stretch
  death, dissolve upward on kill. One enemy type forever.
- `WaveManager.cs` — waves per the web constants (`wave n = 6 + 2n`, spawn over `n` s, +4% speed per
  wave). Spawns at the passthrough room bounds (OVRSceneManager wall/ceiling anchors if available,
  else a 3 m ring around the player, stated in the README which fallback applies).
- `KillJuice.cs` — on kill: haptic pulse (controllers absent in hands-only mode: state that haptics
  are skipped and audio-visual juice carries it), a bass thud via a generated tone (no audio files),
  score pop, the multi-kill variant at >= 3.
- `GameManager.cs` — score, wave counter, three lives, life lost when a ghost reaches the player
  (distance threshold, match web), red vignette flash, game over with score and restart. No menus.

### 3. `unity/THIRD_PARTY_NOTICES.md`

Meta XR SDK licence terms noted by name; everything else is original, AGPL-3.0.

## Rules

- No second enemy type, no weapons, no movement, no menus, no story. If you want to add any of these,
  stop and write it in the report instead.
- The web constants are the single source of truth for feel. Read them first.
- Unity's scene must be assemblable by hand from your README in under 30 minutes; if a reference is
  awkward, change your script to find it by name, not the other way round.
- C# that compiles matters more than cleverness: prefer plain MonoBehaviour code, `[SerializeField]`
  fields, no source generators, no asmdef beyond one.

## Verify

You cannot run Unity here; the human assembles. So verify what you can: the C# must be syntactically
consistent (no missing braces/usings), the README-ASSEMBLY must name every reference your scripts
expect, and every tunable default must match the web constant it mirrors. End the report with a table:
script -> GameObject it lives on -> the references it needs.
