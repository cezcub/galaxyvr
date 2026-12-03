using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// DESI > Configure Project For Quest: URP pipeline asset and the
/// Android player settings Meta Quest standalone expects.
///
/// The XR loader is left to the XR Plug-in Management UI (Android tab:
/// enable OpenXR, then the Meta Quest feature group, then run Project
/// Validation > Fix All), because that flow is version specific.
/// </summary>
public static class DESIQuestProjectSetup
{
    private const string SettingsFolder = "Assets/Settings";
    private const string PipelinePath = SettingsFolder + "/DESI_QuestURP.asset";

    [MenuItem("DESI/Configure Project For Quest")]
    public static void Configure()
    {
        AssignRenderPipeline();
        ConfigureAndroidPlayer();

        AssetDatabase.SaveAssets();

        Debug.Log("DESI: project configured for Meta Quest (URP + Android).");

        if (Application.isBatchMode)
            EditorApplication.Exit(0);
    }

    private static void AssignRenderPipeline()
    {
        UniversalRenderPipelineAsset pipeline =
            AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);

        if (pipeline == null)
        {
            if (!AssetDatabase.IsValidFolder(SettingsFolder))
                AssetDatabase.CreateFolder("Assets", "Settings");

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

        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            QualitySettings.renderPipeline = pipeline;
        }
    }

    private static void ConfigureAndroidPlayer()
    {
        NamedBuildTarget android = NamedBuildTarget.Android;

        PlayerSettings.colorSpace = ColorSpace.Linear;

        PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;

        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(
            BuildTarget.Android,
            new[] { GraphicsDeviceType.Vulkan });

        EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
    }
}
