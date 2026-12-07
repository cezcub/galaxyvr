using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Draws the exported galaxy sample as camera-facing billboards.
///
/// Galaxy positions are stored in this object's local space (the
/// dataset frame shared with the volume), so moving, rotating or
/// scaling this transform moves the galaxies with it. Put this on the
/// same GameObject as <see cref="DESIVolumeRenderer"/>.
/// </summary>
public class DESIGalaxyRenderer : MonoBehaviour
{
    private static readonly int PositionsId = Shader.PropertyToID("_GalaxyPositions");
    private static readonly int DatasetToWorldId = Shader.PropertyToID("_DatasetToWorld");
    private static readonly int GalaxySizeId = Shader.PropertyToID("_GalaxySize");
    private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");
    private static readonly int ColorByRedshiftId = Shader.PropertyToID("_ColorByRedshift");
    private static readonly int RedshiftMaxId = Shader.PropertyToID("_RedshiftMax");
    private static readonly int RedshiftSplitId = Shader.PropertyToID("_RedshiftSplit");

    [Header("References")]
    public DESIDataLoader dataLoader;
    public Material galaxyMaterial;

    [Header("Rendering")]
    [Tooltip("Billboard half-size in dataset local units (0.025 = 2.5 Mpc at 0.01 units/Mpc).")]
    public float galaxySize = 0.025f;
    public float brightness = 1f;

    [Tooltip("Colour galaxies by redshift (pale blue near, red far) instead of one colour.")]
    public bool colorByRedshift = true;

    [Tooltip("Redshift where the colour scale switches from the cosmic-web " +
             "range (blue to mint) to the far survey (yellow to red).")]
    public float redshiftSplit = 0.2f;

    private GraphicsBuffer galaxyBuffer;
    private MaterialPropertyBlock properties;
    private Material materialInstance;

    private int galaxyCount;
    private Bounds localBounds;
    private float redshiftMax = 1f;
    private bool isReady;
    private bool visible = true;

    public bool IsReady => isReady;
    public int GalaxyCount => galaxyCount;

    public void SetVisible(bool value)
    {
        visible = value;
    }

    private void OnEnable()
    {
        if (dataLoader == null)
            dataLoader = GetComponent<DESIDataLoader>();

        if (dataLoader == null)
        {
            Debug.LogError("DESIGalaxyRenderer: assign the data loader.");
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

        Release();
    }

    private void Initialize()
    {
        if (isReady)
            return;

        if (galaxyMaterial == null)
        {
            Debug.LogError("DESIGalaxyRenderer: assign the galaxy material.");
            return;
        }

        Vector4[] positions = dataLoader.GalaxyPositions;
        galaxyCount = positions.Length;

        if (galaxyCount == 0)
            return;

        galaxyBuffer = new GraphicsBuffer(
            GraphicsBuffer.Target.Structured,
            galaxyCount,
            sizeof(float) * 4
        );

        galaxyBuffer.SetData(positions);

        // Never modify the shared material asset at runtime.
        materialInstance = new Material(galaxyMaterial);

        properties = new MaterialPropertyBlock();
        properties.SetBuffer(PositionsId, galaxyBuffer);

        redshiftMax = 0f;

        foreach (Vector4 galaxy in positions)
            redshiftMax = Mathf.Max(redshiftMax, galaxy.w);

        // Galaxies extend beyond the cosmic-web volume.
        localBounds = dataLoader.GalaxyLocalBounds;
        localBounds.Expand(galaxySize * 2f);

        isReady = true;
    }

    private void LateUpdate()
    {
        if (!isReady || !visible)
            return;

        Matrix4x4 datasetToWorld = transform.localToWorldMatrix;

        properties.SetMatrix(DatasetToWorldId, datasetToWorld);
        // Grow with the square root of the dataset scale: zooming in
        // separates galaxies without turning them into large blobs.
        properties.SetFloat(GalaxySizeId, galaxySize * Mathf.Sqrt(transform.lossyScale.x));
        properties.SetFloat(BrightnessId, brightness);
        properties.SetFloat(ColorByRedshiftId, colorByRedshift ? 1f : 0f);
        properties.SetFloat(RedshiftMaxId, Mathf.Max(redshiftMax, 0.01f));
        properties.SetFloat(RedshiftSplitId, Mathf.Max(redshiftSplit, 0.001f));

        RenderParams renderParams = new RenderParams(materialInstance)
        {
            worldBounds = WorldBounds(datasetToWorld),
            matProps = properties,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false,
            layer = gameObject.layer,
        };

        Graphics.RenderPrimitives(
            renderParams,
            MeshTopology.Triangles,
            6,
            galaxyCount
        );
    }

    private Bounds WorldBounds(Matrix4x4 datasetToWorld)
    {
        Vector3 center = localBounds.center;
        Vector3 extents = localBounds.extents;

        Bounds bounds = new Bounds(datasetToWorld.MultiplyPoint3x4(center), Vector3.zero);

        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = center + new Vector3(
                (i & 1) == 0 ? -extents.x : extents.x,
                (i & 2) == 0 ? -extents.y : extents.y,
                (i & 4) == 0 ? -extents.z : extents.z
            );

            bounds.Encapsulate(datasetToWorld.MultiplyPoint3x4(corner));
        }

        return bounds;
    }

    private void Release()
    {
        isReady = false;

        galaxyBuffer?.Release();
        galaxyBuffer = null;

        if (materialInstance != null)
            Destroy(materialInstance);
    }
}
