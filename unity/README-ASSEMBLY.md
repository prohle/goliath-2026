# GOLIATH Quest 3: editor assembly

## Fast path: from "Unity is open on My project" to "I am playing on the Quest"

The Unity project is the repo's `My project/` (Unity 6000.6.2f1, Mixed Reality template). The game
files are already copied in: `Assets/Scripts/` (Bestiary, Flick, FlickRecognizer, FlickSweep,
GameManager, Ghost, GhostFactory, KillJuice, WaveManager), `Assets/Editor/GoliathAssembly.cs`,
`Assets/Art/*.glb` (9 base bodies), `Assets/Art/Creatures/NNN.glb` (the creatures built so far) and
`Assets/StreamingAssets/bestiary.json` (the 100 creatures). `Packages/manifest.json` pins
`com.meta.xr.sdk.core` 209.0.0 and `com.unity.cloud.gltfast` 6.21.0.

Before you start: Unity 6000.6.2f1 has the **Android Build Support** module (with OpenJDK and
Android SDK & NDK Tools); the Quest 3 is in developer mode; a USB-C cable.

1. **Unity Hub → Projects → My project** (opens in 6000.6.2f1). If the editor was already open when
   the manifest changed, click once inside the editor window so it rereads `Packages/manifest.json`.
2. **Wait for the package resolve.** A "Resolving packages" dialog, then an import progress bar,
   then the compile spinner at the bottom right. Several minutes the first time: it downloads the Meta
   XR Core SDK 209.0.0 and glTFast 6.21.0 and imports the 19 glbs. Red console errors about `OVR...`
   or `GLTFast` before it finishes are expected.
3. **If the Meta XR SDK asks** (first import only): a "restart the editor" dialog → **Restart**; a
   hand-skeleton question → choose the **OpenXR** skeleton (the assembly reads whichever you pick).
   Anything else from Meta: close it; step 7 handles setup.
4. **The MCP wizard:** **Window → MCP for Unity** → in the setup window click **Done**. (MCP for
   Unity is the agent bridge; the game does not need it, but the window stays open until dismissed.)
5. **Check the resolve finished:** **Window → General → Console** → **Clear**. No red lines should
   come back. If any do, **Window → Package Manager → In Project** must list **Meta XR Core SDK
   209.0.0** and **glTFast**; if one is missing, wait, then click the editor again.
6. **Menu GOLIATH → Assemble Everything.** If a dialog says packages are not resolved yet: **OK**,
   wait for the spinner to stop, run it again. Otherwise it switches the platform to Android (a
   reimport of a few minutes), sets the player, XR (OpenXR + Meta XR Feature on Android, and on
   Standalone for Link), URP, the materials, checks the bestiary and the glbs, builds and saves
   `Assets/Scenes/Goliath.unity` and starts the Meta Project Setup Tool's Fix All. Wait for the console
   lines "GOLIATH assembly checklist" and then "Meta Project Setup Tool Fix All finished".
7. **Meta → Tools → Project Setup Tool** → **Android** tab: if anything is listed under **Required**,
   click **Fix All**, then fix any line that stays with its own **Fix** button. Repeat on the
   **Windows** tab if you will play over Link.
8. **Menu GOLIATH → Verify.** It opens `Goliath.unity` and logs one PASS/FAIL line per check,
   including "Bestiary loaded: 100 records", "Meta XR Core SDK ... 209.0.0 present" and "glTFast
   ... present". Every line must say PASS. A FAIL line names what to fix; then run step 6 again.
9. **Plug the Quest 3 in over USB-C, put it on, and accept "Allow USB debugging"** (tick **Always
   allow from this computer**). Take it off again.
10. **File → Build Profiles → Android.** Check the scene list shows only `Scenes/Goliath`. **Run
    Device** → **Refresh** → pick the Quest 3. Click **Build And Run**, save as
    `My project/Builds/goliath.apk`. The first IL2CPP build takes 5-15 minutes.
