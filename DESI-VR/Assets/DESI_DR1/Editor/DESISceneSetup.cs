using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds the DESI VR scene:
///   - XR rig: head camera starting at Earth (the dataset origin), tracked
///     controllers (grip pose) with an aim pose for selection, a wrist info
///     panel, a comfort vignette, the views menu and the distance scale;
///   - the dataset (loader, cosmic-web volume, galaxies) with grab
///     navigation, galaxy selection, view modes and Quest performance
///     settings.
/// </summary>
public static class DESISceneSetup
{
    public const string ScenePath = "Assets/DESI_DR1/Scenes/DESI_VR.unity";

    private const string MaterialsFolder = "Assets/DESI_DR1/Materials";
    private const string GalaxyMaterialPath = MaterialsFolder + "/DESIGalaxies.mat";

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

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = Color.black;
        RenderSettings.skybox = null;

        // Rig and input.
        GameObject rig = CreateXRRig(out Camera camera, out Transform left, out Transform right, out Transform rightAim);

        DESIControllerInput input = rig.AddComponent<DESIControllerInput>();

        DESIVRNavigation navigation = rig.AddComponent<DESIVRNavigation>();
        navigation.xrOrigin = rig.transform;
        navigation.headCamera = camera.transform;
        navigation.input = input;
        // The volume spans ~17.5 m (1 m = 100 Mpc): cross it in seconds.
        navigation.movementSpeed = 1f;
        navigation.fastMultiplier = 5f;

        CreateVignette(camera.transform, navigation);
        DESIInfoPanel panel = CreateInfoPanel(left, input);

        // Dataset.
        GameObject dataset = CreateDatasetObject();
        DESIDataLoader loader = dataset.GetComponent<DESIDataLoader>();

        DESIVisualizationController views = dataset.GetComponent<DESIVisualizationController>();
        views.infoPanel = panel;

        // Distance scale below the centre of view, and the views menu (A).
        // Both live on the rig, so locomotion carries them along.
        DESIScaleBar scaleBar = rig.AddComponent<DESIScaleBar>();
        scaleBar.head = camera.transform;
        scaleBar.dataLoader = loader;

        DESIViewMenu menu = rig.AddComponent<DESIViewMenu>();
        menu.input = input;
        menu.views = views;
        menu.scaleBar = scaleBar;
        menu.webRenderer = dataset.GetComponent<DESICosmicWebRenderer>();
        menu.head = camera.transform;
        menu.aim = rightAim;
        menu.aimBeam = rightAim.GetComponent<LineRenderer>();

        DESIGrabNavigation grab = dataset.AddComponent<DESIGrabNavigation>();
        grab.input = input;
        grab.leftHand = left;
        grab.rightHand = right;

        DESIGalaxySelector selector = dataset.AddComponent<DESIGalaxySelector>();
        selector.input = input;
        selector.dataLoader = loader;
        selector.aim = rightAim;
        selector.marker = CreateSelectionMarker();
        selector.infoPanel = panel;
        selector.viewMenu = menu;

