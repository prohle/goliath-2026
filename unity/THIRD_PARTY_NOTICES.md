# Third-party notices: GOLIATH Quest build (`unity/`)

## Original work

Everything in `unity/Assets/` (scripts, procedural meshes, generated sounds and textures) is original
work, licensed under the GNU Affero General Public License v3.0 (see `/LICENSE`). The ghost mesh,
the thud and the vignette are generated at runtime by the scripts; the project contains no third-party
models, textures or audio files.

## Third-party components

None of these are committed to the repository. They are fetched by the Unity Package Manager and are
included in the built APK under their own licences.

| Component | Package | Licence |
|---|---|---|
| Meta XR Core SDK (OVRCameraRig, OVRManager, OVRPassthroughLayer, OVRHand, OVRSkeleton) | `com.meta.xr.sdk.core` | **Meta Platforms Technologies SDK License Agreement** (formerly the Oculus SDK License Agreement), https://developer.oculus.com/licenses/oculussdk/ |
| Unity engine and runtime | - | Unity Terms of Service / Unity Software Additional Terms |
| Universal Render Pipeline | `com.unity.render-pipelines.universal` | Unity Companion License |
| TextMeshPro (inside uGUI) and its essential-resources font | `com.unity.ugui` | Unity Companion License |
| XR Plug-in Management, Oculus XR Plugin | `com.unity.xr.management`, `com.unity.xr.oculus` | Unity Companion License |
| glTFast (imports `Assets/Art/*.glb`; optional, for the crawler) | `com.unity.cloud.gltfast` | Apache License 2.0 |

## Open licence question for the entrant

The Meta XR SDK and the Unity runtime are proprietary, and the AGPL does not by itself permit
distributing an APK that combines AGPL code with them. The usual remedy is an additional permission
under AGPL section 7 from the copyright holder, added to the licence header, for example:

> As an additional permission under GNU AGPL version 3 section 7, you may combine this program with
> the Unity engine and runtime and the Meta XR SDK, and distribute the result, without those
> components being covered by the AGPL.

This text is a suggestion, not legal advice. The entrant decides whether to adopt it.