11. **Put the headset on.** GOLIATH launches by itself (later: **Library → Unknown Sources →
    GOLIATH**). You see your room, your tracked hands and "Flick.". Flick your index finger to start.
    The bestiary arrives in order: Bloated Bram and the Drowned first, every creature by wave 9.

Reinstall without rebuilding: `unity/deploy.ps1 -Apk "My project\Builds\goliath.apk"` (see
`unity/DEPLOY.md`).

**Optional, Play over Quest Link** (faster iteration): Meta Horizon Link app on Windows →
**Settings → General → OpenXR Runtime → Set Meta Horizon Link as active**, and **Settings → Beta →
Passthrough over Meta Quest Link** on. Headset: **Quick Settings → Link → Launch**. In Unity press
**Play**. (Assemble Everything already replaced the template's XR Simulation with OpenXR on
Standalone.)

### When more creature glbs land

Creatures 11-100 are built in parallel into `unity/Assets/Art/Creatures/`. Until a creature's glb is
in the project it spawns as its archetype's base body with its own palette, size, hp and speed; the
game never waits on art. To bring them in, from the repo root:

```
# PowerShell
Copy-Item -Force unity\Assets\Art\Creatures\*.glb "My project\Assets\Art\Creatures\"
# Git Bash / WSL
cp unity/Assets/Art/Creatures/*.glb "My project/Assets/Art/Creatures/"
```

