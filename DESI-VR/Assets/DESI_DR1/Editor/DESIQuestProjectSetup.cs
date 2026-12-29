using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

/// <summary>
/// One-step project setup for Meta Quest (standalone):
///
///   DESI > Set Up Project For Quest
///   or: Unity -batchmode -projectPath DESI-VR -buildTarget Android
///             -executeMethod DESIQuestProjectSetup.SetUpProject -quit
///
/// Everything it writes (URP asset, ProjectSettings, Assets/XR, the scene)
/// is committed, so a fresh clone only needs to be opened and built. It is
/// safe to re-run.
/// </summary>
public static class DESIQuestProjectSetup
{
    private const string SettingsFolder = "Assets/Settings";
    private const string PipelinePath = SettingsFolder + "/DESI_QuestURP.asset";
    private const string XRSettingsPath = "Assets/XR/XRGeneralSettingsPerBuildTarget.asset";

    public const string ApkPath = "Builds/DESI_VR.apk";

    // OpenXR feature IDs (featureId constants in com.unity.xr.openxr).
    private const string MetaQuestFeatureId = "com.unity.openxr.feature.metaquest";
    private const string OculusTouchProfileId = "com.unity.openxr.feature.input.oculustouch";
    private const string MetaQuestTouchPlusProfileId = "com.unity.openxr.feature.input.metaquestplus";
    private const string FoveatedRenderingId = "com.unity.openxr.feature.foveatedrendering";

    private const string ProductName = "DESI VR";
    private const string ApplicationId = "com.desivr.galaxyvr";

