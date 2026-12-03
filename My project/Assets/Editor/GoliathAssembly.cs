// GOLIATH Quest build: README-ASSEMBLY.md steps 2-6 as one menu click inside the open editor.
//
// GOLIATH -> Assemble Everything   does the recipe, step by step, with a progress bar.
// GOLIATH -> Verify                re-checks every step and logs pass/fail per line.
// GoliathAssembly.FullPipeline     batch mode: assemble + build the APK (unity/build-and-install.ps1).
//
// The configuration mirrors the founder's Kiln Quest project (same Unity 6, Meta XR Core SDK 209):
// Android, IL2CPP, ARM64, API 29/34, linear, OpenXR loader + Meta XR feature, OVRProjectConfig hands
// only. Every API name was checked against the Meta SDK 209, OpenXR 1.19, XR Management 4.6.1 and
// URP 17.6 sources on disk. No GUIDs: prefabs are found with AssetDatabase.FindAssets.
//
// Target project: "My project/" (Unity 6 Mixed Reality template). The template already ships the
// OpenXR loader on Android with Meta Quest Support, the Hand Tracking Subsystem and TMP essentials;
// those steps now just confirm them. Its Standalone loader is XR Simulation, which this script swaps
// for OpenXR so Play over Quest Link reaches the headset. The template's AR Foundation Meta features
// (passthrough camera, planes, anchors, ...) are switched off: GOLIATH's passthrough is
// OVRPassthroughLayer over the Meta XR Feature, and the Goliath scene has no AR Session.
// The game reads data from Assets/StreamingAssets/bestiary.json (copied from ../data if missing) and
// links every glb under Assets/Art into GhostFactory.models; run Assemble again after new glbs land.
// This file is editor tooling only; it never touches Assets/Scripts/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

public static class GoliathAssembly
{
    const string Tag = "[GOLIATH] ";
    const string MaterialsDir = "Assets/Materials";
    const string GhostMaterialPath = "Assets/Materials/M_Ghost.mat";
    const string UnlitMaterialPath = "Assets/Materials/M_Unlit.mat";
    const string VertexColourMaterialPath = "Assets/Materials/M_GhostVC.mat";
    const string VertexColourShader = "GOLIATH/Ghost Vertex Colour";
    const string HandMaterialPath = "Assets/Materials/M_GhostHand.mat";
    const string HandShader = "GOLIATH/Ghost Hand"; // brief 23: rim outline, the real hand shows through
    const string ScenesDir = "Assets/Scenes";
    const string ScenePath = "Assets/Scenes/Goliath.unity";
    const string AppId = "com.intentionalstudio.goliath"; // unity/deploy.ps1 $Package
    const string MetaCore = "com.meta.xr.sdk.core";
    const string MetaCoreVersion = "209.0.0";
    const string GltFast = "com.unity.cloud.gltfast";
    const string OpenXrLoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
    const string SimulationLoaderType = "UnityEngine.XR.Simulation.SimulationLoader";
    const string UnityMetaFeatureNamespace = "UnityEngine.XR.OpenXR.Features.Meta"; // com.unity.xr.meta-openxr
    const string ArtDir = "Assets/Art";
    const string BestiaryAsset = "Assets/StreamingAssets/bestiary.json";
    const string BestiarySource = "../data/bestiary.json"; // the repo's data/, relative to My project/
    const int MinSdk = 29;    // Kiln: AndroidMinSdkVersion 29
    const int TargetSdk = 34; // Kiln: AndroidTargetSdkVersion 34 ("Meta rejects 35+")
    const float NearClipM = 0.01f; // brief 19, = GameManager.nearClipM

    static readonly string[] RequiredPackages =
    {
        MetaCore, "com.unity.xr.management", "com.unity.xr.openxr", "com.unity.xr.hands",
        "com.unity.render-pipelines.universal", "com.unity.ugui", GltFast,
    };

    static readonly List<string> doneLog = new List<string>();
    static readonly List<string> manualLog = new List<string>();
    static readonly List<string> failedLog = new List<string>();

    // ------------------------------------------------------------------------------------------
    // Assemble Everything
    // ------------------------------------------------------------------------------------------

