using UnityEngine;

/// <summary>
/// View modes, cycled with A (right controller).
/// </summary>
public class DESIVisualizationController : MonoBehaviour
{
    public enum ViewMode
    {
        CosmicWebAndGalaxies = 0,
        DensityAndGalaxies = 1,
        GalaxiesOnly = 2,
        CosmicWebOnly = 3,
    }

    [Header("Renderers")]
    public DESIGalaxyRenderer galaxyRenderer;
    public DESIVolumeRenderer volumeRenderer;

    [Header("Input (optional)")]
    public DESIControllerInput input;
    public DESIInfoPanel infoPanel;

    [Header("Initial view")]
    public ViewMode initialMode = ViewMode.CosmicWebAndGalaxies;

    public ViewMode CurrentMode { get; private set; }

    private void Start()
    {
        SetMode(initialMode, announce: false);
    }

    private void Update()
    {
        if (input != null && input.Right != null && input.Right.PrimaryPressedThisFrame)
            NextMode();
    }

    public void NextMode()
    {
        int count = System.Enum.GetValues(typeof(ViewMode)).Length;
        SetMode((ViewMode)(((int)CurrentMode + 1) % count), announce: true);
    }

    public void SetMode(ViewMode mode, bool announce = true)
    {
        CurrentMode = mode;

        bool galaxies = mode != ViewMode.CosmicWebOnly;
        bool volume = mode != ViewMode.GalaxiesOnly;

        if (galaxyRenderer != null)
            galaxyRenderer.SetVisible(galaxies);

        if (volumeRenderer != null)
        {
            volumeRenderer.SetVisible(volume);
            volumeRenderer.SetMode(mode == ViewMode.DensityAndGalaxies
                ? DESIVolumeRenderer.VisualizationMode.Density
                : DESIVolumeRenderer.VisualizationMode.Tweb);
        }

        if (announce && infoPanel != null)
            infoPanel.ShowMessage("<b>View</b>\n" + Describe(mode) + "\n\n<size=18>A: next view</size>");
    }

    public static string Describe(ViewMode mode)
    {
        switch (mode)
        {
            case ViewMode.CosmicWebAndGalaxies:
                return "Cosmic web + galaxies\nblue: sheets  cyan: filaments  orange: knots";
            case ViewMode.DensityAndGalaxies:
                return "Galaxy density + galaxies\nbrighter = denser";
            case ViewMode.GalaxiesOnly:
                return "Galaxies only\ncolour = redshift (blue near, red far)";
            default:
                return "Cosmic web only";
        }
    }
}