    [MenuItem("DESI/Set Up Project For Quest", priority = 0)]
    public static void SetUpProject()
    {
        try
        {
            AssignRenderPipeline();
            ConfigureAndroidPlayer();
            ConfigureXR();
            DESISceneSetup.CreateVRScene();

            AssetDatabase.SaveAssets();

            Debug.Log("DESI: project set up for Meta Quest " +
                      "(URP, Android, OpenXR + Meta Quest, DESI_VR scene) " +
                      "and for Play mode through Quest Link (Windows, OpenXR).");

            ExitIfBatch(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            ExitIfBatch(1);
        }
    }

    [MenuItem("DESI/Build Quest APK", priority = 20)]
    public static void BuildQuestApk()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            EditorUserBuildSettings.SwitchActiveBuildTarget(
                BuildTargetGroup.Android, BuildTarget.Android);

        Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));

        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { DESISceneSetup.ScenePath },
            locationPathName = ApkPath,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
            options = BuildOptions.None,
        });

        BuildSummary summary = report.summary;

        Debug.Log(
            $"DESI build: {summary.result}, {summary.totalErrors} error(s), " +
            $"{summary.totalSize / (1024f * 1024f):F1} MB, {summary.totalTime}");

        ExitIfBatch(summary.result == BuildResult.Succeeded ? 0 : 1);
    }

    private static void AssignRenderPipeline()
    {
        UniversalRenderPipelineAsset pipeline =
            AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

        if (pipeline == null)
        {
            DESISceneSetup.EnsureFolder(SettingsFolder);

            UniversalRendererData renderer =
                ScriptableObject.CreateInstance<UniversalRendererData>();

            AssetDatabase.CreateAsset(
                renderer, SettingsFolder + "/DESI_QuestURP_Renderer.asset");

            pipeline = UniversalRenderPipelineAsset.Create(renderer);

            // Mobile VR defaults: the scene is unlit points and a volume.
            pipeline.msaaSampleCount = 4;
            pipeline.renderScale = 1.0f;
            pipeline.supportsHDR = false;
            pipeline.shadowDistance = 0f;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;

            AssetDatabase.CreateAsset(pipeline, PipelinePath);
        }

        GraphicsSettings.defaultRenderPipeline = pipeline;

        int current = QualitySettings.GetQualityLevel();

        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }

        QualitySettings.SetQualityLevel(current, false);
    }

    private static void ConfigureAndroidPlayer()
    {
        NamedBuildTarget android = NamedBuildTarget.Android;

        PlayerSettings.productName = ProductName;
        PlayerSettings.SetApplicationIdentifier(android, ApplicationId);

        PlayerSettings.colorSpace = ColorSpace.Linear;

        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });

        // VR apps run landscape-left on Quest.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;

        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

        UseInputSystemOnly();
    }

    /// <summary>
    /// Active Input Handling = Input System Package (New). "Both" is not
    /// supported on Android. Nothing in the project uses the legacy
    /// Input Manager. There is no public API for this setting, so it is set
    /// on the serialized PlayerSettings (0 = old, 1 = new, 2 = both); the
    /// editor applies it on its next start.
    /// </summary>
    private static void UseInputSystemOnly()
    {
        UnityEngine.Object playerSettings =
            Unsupported.GetSerializedAssetInterfaceSingleton("PlayerSettings");
        var serialized = new SerializedObject(playerSettings);
        SerializedProperty handler = serialized.FindProperty("activeInputHandler");

        if (handler == null)
        {
            Debug.LogWarning("DESI: could not find Active Input Handling; " +
                "set it to Input System Package (New) in Player Settings.");
            return;
        }

        if (handler.intValue != 1)
        {
            handler.intValue = 1;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("DESI: Active Input Handling set to Input System Package (New). " +
                "Restart the editor if it asks.");
        }
    }

    /// <summary>
    /// XR Plug-in Management for both targets:
    ///   Android: the Quest build (OpenXR, Meta Quest group, Touch profiles,
    ///            foveated rendering).
    ///   Standalone: Play mode in the editor through Quest Link on Windows
    ///            (OpenXR and Touch profiles; the editor uses these settings
    ///            in Play mode whatever the build target).
    /// </summary>
    private static void ConfigureXR()
    {
        XRGeneralSettingsPerBuildTarget perTarget = FindOrCreateXRSettings();

        BuildTargetGroup android = BuildTargetGroup.Android;
        OpenXRSettings androidXR = EnableOpenXRLoader(perTarget, android);

        EnableFeature(android, MetaQuestFeatureId);
        EnableFeature(android, OculusTouchProfileId);
        EnableFeature(android, MetaQuestTouchPlusProfileId);
        // Used by DESIPerformance (XRDisplaySubsystem.foveatedRenderingLevel).
        EnableFeature(android, FoveatedRenderingId);

        // Recommended by OpenXR validation when Meta Quest support is on.
        androidXR.latencyOptimization = OpenXRSettings.LatencyOptimization.PrioritizeInputPolling;

        BuildTargetGroup desktop = BuildTargetGroup.Standalone;
        EnableOpenXRLoader(perTarget, desktop);

        EnableFeature(desktop, OculusTouchProfileId);
        // Touch Plus (Quest 3/3S); optional on desktop.
        EnableFeature(desktop, MetaQuestTouchPlusProfileId, required: false);

        EditorUtility.SetDirty(perTarget);
    }

    /// <summary>
    /// OpenXR as the loader for one target, initialised on start, rendering
    /// single-pass instanced (Galaxies.shader and Volume.shader support it).
    /// </summary>
    private static OpenXRSettings EnableOpenXRLoader(
        XRGeneralSettingsPerBuildTarget perTarget, BuildTargetGroup group)
    {
        if (!perTarget.HasManagerSettingsForBuildTarget(group))
            perTarget.CreateDefaultManagerSettingsForBuildTarget(group);

        XRGeneralSettings general = perTarget.SettingsForBuildTarget(group);
        general.InitManagerOnStart = true;

        XRManagerSettings manager = perTarget.ManagerSettingsForBuildTarget(group);

        if (!manager.activeLoaders.Any(loader => loader is OpenXRLoader))
        {
            if (!XRPackageMetadataStore.AssignLoader(
                    manager, typeof(OpenXRLoader).FullName, group))
                throw new Exception($"Could not assign the OpenXR loader for {group}.");
        }

        OpenXRSettings openXR = GetOrCreateOpenXRSettings(group);
        FeatureHelpers.RefreshFeatures(group);

        openXR.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;

        EditorUtility.SetDirty(openXR);
        EditorUtility.SetDirty(general);
        EditorUtility.SetDirty(manager);

        return openXR;
    }

    private static XRGeneralSettingsPerBuildTarget FindOrCreateXRSettings()
    {
        if (EditorBuildSettings.TryGetConfigObject(
                XRGeneralSettings.k_SettingsKey,
                out XRGeneralSettingsPerBuildTarget settings) && settings != null)
            return settings;

        string[] found = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");

        if (found.Length > 0)
        {
            settings = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(
                AssetDatabase.GUIDToAssetPath(found[0]));
        }
        else
        {
            DESISceneSetup.EnsureFolder(Path.GetDirectoryName(XRSettingsPath));
            settings = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
            AssetDatabase.CreateAsset(settings, XRSettingsPath);
            AssetDatabase.SaveAssets();
        }

        EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, settings, true);

        return settings;
    }

    private static OpenXRSettings GetOrCreateOpenXRSettings(BuildTargetGroup group)
    {
        OpenXRSettings settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);

        if (settings != null)
            return settings;

        // OpenXRPackageSettings is internal to the OpenXR package; its
        // public GetOrCreateInstance is what the XR settings UI calls.
        Type packageSettings = Type.GetType(
            "UnityEditor.XR.OpenXR.OpenXRPackageSettings, Unity.XR.OpenXR.Editor");

        MethodInfo create = packageSettings?.GetMethod(
            "GetOrCreateInstance", BindingFlags.Public | BindingFlags.Static);

        if (create == null)
            throw new Exception(
                "OpenXR package settings API not found. Enable OpenXR manually " +
                "(see README).");

        create.Invoke(null, null);

        settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);

        if (settings == null)
            throw new Exception("Could not create OpenXR settings for " + group);

        return settings;
    }

    private static void EnableFeature(
        BuildTargetGroup group, string featureId, bool required = true)
    {
        OpenXRFeature feature = FeatureHelpers.GetFeatureWithIdForBuildTarget(group, featureId);

        if (feature == null)
        {
            if (required)
                throw new Exception($"OpenXR feature {featureId} not found for {group}.");

            Debug.LogWarning($"DESI: OpenXR feature {featureId} not available for {group}.");
            return;
        }

        feature.enabled = true;
        EditorUtility.SetDirty(feature);
    }

    private static void ExitIfBatch(int code)
    {
        if (Application.isBatchMode)
            EditorApplication.Exit(code);
    }
}
