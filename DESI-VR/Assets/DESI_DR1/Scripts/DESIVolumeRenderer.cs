using UnityEngine;

/// <summary>
/// Ray-marched T-web / density volume.
///
/// The cube is sized and placed from spatial_metadata.json, in this
/// object's local space (the dataset frame shared with the galaxies).
/// </summary>
public class DESIVolumeRenderer : MonoBehaviour
{
    public enum VisualizationMode
    {
        Tweb = 0,
        Density = 1,
        TwebWeightedByDensity = 2,
    }

    [Header("References")]
    public DESIDataLoader dataLoader;
    public Shader volumeShader;

    [Header("Rendering")]
    public VisualizationMode mode = VisualizationMode.Tweb;

    [Range(16, 128)]
    public int raySteps = 64;

    [Range(0.01f, 2f)]
    public float opacity = 0.35f;

    [Range(0.1f, 5f)]
    public float brightness = 1.5f;

    [Header("T-web classification visibility")]
    public bool showVoids = false;
    public bool showSheets = true;
    public bool showFilaments = true;
    public bool showKnots = true;

    [Range(0f, 1f)] public float voidOpacity = 0.05f;
    [Range(0f, 1f)] public float sheetOpacity = 0.25f;
    [Range(0f, 1f)] public float filamentOpacity = 0.6f;
    [Range(0f, 1f)] public float knotOpacity = 1f;

    private Material volumeMaterial;
    private GameObject volumeCube;

    private bool volumeVisible = true;

    private void OnEnable()
    {
        if (dataLoader == null)
            dataLoader = GetComponent<DESIDataLoader>();

        if (dataLoader == null || volumeShader == null)
        {
            Debug.LogError("DESIVolumeRenderer: assign the data loader and volume shader.");
            return;
        }

        if (dataLoader.IsLoaded)
            Initialize();
        else
            dataLoader.Loaded += Initialize;
    }

    private void OnDisable()
    {
        if (dataLoader != null)
            dataLoader.Loaded -= Initialize;
    }

    private void Initialize()
    {
        if (volumeCube != null)
            return;

        DESIUnityMetadata metadata = dataLoader.Metadata;

        volumeCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        volumeCube.name = "DESI Cosmic Web Volume";

        Destroy(volumeCube.GetComponent<Collider>());

        volumeCube.transform.SetParent(transform, false);
        volumeCube.transform.localPosition = metadata.volumeCenter;
        volumeCube.transform.localRotation = Quaternion.identity;
        volumeCube.transform.localScale = metadata.volumeSize;

        volumeMaterial = new Material(volumeShader);

        volumeMaterial.SetTexture("_TwebTex", dataLoader.TwebTexture);
        volumeMaterial.SetTexture("_DensityTex", dataLoader.DensityTexture);
        volumeMaterial.SetFloat("_DensityMin", metadata.densityDisplayMin);
        volumeMaterial.SetFloat("_DensityMax", metadata.densityDisplayMax);
        volumeMaterial.SetFloat("_DensityLogMax", metadata.densityLogMax);

        volumeCube.GetComponent<MeshRenderer>().sharedMaterial = volumeMaterial;
        volumeCube.SetActive(volumeVisible);

        UpdateShaderSettings();
    }

    private void OnValidate()
    {
        UpdateShaderSettings();
    }

    public void UpdateShaderSettings()
    {
        if (volumeMaterial == null)
            return;

        volumeMaterial.SetInteger("_VisualizationMode", (int)mode);
        volumeMaterial.SetInteger("_RaySteps", raySteps);
        volumeMaterial.SetFloat("_Opacity", opacity);
        volumeMaterial.SetFloat("_Brightness", brightness);

        volumeMaterial.SetFloat("_ShowVoids", showVoids ? 1f : 0f);
        volumeMaterial.SetFloat("_ShowSheets", showSheets ? 1f : 0f);
        volumeMaterial.SetFloat("_ShowFilaments", showFilaments ? 1f : 0f);
        volumeMaterial.SetFloat("_ShowKnots", showKnots ? 1f : 0f);

        volumeMaterial.SetFloat("_VoidOpacity", voidOpacity);
        volumeMaterial.SetFloat("_SheetOpacity", sheetOpacity);
        volumeMaterial.SetFloat("_FilamentOpacity", filamentOpacity);
        volumeMaterial.SetFloat("_KnotOpacity", knotOpacity);
    }

    public void SetVisible(bool visible)
    {
        volumeVisible = visible;

        if (volumeCube != null)
            volumeCube.SetActive(visible);
    }

    public void SetMode(VisualizationMode value)
    {
        mode = value;
        UpdateShaderSettings();
    }

    public void SetRaySteps(int value)
    {
        raySteps = Mathf.Clamp(value, 16, 128);
        UpdateShaderSettings();
    }

    public void SetOpacity(float value)
    {
        opacity = Mathf.Clamp(value, 0.01f, 2f);
        UpdateShaderSettings();
    }

    public void SetBrightness(float value)
    {
        brightness = Mathf.Clamp(value, 0.1f, 5f);
        UpdateShaderSettings();
    }

    private void OnDestroy()
    {
        if (volumeMaterial != null)
            Destroy(volumeMaterial);

        if (volumeCube != null)
            Destroy(volumeCube);
    }
}
