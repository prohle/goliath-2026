# GOLIATH Quest 3: editor assembly

## Fast path (three steps)

1. **Only if `unity/ProjectSettings/` does not exist yet:** Unity Hub → **New project** →
   **Universal 3D** (URP) → name `goliath-quest-tmp`, any location outside the repo → **Create
   project**, then close that editor. Copy its `Assets/`, `Packages/` and `ProjectSettings/` into the
   repo's `unity/`, merging `Assets/`, and **keep the repo's `Packages/manifest.json`** (it pins the
   Meta SDK 209.0.0, OpenXR 1.19.0, XR Management 4.6.1 and glTFast). Hub → **Add** → **Add
   project from disk** → `unity/` → open it.
2. **Wait for the package resolve** (the progress bar at the bottom right). Compile errors about
   `OVRHand`, `OVRManager` or `TMPro` before it finishes are expected. If Unity was already open
   when the manifest changed, click the editor window so it refreshes.
3. Menu **GOLIATH → Assemble Everything**. When the console prints the checklist and "Fix All
   finished", run **GOLIATH → Verify**. Every line should say PASS. Then press **Play**.

The script does steps 2-6 below and runs the Meta Project Setup Tool's Fix All. Its checklist names
anything left for you, which is normally: confirm the Project Setup Tool shows nothing under Required,
and (optional) drag `Assets/Art/crawler.glb` onto GhostFactory's Crawler Model. The long recipe
below stays as the manual reference.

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
| 1 | `OVRCameraRig` | drag prefab `OVRCameraRig` into the scene, position (0,0,0) | OVRCameraRig, **OVRManager** | **OVRManager → Tracking → Tracking Origin Type: Floor Level**. **Quest Features → General: Hand Tracking Support: Hands Only**, Hand Tracking Frequency: **High**, **Passthrough Support: Required**. **Insight Passthrough → Enable Passthrough ✓**. Scene / Anchor support: leave off (see Spawn bounds). |
| 2 | `OVRCameraRig` (same object) | Add Component → **OVR Passthrough Layer** | OVRPassthroughLayer | Projection Surface: **Reconstructed**; Placement: **Underlay**; Opacity 1. |
| 3 | `OVRCameraRig/TrackingSpace/CenterEyeAnchor` | already in the prefab | Camera (tag **MainCamera**) | Camera → **Environment → Background Type: Solid Color**, colour **(0,0,0) with A = 0**. **Rendering → Post Processing off**. The scripts find the head as `Camera.main`, else by the name `CenterEyeAnchor`. |
| 4 | `OVRHandPrefab` (left) | drag prefab `OVRHandPrefab` onto `TrackingSpace/LeftHandAnchor` | OVRHand, OVRSkeleton, OVRMesh, OVRMeshRenderer, SkinnedMeshRenderer | OVRHand **Hand Type: Hand Left**; OVRSkeleton **Skeleton Type: Hand Left**; OVRMesh **Mesh Type: Hand Left**. Optional: untick **Skinned Mesh Renderer** so your real hand shows through passthrough. |
| 5 | `OVRHandPrefab` (right) | drag prefab onto `TrackingSpace/RightHandAnchor` | same as #4 | same as #4 with **Right**. |
| 6 | `Game` | GameObject → Create Empty, position (0,0,0) | **FlickRecognizer**, **FlickSweep**, **GhostFactory**, **WaveManager**, **KillJuice**, **GameManager**, AudioSource (added by KillJuice) | **GhostFactory → Ghost Material** (`ghostMaterial`) = `M_Ghost`; **GhostFactory → Unlit Material** (`unlitMaterial`) = `M_Unlit`. Optional, the crawler: **GhostFactory → Crawler Model** (`crawlerModel`) = `Assets/Art/crawler.glb` (see "The crawler"). Nothing else to wire. |

Add all six scripts to the one `Game` object: they find each other with `GetComponent`, and they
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
flick starts the game; ghosts spawn around you, march at your head, and cost a life when they get
within 2 m (web `GHOST_REACH_DIST`). Three lives. Game over shows the score and "Flick."; a flick at
least 2 s later restarts.

## The crawler (task 3.5)

12% of spawns are crawlers (12 of the registry's 100 variants): the half-torso from
`Assets/Art/crawler.glb` dragging itself on its hands, at half the march speed, from the 60° arc of the
ring in front of where you look. They stop 1.2 m from you, not 2 m. To turn them on:

1. **Window → Package Manager → + → Add package by name** `com.unity.cloud.gltfast` (glTFast,
   Apache-2.0). Unity then imports every `Assets/Art/*.glb` as a model.
2. Drag `Assets/Art/crawler.glb` onto **GhostFactory → Crawler Model** (`crawlerModel`).

If Crawler Model is empty, the game runs with the soldier only. The crawl is two beats per 0.9 s
and uses no rig or Animator. On the reach beat the body rears up about its torn waist and creeps
forward. On the pull beat it pitches over the planted hands and surges forward. It rolls toward a
different hand each cycle.

## Spawn bounds: which fallback applies

The **3 m ring around the player applies.** Ghosts spawn on the floor at a random angle, 3 m
(`WaveManager → Spawn Ring Radius`) from your head. Room walls from Scene anchors are not used:
`OVRSceneManager` is deprecated in current Meta SDKs in favour of the MR Utility Kit, which is a
separate package outside this build's two-package rule. The game needs no room setup.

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
