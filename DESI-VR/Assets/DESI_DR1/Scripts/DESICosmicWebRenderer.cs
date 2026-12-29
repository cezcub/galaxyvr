using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the cosmic web as the shapes the T-web describes:
///   knots     glowing white-gold nodes where filaments meet,
///   filaments amber threads along the filament spines,
///   walls     faint violet films (sheets) around the voids; the voids
///             are the empty bubbles they enclose.
/// Built as three meshes under the dataset, so grabbing and scaling the
/// dataset moves them too. Appearance settings apply live.
/// </summary>
public class DESICosmicWebRenderer : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int WidthId = Shader.PropertyToID("_Width");

    public DESIDataLoader dataLoader;

    [Header("Materials")]
    public Material knotMaterial;
    public Material filamentMaterial;
    public Material sheetMaterial;

    [Header("Layers")]
    public bool showKnots = true;
    public bool showFilaments = true;
    public bool showWalls = true;

    [Header("Appearance")]
    public float knotIntensity = 0.8f;

    public Color filamentColor = new Color(1f, 0.66f, 0.26f);
    public float filamentIntensity = 0.5f;

    [Tooltip("Thread width as a fraction of the filament's radius.")]
    public float filamentWidth = 0.35f;

    public Color wallColor = new Color(0.5f, 0.45f, 1f);
    public float wallIntensity = 0.08f;

    public bool IsReady { get; private set; }

    public MeshRenderer KnotRenderer { get; private set; }
    public MeshRenderer FilamentRenderer { get; private set; }
    public MeshRenderer WallRenderer { get; private set; }

    private bool visible = true;
    private MaterialPropertyBlock properties;

    public void SetVisible(bool value)
    {
        visible = value;
        ApplyVisibility();
    }

    public void SetLayers(bool knots, bool filaments, bool walls)
    {
        showKnots = knots;
        showFilaments = filaments;
        showWalls = walls;
        ApplyVisibility();
    }

    private void OnEnable()
    {
        if (dataLoader == null)
            dataLoader = GetComponent<DESIDataLoader>();

        if (dataLoader == null)
            return;

        if (dataLoader.IsLoaded)
            Build();
        else
            dataLoader.Loaded += Build;
    }

    private void OnDisable()
    {
        if (dataLoader != null)
            dataLoader.Loaded -= Build;
    }

    private void Build()
    {
        if (IsReady || dataLoader.CosmicWeb == null)
            return;

        DESICosmicWeb web = dataLoader.CosmicWeb;

        WallRenderer = CreatePart("Cosmic Web Walls", web.BuildSheetMesh(), sheetMaterial);
        FilamentRenderer = CreatePart("Cosmic Web Filaments", web.BuildFilamentMesh(), filamentMaterial);
        KnotRenderer = CreatePart("Cosmic Web Knots", web.BuildKnotMesh(), knotMaterial);

        properties = new MaterialPropertyBlock();
        IsReady = true;

        ApplyAppearance();
        ApplyVisibility();
    }

    private void LateUpdate()
    {
        if (IsReady)
            ApplyAppearance();
    }

    private MeshRenderer CreatePart(string name, Mesh mesh, Material material)
    {
        GameObject part = new GameObject(name);
        part.transform.SetParent(transform, false);

        part.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer renderer = part.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

        return renderer;
    }

    private void ApplyVisibility()
    {
        if (!IsReady)
            return;

        KnotRenderer.enabled = visible && showKnots;
        FilamentRenderer.enabled = visible && showFilaments;
        WallRenderer.enabled = visible && showWalls;
    }

    private void ApplyAppearance()
    {
        properties.Clear();
        properties.SetFloat(IntensityId, knotIntensity);
        KnotRenderer.SetPropertyBlock(properties);

        properties.Clear();
        properties.SetColor(ColorId, filamentColor);
        properties.SetFloat(IntensityId, filamentIntensity);
        properties.SetFloat(WidthId, filamentWidth);
        FilamentRenderer.SetPropertyBlock(properties);

        properties.Clear();
        properties.SetColor(ColorId, wallColor);
        properties.SetFloat(IntensityId, wallIntensity);
        WallRenderer.SetPropertyBlock(properties);
    }

    private void OnDestroy()
    {
        foreach (MeshRenderer renderer in new[] { KnotRenderer, FilamentRenderer, WallRenderer })
        {
            if (renderer != null)
                Destroy(renderer.GetComponent<MeshFilter>().sharedMesh);
        }
    }
}