    [MenuItem("GOLIATH/Assemble Everything", priority = 0)]
    public static void AssembleEverything()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorUtility.DisplayDialog("GOLIATH", "Leave Play mode first, then run Assemble Everything.", "OK");
            return;
        }
        if (!PackagesReady()) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.Log(Tag + "Assembly cancelled: the open scene has unsaved changes.");
            return;
        }

        doneLog.Clear();
        manualLog.Clear();
        failedLog.Clear();

        var steps = AssemblySteps(false);

        try
        {
            for (int i = 0; i < steps.Length; i++)
            {
                string name = steps[i].name;
                EditorUtility.DisplayProgressBar("GOLIATH: Assemble Everything", name, (float)i / steps.Length);
                Debug.Log(Tag + "Step " + name + " ...");
                try
                {
                    steps[i].run();
                    Debug.Log(Tag + "Step " + name + ": OK");
                }
                catch (Exception e)
                {
                    failedLog.Add("Step " + name + ": " + e.Message);
                    Debug.LogError(Tag + "Step " + name + " FAILED: " + e.Message + "\n" + e);
                }
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();
        Report();
    }

    /// <summary>The Assemble Everything recipe. In batch mode step 7 is skipped: Fix All runs in the
    /// background and -quit would kill it half way.</summary>
    static (string name, Action run)[] AssemblySteps(bool batch)
    {
        return new (string name, Action run)[]
        {
            ("1 [recipe 2] Android platform + player settings", new Action(AndroidAndPlayer)),
            ("2 [recipe 3] XR Plug-in Management: OpenXR + Meta XR feature, Quest 3, multiview", new Action(XrManagement)),
            ("3 [recipe 4] URP asset + renderer for passthrough", new Action(Urp)),
            ("4 [recipe 3.4] TextMeshPro essentials", new Action(TmpEssentials)),
            ("4b Brief 70 creepy font: Rubik Glitch as the TMP default", new Action(CreepyFont)),
            ("5 [recipe 5] Materials M_Ghost + M_Unlit", new Action(Materials)),
            ("5b Bestiary in StreamingAssets + glb import check", new Action(BestiaryAndArt)),
            ("5c Brief 28 local AI: arm64 plugins + bundled models", new Action(LocalAi)),
            ("6 [recipe 6] Scene Goliath.unity", new Action(BuildScene)),
            batch
                ? ("7 [recipe 3.5] Meta Project Setup Tool: Fix All (skipped in batch mode)", new Action(ProjectSetupSkipped))
                : ("7 [recipe 3.5] Meta Project Setup Tool: Fix All", new Action(ProjectSetupFixAll)),
        };
    }

    static List<string> MissingPackages()
    {
        var installed = new HashSet<string>();
        foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()) installed.Add(p.name);
        var missing = new List<string>();
        foreach (string name in RequiredPackages)
            if (!installed.Contains(name)) missing.Add(name);
        return missing;
    }

    static bool PackagesReady()
    {
        var missing = MissingPackages();
        if (missing.Count == 0) return true;

        UnityEditor.PackageManager.Client.Resolve();
        string list = string.Join(", ", missing);
        Debug.LogWarning(Tag + "Packages not resolved yet: " + list + ". Package Manager refresh requested.");
        EditorUtility.DisplayDialog("GOLIATH",
            "Unity has not finished installing these packages from Packages/manifest.json:\n\n" + list +
            "\n\nA refresh has been requested. Wait until the progress bar at the bottom right is gone and " +
            "the console stops compiling, then run GOLIATH > Assemble Everything again.", "OK");
        return false;
    }

    // Step 1 [recipe 2] ---------------------------------------------------------------------------

    static void AndroidAndPlayer()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                throw new Exception("SwitchActiveBuildTarget(Android) returned false. Install Android Build " +
                                    "Support (with OpenJDK and SDK/NDK) for this editor in Unity Hub.");
            Done("Build target switched to Android");
        }
        else
        {
            Done("Build target already Android");
        }
        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)MinSdk;
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetSdk;
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.SetMobileMTRendering(BuildTargetGroup.Android, true);
        // Brief 23: the creatures are skinned at runtime (GhostWalk.cs); skinning on the CPU would cost frames.
        if (PlayerSettings.meshDeformation == MeshDeformation.CPU) PlayerSettings.meshDeformation = MeshDeformation.GPUBatched;

        // Kiln: VR is landscape only; auto-rotation in all four directions fails Meta's validator.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
        PlayerSettings.allowedAutorotateToPortrait = false;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;

        PlayerSettings.productName = "GOLIATH";
        PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, AppId);

        Done("Player (Android): Vulkan only, IL2CPP, ARM64, API " + MinSdk + "/" + TargetSdk +
             ", linear, ASTC, landscape, " + AppId);
    }

    // Step 2 [recipe 3] ---------------------------------------------------------------------------

    static XRGeneralSettingsPerBuildTarget XrSettingsAsset(bool create)
    {
        EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out XRGeneralSettingsPerBuildTarget per);
        if (per != null) return per;

        string[] found = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
        if (found.Length > 0)
            per = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(found[0]));
        if (per == null && create)
        {
            EnsureFolder("Assets/XR");
            per = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(per, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
        }
        if (per != null) EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, per, true);
        return per;
    }

    static bool HasOpenXrLoader(XRManagerSettings manager)
    {
        if (manager == null) return false;
        foreach (var loader in manager.activeLoaders)
            if (loader != null && loader.GetType().FullName == OpenXrLoaderType) return true;
        return false;
    }

    static void XrManagement()
    {
        var per = XrSettingsAsset(true);
        if (!per.HasSettingsForBuildTarget(BuildTargetGroup.Android)) per.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Android);
        if (!per.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android)) per.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

        var android = per.SettingsForBuildTarget(BuildTargetGroup.Android);
        android.InitManagerOnStart = true;
        EditorUtility.SetDirty(android);

        if (!HasOpenXrLoader(android.Manager) &&
            !XRPackageMetadataStore.AssignLoader(android.Manager, OpenXrLoaderType, BuildTargetGroup.Android))
            throw new Exception("XR Plug-in Management refused the OpenXR loader for Android.");
        EditorUtility.SetDirty(android.Manager);
        Done("XR Plug-in Management: OpenXR loader on Android, initialise on startup (Kiln's setup)");

        var openxr = ConfigureFeatures(BuildTargetGroup.Android, true);
        openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced; // Multiview on Android
        EditorUtility.SetDirty(openxr);
        Done("OpenXR (Android): Meta XR Feature + Meta Quest Support + Hand Tracking Subsystem on, Meta Quest Occlusion + Session on " +
             "(brief 42: the Depth API room), the other template AR Foundation Meta features off, render mode Single Pass Instanced (Multiview)");

        // Standalone = Play in the editor over Quest Link. The MR template ships XR Simulation here.
        if (!per.HasSettingsForBuildTarget(BuildTargetGroup.Standalone)) per.CreateDefaultSettingsForBuildTarget(BuildTargetGroup.Standalone);
        if (!per.HasManagerSettingsForBuildTarget(BuildTargetGroup.Standalone)) per.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Standalone);
        var desktop = per.SettingsForBuildTarget(BuildTargetGroup.Standalone);
        desktop.InitManagerOnStart = true;
        EditorUtility.SetDirty(desktop);
        XRPackageMetadataStore.RemoveLoader(desktop.Manager, SimulationLoaderType, BuildTargetGroup.Standalone);
        if (!HasOpenXrLoader(desktop.Manager) &&
            !XRPackageMetadataStore.AssignLoader(desktop.Manager, OpenXrLoaderType, BuildTargetGroup.Standalone))
            throw new Exception("XR Plug-in Management refused the OpenXR loader for Standalone.");
        EditorUtility.SetDirty(desktop.Manager);
        ConfigureFeatures(BuildTargetGroup.Standalone, false);
        Done("XR Plug-in Management (Standalone, for Play over Link): XR Simulation off, OpenXR on, Meta XR Feature + Hand Tracking on");

        var config = OVRProjectConfig.CachedProjectConfig;
        config.targetDeviceTypes = new List<OVRProjectConfig.DeviceType>
            { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S };
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.HandsOnly;
        config.handTrackingFrequency = OVRProjectConfig.HandTrackingFrequency.HIGH;
        config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        // Brief 19: RoomScene reads the room's planes and volumes. Supported, not Required: without a
        // scene model or the permission the game spawns from the floor ring.
        config.anchorSupport = OVRProjectConfig.AnchorSupport.Enabled;
        config.sceneSupport = OVRProjectConfig.FeatureSupport.Supported;
        // Brief 39 (the purple orb when looking down): a passthrough app may suppress the system boundary
        // visuals; BOUNDARY_VISIBILITY in the manifest, OVRManager asks for it once passthrough is up.
        config.boundaryVisibilitySupport = OVRProjectConfig.FeatureSupport.Supported;
        OVRProjectConfig.CommitProjectConfig(config);
        Done("Meta project config: Quest 3 + 3S, Hands Only, hand tracking High, Passthrough Required, " +
             "Anchor support Enabled, Scene support Supported (USE_SCENE in the manifest), boundary visibility Supported");
    }

    /// <summary>Meta XR Feature + hand tracking on (and Meta Quest Support on Android); the MR template's
    /// AR Foundation Meta features off.</summary>
    static OpenXRSettings ConfigureFeatures(BuildTargetGroup group, bool android)
    {
        FeatureHelpers.RefreshFeatures(group);
        var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (openxr == null) throw new Exception("No OpenXR settings for " + group + ": is com.unity.xr.openxr installed?");
        bool meta = false;
        var off = new List<string>();
        foreach (var feature in openxr.GetFeatures<OpenXRFeature>())
        {
            Type t = feature.GetType();
            // Brief 42: the Depth API (DepthRoom's no-scan room) needs Unity's Meta Quest Occlusion feature (the OpenXR
            // XR_META_environment_depth provider Meta XR Core's EnvironmentDepthManager uses) and, by its validation
            // rule, the Meta Quest Session feature (it only creates an unstarted session subsystem).
            bool on = t.Name == "MetaXRFeature" || t.Name == "HandTracking" ||
                      (android && (t.Name == "MetaQuestFeature" || t.Name == "AROcclusionFeature" || t.Name == "ARSessionFeature"));
            if (on)
            {
                feature.enabled = true;
                EditorUtility.SetDirty(feature);
                if (t.Name == "MetaXRFeature") meta = true;
            }
            else if (t.Namespace == UnityMetaFeatureNamespace && t.Name.StartsWith("AR") && feature.enabled)
            {
                feature.enabled = false;
                EditorUtility.SetDirty(feature);
                off.Add(t.Name);
            }
        }
        if (!meta) throw new Exception("The Meta XR OpenXR feature is not registered for " + group +
                                       ": is com.meta.xr.sdk.core " + MetaCoreVersion + " installed?");
        if (off.Count > 0) Done("OpenXR (" + group + "): switched off " + string.Join(", ", off));
        return openxr;
    }

    static bool FeatureEnabled(BuildTargetGroup group, string typeName)
    {
        var s = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
        if (s == null) return false;
        foreach (var f in s.GetFeatures<OpenXRFeature>())
            if (f.GetType().Name == typeName) return f.enabled;
        return false;
    }

    // Step 3 [recipe 4] ---------------------------------------------------------------------------

    static int AndroidDefaultQualityLevel()
    {
        try
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (assets.Length == 0) return -1;
            var map = new SerializedObject(assets[0]).FindProperty("m_PerPlatformDefaultQuality");
            if (map == null || !map.isArray) return -1;
            for (int i = 0; i < map.arraySize; i++)
            {
                var entry = map.GetArrayElementAtIndex(i);
                var key = entry.FindPropertyRelative("first");
                var value = entry.FindPropertyRelative("second");
                if (key != null && value != null && key.stringValue == "Android") return value.intValue;
            }
        }
        catch (Exception)
        {
            // Fall through: the caller uses every quality level that includes Android.
        }
        return -1;
    }

    static List<UniversalRenderPipelineAsset> AndroidUrpAssets()
    {
        var result = new List<UniversalRenderPipelineAsset>();
        int level = AndroidDefaultQualityLevel();
        var levels = level >= 0 ? new[] { level } : QualitySettings.GetActiveQualityLevelsForPlatform("Android");
        foreach (int l in levels)
        {
            var asset = QualitySettings.GetRenderPipelineAssetAt(l) as UniversalRenderPipelineAsset;
            if (asset == null) asset = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (asset != null && !result.Contains(asset)) result.Add(asset);
        }
        return result;
    }

    static void Urp()
    {
        var assets = AndroidUrpAssets();
        if (assets.Count == 0)
            throw new Exception("No URP asset on the Android quality level. Was the project made from the Universal 3D template?");
        foreach (var asset in assets)
        {
            asset.supportsHDR = false;
            asset.msaaSampleCount = 4;
            asset.renderScale = 1f;
            asset.supportsCameraOpaqueTexture = false;
            asset.supportsCameraDepthTexture = false;
            EditorUtility.SetDirty(asset);
            var renderers = new List<string>();
            foreach (var data in asset.rendererDataList)
            {
                if (data is UniversalRendererData universal)
                {
                    universal.postProcessData = null; // the renderer's "Post-processing" toggle off
                    EditorUtility.SetDirty(universal);
                    renderers.Add(universal.name);
                }
            }
            Done("URP " + asset.name + ": HDR off, MSAA 4x, render scale 1, opaque/depth texture off; renderer " +
                 string.Join(", ", renderers) + ": post-processing off");
        }
    }

    // Step 4 [recipe 3.4] -------------------------------------------------------------------------

    static bool TmpEssentialsPresent() => AssetDatabase.FindAssets("t:TMP_Settings").Length > 0;

    static void TmpEssentials()
    {
        if (TmpEssentialsPresent())
        {
            Done("TextMeshPro essentials already imported");
            return;
        }
        try
        {
            TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);
            Done("TextMeshPro essentials import started (non-interactive)");
        }
        catch (Exception e)
        {
            Manual("Window > TextMeshPro > Import TMP Essential Resources > Import (automatic import failed: " + e.Message + ")");
        }
    }

    // Step 4b -------------------------------------------------------------------------------------
    // Brief 70 (the founder, 2 Dec: "the font is not creepy, it should be something like Rubik Glitch"):
    // every TextMeshPro in the game uses the TMP default font asset, so the default becomes Rubik Glitch
    // (a dynamic SDF asset; LiberationSans SDF stays as its fallback for the glyphs it lacks: ✦, ◆, —).
    const string CreepyFontTtf = "Assets/Fonts/RubikGlitch-Regular.ttf";
    const string CreepyFontSdf = "Assets/Fonts/RubikGlitch SDF.asset";

    static void CreepyFont()
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>(CreepyFontTtf);
        if (font == null)
        {
            Manual("RubikGlitch-Regular.ttf missing from Assets/Fonts: the TMP default stays LiberationSans");
            return;
        }
        var sdf = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(CreepyFontSdf);
        // brief 72: brief 70's CreateAsset saved the font asset but NOT its atlas texture or material — on the
        // device every TextMeshPro threw NullReferenceException in LoadFontAsset, the gear's Build retried every
        // frame, and the whole game ran at 1.9 fps with exceptions (the founder: "not stable, not smooth, shakes
        // a lot"). A font asset whose atlas or material did not persist is deleted and rebuilt properly.
        if (sdf != null && (sdf.material == null || sdf.atlasTextures == null || sdf.atlasTextures.Length == 0 || sdf.atlasTextures[0] == null))
        {
            AssetDatabase.DeleteAsset(CreepyFontSdf);
            sdf = null;
        }
        if (sdf == null)
        {
            // the full overload creates the atlas texture and material up front (dynamic population: glyphs
            // rasterise from the source font once each, cached — no per-frame rebuild on the device)
            sdf = TMPro.TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                                                      1024, 1024, TMPro.AtlasPopulationMode.Dynamic, true);
            if (sdf == null)
            {
                Manual("TMP_FontAsset.CreateFontAsset failed for Rubik Glitch: the TMP default stays LiberationSans");
                return;
            }
            sdf.name = "RubikGlitch SDF";
            var libs = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (libs != null)
            {
                // brief 70: CreateFontAsset leaves the fallback table null until the asset's Awake runs
                if (sdf.fallbackFontAssetTable == null) sdf.fallbackFontAssetTable = new List<TMPro.TMP_FontAsset>();
                if (!sdf.fallbackFontAssetTable.Contains(libs)) sdf.fallbackFontAssetTable.Add(libs);
            }
            AssetDatabase.CreateAsset(sdf, CreepyFontSdf);
            // brief 72: persist the atlas texture(s) and material INSIDE the font asset file — a plain
            // CreateAsset leaves them transient, and the serialized references dangle after the next import
            if (sdf.atlasTextures != null)
                foreach (var tex in sdf.atlasTextures)
                    if (tex != null && !AssetDatabase.Contains(tex)) { tex.name = "RubikGlitch Atlas"; AssetDatabase.AddObjectToAsset(tex, sdf); }
            if (sdf.material != null && !AssetDatabase.Contains(sdf.material))
            {
                sdf.material.name = "RubikGlitch Material";
                AssetDatabase.AddObjectToAsset(sdf.material, sdf);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(CreepyFontSdf);
        }
        var settings = TMPro.TMP_Settings.instance;
        SetSerialized(settings, "m_defaultFontAsset", p => p.objectReferenceValue = sdf);
        EditorUtility.SetDirty(settings);
        Done("Rubik Glitch is the TMP default font (the creepy, distressed face)");
    }

    // Step 5 [recipe 5] ---------------------------------------------------------------------------

    static Material MakeTransparent(string path, string shaderName, float cull, bool emission, bool opaque = false)
    {
        var shader = Shader.Find(shaderName);
        if (shader == null) throw new Exception("Shader '" + shaderName + "' not found: is URP installed and active?");
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = shader;
        }

        mat.SetFloat("_Surface", opaque ? 0f : 1f);   // Transparent (brief 39: M_Ghost opaque)
        mat.SetFloat("_Blend", 0f);     // Alpha
        mat.SetFloat("_AlphaClip", 0f);
        mat.SetFloat("_Cull", cull);    // 2 = Back (render Front), 0 = Off (render Both)
        if (emission)
        {
            // A non-black placeholder so URP keeps _EMISSION on; GhostFactory sets the real colours.
            mat.SetColor("_EmissionColor", Color.white);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        BaseShaderGUI.SetMaterialKeywords(mat); // URP's own blend/queue/keyword setup
        if (emission) mat.EnableKeyword("_EMISSION");
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void Materials()
    {
        EnsureFolder(MaterialsDir);
        // Brief 39, no alpha on a living monster: M_Ghost (the crawler's and base bodies' lit flesh) is opaque,
        // so the opaque URP/Lit variant ships and the runtime copy needs no transparent keyword.
        MakeTransparent(GhostMaterialPath, "Universal Render Pipeline/Lit", 2f, true, opaque: true);
        MakeTransparent(UnlitMaterialPath, "Universal Render Pipeline/Unlit", 0f, false);
        var vcShader = Shader.Find(VertexColourShader);
        if (vcShader == null) throw new Exception("Shader '" + VertexColourShader + "' not found: Assets/Shaders/GhostVertexColour.shader missing or failed to compile");
        var vc = AssetDatabase.LoadAssetAtPath<Material>(VertexColourMaterialPath);
        if (vc == null)
        {
            vc = new Material(vcShader);
            AssetDatabase.CreateAsset(vc, VertexColourMaterialPath);
        }
        vc.shader = vcShader;
        // Brief 31: opaque flesh. The shader is Geometry-queue; -1 keeps the shader's own queue (it was
        // forced Transparent here, so the bodies alpha-blended over the passthrough underlay).
        vc.renderQueue = -1;
        EditorUtility.SetDirty(vc);
        var handShader = Shader.Find(HandShader);
        if (handShader == null) throw new Exception("Shader '" + HandShader + "' not found: Assets/Shaders/GhostHand.shader missing or failed to compile");
        var hand = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
        if (hand == null)
        {
            hand = new Material(handShader);
            AssetDatabase.CreateAsset(hand, HandMaterialPath);
        }
        hand.shader = handShader;
        hand.renderQueue = (int)RenderQueue.Transparent + 100;
        // Brief 30: the ghost glove. Written every run, so an older saved material (brief 23's 15% centre)
        // cannot keep the hand nearly invisible.
        // Brief 44 (the founder): the dark rim is gone. A near-invisible body and a very faint WHITE rim, soft, on the
        // OVRHand skinned mesh (the tracked hand's own skin: the wrap is exact).
        hand.SetColor("_Color", new Color(0.92f, 0.95f, 1f, 1f));
        hand.SetColor("_RimColor", new Color(1f, 1f, 1f, 1f));
        hand.SetFloat("_CentreAlpha", 0.015f);
        hand.SetFloat("_RimAlpha", 0.32f);
        hand.SetFloat("_RimPower", 2.2f);
        hand.SetFloat("_RimEdge", 0.55f);
        hand.SetFloat("_RimSoft", 0.3f);
        EditorUtility.SetDirty(hand);
        AssetDatabase.SaveAssets();
        Done("Materials: M_Ghost (URP/Lit, OPAQUE, front face, emission), M_Unlit (URP/Unlit, transparent alpha, both faces), " +
             "M_GhostVC (GOLIATH/Ghost Vertex Colour: the creatures' COLOR_0 palette, depth pre-pass), " +
             "M_GhostHand (GOLIATH/Ghost Hand: brief 44's glove, 1.5% centre, a very faint white 32% rim)");
    }

    // Step 5b ----------------------------------------------------------------------------------------

    static void BestiaryAndArt()
    {
        if (!File.Exists(BestiaryAsset))
        {
            if (!File.Exists(BestiarySource))
                throw new Exception(BestiaryAsset + " is missing and " + BestiarySource + " is not there to copy. " +
                                    "Copy the repo's data/bestiary.json to My project/Assets/StreamingAssets/.");
            Directory.CreateDirectory(Path.GetDirectoryName(BestiaryAsset));
            File.Copy(BestiarySource, BestiaryAsset);
            AssetDatabase.Refresh();
            Done("Copied " + BestiarySource + " to " + BestiaryAsset);
        }
        int n = Bestiary.Load();
        if (n != 100) throw new Exception(BestiaryAsset + " holds " + n + " records, expected 100");
        Done("Bestiary: " + n + " records in " + BestiaryAsset);

        var glbs = ArtModels();
        int creatures = CreatureCount(glbs);
        if (glbs.Count == 0)
            throw new Exception("No glb under " + ArtDir + " imports as a model: is " + GltFast + " installed?");
        Done("glTFast: " + glbs.Count + " glbs import as models (" + creatures + " of 100 creatures; the rest spawn their base body)");
        if (creatures < 100)
            Manual("When more creature glbs land in unity/Assets/Art/Creatures, copy them in (README fast path) " +
                   "and run GOLIATH > Assemble Everything again to link them");
    }

    // Step 5c (brief 28) ----------------------------------------------------------------------

    const string AiPluginDir = "Assets/Plugins/Android/arm64-v8a";
    const string AiManifest = "Assets/StreamingAssets/ai/manifest.txt";
    static readonly string[] AiPlugins =
    {
        "libgoliath_ear.so", "libgoliath_brain.so", "libgoliath_voice.so", "libsherpa-onnx-c-api.so", "libonnxruntime.so",
    };

    /// <summary>The local AI's native plugins import for Android ARM64 only (never the editor); the models are
    /// in StreamingAssets/ai (unity/fetch-ai.ps1). Missing pieces warn and the build ships without the AI:
    /// the game never depends on it.</summary>
    static void LocalAi()
    {
        int ok = 0;
        var missing = new List<string>();
        foreach (string lib in AiPlugins)
        {
            string path = AiPluginDir + "/" + lib;
            var imp = AssetImporter.GetAtPath(path) as PluginImporter;
            if (imp == null)
            {
                missing.Add(lib);
                continue;
            }
            imp.SetCompatibleWithAnyPlatform(false);
            imp.SetCompatibleWithEditor(false);
            imp.SetCompatibleWithPlatform(BuildTarget.Android, true);
            imp.SetPlatformData(BuildTarget.Android, "CPU", "ARM64");
            imp.SaveAndReimport();
            ok++;
        }
        if (missing.Count > 0)
            Manual("Local AI plugins missing from " + AiPluginDir + ": " + string.Join(", ", missing) +
                   ". Run unity/fetch-ai.ps1 (sherpa-onnx + onnxruntime) and bash unity/native/build-native.sh (ear, brain, voice).");
        if (!File.Exists(AiManifest))
        {
            Manual("No " + AiManifest + ": the APK ships WITHOUT the local AI models (held ghosts use the grumble corpus). Run unity/fetch-ai.ps1.");
            return;
        }
        long bytes = 0;
        int files = 0;
        foreach (string line in File.ReadAllLines(AiManifest))
        {
            int sp = line.LastIndexOf(' ');
            if (line.Length == 0 || line[0] == '#' || sp <= 0) continue;
            if (long.TryParse(line.Substring(sp + 1), out long b)) { bytes += b; files++; }
        }
        Done("Local AI: " + ok + "/" + AiPlugins.Length + " plugins set to Android ARM64; " + files + " model files (" +
             (bytes / 1048576L) + " MB) in StreamingAssets/ai");
    }

    /// <summary>Every .glb under Assets/Art that glTFast imported as a model, sorted by path.</summary>
    static List<GameObject> ArtModels()
    {
        var result = new List<GameObject>();
        if (!AssetDatabase.IsValidFolder(ArtDir)) return result;
        var paths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("", new[] { ArtDir }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && !paths.Contains(path)) paths.Add(path);
        }
        paths.Sort(StringComparer.Ordinal);
        foreach (string path in paths)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go != null && go.GetComponentInChildren<MeshFilter>(true) != null) result.Add(go);
        }
        return result;
    }

    static int CreatureCount(List<GameObject> glbs)
    {
        int n = 0;
        foreach (var g in glbs)
            if (g.name.Length == 3 && int.TryParse(g.name, out int id) && id >= 1 && id <= 100) n++;
        return n;
    }

    // Step 6 [recipe 6] ---------------------------------------------------------------------------

    static GameObject FindMetaPrefab(string name)
    {
        foreach (string[] scope in new[] { new[] { "Packages/" + MetaCore }, null })
        {
            string[] guids = scope == null
                ? AssetDatabase.FindAssets(name + " t:Prefab")
                : AssetDatabase.FindAssets(name + " t:Prefab", scope);
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) == name)
                    return AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
        }
        throw new Exception("Prefab '" + name + "' not found. Is " + MetaCore + " 209.0.0 installed?");
    }

    static void SetSerialized(UnityEngine.Object target, string property, Action<SerializedProperty> set)
    {
        var so = new SerializedObject(target);
        var p = so.FindProperty(property);
        if (p == null) throw new Exception(target.GetType().Name + " has no serialized field '" + property + "'");
        set(p);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static int ReadInt(UnityEngine.Object target, string property)
    {
        var p = new SerializedObject(target).FindProperty(property);
        return p == null ? int.MinValue : p.intValue;
    }

    static bool OpenXrSkeleton() =>
        OVRRuntimeSettings.Instance == null ||
        OVRRuntimeSettings.Instance.HandSkeletonVersion != OVRHandSkeletonVersion.OVR;

    static int SkeletonFor(bool left) => (int)(OpenXrSkeleton()
        ? (left ? OVRSkeleton.SkeletonType.XRHandLeft : OVRSkeleton.SkeletonType.XRHandRight)
        : (left ? OVRSkeleton.SkeletonType.HandLeft : OVRSkeleton.SkeletonType.HandRight));

    static int MeshFor(bool left) => (int)(OpenXrSkeleton()
        ? (left ? OVRMesh.MeshType.XRHandLeft : OVRMesh.MeshType.XRHandRight)
        : (left ? OVRMesh.MeshType.HandLeft : OVRMesh.MeshType.HandRight));

    static void AddHand(GameObject prefab, Transform anchor, bool left)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, anchor);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        var hand = go.GetComponent<OVRHand>();
        var skeleton = go.GetComponent<OVRSkeleton>();
        var mesh = go.GetComponent<OVRMesh>();
        if (hand == null || skeleton == null || mesh == null)
            throw new Exception("OVRHandPrefab lacks OVRHand/OVRSkeleton/OVRMesh");
        int handType = (int)(left ? OVRHand.Hand.HandLeft : OVRHand.Hand.HandRight);
        SetSerialized(hand, "HandType", p => p.intValue = handType);
        SetSerialized(skeleton, "_skeletonType", p => p.intValue = SkeletonFor(left));
        SetSerialized(mesh, "_meshType", p => p.intValue = MeshFor(left));
        // Brief 30: the Meta hand mesh is drawn again as the ghost glove (M_GhostHand). The skin starts
        // off (OVRMeshRenderer turns it on with the tracking confidence); GhostHands binds the material,
        // and the system-gesture swap uses the same glove so it never flashes Meta's default hand.
        var skin = go.GetComponent<SkinnedMeshRenderer>();
        var meshRenderer = go.GetComponent<OVRMeshRenderer>();
        if (skin == null || meshRenderer == null) throw new Exception("OVRHandPrefab lacks SkinnedMeshRenderer/OVRMeshRenderer");
        var glove = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
        if (glove == null) throw new Exception("M_GhostHand missing: step 5 must succeed first");
        skin.enabled = false;
        skin.sharedMaterial = glove;
        skin.shadowCastingMode = ShadowCastingMode.Off;
        skin.receiveShadows = false;
        meshRenderer.enabled = true;
        SetSerialized(meshRenderer, "_systemGestureMaterial", p => p.objectReferenceValue = glove);
        PrefabUtility.RecordPrefabInstancePropertyModifications(skin);
        PrefabUtility.RecordPrefabInstancePropertyModifications(meshRenderer);
    }

    static void BuildScene()
    {
        var ghost = AssetDatabase.LoadAssetAtPath<Material>(GhostMaterialPath);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
        if (ghost == null || unlit == null) throw new Exception("M_Ghost / M_Unlit missing: step 5 must succeed first");
        var rigPrefab = FindMetaPrefab("OVRCameraRig");
        var handPrefab = FindMetaPrefab("OVRHandPrefab");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        foreach (var cam in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            UnityEngine.Object.DestroyImmediate(cam.gameObject);
        foreach (var volume in UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None))
            UnityEngine.Object.DestroyImmediate(volume.gameObject);
        if (UnityEngine.Object.FindFirstObjectByType<Light>() == null)
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        }

        // OVRCameraRig + OVRManager
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
        rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        var manager = rig.GetComponent<OVRManager>();
        if (manager == null) manager = rig.AddComponent<OVRManager>();
        SetSerialized(manager, "_trackingOriginType", p => p.intValue = (int)OVRManager.TrackingOrigin.FloorLevel);
        SetSerialized(manager, "isInsightPassthroughEnabled", p => p.boolValue = true);
        SetSerialized(manager, "requestScenePermissionOnStartup", p => p.boolValue = true);
        // Brief 46: the brief-39 boundary suppression is gone. OVRManager.UpdateBoundary re-sends
        // xrRequestBoundaryVisibilityMETA EVERY frame until it succeeds (it backs off only on success or the
        // not-allowed warning); on XR_ERROR_RUNTIME_FAILURE that is a failing runtime call per frame, forever.
        SetSerialized(manager, "shouldBoundaryVisibilityBeSuppressed", p => p.boolValue = false);

        // Passthrough layer. In SDK 209 it is always an underlay on the reconstructed surface;
        // the old Projection Surface / Placement fields no longer exist (checked in the source).
        var passthrough = rig.GetComponent<OVRPassthroughLayer>();
        if (passthrough == null) passthrough = rig.AddComponent<OVRPassthroughLayer>();
        passthrough.textureOpacity = 1f;
        passthrough.hidden = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(passthrough);

        var space = rig.transform.Find("TrackingSpace");
        var center = space != null ? space.Find("CenterEyeAnchor") : null;
        var leftAnchor = space != null ? space.Find("LeftHandAnchor") : null;
        var rightAnchor = space != null ? space.Find("RightHandAnchor") : null;
        if (center == null || leftAnchor == null || rightAnchor == null)
            throw new Exception("OVRCameraRig lacks TrackingSpace/CenterEyeAnchor, LeftHandAnchor or RightHandAnchor");

        var eye = center.GetComponent<Camera>();
        if (eye == null) throw new Exception("CenterEyeAnchor has no Camera");
        center.gameObject.tag = "MainCamera";
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = new Color(0f, 0f, 0f, 0f);
        eye.allowHDR = false;
        eye.nearClipPlane = NearClipM; // brief 19: 5 cm ghosts held 0.2 m from the eye
        PrefabUtility.RecordPrefabInstancePropertyModifications(eye);
        var eyeData = eye.GetUniversalAdditionalCameraData();
        eyeData.renderPostProcessing = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(eyeData);
        Done("OVRCameraRig at origin: OVRManager Floor Level + passthrough on, OVRPassthroughLayer opacity 1, " +
             "CenterEyeAnchor background black alpha 0, near clip " + NearClipM + " m, post-processing off, " +
             "scene permission requested on startup");

        AddHand(handPrefab, leftAnchor, true);
        AddHand(handPrefab, rightAnchor, false);
        Done("OVRHandPrefab under Left/RightHandAnchor (hand, skeleton, mesh types set; the hand mesh drawn as the " +
             "ghost glove M_GhostHand, no rings; skeleton " +
             (OpenXrSkeleton() ? "OpenXR" : "OVR") + ")");

        var game = new GameObject("Game");
        game.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        game.AddComponent<FlickRecognizer>();
        game.AddComponent<FlickSweep>();
        var factory = game.AddComponent<GhostFactory>();
        game.AddComponent<WaveManager>();
        game.AddComponent<KillJuice>();
        game.AddComponent<GameManager>();
        game.AddComponent<RoomScene>();
        game.AddComponent<GhostGrab>();
        game.AddComponent<HandTouch>(); // brief 39: contact dents, the palm platform, the scoop
        var ghostHands = game.AddComponent<GhostHands>();
        SetSerialized(ghostHands, "handMaterial", p => p.objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath));
        game.AddComponent<HandSmash>();
        game.AddComponent<GhostGear>();
        game.AddComponent<FrameStats>();
        // Brief 27: the horror layer - the hands' shapes, the voices, the trap circle, the wards, the grave
        game.AddComponent<HandPose>();
        game.AddComponent<GhostVoices>();
        game.AddComponent<TrapCircle>();
        game.AddComponent<Wards>();
        game.AddComponent<Grave>();
        // Brief 28: the local AI (whisper + llama + piper on-device) and the argument it drives
        game.AddComponent<LocalAI>();
        game.AddComponent<GhostArgue>();
        // Brief 44: the Combat Director (tokens, the stalk, four at a time, the sectors, the entry tear)
        game.AddComponent<CombatDirector>();
        // Brief 48: the ghost world (the cathedral, the authored terrain), the real hands, the two-hand spells
        game.AddComponent<WorldMode>();
        game.AddComponent<RealHands>();
        game.AddComponent<Spells>();
        game.AddComponent<Cinematic>();   // brief 53: lighting drama + the world's cinematic grade
        game.AddComponent<ShowRunner>();  // brief 53: the live LLM Director (scene choice)
        game.AddComponent<StoryMode>();   // brief 53: the intro + the cathedral + the Bone Baron
        game.AddComponent<NightsManager>(); // brief 64: Ten Nights — the campaign (theme-locked nights, mini-boss duels, Blood Night)
        SetSerialized(factory, "ghostMaterial", p => p.objectReferenceValue = ghost);
        SetSerialized(factory, "unlitMaterial", p => p.objectReferenceValue = unlit);
        SetSerialized(factory, "vertexColourMaterial", p => p.objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<Material>(VertexColourMaterialPath));
        var glbs = ArtModels();
        SetSerialized(factory, "models", p =>
        {
            p.arraySize = glbs.Count;
            for (int i = 0; i < glbs.Count; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = glbs[i];
        });
        Done("Game at origin: FlickRecognizer, FlickSweep, GhostFactory, WaveManager, KillJuice, GameManager, " +
             "RoomScene, GhostGrab, GhostHands, HandSmash, GhostGear, FrameStats, HandPose, GhostVoices, TrapCircle, Wards, Grave, LocalAI, GhostArgue, CombatDirector, WorldMode, RealHands, Spells; " +
             "GhostFactory ghostMaterial = M_Ghost, unlitMaterial = M_Unlit, models = " + glbs.Count + " glbs (" +
             CreatureCount(glbs) + " creatures)");

        EnsureFolder(ScenesDir);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("Could not save " + ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Done("Scene saved as " + ScenePath + ", the only scene in the build");
    }

    // Step 7 [recipe 3.5] -------------------------------------------------------------------------

    static void ProjectSetupFixAll()
    {
        var task = OVRProjectSetup.FixAllAsync(BuildTargetGroup.Android);
        task.ContinueWith(t =>
        {
            if (t.IsFaulted) Debug.LogError(Tag + "Meta Project Setup Tool Fix All failed: " + t.Exception);
            else Debug.Log(Tag + "Meta Project Setup Tool Fix All finished. Now run GOLIATH > Verify.");
        });
        Done("Meta Project Setup Tool: Fix All started for Android (runs in the background)");
        Manual("Meta > Tools > Project Setup Tool > Android: when Fix All has finished, check nothing is left " +
               "under Required (some items need their own click)");
    }

    static void ProjectSetupSkipped()
    {
        Done("Meta Project Setup Tool: skipped in batch mode; steps 1-2 already set every setting GOLIATH relies on");
    }

    // ------------------------------------------------------------------------------------------
    // Batch mode: AssembleFromCommandLine, BuildApkFromCommandLine, FullPipeline
    // ------------------------------------------------------------------------------------------
    // Unity.exe -batchmode -quit -buildTarget Android -projectPath "My project"
    //           -executeMethod GoliathAssembly.FullPipeline -logFile goliath-batch.log
    // No dialogs or progress bars here: batch mode has no UI and a dialog hangs the run. Failures
    // throw, so Unity exits non-zero. Paths are relative to the project root (Unity's working dir).

    const string AssemblyLogPath = "Library/goliath-assembly.log";
    const string AssemblyDonePath = "Library/goliath-assembly.done";
    const string BuildLogPath = "Library/goliath-build.log";
    const string DefaultApkPath = "Builds/goliath.apk"; // = My project/Builds/goliath.apk; unity/build-and-install.ps1 $apk

    static void LogLine(string path, string line)
    {
        File.AppendAllText(path, DateTime.Now.ToString("HH:mm:ss") + "  " + line + Environment.NewLine);
        Debug.Log(Tag + line);
    }

    /// <summary>Batch-mode Assemble Everything: one PASS/FAIL line per step in Library/goliath-assembly.log,
    /// Library/goliath-assembly.done written only when every step passed.</summary>
    public static void AssembleFromCommandLine()
    {
        Directory.CreateDirectory("Library");
        if (File.Exists(AssemblyDonePath)) File.Delete(AssemblyDonePath);
        File.WriteAllText(AssemblyLogPath, "GOLIATH batch assembly " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                                           ", Unity " + Application.unityVersion + Environment.NewLine);

        var missing = MissingPackages();
        if (missing.Count > 0)
        {
            string list = string.Join(", ", missing);
            LogLine(AssemblyLogPath, "FAIL  0 Packages resolved: missing " + list);
            throw new Exception("GOLIATH assembly: packages not resolved: " + list +
                                ". Check Packages/manifest.json and the package resolution errors in the -logFile.");
        }
        LogLine(AssemblyLogPath, "PASS  0 Packages resolved");

        doneLog.Clear();
        manualLog.Clear();
        failedLog.Clear();
        foreach (var step in AssemblySteps(true))
        {
            try
            {
                step.run();
                LogLine(AssemblyLogPath, "PASS  " + step.name);
            }
            catch (Exception e)
            {
                failedLog.Add("Step " + step.name + ": " + e.Message);
                LogLine(AssemblyLogPath, "FAIL  " + step.name + ": " + e.Message);
                Debug.LogError(Tag + e);
            }
        }
        AssetDatabase.SaveAssets();
        foreach (string line in manualLog) LogLine(AssemblyLogPath, "NOTE  " + line);

        if (failedLog.Count > 0)
            throw new Exception("GOLIATH assembly: " + failedLog.Count + " step(s) failed; see " + AssemblyLogPath);
        File.WriteAllText(AssemblyDonePath, DateTime.Now.ToString("o") + Environment.NewLine);
        LogLine(AssemblyLogPath, "DONE  wrote " + AssemblyDonePath);
    }

    /// <summary>The APK path: the value after -buildPath on the command line, else Builds/goliath.apk
    /// under the project root. Always absolute.</summary>
    static string ApkPath()
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], "-buildPath", StringComparison.OrdinalIgnoreCase))
                return Path.GetFullPath(args[i + 1]);
        return Path.GetFullPath(DefaultApkPath);
    }

    /// <summary>Builds Assets/Scenes/Goliath.unity to an Android APK. Summary in Library/goliath-build.log;
    /// throws unless the build succeeded.</summary>
    public static void BuildApkFromCommandLine()
    {
        Directory.CreateDirectory("Library");
        string apk = ApkPath();
        File.WriteAllText(BuildLogPath, "GOLIATH batch build " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                                        ", Unity " + Application.unityVersion + Environment.NewLine);
        LogLine(BuildLogPath, "Scene " + ScenePath + " -> " + apk);

        if (!File.Exists(ScenePath))
        {
            LogLine(BuildLogPath, "FAIL  " + ScenePath + " missing");
            throw new Exception("GOLIATH build: " + ScenePath + " missing. Run GoliathAssembly.AssembleFromCommandLine first.");
        }
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
        {
            LogLine(BuildLogPath, "FAIL  active build target is " + EditorUserBuildSettings.activeBuildTarget);
            throw new Exception("GOLIATH build: active build target is " + EditorUserBuildSettings.activeBuildTarget +
                                ", not Android. Pass -buildTarget Android to Unity.exe.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(apk));
        if (File.Exists(apk)) File.Delete(apk); // never leave a stale APK for the deploy step to install
        EditorUserBuildSettings.buildAppBundle = false;

        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = apk,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        long size = File.Exists(apk) ? new FileInfo(apk).Length : 0;
        LogLine(BuildLogPath, "Result " + summary.result + ", " + summary.totalErrors + " error(s), " +
                              summary.totalWarnings + " warning(s), duration " +
                              summary.totalTime.TotalSeconds.ToString("F0") + " s, APK " +
                              (size / (1024.0 * 1024.0)).ToString("F1") + " MB");
        if (summary.result != BuildResult.Succeeded || size == 0)
        {
            LogLine(BuildLogPath, "FAIL  build " + summary.result);
            throw new Exception("GOLIATH build: BuildPipeline.BuildPlayer result " + summary.result + " with " +
                                summary.totalErrors + " error(s). The errors are in the -logFile; summary in " + BuildLogPath);
        }
        LogLine(BuildLogPath, "PASS  " + apk);
    }

    /// <summary>Assemble, then build the APK, in one Unity invocation. Stops before the build if assembly failed.</summary>
    public static void FullPipeline()
    {
        AssembleFromCommandLine();
        BuildApkFromCommandLine();
    }

    // ------------------------------------------------------------------------------------------
    // Verify
    // ------------------------------------------------------------------------------------------

    [MenuItem("GOLIATH/Verify", priority = 1)]
    public static void Verify()
    {
        int pass = 0, fail = 0;
        var sb = new StringBuilder();

        void Check(string label, Func<bool> test)
        {
            bool ok;
            string error = null;
            try { ok = test(); }
            catch (Exception e) { ok = false; error = e.Message; }
            if (ok) pass++; else fail++;
            sb.AppendLine((ok ? "PASS  " : "FAIL  ") + label + (error != null ? "  (" + error + ")" : ""));
        }

        // Packages and data
        var registered = new Dictionary<string, string>();
        foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()) registered[p.name] = p.version;
        Check("Meta XR Core SDK " + MetaCore + " " + MetaCoreVersion + " present", () =>
            registered.TryGetValue(MetaCore, out string v) && v == MetaCoreVersion);
        Check("glTFast " + GltFast + " present", () => registered.ContainsKey(GltFast));
        var glbs = ArtModels();
        Check("glTFast imports the base bodies (hood.glb, crawler.glb, ...) as models", () =>
            glbs.Exists(g => g.name == "hood") && glbs.Exists(g => g.name == "crawler"));
        Check("Bestiary loaded: 100 records in " + BestiaryAsset, () => Bestiary.Load() == 100);
        Debug.Log(Tag + "Info: " + CreatureCount(glbs) + " of 100 creature glbs in " + ArtDir + "/Creatures; " +
                  "the rest spawn their archetype's base body.");

        // Platform and player [recipe 2]
        Check("Build target is Android", () => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android);
        Check("Graphics API: Vulkan only, Auto off", () =>
        {
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            return !PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.Android) &&
                   apis.Length == 1 && apis[0] == GraphicsDeviceType.Vulkan;
        });
        Check("Scripting backend IL2CPP", () =>
            PlayerSettings.GetScriptingBackend(BuildTargetGroup.Android) == ScriptingImplementation.IL2CPP);
        Check("Target architectures ARM64 only", () => PlayerSettings.Android.targetArchitectures == AndroidArchitecture.ARM64);
        Check("Minimum API " + MinSdk, () => (int)PlayerSettings.Android.minSdkVersion >= MinSdk);
        Check("Target API " + TargetSdk, () => (int)PlayerSettings.Android.targetSdkVersion == TargetSdk);
        Check("Colour space Linear", () => PlayerSettings.colorSpace == ColorSpace.Linear);
        Check("Application id " + AppId, () => PlayerSettings.GetApplicationIdentifier(BuildTargetGroup.Android) == AppId);
        Check("Mesh deformation on the GPU (the walking creatures are skinned)", () =>
            PlayerSettings.meshDeformation != MeshDeformation.CPU);

        // XR [recipe 3]
        Check("XR Plug-in Management: OpenXR loader on Android", () =>
        {
            var per = XrSettingsAsset(false);
            var android = per != null ? per.SettingsForBuildTarget(BuildTargetGroup.Android) : null;
            return android != null && android.InitManagerOnStart && HasOpenXrLoader(android.Manager);
        });
        Check("OpenXR: Meta XR Feature enabled", () => FeatureEnabled(BuildTargetGroup.Android, "MetaXRFeature"));
        Check("OpenXR: Meta Quest Support enabled", () => FeatureEnabled(BuildTargetGroup.Android, "MetaQuestFeature"));
        Check("Standalone (Play over Link): OpenXR loader, no XR Simulation, Meta XR Feature on", () =>
        {
            var per = XrSettingsAsset(false);
            var desktop = per != null ? per.SettingsForBuildTarget(BuildTargetGroup.Standalone) : null;
            if (desktop == null || !HasOpenXrLoader(desktop.Manager)) return false;
            foreach (var loader in desktop.Manager.activeLoaders)
                if (loader != null && loader.GetType().FullName == SimulationLoaderType) return false;
            return FeatureEnabled(BuildTargetGroup.Standalone, "MetaXRFeature");
        });
        Check("OpenXR: render mode Single Pass Instanced (Multiview)", () =>
            OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android).renderMode ==
            OpenXRSettings.RenderMode.SinglePassInstanced);
        Check("Meta config: targets Quest 3", () =>
            OVRProjectConfig.CachedProjectConfig.targetDeviceTypes.Contains(OVRProjectConfig.DeviceType.Quest3));
        Check("Meta config: Hands Only", () =>
            OVRProjectConfig.CachedProjectConfig.handTrackingSupport == OVRProjectConfig.HandTrackingSupport.HandsOnly);
        Check("Meta config: hand tracking frequency High or Max", () =>
            OVRProjectConfig.CachedProjectConfig.handTrackingFrequency != OVRProjectConfig.HandTrackingFrequency.LOW);
        Check("Meta config: Passthrough Required", () =>
            OVRProjectConfig.CachedProjectConfig.insightPassthroughSupport == OVRProjectConfig.FeatureSupport.Required);
        Check("Meta config: Scene support on, Anchor support Enabled", () =>
            OVRProjectConfig.CachedProjectConfig.sceneSupport != OVRProjectConfig.FeatureSupport.None &&
            OVRProjectConfig.CachedProjectConfig.anchorSupport == OVRProjectConfig.AnchorSupport.Enabled);

        // URP [recipe 4]
        var urp = AndroidUrpAssets();
        Check("URP asset on the Android quality level", () => urp.Count > 0);
        foreach (var asset in urp)
        {
            Check("URP " + asset.name + ": HDR off", () => !asset.supportsHDR);
            Check("URP " + asset.name + ": MSAA 4x", () => asset.msaaSampleCount == 4);
            Check("URP " + asset.name + ": render scale 1", () => Mathf.Approximately(asset.renderScale, 1f));
            Check("URP " + asset.name + ": opaque + depth texture off", () =>
                !asset.supportsCameraOpaqueTexture && !asset.supportsCameraDepthTexture);
            Check("URP " + asset.name + ": renderer post-processing off", () =>
            {
                foreach (var data in asset.rendererDataList)
                    if (data is UniversalRendererData u && u.postProcessData != null) return false;
                return true;
            });
        }

        // TMP [recipe 3.4]
        Check("TextMeshPro essentials imported", TmpEssentialsPresent);

        // Materials [recipe 5]
        var ghost = AssetDatabase.LoadAssetAtPath<Material>(GhostMaterialPath);
        var unlit = AssetDatabase.LoadAssetAtPath<Material>(UnlitMaterialPath);
        Check("M_Ghost: URP/Lit, opaque (brief 39), front face, emission", () =>
            ghost != null && ghost.shader.name == "Universal Render Pipeline/Lit" &&
            ghost.GetFloat("_Surface") == 0f && !ghost.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT") &&
            ghost.GetFloat("_Cull") == 2f && ghost.IsKeywordEnabled("_EMISSION"));
        Check("GOLIATH/Monster Glow (the eye/void slots, opaque) in Resources", () =>
            Shader.Find("GOLIATH/Monster Glow") != null && AssetDatabase.LoadAssetAtPath<Shader>("Assets/Resources/GoliathMonsterGlow.shader") != null);
        Check("M_Unlit: URP/Unlit, transparent, both faces", () =>
            unlit != null && unlit.shader.name == "Universal Render Pipeline/Unlit" &&
            unlit.GetFloat("_Surface") == 1f && unlit.GetFloat("_Cull") == 0f);
        Check("M_GhostHand: " + HandShader + ", after the ghosts", () =>
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
            return m != null && m.shader.name == HandShader && m.renderQueue > (int)RenderQueue.Transparent;
        });
        // Brief 35 ("they should never be transparent"): the creature body draws opaque (geometry queue, the
        // shader's own), and every alpha-blended slot ADDS its alpha to the passthrough mask (One/OneMinusSrcAlpha),
        // so nothing drawn over a body can thin it.
        Check("M_GhostVC: opaque, geometry queue (not forced transparent)", () =>
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(VertexColourMaterialPath);
            return m != null && m.renderQueue <= (int)RenderQueue.GeometryLast;
        });
        Check("M_Unlit (effects, never a monster slot): alpha channel blends One/OneMinusSrcAlpha", () =>
            unlit != null &&
            unlit.GetFloat("_SrcBlendAlpha") == (float)UnityEngine.Rendering.BlendMode.One && unlit.GetFloat("_DstBlendAlpha") == (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);

        // Scene [recipe 6]
        Check(ScenePath + " is the only scene in the build", () =>
            EditorBuildSettings.scenes.Length == 1 && EditorBuildSettings.scenes[0].path == ScenePath &&
            EditorBuildSettings.scenes[0].enabled);
        bool sceneOpen = SceneManager.GetActiveScene().path == ScenePath;
        if (!sceneOpen && File.Exists(ScenePath) && EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            sceneOpen = true;
        }
        Check(ScenePath + " open", () => sceneOpen);
        if (sceneOpen) VerifyScene(Check, ghost, unlit);

        string summary = "Verify: " + pass + " passed, " + fail + " failed";
        if (fail == 0) Debug.Log(Tag + summary + ". Ready for Play.\n" + sb);
        else Debug.LogError(Tag + summary + ". Run GOLIATH > Assemble Everything again, or fix the FAIL lines.\n" + sb);
    }

    static void VerifyScene(Action<string, Func<bool>> check, Material ghost, Material unlit)
    {
        var rig = UnityEngine.Object.FindFirstObjectByType<OVRCameraRig>();
        check("OVRCameraRig at origin", () => rig != null && rig.transform.position == Vector3.zero);
        if (rig == null) return;

        var manager = rig.GetComponent<OVRManager>();
        check("OVRManager: Floor Level", () =>
            manager != null && ReadInt(manager, "_trackingOriginType") == (int)OVRManager.TrackingOrigin.FloorLevel);
        check("OVRManager: Enable Passthrough", () => manager != null && manager.isInsightPassthroughEnabled);
        var passthrough = rig.GetComponent<OVRPassthroughLayer>();
        check("OVRPassthroughLayer on the rig, opacity 1", () =>
            passthrough != null && !passthrough.hidden && Mathf.Approximately(passthrough.textureOpacity, 1f));

        var center = rig.transform.Find("TrackingSpace/CenterEyeAnchor");
        var eye = center != null ? center.GetComponent<Camera>() : null;
        check("CenterEyeAnchor camera tagged MainCamera", () => eye != null && center.CompareTag("MainCamera"));
        check("CenterEyeAnchor background solid black, alpha 0", () =>
            eye != null && eye.clearFlags == CameraClearFlags.SolidColor && eye.backgroundColor.a == 0f &&
            eye.backgroundColor.r == 0f && eye.backgroundColor.g == 0f && eye.backgroundColor.b == 0f);
        check("CenterEyeAnchor near clip " + NearClipM + " m", () => eye != null && eye.nearClipPlane <= NearClipM);
        check("OVRManager requests the scene permission on startup", () =>
        {
            var p = manager != null ? new SerializedObject(manager).FindProperty("requestScenePermissionOnStartup") : null;
            return p != null && p.boolValue;
        });
        check("CenterEyeAnchor post-processing off", () =>
            eye != null && !eye.GetUniversalAdditionalCameraData().renderPostProcessing);
        check("No other camera, no Global Volume", () =>
            UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length == 1 &&
            UnityEngine.Object.FindObjectsByType<Volume>(FindObjectsSortMode.None).Length == 0);
        check("Directional light present", () =>
        {
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) return true;
            return false;
        });

        foreach (bool left in new[] { true, false })
        {
            string side = left ? "Left" : "Right";
            check("OVRHandPrefab under " + side + "HandAnchor with " + side + " hand/skeleton/mesh types, hand mesh off (brief 24)", () =>
            {
                var anchor = rig.transform.Find("TrackingSpace/" + side + "HandAnchor");
                var hand = anchor != null ? anchor.GetComponentInChildren<OVRHand>(true) : null;
                if (hand == null) return false;
                var skeleton = hand.GetComponent<OVRSkeleton>();
                var mesh = hand.GetComponent<OVRMesh>();
                var skin = hand.GetComponent<SkinnedMeshRenderer>();
                var meshRenderer = hand.GetComponent<OVRMeshRenderer>();
                if (skin == null || skin.enabled || meshRenderer == null || meshRenderer.enabled) return false; // brief 24: rings only
                return ReadInt(hand, "HandType") == (int)(left ? OVRHand.Hand.HandLeft : OVRHand.Hand.HandRight) &&
                       skeleton != null && ReadInt(skeleton, "_skeletonType") == SkeletonFor(left) &&
                       mesh != null && ReadInt(mesh, "_meshType") == MeshFor(left);
            });
        }

        var game = GameObject.Find("Game");
        check("Game has all seventeen scripts", () =>
            game != null && game.GetComponent<FlickRecognizer>() != null && game.GetComponent<FlickSweep>() != null &&
            game.GetComponent<GhostFactory>() != null && game.GetComponent<WaveManager>() != null &&
            game.GetComponent<KillJuice>() != null && game.GetComponent<GameManager>() != null &&
            game.GetComponent<RoomScene>() != null && game.GetComponent<GhostGrab>() != null &&
            game.GetComponent<GhostHands>() != null && game.GetComponent<HandSmash>() != null &&
            game.GetComponent<GhostGear>() != null && game.GetComponent<FrameStats>() != null &&
            game.GetComponent<HandPose>() != null && game.GetComponent<GhostVoices>() != null &&
            game.GetComponent<TrapCircle>() != null && game.GetComponent<Wards>() != null && game.GetComponent<Grave>() != null);
        check("GOLIATH/Arcane shader in Resources (the spell, the bubble, the wards)", () => Shader.Find("GOLIATH/Arcane") != null);
        var factory = game != null ? game.GetComponent<GhostFactory>() : null;
        check("GhostFactory ghostMaterial = M_Ghost, unlitMaterial = M_Unlit", () =>
        {
            if (factory == null || ghost == null || unlit == null) return false;
            var so = new SerializedObject(factory);
            return so.FindProperty("ghostMaterial").objectReferenceValue == ghost &&
                   so.FindProperty("unlitMaterial").objectReferenceValue == unlit;
        });
        check("GhostFactory models: every glb under " + ArtDir + " linked", () =>
        {
            if (factory == null) return false;
            var p = new SerializedObject(factory).FindProperty("models");
            var want = ArtModels();
            if (p == null || p.arraySize != want.Count || want.Count == 0) return false;
            for (int i = 0; i < want.Count; i++)
                if (p.GetArrayElementAtIndex(i).objectReferenceValue != want[i]) return false;
            return true;
        });
    }

    // ------------------------------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------------------------------

    static void Done(string line)
    {
        doneLog.Add(line);
        Debug.Log(Tag + "  done: " + line);
    }

    static void Manual(string line)
    {
        manualLog.Add(line);
        Debug.LogWarning(Tag + "  manual: " + line);
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    static void Report()
    {
        var sb = new StringBuilder();
        sb.AppendLine("GOLIATH assembly checklist");
        foreach (string line in doneLog) sb.AppendLine("  [x] " + line);
        foreach (string line in failedLog) sb.AppendLine("  [FAILED] " + line);
        foreach (string line in manualLog) sb.AppendLine("  [ ] MANUAL: " + line);
        sb.AppendLine(failedLog.Count == 0
            ? "Next: wait for Fix All to finish, then GOLIATH > Verify, then Play."
            : "Fix the FAILED lines (the error above each says why), then run Assemble Everything again.");
        if (failedLog.Count == 0) Debug.Log(Tag + sb);
        else Debug.LogError(Tag + sb);
    }
}
