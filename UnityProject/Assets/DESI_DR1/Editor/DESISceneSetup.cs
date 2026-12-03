using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the DESI VR scene: an XR rig whose head starts at Earth (the
/// dataset origin), the dataset (loader, cosmic-web volume, galaxies)
/// and controller navigation.
/// </summary>
public static class DESISceneSetup
{
    public const string ScenePath = "Assets/DESI_DR1/Scenes/DESI_VR.unity";

    private const string GalaxyMaterialPath = "Assets/DESI_DR1/Materials/DESIGalaxies.mat";

    private static readonly Color Background = new Color(0.02f, 0.027f, 0.067f);

    [MenuItem("DESI/Create VR Scene")]
    public static void CreateVRSceneMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        CreateVRScene();
        EditorSceneManager.OpenScene(ScenePath);
    }

    /// <summary>
    /// (Re)creates Assets/DESI_DR1/Scenes/DESI_VR.unity and makes it the
    /// only scene in the build.
    /// </summary>
    public static void CreateVRScene()
    {
        EnsureFolder("Assets/DESI_DR1/Scenes");

        Scene scene = EditorSceneManager.NewScene(
            NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.skybox = null;

        GameObject rig = CreateXRRig(out Camera camera);
        GameObject dataset = CreateDatasetObject();

        DESIVRNavigation navigation = rig.AddComponent<DESIVRNavigation>();
        navigation.xrOrigin = rig.transform;
        navigation.headCamera = camera.transform;

        // The volume spans ~17.5 units (1 unit = 100 Mpc); move at a
        // pace that crosses it in seconds rather than instantly.
        navigation.movementSpeed = 1f;
        navigation.fastMultiplier = 5f;
        navigation.rotationSpeed = 60f;

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new System.Exception("Could not save " + ScenePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true),
        };

        Debug.Log($"DESI: created {ScenePath} ({rig.name}, {dataset.name}).");
    }

    /// <summary>
    /// XR Origin with a head-tracked camera. Tracking origin is Device, so
    /// the viewer's eyes start at the rig origin: Earth.
    /// </summary>
    private static GameObject CreateXRRig(out Camera camera)
    {
        GameObject rig = new GameObject("XR Origin (VR)");
        XROrigin origin = rig.AddComponent<XROrigin>();

        GameObject offset = new GameObject("Camera Offset");
        offset.transform.SetParent(rig.transform, false);

        GameObject head = new GameObject("Main Camera") { tag = "MainCamera" };
        head.transform.SetParent(offset.transform, false);

        camera = head.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Background;
        camera.nearClipPlane = 0.01f;
        // Survey galaxies reach ~47 units from Earth.
        camera.farClipPlane = 500f;

        head.AddComponent<AudioListener>();

        TrackedPoseDriver pose = head.AddComponent<TrackedPoseDriver>();
        pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        pose.positionInput = new InputActionProperty(new InputAction(
            "Head Position", InputActionType.Value,
            "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
        pose.rotationInput = new InputActionProperty(new InputAction(
            "Head Rotation", InputActionType.Value,
            "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
        pose.trackingStateInput = new InputActionProperty(new InputAction(
            "Head Tracking State", InputActionType.Value,
            "<XRHMD>/trackingState", expectedControlType: "Integer"));

        origin.Origin = rig;
        origin.CameraFloorOffsetObject = offset;
        origin.Camera = camera;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = 0f;

        return rig;
    }

    [MenuItem("DESI/Add Dataset To Open Scene")]
    public static void AddDatasetMenu()
    {
        Selection.activeGameObject = CreateDatasetObject();
    }

    /// <summary>
    /// Dataset root: loader, cosmic-web volume, galaxies and view-mode
    /// control, wired together. Its transform is the dataset frame
    /// (origin = Earth, 1 unit = 100 Mpc, +Y = north celestial pole).
    /// </summary>
    public static GameObject CreateDatasetObject()
    {
        Shader volumeShader = Shader.Find("DESI/CosmicWebVolume");
        Shader galaxyShader = Shader.Find("DESI/GalaxyPoints");

        if (volumeShader == null || galaxyShader == null)
            throw new System.Exception(
                "DESI shaders not found. Make sure URP is installed and the " +
                "shaders under Assets/DESI_DR1/Shaders compiled.");

        Material galaxyMaterial =
            AssetDatabase.LoadAssetAtPath<Material>(GalaxyMaterialPath);

        if (galaxyMaterial == null)
        {
            EnsureFolder("Assets/DESI_DR1/Materials");
            galaxyMaterial = new Material(galaxyShader);
            AssetDatabase.CreateAsset(galaxyMaterial, GalaxyMaterialPath);
            AssetDatabase.SaveAssets();
        }

        GameObject dataset = new GameObject("DESI Dataset");
        Undo.RegisterCreatedObjectUndo(dataset, "Create DESI Dataset");

        DESIDataLoader loader = dataset.AddComponent<DESIDataLoader>();

        DESIVolumeRenderer volume = dataset.AddComponent<DESIVolumeRenderer>();
        volume.dataLoader = loader;
        volume.volumeShader = volumeShader;

        DESIGalaxyRenderer galaxies = dataset.AddComponent<DESIGalaxyRenderer>();
        galaxies.dataLoader = loader;
        galaxies.galaxyMaterial = galaxyMaterial;

        DESIVisualizationController controller =
            dataset.AddComponent<DESIVisualizationController>();
        controller.galaxyRenderer = galaxies;
        controller.volumeRenderer = volume;

        return dataset;
    }

    [MenuItem("DESI/Validate Shaders")]
    public static void ValidateShaders()
    {
        int errors = 0;

        foreach (string name in new[] { "DESI/CosmicWebVolume", "DESI/GalaxyPoints" })
        {
            Shader shader = Shader.Find(name);

            if (shader == null)
            {
                Debug.LogError($"DESI shader validation: {name} not found.");
                errors++;
                continue;
            }

            foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
            {
                string text =
                    $"DESI shader validation: {name} [{message.platform}] " +
                    $"line {message.line}: {message.message}";

                if (message.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                {
                    Debug.LogError(text);
                    errors++;
                }
                else
                {
                    Debug.LogWarning(text);
                }
            }
        }

        Debug.Log($"DESI shader validation finished: {errors} error(s).");

        if (Application.isBatchMode)
            EditorApplication.Exit(errors == 0 ? 0 : 1);
    }

    internal static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }
}
