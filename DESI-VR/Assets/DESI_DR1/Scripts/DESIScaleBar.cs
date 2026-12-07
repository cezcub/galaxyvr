using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Distance scale at the bottom of your view.
///
///   |====|  200 Mpc
///   652 million light-years
///   Looking at: 1,240 Mpc away  ·  z = 0.310
///   You: at Earth  ·  1 m = 100 Mpc
///
/// The bar's length matches the labelled distance at the depth of the
/// galaxy you are looking at (the one nearest the centre of your view),
/// so it reads like a map scale for what is in front of you. With no
/// galaxy in view, it is the scale at arm's length (where the bar is).
/// The last line also gives the zoom: how much of the universe one real
/// metre spans (changes when you scale with both grips).
///
/// The panel floats below the centre of your view and follows your head
/// smoothly rather than rigidly (more comfortable in VR).
/// </summary>
public class DESIScaleBar : MonoBehaviour
{
    // Text sizes: 30 px = 2.7 cm and 24 px = 2.2 cm at 1 m, about 1.5 and
    // 1.2 degrees tall, which stays readable on Quest displays.
    private const float MetresPerPixel = 0.0009f;
    private const float Width = 540f;
    private const float Height = 170f;
    private const float BarLeft = 20f;
    private const float BarTop = 20f;
    private const float MaxBarPixels = 200f;

    /// <summary>Longest bar, in metres.</summary>
    public const float MaxBarMetres = MaxBarPixels * MetresPerPixel;

    [Header("References")]
    public Transform head;
    public DESIDataLoader dataLoader;

    [Header("Placement")]
    [Tooltip("Distance from the eyes, in metres (also the arm's-length scale reference).")]
    public float hudDistance = 1f;

    [Tooltip("Degrees below the centre of view.")]
    public float angleBelowCentre = 24f;

    [Tooltip("How quickly the panel catches up with head turns (1/s).")]
    public float followRate = 5f;

    [Header("Gaze")]
    [Tooltip("Galaxies within this angle of the centre of view count as 'looking at'.")]
    public float gazeAngleDegrees = 4f;

    [Tooltip("Galaxies checked per frame (spreads the search over frames).")]
    public int galaxiesPerFrame = 25000;

    [Tooltip("Starts visible; toggled from the views menu.")]
    public bool startVisible = true;

    public bool IsVisible => canvas != null && canvas.gameObject.activeSelf;

    /// <summary>The distance the bar represents, in Mpc (0 until data loads).</summary>
    public float ScaleMpc { get; private set; }

    /// <summary>The bar's drawn length in metres.</summary>
    public float BarMetres { get; private set; }

    /// <summary>Index of the galaxy being looked at, or -1.</summary>
    public int LookingAtIndex => scanner.HasCompletedPass ? scanner.Result : -1;

    public string CurrentText => scaleText.text + "\n" + detailText.text;

    private readonly DESIGazeScanner scanner = new DESIGazeScanner();

    private RectTransform canvas;
    private RectTransform bar;
    private RectTransform leftTick;
    private RectTransform rightTick;
    private Text scaleText;
    private Text detailText;

    private float smoothedTargetDistance;
    private bool placed;

    private void Awake()
    {
        Build();
        canvas.gameObject.SetActive(startVisible);
    }

    public void SetVisible(bool visible)
    {
        canvas.gameObject.SetActive(visible);
        placed = false;
    }

    private void LateUpdate()
    {
        if (!IsVisible || head == null)
            return;

        FollowHead();

        if (dataLoader == null || !dataLoader.IsLoaded)
        {
            scaleText.text = "Loading the DESI data…";
            detailText.text = string.Empty;
            SetBarPixels(0f);
            return;
        }

        Refresh();
    }

