# Submission build record — December 4, 2026

- Native application: GOLIATH, `com.intentionalstudio.goliath`.
- Unity: 6000.6.2f1, Android IL2CPP build.
- Latest build completed at **14:54 EST**: **Succeeded, zero errors**, 119 seconds. Unity reported 407 warnings; these are not presented as a warning-free build.
- Installed and launched on the connected Quest 3 at 14:56 EST. Crowded combat and two night clears were recorded, followed by isolated witch, bat and boss captures. The witch was defeated through tracked hand contact at 15:07 EST, the bat flyby ran at 15:09 EST, and the selected boss was defeated with its earned clear celebration at 15:12 EST.
- The unchanged conversation pipeline was verified on the preceding build at 13:59 EST, in both the Quest recording and device logs.
- APK signature verified with Android apksigner, APK Signature Scheme v2.
- APK SHA-256: `e63af2ea3918d8c2498ee7b7b97a41649edc4b30dffd3c822fa12b01af6b3cfa` (825,758,107 bytes).
- APK uses the existing Android debug certificate for sideloaded hackathon testing; it is not represented as a production-store release.
- This build adds the persistent Crowd Next setting and explicit recording encounter selection to gameplay baseline bc9d1a2. Conversation participants are protected through a nearby release; other ghosts and combat timers wait. Follow-up questions wait for a pending answer instead of cancelling it. Dialogue above held ghosts defaults on, persists the player choice, and is controlled in the gear. Mic Setup shares the startup route to Quest microphone settings.
- The existing startup microphone check prompts on missing permission or a system-muted microphone. The app does not bypass OS permission or secretly unmute the microphone.
- Repository history and the updated gameplay script directory were scanned with Gitleaks on December 4, with no detected secrets. This is a scanner result, not a guarantee that every possible secret is absent.

The demo uses actual Quest capture. Generated narration is an editorial track, not substituted ghost dialogue. Response latency is only stated if supported by the recorded exchange or matching device logs.

## Recorded conversation check

On December 4 at 13:59 EST, the player asked **“What is your name?”** The device transcribed that question and generated **“Gemmulla Greta, my name is.”** Kokoro then spoke the complete answer. The generated name differs from the character's authored name (Gallows Greta); the demo retains the actual response rather than correcting or replacing it.

- Speech recognition: **918 ms**.
- Language model: **265 ms to first token**, **727 ms for the complete 10-token reply**.
- Speech synthesis: **3,073 ms**.
- Last detected player word to first spoken reply: **5.37 seconds** including endpoint detection, queueing and playback.
- The conversation ended after **one completed exchange**, rather than being killed mid-answer. Combat director state stayed at Crossfire 3 seconds during the conversation and resumed afterward.

These measurements describe this one recorded exchange, not guaranteed latency. The demo preserves the question, waiting time and reply in one continuous excerpt. A separate synthetic-input test did not complete and is not used as submission proof.