        DESIPerformance performance = dataset.AddComponent<DESIPerformance>();
        performance.volumeRenderer = dataset.GetComponent<DESIVolumeRenderer>();

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new System.Exception("Could not save " + ScenePath);

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(ScenePath, true),
        };

        Debug.Log($"DESI: created {ScenePath} ({rig.name}, {dataset.name}).");
    }

    /// <summary>
    /// XR Origin with a head-tracked camera and two tracked controllers.
    /// Tracking origin is Device, so the viewer's eyes start at the rig
    /// origin: Earth.
    /// </summary>
    private static GameObject CreateXRRig(
        out Camera camera, out Transform leftHand, out Transform rightHand, out Transform rightAim)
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
        // Survey galaxies reach ~47 m from Earth; leave room to zoom out.
        camera.farClipPlane = 500f;

        head.AddComponent<AudioListener>();

        AddPoseDriver(head, "<XRHMD>/centerEyePosition", "<XRHMD>/centerEyeRotation", "<XRHMD>/trackingState");

        origin.Origin = rig;
        origin.CameraFloorOffsetObject = offset;
        origin.Camera = camera;
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Device;
        origin.CameraYOffset = 0f;

        leftHand = CreateController(offset.transform, "LeftHand", "Left Controller", out _);
        rightHand = CreateController(offset.transform, "RightHand", "Right Controller", out rightAim);

        AddAimBeam(rightAim);

        return rig;
    }

    /// <summary>
    /// Controller at the grip pose, with a child at the aim (pointer) pose.
    /// </summary>
    private static Transform CreateController(Transform parent, string side, string name, out Transform aim)
    {
        string device = $"<XRController>{{{side}}}";

        GameObject controller = new GameObject(name);
        controller.transform.SetParent(parent, false);

        AddPoseDriver(controller, device + "/devicePosition", device + "/deviceRotation", device + "/trackingState");

        GameObject model = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        model.name = "Model";
        Object.DestroyImmediate(model.GetComponent<Collider>());
        model.transform.SetParent(controller.transform, false);
        model.transform.localScale = new Vector3(0.04f, 0.04f, 0.06f);
        model.GetComponent<MeshRenderer>().sharedMaterial =
            UnlitMaterial("DESIController", new Color(0.75f, 0.8f, 0.9f), transparent: false);

        // The aim pose is tracked independently of the grip pose, so it is
        // a sibling under the camera offset rather than a child.
        GameObject aimObject = new GameObject(name + " Aim");
        aimObject.transform.SetParent(parent, false);

        AddPoseDriver(aimObject, device + "/pointerPosition", device + "/pointerRotation", device + "/trackingState");

        aim = aimObject.transform;
        return controller.transform;
    }

    private static void AddPoseDriver(GameObject target, string position, string rotation, string trackingState)
    {
        TrackedPoseDriver pose = target.AddComponent<TrackedPoseDriver>();
        pose.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;
        pose.positionInput = new InputActionProperty(new InputAction(
            target.name + " Position", InputActionType.Value, position, expectedControlType: "Vector3"));
        pose.rotationInput = new InputActionProperty(new InputAction(
            target.name + " Rotation", InputActionType.Value, rotation, expectedControlType: "Quaternion"));
        pose.trackingStateInput = new InputActionProperty(new InputAction(
            target.name + " Tracking State", InputActionType.Value, trackingState, expectedControlType: "Integer"));
    }

    private static void AddAimBeam(Transform aim)
    {
        LineRenderer beam = aim.gameObject.AddComponent<LineRenderer>();
        beam.useWorldSpace = false;
        beam.positionCount = 2;
        beam.SetPosition(0, Vector3.zero);
        beam.SetPosition(1, Vector3.forward * 3f);
        beam.startWidth = 0.004f;
        beam.endWidth = 0.001f;
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.receiveShadows = false;
        beam.sharedMaterial = UnlitMaterial("DESIAimBeam", new Color(0.4f, 0.9f, 1f, 0.35f), transparent: true);
    }

    private static void CreateVignette(Transform head, DESIVRNavigation navigation)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "Comfort Vignette";
        Object.DestroyImmediate(sphere.GetComponent<Collider>());
        sphere.transform.SetParent(head, false);
        sphere.transform.localScale = Vector3.one * 0.3f;

        MeshRenderer renderer = sphere.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = ShaderMaterial("DESIVignette", "DESI/ComfortVignette");

        DESIComfortVignette vignette = sphere.AddComponent<DESIComfortVignette>();
        vignette.navigation = navigation;
    }

    /// <summary>
    /// World-space wrist panel on the left controller.
    /// </summary>
    private static DESIInfoPanel CreateInfoPanel(Transform leftHand, DESIControllerInput input)
    {
        GameObject canvasObject = new GameObject("Info Panel", typeof(RectTransform));
        canvasObject.transform.SetParent(leftHand, false);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform rect = (RectTransform)canvasObject.transform;
        rect.sizeDelta = new Vector2(440f, 230f);
        // 440 px = 0.22 m; just above the controller, tilted toward the face.
        rect.localScale = Vector3.one * 0.0005f;
        rect.localPosition = new Vector3(0f, 0.09f, 0.04f);
        rect.localRotation = Quaternion.Euler(35f, 0f, 0f);

        Image background = canvasObject.AddComponent<Image>();
        background.color = new Color(0.02f, 0.03f, 0.08f, 0.85f);

        GameObject textObject = new GameObject("Text", typeof(RectTransform));
        textObject.transform.SetParent(canvasObject.transform, false);

        RectTransform textRect = (RectTransform)textObject.transform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(14f, 10f);
        textRect.offsetMax = new Vector2(-14f, -10f);

        Text text = textObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 22;
        text.supportRichText = true;
        text.color = Color.white;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.text = DESIInfoPanel.HelpText;

        // The panel logic lives on the always-active controller, so B can
        // show the canvas again after hiding it.
        DESIInfoPanel panel = leftHand.gameObject.AddComponent<DESIInfoPanel>();
        panel.input = input;
        panel.text = text;
        panel.panelRoot = canvasObject;

        return panel;
    }

    private static Transform CreateSelectionMarker()
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        marker.name = "Selection Marker";
        Object.DestroyImmediate(marker.GetComponent<Collider>());

        MeshRenderer renderer = marker.GetComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.sharedMaterial = UnlitMaterial("DESISelection", new Color(1f, 0.85f, 0.2f, 0.35f), transparent: true);

        marker.SetActive(false);
        return marker.transform;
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
            EnsureFolder(MaterialsFolder);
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

        DESICosmicWebRenderer web = dataset.AddComponent<DESICosmicWebRenderer>();
        web.dataLoader = loader;
        web.knotMaterial = ShaderMaterial("DESIWebKnots", "DESI/WebKnots");
        web.filamentMaterial = ShaderMaterial("DESIWebFilaments", "DESI/WebFilaments");
        web.sheetMaterial = ShaderMaterial("DESIWebWalls", "DESI/WebSheets");

        DESIVisualizationController controller =
            dataset.AddComponent<DESIVisualizationController>();
        controller.galaxyRenderer = galaxies;
        controller.volumeRenderer = volume;
        controller.webRenderer = web;

        return dataset;
    }

    /// <summary>URP Unlit material asset (created once, then reused).</summary>
    private static Material UnlitMaterial(string name, Color color, bool transparent)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material != null)
            return material;

        EnsureFolder(MaterialsFolder);

        material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.SetColor("_BaseColor", color);

        if (transparent)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static Material ShaderMaterial(string name, string shaderName)
    {
        string path = $"{MaterialsFolder}/{name}.mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);

        if (material != null)
            return material;

        Shader shader = Shader.Find(shaderName);

        if (shader == null)
            throw new System.Exception($"Shader {shaderName} not found.");

        EnsureFolder(MaterialsFolder);
        material = new Material(shader);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    [MenuItem("DESI/Validate Shaders")]
    public static void ValidateShaders()
    {
        int errors = 0;

        foreach (string name in new[] { "DESI/CosmicWebVolume", "DESI/GalaxyPoints", "DESI/ComfortVignette", "DESI/WebKnots", "DESI/WebFilaments", "DESI/WebSheets" })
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
