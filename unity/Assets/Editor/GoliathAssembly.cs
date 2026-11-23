// GOLIATH Quest build: README-ASSEMBLY.md steps 2-6 as one menu click inside the open editor.
//
// GOLIATH -> Assemble Everything   does the recipe, step by step, with a progress bar.
// GOLIATH -> Verify                re-checks every step and logs pass/fail per line.
//
// The configuration mirrors the founder's Kiln Quest project (same Unity 6, Meta XR Core SDK 209):
// Android, IL2CPP, ARM64, API 29/34, linear, OpenXR loader + Meta XR feature, OVRProjectConfig hands
// only. Every API name was checked against the Meta SDK 209, OpenXR 1.19, XR Management 4.6.1 and
// URP 17.6 sources on disk. No GUIDs: prefabs are found with AssetDatabase.FindAssets.
// This file is editor tooling only; it never touches Assets/Scripts/.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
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
    const string ScenesDir = "Assets/Scenes";
    const string ScenePath = "Assets/Scenes/Goliath.unity";
    const string AppId = "com.intentionalstudio.goliath"; // unity/deploy.ps1 $Package
    const string MetaCore = "com.meta.xr.sdk.core";
    const string OpenXrLoaderType = "UnityEngine.XR.OpenXR.OpenXRLoader";
    const int MinSdk = 29;    // Kiln: AndroidMinSdkVersion 29
    const int TargetSdk = 34; // Kiln: AndroidTargetSdkVersion 34 ("Meta rejects 35+")

    static readonly string[] RequiredPackages =
    {
        MetaCore, "com.unity.xr.management", "com.unity.xr.openxr", "com.unity.xr.hands",
        "com.unity.render-pipelines.universal", "com.unity.ugui", "com.unity.cloud.gltfast",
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

        var steps = new (string name, Action run)[]
        {
            ("1 [recipe 2] Android platform + player settings", new Action(AndroidAndPlayer)),
            ("2 [recipe 3] XR Plug-in Management: OpenXR + Meta XR feature, Quest 3, multiview", new Action(XrManagement)),
            ("3 [recipe 4] URP asset + renderer for passthrough", new Action(Urp)),
            ("4 [recipe 3.4] TextMeshPro essentials", new Action(TmpEssentials)),
            ("5 [recipe 5] Materials M_Ghost + M_Unlit", new Action(Materials)),
            ("6 [recipe 6] Scene Goliath.unity", new Action(BuildScene)),
            ("7 [recipe 3.5] Meta Project Setup Tool: Fix All", new Action(ProjectSetupFixAll)),
        };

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

    static bool PackagesReady()
    {
        var installed = new HashSet<string>();
        foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages()) installed.Add(p.name);
        var missing = new List<string>();
        foreach (string name in RequiredPackages)
            if (!installed.Contains(name)) missing.Add(name);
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

        FeatureHelpers.RefreshFeatures(BuildTargetGroup.Android);
        var openxr = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (openxr == null) throw new Exception("No OpenXR settings for Android: is com.unity.xr.openxr installed?");
        bool meta = false;
        foreach (var feature in openxr.GetFeatures<OpenXRFeature>())
        {
            string type = feature.GetType().Name;
            if (type != "MetaXRFeature" && type != "HandTracking") continue;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            if (type == "MetaXRFeature") meta = true;
        }
        if (!meta) throw new Exception("The Meta XR OpenXR feature is not registered: is com.meta.xr.sdk.core 209 installed?");
        openxr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced; // Multiview on Android
        EditorUtility.SetDirty(openxr);
        Done("OpenXR (Android): Meta XR Feature + Hand Tracking Subsystem on, render mode Single Pass Instanced (Multiview)");

        var config = OVRProjectConfig.CachedProjectConfig;
        config.targetDeviceTypes = new List<OVRProjectConfig.DeviceType>
            { OVRProjectConfig.DeviceType.Quest3, OVRProjectConfig.DeviceType.Quest3S };
        config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.HandsOnly;
        config.handTrackingFrequency = OVRProjectConfig.HandTrackingFrequency.HIGH;
        config.insightPassthroughSupport = OVRProjectConfig.FeatureSupport.Required;
        OVRProjectConfig.CommitProjectConfig(config);
        Done("Meta project config: Quest 3 + 3S, Hands Only, hand tracking High, Passthrough Required");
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

    // Step 5 [recipe 5] ---------------------------------------------------------------------------

    static Material MakeTransparent(string path, string shaderName, float cull, bool emission)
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

        mat.SetFloat("_Surface", 1f);   // Transparent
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
        MakeTransparent(GhostMaterialPath, "Universal Render Pipeline/Lit", 2f, true);
        MakeTransparent(UnlitMaterialPath, "Universal Render Pipeline/Unlit", 0f, false);
        AssetDatabase.SaveAssets();
        Done("Materials: M_Ghost (URP/Lit, transparent alpha, front face, emission), M_Unlit (URP/Unlit, transparent alpha, both faces)");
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
        PrefabUtility.RecordPrefabInstancePropertyModifications(eye);
        var eyeData = eye.GetUniversalAdditionalCameraData();
        eyeData.renderPostProcessing = false;
        PrefabUtility.RecordPrefabInstancePropertyModifications(eyeData);
        Done("OVRCameraRig at origin: OVRManager Floor Level + passthrough on, OVRPassthroughLayer opacity 1, " +
             "CenterEyeAnchor background black alpha 0, post-processing off");

        AddHand(handPrefab, leftAnchor, true);
        AddHand(handPrefab, rightAnchor, false);
        Done("OVRHandPrefab under Left/RightHandAnchor (hand, skeleton, mesh types set; skeleton " +
             (OpenXrSkeleton() ? "OpenXR" : "OVR") + ")");

        var game = new GameObject("Game");
        game.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        game.AddComponent<FlickRecognizer>();
        game.AddComponent<FlickSweep>();
        var factory = game.AddComponent<GhostFactory>();
        game.AddComponent<WaveManager>();
        game.AddComponent<KillJuice>();
        game.AddComponent<GameManager>();
        SetSerialized(factory, "ghostMaterial", p => p.objectReferenceValue = ghost);
        SetSerialized(factory, "unlitMaterial", p => p.objectReferenceValue = unlit);
        Done("Game at origin: FlickRecognizer, FlickSweep, GhostFactory, WaveManager, KillJuice, GameManager; " +
             "GhostFactory ghostMaterial = M_Ghost, unlitMaterial = M_Unlit");

        EnsureFolder(ScenesDir);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new Exception("Could not save " + ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        Done("Scene saved as " + ScenePath + ", the only scene in the build");
        Manual("Optional, the crawler: drag Assets/Art/crawler.glb onto Game > GhostFactory > Crawler Model");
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

        // XR [recipe 3]
        Check("XR Plug-in Management: OpenXR loader on Android", () =>
        {
            var per = XrSettingsAsset(false);
            var android = per != null ? per.SettingsForBuildTarget(BuildTargetGroup.Android) : null;
            return android != null && android.InitManagerOnStart && HasOpenXrLoader(android.Manager);
        });
        Check("OpenXR: Meta XR Feature enabled", () =>
        {
            var s = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            foreach (var f in s.GetFeatures<OpenXRFeature>())
                if (f.GetType().Name == "MetaXRFeature") return f.enabled;
            return false;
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

        // URP [recipe 4]
        var urp = AndroidUrpAssets();
        Check("URP asset on the Android quality level", () => urp.Count > 0);
        foreach (var asset in urp)
        {
            Check("URP " + asset.name + ": HDR off", () => !asset.supportsHDR);
            Check("URP " + asset.name + ": MSAA 4x", () => asset.msaaSampleCount == 4);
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
        Check("M_Ghost: URP/Lit, transparent, front face, emission", () =>
            ghost != null && ghost.shader.name == "Universal Render Pipeline/Lit" &&
            ghost.GetFloat("_Surface") == 1f && ghost.GetFloat("_Cull") == 2f && ghost.IsKeywordEnabled("_EMISSION"));
        Check("M_Unlit: URP/Unlit, transparent, both faces", () =>
            unlit != null && unlit.shader.name == "Universal Render Pipeline/Unlit" &&
            unlit.GetFloat("_Surface") == 1f && unlit.GetFloat("_Cull") == 0f);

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
            check("OVRHandPrefab under " + side + "HandAnchor with " + side + " hand/skeleton/mesh types", () =>
            {
                var anchor = rig.transform.Find("TrackingSpace/" + side + "HandAnchor");
                var hand = anchor != null ? anchor.GetComponentInChildren<OVRHand>(true) : null;
                if (hand == null) return false;
                var skeleton = hand.GetComponent<OVRSkeleton>();
                var mesh = hand.GetComponent<OVRMesh>();
                return ReadInt(hand, "HandType") == (int)(left ? OVRHand.Hand.HandLeft : OVRHand.Hand.HandRight) &&
                       skeleton != null && ReadInt(skeleton, "_skeletonType") == SkeletonFor(left) &&
                       mesh != null && ReadInt(mesh, "_meshType") == MeshFor(left);
            });
        }

        var game = GameObject.Find("Game");
        check("Game has all six scripts", () =>
            game != null && game.GetComponent<FlickRecognizer>() != null && game.GetComponent<FlickSweep>() != null &&
            game.GetComponent<GhostFactory>() != null && game.GetComponent<WaveManager>() != null &&
            game.GetComponent<KillJuice>() != null && game.GetComponent<GameManager>() != null);
        var factory = game != null ? game.GetComponent<GhostFactory>() : null;
        check("GhostFactory ghostMaterial = M_Ghost, unlitMaterial = M_Unlit", () =>
        {
            if (factory == null || ghost == null || unlit == null) return false;
            var so = new SerializedObject(factory);
            return so.FindProperty("ghostMaterial").objectReferenceValue == ghost &&
                   so.FindProperty("unlitMaterial").objectReferenceValue == unlit;
        });
        if (factory != null && new SerializedObject(factory).FindProperty("crawlerModel").objectReferenceValue == null)
            Debug.Log(Tag + "Info: GhostFactory > Crawler Model is empty (optional; the soldier still plays).");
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
