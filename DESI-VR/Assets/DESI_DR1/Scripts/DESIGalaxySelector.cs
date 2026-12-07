using UnityEngine;

/// <summary>
/// Right trigger: pick the galaxy nearest the right controller's aim ray
/// and show its details on the info panel, with a marker on the galaxy.
/// </summary>
public class DESIGalaxySelector : MonoBehaviour
{
    private static readonly string[] WebClassNames =
    {
        "void", "sheet", "filament", "knot",
    };

    [Header("References")]
    public DESIControllerInput input;
    public DESIDataLoader dataLoader;
    public Transform aim;
    public Transform marker;
    public DESIInfoPanel infoPanel;

    [Tooltip("While this menu is open, the trigger works the menu instead.")]
    public DESIViewMenu viewMenu;

    [Header("Picking")]
    [Tooltip("Largest angle (degrees) between the aim ray and a galaxy.")]
    public float maxAngleDegrees = 2f;

    [Tooltip("Marker size relative to the galaxy billboard.")]
    public float markerScale = 4f;

    public int SelectedIndex { get; private set; } = -1;

    private DESIGalaxyRenderer galaxyRenderer;

    private void Start()
    {
        if (marker != null)
            marker.gameObject.SetActive(false);

        if (dataLoader != null)
            galaxyRenderer = dataLoader.GetComponent<DESIGalaxyRenderer>();
    }

    private void Update()
    {
        if (input == null || input.Right == null || dataLoader == null || !dataLoader.IsLoaded)
            return;

        bool menuHasTrigger = viewMenu != null
            && (viewMenu.IsOpen || viewMenu.LastClickFrame == Time.frameCount);

        if (input.Right.TriggerPressedThisFrame && aim != null && !menuHasTrigger)
            SelectAlongRay(new Ray(aim.position, aim.forward));

        UpdateMarker();
    }

    /// <summary>Select the galaxy nearest a world-space ray; -1 if none.</summary>
    public int SelectAlongRay(Ray ray)
    {
        int index = DESIInteractionMath.PickNearestToRay(
            dataLoader.GalaxyPositions,
            dataLoader.transform.localToWorldMatrix,
            ray,
            maxAngleDegrees);

        if (index < 0)
        {
            infoPanel?.ShowMessage("No galaxy there.\nAim closer to one and pull the trigger.");
            return -1;
        }

        Select(index);
        return index;
    }

    public void Select(int index)
    {
        SelectedIndex = index;

        Vector4 galaxy = dataLoader.GalaxyPositions[index];
        Vector3 local = new Vector3(galaxy.x, galaxy.y, galaxy.z);

        bool inVolume = dataLoader.TrySampleVolume(local, out int webClass, out float density);

        infoPanel?.ShowMessage(DescribeGalaxy(
            dataLoader.GalaxyTargetIDs[index],
            galaxy.w,
            local.magnitude / dataLoader.Metadata.unitsPerMpc,
            index < dataLoader.Metadata.lssGalaxyCount,
            inVolume,
            webClass,
            density));
    }

    /// <summary>Info-panel text for one galaxy.</summary>
    public static string DescribeGalaxy(
        ulong targetId, float redshift, float distanceMpc, bool isLssSample,
        bool inVolume, int webClass, float relativeDensity)
    {
        string sample = isLssSample
            ? "DESI bright galaxy survey (cosmic-web sample)"
            : "DESI redshift catalog";

        string environment;

        if (!inVolume || webClass >= WebClassNames.Length)
            environment = "outside the cosmic-web map";
        else
            environment = $"{WebClassNames[webClass]}, density {relativeDensity:0.0}x mean";

        return
            $"<b>Galaxy {targetId}</b>\n" +
            $"Redshift z = {redshift:0.0000}\n" +
            $"Comoving distance {distanceMpc:N0} Mpc ({distanceMpc * 3.2616f / 1000f:0.00} billion light-years)\n" +
            $"Cosmic web: {environment}\n" +
            $"<size=18>{sample}</size>";
    }

    private void UpdateMarker()
    {
        if (marker == null)
            return;

        bool show = SelectedIndex >= 0;
        marker.gameObject.SetActive(show);

        if (!show)
            return;

        Vector4 galaxy = dataLoader.GalaxyPositions[SelectedIndex];
        marker.position = dataLoader.transform.TransformPoint(new Vector3(galaxy.x, galaxy.y, galaxy.z));

        float size = galaxyRenderer != null
            ? galaxyRenderer.galaxySize * Mathf.Sqrt(dataLoader.transform.lossyScale.x)
            : 0.025f;

        marker.localScale = Vector3.one * size * markerScale;
    }
}
