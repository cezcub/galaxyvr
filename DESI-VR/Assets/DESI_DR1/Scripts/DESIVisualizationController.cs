using UnityEngine;

/// <summary>
/// View modes: which of the galaxies and the volume are shown, and what
/// the volume shows. Chosen from the views menu (DESIViewMenu, A).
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
    public DESICosmicWebRenderer webRenderer;

    [Header("Feedback (optional)")]
    public DESIInfoPanel infoPanel;

    [Header("Initial view")]
    public ViewMode initialMode = ViewMode.CosmicWebAndGalaxies;

    public ViewMode CurrentMode { get; private set; }

    private void Start()
    {
        SetMode(initialMode, announce: false);
    }

    public void NextMode()
    {
        int count = System.Enum.GetValues(typeof(ViewMode)).Length;
        SetMode((ViewMode)(((int)CurrentMode + 1) % count));
    }

    public void SetMode(ViewMode mode, bool announce = true)
    {
        CurrentMode = mode;

        bool galaxies = mode != ViewMode.CosmicWebOnly;
        bool web = mode == ViewMode.CosmicWebAndGalaxies || mode == ViewMode.CosmicWebOnly;
        bool density = mode == ViewMode.DensityAndGalaxies;

        if (galaxyRenderer != null)
            galaxyRenderer.SetVisible(galaxies);

        if (webRenderer != null)
            webRenderer.SetVisible(web);

        // The volume renderer now only shows the smooth density field; the
        // cosmic web is drawn as geometry (DESICosmicWebRenderer).
        if (volumeRenderer != null)
        {
            volumeRenderer.SetMode(DESIVolumeRenderer.VisualizationMode.Density);
            volumeRenderer.SetVisible(density);
        }

        if (announce && infoPanel != null)
            infoPanel.ShowMessage("<b>View</b>\n" + Describe(mode) + "\n\n<size=18>A: views menu</size>");
    }

    public static string Title(ViewMode mode)
    {
        switch (mode)
        {
            case ViewMode.CosmicWebAndGalaxies: return "Cosmic web + galaxies";
            case ViewMode.DensityAndGalaxies: return "Galaxy density + galaxies";
            case ViewMode.GalaxiesOnly: return "Galaxies only";
            default: return "Cosmic web only";
        }
    }

    /// <summary>Colour key for a view (UGUI rich text).</summary>
    public static string Legend(ViewMode mode)
    {
        switch (mode)
        {
            case ViewMode.CosmicWebAndGalaxies: return WebLegend + "   galaxies: redshift";
            case ViewMode.DensityAndGalaxies: return "brighter = more galaxies than average";
            case ViewMode.GalaxiesOnly: return RedshiftLegend;
            default: return WebLegend + "   voids: empty";
        }
    }

    public const string WebLegend =
        "<color=#FFE9C0>knots</color>   <color=#FFA842>filaments</color>   <color=#9C8CFF>walls</color>";

    public const string RedshiftLegend =
        "colour = redshift: <color=#6B6BFF>near</color> to <color=#73FFB3>z 0.2</color> " +
        "to <color=#FFEB59>z 0.5</color> to <color=#FF384D>far</color>";

    public static string Describe(ViewMode mode) => Title(mode) + "\n" + Legend(mode);
}
