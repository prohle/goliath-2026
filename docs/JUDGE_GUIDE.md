# Judge guide — GOLIATH

## Intended device and access

The submission is the native **Meta Quest 3** application, package `com.intentionalstudio.goliath`. No app login or API key is needed. Download the APK from the [Kiroween release](https://github.com/prohle/goliath-2026/releases/tag/kiroween-2026-final); install with Android platform-tools as described in the README. Use a clear, safe seated or standing play space and enable hand tracking. Developer mode/USB debugging is required for sideloading.

The `web/` directory is an early mouse/touch prototype. It is not evidence of the full Quest hand-tracking or local speech experience.

## A short test

1. Open Goliath with the headset worn. Allow microphone access and make sure the system microphone is unmuted. The introduction provides the premise; the skip/resume controls let returning players reach play.
2. In the cathedral, let a wave approach. Reach toward a ghost and close your fingers to hold it. Try a flick for knockback and a close-hand attack for a finish. The objective and wave feedback provide the combat goal.
3. Try the tornado near enemies, then throw the galaxy with a deliberate hand release. Its throw distance depends on hand motion; the tornado hits harder nearer its centre.
4. Hold a ghost, speak a short clear question, then pause for its reply. While conversation is active, other ghosts wait and the participant is protected, including a brief nearby release. The models are bundled on the device. Initial preparation and subsequent reply timing depend on load. An immediate stock reaction is not proof of an LLM-generated answer. See `SUBMISSION_BUILD.md` for the recorded exchange and measured timing.
5. In the gear, **DIALOGUE ON/OFF** toggles the text above a held ghost; it defaults on and remembers the choice. **MIC SETUP** opens Quest settings so the player can enable the microphone. Use the gear to inspect settings and switch to mixed reality. Permit space access/scan when requested for room-aware placement. Cathedral play does not require a room scan.
6. Clear an encounter and observe progress. Remove the headset briefly and return to check pause/resume.

The campaign has ten nights and three assaults per night, with bosses at the campaign's five boss checkpoints. Clear celebrations mark progress, and completing the campaign unlocks Blood Night. The gear's Ghost Size slider changes creature scale; Crowd Next changes the population of the next assault, so it does not suddenly remove a fight already in progress.

## Recording controls

For the demonstration, explicit Android launch extras selected existing witch, bat and boss encounters so they could be filmed separately. `goliath_capture` accepts `crowd`, `witch`, `bats` or `boss`; these controls are inactive on an ordinary launch. They set the recording size/crowd settings and select an encounter; they do not synthesize tracked hands, award kills or trigger an unearned victory. The crowded recording also includes a naturally completed Night 2 and its boss-clear celebration. The edited demo does not represent its selected shots as one continuous campaign run; its conversation excerpt is explicitly uncut.

## What to inspect in the source

- `GhostGrab.cs`, `HandSmash.cs`, `Spells.cs`: gesture-driven combat and attack roles.
- `GhostArgue.cs`, `LocalAI.cs`, `unity/native/`: voice detection, transcription, generated responses and speech playback.
- `WorldMode.cs`, `RoomScene.cs`: virtual and mixed-reality worlds.
- `.kiro/`, `briefs/`: development process and evolving intent.

## Troubleshooting

- **Not in the regular app grid:** check Library → Unknown Sources after sideloading.
- **No conversation:** unmute the system microphone, allow permission, hold a ghost, wait for initial model preparation, speak clearly and leave a pause. In diagnostic logs, `[GOLIATH ear]`, `[GOLIATH brain]`, and `[GOLIATH voice]` identify the three stages.
- **No sound:** check headset speaker volume and the game's audio settings.
- **Multiple USB devices:** specify the target serial with `adb -s`.
- **Unsafe or misplaced room layout:** use a clear play area and the in-game environment/setup controls before continuing.

## Evidence limits

The video is edited gameplay captured on a real Quest 3. Any conversational excerpt presented as a response-time demonstration must retain its real waiting time. The application includes both scripted ghost reactions and generated speech. A 90 Hz display request is not a guarantee of 90 rendered frames per second. The submitted artifact is a hackathon build, not a claim of production certification across all Quest hardware.

