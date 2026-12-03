using UnityEditor;
using UnityEngine;

/// <summary>
/// DESI > Create Dataset In Scene: builds the dataset root with the
/// loader, volume and galaxy renderers wired together.
///
/// Add the XR rig separately (GameObject > XR > XR Origin (VR)).
/// </summary>
public static class DESISceneSetup
{
    private const string Root = "Assets/DESI_DR1";
    private const string GalaxyMaterialPath = Root + "/Materials/DESIGalaxies.mat";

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

    [MenuItem("DESI/Create Dataset In Scene")]
    public static void CreateDataset()
    {
        Shader volumeShader = Shader.Find("DESI/CosmicWebVolume");
        Shader galaxyShader = Shader.Find("DESI/GalaxyPoints");

        if (volumeShader == null || galaxyShader == null)
        {
            EditorUtility.DisplayDialog(
                "DESI",
                "DESI shaders not found. Make sure URP is installed and the " +
                "shaders under Assets/DESI_DR1/Shaders compiled.",
                "OK");
            return;
        }

        Material galaxyMaterial =
            AssetDatabase.LoadAssetAtPath<Material>(GalaxyMaterialPath);

        if (galaxyMaterial == null)
        {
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

        Selection.activeGameObject = dataset;
    }
}
