# GOLIATH

**You are the giant. The ghosts have picked the wrong room.**

A hands-first ghost battle for **Meta Quest 3**, with a virtual cathedral and mixed-reality play in your own room. Grab, flick, crush, cast a tornado, or throw a galaxy. Hold a ghost and speak to it: an on-device speech pipeline can turn your words into a spoken reply.

**Kiroween 2026 · Frankenstein category · Built with Kiro**

[Submitted to Kiroween on December 4, 2026](https://devpost.com/software/goliath-vcap4m).

- [Watch the 2:57 public demo](https://youtu.be/72pekxaWqvA) — actual Quest play, all 100 designs, an uncut conversation and Kiro evidence.
- [Download the submitted Quest APK](https://github.com/prohle/goliath-2026/releases/tag/kiroween-2026-final)
- [Judge setup and five-minute test](docs/JUDGE_GUIDE.md)
- [Kiro evidence and development history](docs/KIRO_EVIDENCE.md)
- [Third-party software, models, and attribution](THIRD_PARTY_NOTICES.md)

## Play

Use tracked hands, without controllers. Fight through the cathedral's encounters or switch to mixed reality and defend your real room. Physical gestures have different purposes: a flick knocks an enemy back, close contact can finish it, and spells reach or control a crowd. Ghosts react to being held and to the player's voice.

Survive **10 nights**, clear **three assaults per night**, and defeat the **five bosses** along the way to unlock endless Blood Night. Successful clears trigger the Ascension celebration. The gear lets players resize ghosts from **5–45 cm** and set **Crowd Next** from **1–2×** for subsequent assaults.

The authored bestiary contains **100 individually named ghosts across 10 themes**. Kiro's collection design specifies appearances, palettes, body details, movement tells and death designs; procedural Blender tools turn that data into creature assets. Character identity and death-story context inform spoken replies, with extended histories and secrets for featured characters. The flying witch and bat flocks add encounters beyond that hundred-character collection. [Explore the design and implementation evidence](docs/KIRO_EVIDENCE.md).

The speech system combines **Whisper STT → Qwen2.5 LLM → Kokoro TTS**. The submitted build bundles the models and runs inference locally on the headset. Speech recognition and generation use background workers; speech can start sentence by sentence. Spoken exchanges depend on microphone access, a clear phrase, model readiness, and headset load. Scripted reactions and generated replies are separate systems; not every ghost line is an LLM response. We do not claim a universal response time or a measured constant 90 FPS.

## Install the submitted build

Download `Goliath-Kiroween-2026.apk` from the release above. Enable developer mode and USB debugging on your Quest, accept the computer's debugging prompt, then use Android platform-tools:

```powershell
adb devices
adb install -r Goliath-Kiroween-2026.apk
adb shell am start -n com.intentionalstudio.goliath/com.unity3d.player.UnityPlayerGameActivity
```

If the activity differs on your device, launch **Goliath** from Library → Unknown Sources. With multiple connected headsets, add `-s YOUR_DEVICE_SERIAL` after `adb`. No Goliath account or cloud API key is required. Allow microphone permission and unmute the Quest microphone for conversation; room scanning is optional for the virtual cathedral. Allow the initial model preparation to finish before testing speech.

## Build from source

The active project is **`My project/`**, using Unity **6000.6.2f1**, Android Build Support, the Android SDK/NDK, and OpenJDK installed through Unity Hub. Package versions are recorded in its `Packages/` directory. Open that project, allow package resolution, and close the editor before a batch build.

From the repository root in PowerShell:

```powershell
.\unity\fetch-ai.ps1 -Brain 0.5b
& 'C:\Program Files\Unity\Hub\Editor\6000.6.2f1\Editor\Unity.exe' `
  -batchmode -quit -buildTarget Android -projectPath "$PWD\My project" `
  -executeMethod GoliathAssembly.FullPipeline -logFile "$PWD\goliath-batch.log"
```

The output is `My project/Builds/goliath.apk`. Model downloads and some native dependencies are intentionally excluded from Git; `fetch-ai.ps1` retrieves pinned files and checks their hashes. The submitted APK uses **Qwen2.5 0.5B**, so specify that option rather than the fetch script's older default. Native bridge sources and their build instructions live in `unity/native/`. The committed project contains the game source, authored assets, narration, and assembly tooling; large upstream model files are reproducibly fetched rather than checked in.

The older `unity/build-and-install.ps1` and `unity/deploy.ps1` wrappers contain workstation-specific paths; the commands above avoid those assumptions. Do not replace active scripts with the historical copies under `unity/Assets/`.

## Repository map

| Path | Purpose |
|---|---|
| `.kiro/` | Original requirements, design, tasks, steering, custom agent and MCP configuration |
| `briefs/` | Focused implementation briefs and evolving acceptance criteria |
| `My project/Assets/Scripts/` | Current Quest gameplay, hand interaction, speech, and presentation |
| `My project/Assets/Editor/` | Scene assembly, checks, and Android build tooling |
| `unity/native/` | Native STT, LLM and TTS bridges |
| `unity/fetch-ai.ps1` | Pinned upstream model and runtime downloads |
| `blender/`, `design/`, `data/` | Procedural creature tooling, bestiary design and data |
| `web/` | Early browser prototype, frozen on November 22; not Quest feature parity |
| `docs/` | Submission evidence and judge instructions |

## Kiro and other development tools

Kiro's specifications, steering, CLI workflow and `goliath-builder` agent structured development. The public `.kiro` directory and focused briefs show that process. Later testing, debugging and submission preparation also used Codex; we do not attribute every change exclusively to Kiro. [See the evidence map](docs/KIRO_EVIDENCE.md).

## Project origin and license

The first repository commit is **November 21, 2026** (`223e4ed`), within the stated Kiroween creation window. The original project disclosure records that Quest deployment procedures and Meta SDK configuration knowledge were adapted from the entrant's earlier Kiln notes, not its game code or assets. Unity, Meta SDKs, open-source libraries, fonts, pretrained speech/language models and development tools predate this entry and are disclosed in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

Original repository code is **AGPL-3.0**; see [LICENSE](LICENSE). Dependencies retain their own licenses. Historical specs document the starting design and are not a claim that every early requirement matches the final game.