    /// <summary>Recompute the scale and text now (also used by tests).</summary>
    public void Refresh()
    {
        Transform dataset = dataLoader.transform;
        DESIUnityMetadata metadata = dataLoader.Metadata;

        // World metres per Mpc at the current zoom.
        float metresPerMpc = metadata.unitsPerMpc * dataset.lossyScale.x;

        Ray gaze = new Ray(head.position, head.forward);
        scanner.Step(dataLoader.GalaxyPositions, dataset.localToWorldMatrix, gaze, gazeAngleDegrees, galaxiesPerFrame);

        int target = LookingAtIndex;
        float targetDistance = hudDistance;
        Vector3 targetWorld = Vector3.zero;

        if (target >= 0)
        {
            Vector4 g = dataLoader.GalaxyPositions[target];
            targetWorld = dataset.TransformPoint(new Vector3(g.x, g.y, g.z));
            targetDistance = Mathf.Max(hudDistance * 0.1f, Vector3.Distance(head.position, targetWorld));
        }

        // Smooth in log space so the label doesn't flicker between targets.
        smoothedTargetDistance = smoothedTargetDistance <= 0f
            ? targetDistance
            : Mathf.Exp(Mathf.Lerp(Mathf.Log(smoothedTargetDistance), Mathf.Log(targetDistance),
                1f - Mathf.Exp(-6f * Time.unscaledDeltaTime)));

        float maxBarMetres = MaxBarMetres;

        ScaleMpc = DESIHudMath.ScaleBar(
            metresPerMpc, hudDistance, smoothedTargetDistance, maxBarMetres, out float barMetres);
        BarMetres = barMetres;

        SetBarPixels(barMetres / MetresPerPixel);

        scaleText.text = $"<b>{DESIHudMath.FormatMpc(ScaleMpc)}</b>";

        string looking;

        if (target >= 0)
        {
            Vector4 g = dataLoader.GalaxyPositions[target];
            float awayMpc = Vector3.Distance(head.position, targetWorld) / metresPerMpc;
            looking = $"Looking at: {DESIHudMath.FormatMpc(awayMpc)} away  ·  z = {g.w:0.000}";
        }
        else
        {
            looking = "Looking at: empty space (scale at 1 m)";
        }

        float fromEarthMpc = dataset.InverseTransformPoint(head.position).magnitude / metadata.unitsPerMpc;

        string you = fromEarthMpc < 1f
            ? "You: at Earth"
            : $"You: {DESIHudMath.FormatMpc(fromEarthMpc)} from Earth";

        // Zoom: how much of the universe one real metre spans.
        string zoom = $"1 m = {DESIHudMath.FormatMpc(1f / metresPerMpc)}";

        detailText.text = DESIHudMath.FormatLightYears(ScaleMpc) + "\n" + looking + "\n" + you + "  ·  " + zoom;
    }

    private void FollowHead()
    {
        Vector3 direction = Quaternion.AngleAxis(angleBelowCentre, head.right) * head.forward;
        Vector3 targetPosition = head.position + direction * hudDistance;
        Quaternion targetRotation = Quaternion.LookRotation(targetPosition - head.position, head.up);

        if (!placed)
        {
            canvas.SetPositionAndRotation(targetPosition, targetRotation);
            placed = true;
            return;
        }

        float t = 1f - Mathf.Exp(-followRate * Time.unscaledDeltaTime);

        canvas.SetPositionAndRotation(
            Vector3.Lerp(canvas.position, targetPosition, t),
            Quaternion.Slerp(canvas.rotation, targetRotation, t));

        // Keep the distance exact so the bar's scale stays correct.
        Vector3 offset = canvas.position - head.position;

        if (offset.sqrMagnitude > 1e-6f)
            canvas.position = head.position + offset.normalized * hudDistance;
    }

    private void SetBarPixels(float pixels)
    {
        bar.sizeDelta = new Vector2(pixels, bar.sizeDelta.y);
        rightTick.anchoredPosition = new Vector2(BarLeft + pixels - 3f, rightTick.anchoredPosition.y);
        leftTick.gameObject.SetActive(pixels > 0f);
        rightTick.gameObject.SetActive(pixels > 0f);
    }

    private void Build()
    {
        canvas = DESIUI.CreateCanvas(transform, "Scale Bar", new Vector2(Width, Height), MetresPerPixel);
        DESIUI.AddImage(canvas, DESIUI.PanelColor);

        Color barColor = new Color(0.92f, 0.95f, 1f, 1f);

        bar = DESIUI.CreateRect(canvas, "Bar", new Vector2(BarLeft, BarTop + 8f), new Vector2(MaxBarPixels, 6f));
        DESIUI.AddImage(bar, barColor);

        leftTick = DESIUI.CreateRect(canvas, "Left Tick", new Vector2(BarLeft, BarTop), new Vector2(3f, 22f));
        DESIUI.AddImage(leftTick, barColor);

        rightTick = DESIUI.CreateRect(canvas, "Right Tick", new Vector2(BarLeft + MaxBarPixels - 3f, BarTop), new Vector2(3f, 22f));
        DESIUI.AddImage(rightTick, barColor);

        float textLeft = BarLeft + MaxBarPixels + 18f;

        scaleText = DESIUI.AddText(
            DESIUI.CreateRect(canvas, "Scale", new Vector2(textLeft, BarTop - 8f), new Vector2(Width - textLeft - 16f, 40f)),
            30, TextAnchor.MiddleLeft, DESIUI.TextColor);

        detailText = DESIUI.AddText(
            DESIUI.CreateRect(canvas, "Detail", new Vector2(BarLeft, BarTop + 44f), new Vector2(Width - 2f * BarLeft, 100f)),
            24, TextAnchor.UpperLeft, DESIUI.DimTextColor);

        scaleText.text = string.Empty;
        detailText.text = string.Empty;
    }
}
