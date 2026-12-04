# Submission build record — December 4, 2026

- Native application: GOLIATH, `com.intentionalstudio.goliath`.
- Unity: 6000.6.2f1, Android IL2CPP build.
- Build completed at 13:17 EST: **Succeeded, zero errors**. Unity reported 407 warnings; these are not presented as a warning-free build.
- Installed on the connected Quest 3 at 13:18 EST and launched successfully.
- APK signature verified with Android apksigner, APK Signature Scheme v2.
- APK SHA-256: `75a2972e4d951c5b9004f5a2fda3eb02e406bdfe2aef07542cdb7ecce31cf9d8`.
- The final gameplay change restores optional dialogue above held ghosts. It defaults on, persists the player choice, and is controlled in the gear. Mic Setup in the gear shares the startup route to Quest microphone settings.
- The existing startup microphone check prompts on missing permission or a system-muted microphone. The app does not bypass OS permission or secretly unmute the microphone.
- Repository history was scanned with Gitleaks before submission documentation changes: 112 commits, no detected secrets. This is a scanner result, not a guarantee that every possible secret is absent.

The demo uses actual Quest capture. Generated narration is an editorial track, not substituted ghost dialogue. Response latency is only stated if supported by the recorded exchange or matching device logs.