Then click the editor, wait for the import, run **GOLIATH → Assemble Everything** (it relinks every
glb into GhostFactory's `models` list), **GOLIATH → Verify**, and step 10 again.

## Manual recipe

The scripts in `Assets/Scripts/` are written; this is the editor work they need. Follow it top to
bottom. It assumes you know Unity but not Meta's SDK. Target: under 30 minutes after the installs.

Every number in the scripts comes from the web build (`web/src/*.ts`); `npm run check` in `web/`
fails if a tagged C# default drifts from its web constant.

## 0. Before you start

- Unity Hub with **Unity 6 (6000.0 LTS)** and the **Android Build Support** module, including
  OpenJDK and Android SDK & NDK Tools.
- Quest 3 in developer mode (Meta Horizon phone app → Devices → Developer Mode), a USB-C cable.
- For Play mode in the editor: Meta Quest Link on Windows, and in the Link app
  Settings → Beta → **Passthrough over Meta Quest Link** on.

## 1. Create the project

The repo already holds `unity/Assets/Scripts/`, and the Hub will not create a project in a
non-empty folder, so create it elsewhere and move it in:

1. Unity Hub → **New project** → template **Universal 3D** (URP) → name `goliath-quest-tmp`,
   any location outside the repo → **Create project**. Close the editor once it has opened.
2. Copy `Assets/`, `Packages/` and `ProjectSettings/` from `goliath-quest-tmp` into the repo's
   `unity/` folder. Merge `Assets/` (keep `Assets/Scripts/`).
3. Unity Hub → **Add** → **Add project from disk** → select the repo's `unity/` folder → open it.
   The console shows compile errors about `OVRHand` and `TMPro` until steps 3 and 4 are done; that
   is expected.

`unity/.gitignore` already ignores `Library/`, `Temp/`, `Logs/`, `UserSettings/` and builds.

## 2. Switch to Android and set the player

1. **File → Build Profiles** → select **Android** → **Switch Platform**.
   In the Android profile: **Texture Compression: ASTC**, **Run Device: your Quest 3**.
2. **Edit → Project Settings → Player** → Android tab (robot icon):
   - **Other Settings → Rendering**: Color Space **Linear**. Untick **Auto Graphics API** and leave
     **Vulkan** only.
   - **Other Settings → Identification**: Minimum API Level **Android 10 (API 29)** or higher;
     Target API Level as your pinned Meta SDK asks (the Project Setup Tool in step 3.5 says).
   - **Other Settings → Configuration**: Scripting Backend **IL2CPP**; Target Architectures
     **ARM64** only (untick ARMv7).

## 3. Install the Meta XR SDK and the XR plug-in

1. **Window → Package Manager** → **+** → **Add package by name** → name
   **`com.meta.xr.sdk.core`** (Meta XR Core SDK). In the version field, enter **the version you
   pinned in your previous Quest project. Confirm it yourself; these scripts do not assume one.**
   If the name does not resolve, get "Meta XR Core SDK" from the Asset Store, then install it from
   Package Manager → My Assets, at the same version.
   Only the Core SDK is needed (OVRCameraRig, OVRManager, OVRPassthroughLayer, OVRHand,
   OVRSkeleton). The All-in-One package (`com.meta.xr.sdk.all`) also works.
2. **Edit → Project Settings → XR Plug-in Management** → **Install XR Plugin Management** if asked →
   Android tab → tick **Oculus**. (If your pinned SDK's Setup Tool asks for OpenXR with the Meta
   feature group instead, use that. The scripts only touch OVR components and work with either.)
3. **XR Plug-in Management → Oculus** → Android tab:
   - Target Devices: **Quest 3** (and Quest 3S).
   - Stereo Rendering Mode: **Multiview**.
   - Low Overhead Mode **on**, Optimize Buffer Discards **on**, Phase Sync **on**.
4. **Window → TextMeshPro → Import TMP Essential Resources** → Import. The HUD and kill labels are
   TextMeshPro 3D text (it ships inside Unity 6's uGUI package; nothing extra to install).
5. **Meta → Tools → Project Setup Tool** → Android tab → **Fix All**, then **Apply All**. Repeat until
   nothing is left under Required. This writes the standard Quest manifest bits. Then
   **Meta → Tools → Create store-compatible AndroidManifest.xml**.

Foveated rendering and 90 Hz are applied by `GameManager` at runtime on the device
(`OVRManager.foveatedRenderingLevel = High`, dynamic foveation on, `displayFrequency = 90`); no
setting is needed for them.

## 4. URP settings for passthrough

Passthrough shows through wherever the eye buffer's alpha is 0, so the URP output must keep alpha.

1. **Edit → Project Settings → Quality**: note which level the Android column uses (the green tick),
   and the Render Pipeline Asset on that level (in the URP template: `Mobile_RPAsset` in
   `Assets/Settings/`).
2. Select that asset: **Quality → HDR off**, **Anti Aliasing (MSAA) 4x**, **Render Scale 1**;
   **Rendering → Opaque Texture off**, **Depth Texture off**.
3. Select its renderer (`Mobile_Renderer`): **Post-processing off**.

## 5. Materials

Create both in `Assets/Materials/` (Project window → right-click → Create → Material). The scripts
set every colour; you only set the shader and transparency.

| Asset | Shader | Settings |
|---|---|---|
| `M_Ghost` | Universal Render Pipeline/Lit | Surface Type **Transparent**, Blending Mode **Alpha**, Render Face **Front**, **Emission** ticked |
| `M_Unlit` | Universal Render Pipeline/Unlit | Surface Type **Transparent**, Blending Mode **Alpha**, Render Face **Both** |

## 6. The scene

**File → New Scene → Basic (URP)** → save as `Assets/Scenes/Goliath.unity`. Delete **Main Camera**
and any **Global Volume**. Keep **Directional Light** (it lights the ghosts' Lit material).

Then build this, top to bottom. Prefabs are in the Project window under
**Packages → Meta XR Core SDK → Prefabs**. (Meta → Tools → Building Blocks "Camera Rig",
"Passthrough" and "Hand Tracking" produce the same components; set them as below either way.)

| # | GameObject | How | Components | Settings / references |
|---|---|---|---|---|
| 1 | `OVRCameraRig` | drag prefab `OVRCameraRig` into the scene, position (0,0,0) | OVRCameraRig, **OVRManager** | **OVRManager → Tracking → Tracking Origin Type: Floor Level**. **Quest Features → General: Hand Tracking Support: Hands Only**, Hand Tracking Frequency: **High**, **Passthrough Support: Required**. **Insight Passthrough → Enable Passthrough ✓**. **Quest Features → General: Anchor Support Enabled, Scene Support: Supported**; **Permission Requests On Startup → Scene ✓** (brief 19, see Spawn bounds). |
| 2 | `OVRCameraRig` (same object) | Add Component → **OVR Passthrough Layer** | OVRPassthroughLayer | Projection Surface: **Reconstructed**; Placement: **Underlay**; Opacity 1. |
| 3 | `OVRCameraRig/TrackingSpace/CenterEyeAnchor` | already in the prefab | Camera (tag **MainCamera**) | Camera → **Clipping Planes → Near 0.01**. **Environment → Background Type: Solid Color**, colour **(0,0,0) with A = 0**. **Rendering → Post Processing off**. The scripts find the head as `Camera.main`, else by the name `CenterEyeAnchor`. |
| 4 | `OVRHandPrefab` (left) | drag prefab `OVRHandPrefab` onto `TrackingSpace/LeftHandAnchor` | OVRHand, OVRSkeleton, OVRMesh, OVRMeshRenderer, SkinnedMeshRenderer | OVRHand **Hand Type: Hand Left**; OVRSkeleton **Skeleton Type: Hand Left**; OVRMesh **Mesh Type: Hand Left**. Leave **Skinned Mesh Renderer** and **OVR Mesh Renderer** ticked: the player sees their tracked hands (brief 19). |
| 5 | `OVRHandPrefab` (right) | drag prefab onto `TrackingSpace/RightHandAnchor` | same as #4 | same as #4 with **Right**. |
| 6 | `Game` | GameObject → Create Empty, position (0,0,0) | **FlickRecognizer**, **FlickSweep**, **GhostFactory**, **WaveManager**, **KillJuice**, **GameManager**, **RoomScene**, **GhostGrab**, AudioSource (added by KillJuice) | **GhostFactory → Ghost Material** (`ghostMaterial`) = `M_Ghost`; **GhostFactory → Unlit Material** (`unlitMaterial`) = `M_Unlit`. **GhostFactory → Models** (`models`) = every glb under `Assets/Art` (the 9 base bodies and the `Creatures/NNN.glb`); Assemble Everything fills it. Nothing else to wire. |

Add all eight scripts to the one `Game` object: they find each other with `GetComponent`, and they
find the hands at runtime (any `OVRSkeleton` with an `OVRHand` on the same object; the fingertip is
the bone named `*IndexTip*`). They create the rest themselves at Play: `Horde` (ghost root),
`Particles`, `Flick Trail`, `Kill Label`s, and head-locked `HUD Score`, `HUD Wave`, `HUD Message`
and `Vignette` under `CenterEyeAnchor`.

Leave every other Inspector value at its default: those are the web constants.

**File → Build Profiles → Android → Scene List**: add `Goliath.unity` and untick any other scene.

## 7. Play

- **Editor**: put on the headset with Link running, press **Play**. You should see your room, your
  tracked hands, and "Flick." at the bottom of your view.
- **Device**: Quest 3 on USB, accept the debugging prompt in the headset, then
  **File → Build Profiles → Android → Build And Run** → save the APK as `Builds/goliath.apk`.
  Later launches: headset → Library → Unknown Sources → GOLIATH.

How it plays: raise a hand, flick your index finger across a ghost as seen from your eye. The first
flick starts the game. The ghosts are 5 cm tall (`GhostFactory → Ghost Height M`); they crawl out of
the room's wall seams, corners and furniture, walk at about 0.25 m/s, climb over tables and couches,
and cost a life when they get within 10 cm of your feet (horizontally from your head). Pinch one
(thumb and index tips within 2 cm, the ghost's centre within 3 cm of the pinch) to lift it: it
struggles and grumbles in a bubble. Open the pinch to drop it, or flick the hand (over 0.5 m/s) to
throw it; it takes 1 damage when it lands, and a thrown one damages the ghosts it passes. Three
lives. Game over shows the score and "Flick."; a flick at least 2 s later restarts.

## The bestiary and the crawler

**Bestiary** (`Assets/Scripts/Bestiary.cs`) loads `Assets/StreamingAssets/bestiary.json` (a copy of the
repo's `data/bestiary.json`) once, at startup. **WaveManager** spawns the records in bestiary order,
ids 1 to 100 and round again, carried across waves; every random draw is mulberry32 seeded with the
wave number, as in the web build. **GhostFactory** picks, per record: `Creatures/NNN.glb` if linked,
else the archetype's base body (the table in `Bestiary.BaseBody`), else the procedural soldier. It
tints the slots with the record's palette (or the creature glb's own painted colours) through one
MaterialPropertyBlock per slot, scales by `size`, and sets `hp` (a flick is 1 damage; a hit that does
not kill flashes white and pulses) and `speed` (a multiplier on the 1.6 m/s march).

**The crawler** (task 3.5) keeps its rule: 12% of spawns are `Assets/Art/crawler.glb`, the half-torso
dragging itself on its hands at half the march speed (in the ring fallback, from the 60° arc in front of where
you look); they stop 6 cm from you, not 10 cm. A crawler roll does not use up a bestiary slot. The
bestiary's own crawler-archetype creatures use the same drag. If `crawler.glb` is not linked, there
are no crawler rolls. The crawl is two beats per 0.9 s and uses no rig or Animator. On the reach beat
the body rears up about its torn waist and creeps forward. On the pull beat it pitches over the
planted hands and surges forward. It rolls toward a different hand each cycle.

## Spawn bounds: which fallback applies

**The real room applies when the headset has one** (brief 19). `RoomScene` reads the Scene model
through the Meta XR Core SDK's own `OVRAnchor` API (no new package; `OVRSceneManager` is deprecated
since v65). It needs the room scanned in **Settings → Physical Space → Space Setup** and the
**spatial data** permission, which OVRManager asks for on first launch. Ghosts then crawl out of
floor-wall seams, wall corners, and the feet and top corners of furniture, 70% from within 2 m of you,
never nearer than 0.6 m, and climb any table, couch or box in their way.

**Fallback, no scene** (permission denied, no Space Setup, no anchors, or the read fails): a floor
ring around your head, 70% at 1-2 m and 30% at 2-3 m, on the tracking floor (y = 0), nothing to
climb. Granting the permission later switches to the room on the next spawn. The log says which
(`WaveManager: spawning from ...`, `RoomScene: ...`).

## Haptics

None. The build is hands-only, so there is no controller to vibrate. The kill reads through the
squash, the 12 particles, the shake, the thud and the score pop.

## Troubleshooting

| Symptom | Fix |
|---|---|
| Black background instead of your room | Camera background alpha must be 0; HDR off in the URP asset; Enable Passthrough ticked on OVRManager; over Link, the Link beta passthrough setting on. |
| Pink ghosts | `M_Ghost` / `M_Unlit` not assigned on GhostFactory, or not URP shaders. |
| No HUD text, console asks for TMP | Step 3.4: Import TMP Essential Resources. |
| Console: "no index fingertip found" | The `OVRHandPrefab`s are missing or set to the wrong hand type, or hand tracking is off in the headset (Settings → Movement tracking → Hand tracking). |
| Flicks never register | Hold the hand at least 10 cm from your eyes and in view; the stroke must be fast and short, as in the web build. Check that hand tracking confidence is high (good lighting). |
