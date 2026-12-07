using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Views menu. A (right controller) opens it in front of you; point the
/// right controller at an item and pull the trigger to choose it. The
/// current view is highlighted. A again (or Close) hides it.
///
/// While the menu is open the trigger works the menu, not galaxy
/// selection. The menu builds its own UI at start-up.
/// </summary>
public class DESIViewMenu : MonoBehaviour
{
    public class Item
    {
        public string Name;
        public RectTransform Rect;
        public Image Background;
        public Image Accent;
        public Text Label;
        public Action OnClick;
        public Func<bool> IsSelected;
        public Func<string> LabelText;
    }

    private const float MetresPerPixel = 0.0008f;
    private const float Width = 560f;
    private const float Padding = 20f;
    private const float ViewItemHeight = 92f;
    private const float SmallItemHeight = 56f;
    private const float Gap = 10f;

    private static readonly Color ItemColor = new Color(0.08f, 0.11f, 0.2f, 1f);
    private static readonly Color HoverColor = new Color(0.16f, 0.27f, 0.48f, 1f);
    private static readonly Color SelectedColor = new Color(0.1f, 0.2f, 0.36f, 1f);

    [Header("References")]
    public DESIControllerInput input;
    public DESIVisualizationController views;
    public DESIScaleBar scaleBar;
    public DESICosmicWebRenderer webRenderer;

    [Tooltip("Head (camera); the menu opens in front of it.")]
    public Transform head;

    [Tooltip("Right controller aim pose; its ray points at menu items.")]
    public Transform aim;

    [Tooltip("Aim beam, shortened to end on the menu while pointing at it.")]
    public LineRenderer aimBeam;

    [Header("Placement")]
    [Tooltip("Distance in front of the head, in metres.")]
    public float distance = 0.7f;

    [Tooltip("How far below eye level the menu's centre sits, in metres.")]
    public float dropBelowEyes = 0.08f;

    public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;
    public IReadOnlyList<Item> Items => items;
    public Item HoveredItem { get; private set; }

    /// <summary>Frame on which the menu last used a trigger pull.</summary>
    public int LastClickFrame { get; private set; } = -1;

    private readonly List<Item> items = new List<Item>();
    private RectTransform canvas;
    private float defaultBeamLength = 3f;

    private void Awake()
    {
        Build();
        canvas.gameObject.SetActive(false);

        if (aimBeam != null && aimBeam.positionCount > 1)
            defaultBeamLength = aimBeam.GetPosition(1).z;
    }

    private void Update()
    {
        if (input != null && input.Right != null && input.Right.PrimaryPressedThisFrame)
        {
            if (IsOpen)
                Close();
            else
                Open();
        }

        if (!IsOpen)
            return;

        float beamLength = defaultBeamLength;

        HoveredItem = aim != null ? ItemAlongRay(new Ray(aim.position, aim.forward), out beamLength) : null;

        if (HoveredItem == null)
            beamLength = defaultBeamLength;

        if (aimBeam != null)
            aimBeam.SetPosition(1, Vector3.forward * beamLength / Mathf.Max(1e-6f, aim.lossyScale.z));

        if (HoveredItem != null && input != null && input.Right != null && input.Right.TriggerPressedThisFrame)
            Click(HoveredItem);

        RefreshVisuals();
    }

    /// <summary>Open the menu facing the head, at a comfortable distance.</summary>
    public void Open()
    {
        if (head != null)
        {
            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);

            if (forward.sqrMagnitude < 1e-4f)
                forward = Vector3.ProjectOnPlane(head.up, Vector3.up);

            forward = forward.sqrMagnitude < 1e-4f ? Vector3.forward : forward.normalized;

            Vector3 position = head.position + forward * distance + Vector3.down * dropBelowEyes;

            canvas.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, Vector3.up));
        }

        canvas.gameObject.SetActive(true);
        RefreshVisuals();
    }

    public void Close()
    {
        canvas.gameObject.SetActive(false);
        HoveredItem = null;

        if (aimBeam != null)
            aimBeam.SetPosition(1, Vector3.forward * defaultBeamLength / Mathf.Max(1e-6f, aim != null ? aim.lossyScale.z : 1f));
    }

    /// <summary>The menu item a world-space ray points at, or null.</summary>
    public Item ItemAlongRay(Ray ray, out float distanceToItem)
    {
        distanceToItem = 0f;

        if (!IsOpen)
            return null;

        foreach (Item item in items)
        {
            if (DESIHudMath.RayHitsRect(
                    ray, item.Rect.worldToLocalMatrix, item.Rect.localToWorldMatrix,
                    item.Rect.rect, out _, out distanceToItem))
                return item;
        }

        return null;
    }

    public Item FindItem(string name) => items.Find(item => item.Name == name);

    public void Click(Item item)
    {
        LastClickFrame = Time.frameCount;
        item.OnClick?.Invoke();
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        foreach (Item item in items)
        {
            bool selected = item.IsSelected != null && item.IsSelected();

            item.Background.color = item == HoveredItem ? HoverColor : selected ? SelectedColor : ItemColor;
            item.Accent.enabled = selected;

            if (item.LabelText != null)
                item.Label.text = item.LabelText();
        }
    }

    private void Build()
    {
        float y = Padding;

        // Height: title, four views, web layers row, divider, two small items.
        float height = Padding + 74f
            + 4f * (ViewItemHeight + Gap)
            + 30f + SmallItemHeight + Gap
            + 14f
            + 2f * (SmallItemHeight + Gap)
            + Padding - Gap;

        // Above the scale bar (sorting order 100).
        canvas = DESIUI.CreateCanvas(transform, "Views Menu", new Vector2(Width, height), MetresPerPixel, sortingOrder: 110);
        DESIUI.AddImage(canvas, DESIUI.PanelColor);

        Text title = DESIUI.AddText(
            DESIUI.CreateRect(canvas, "Title", new Vector2(Padding, y), new Vector2(Width - 2f * Padding, 40f)),
            30, TextAnchor.UpperLeft, DESIUI.TextColor);
        title.text = "<b>Views</b>";

        Text hint = DESIUI.AddText(
            DESIUI.CreateRect(canvas, "Hint", new Vector2(Padding, y + 40f), new Vector2(Width - 2f * Padding, 30f)),
            18, TextAnchor.UpperLeft, DESIUI.DimTextColor);
        hint.text = "Point with the right controller and pull the trigger.  A: close";

        y += 74f;

        foreach (DESIVisualizationController.ViewMode mode in
                 (DESIVisualizationController.ViewMode[])Enum.GetValues(typeof(DESIVisualizationController.ViewMode)))
        {
            DESIVisualizationController.ViewMode captured = mode;

            AddItem(
                "View: " + mode, y, ViewItemHeight,
                () => DESIVisualizationController.Title(captured) + "\n<size=18>" +
                      DESIVisualizationController.Legend(captured) + "</size>",
                () => views?.SetMode(captured, announce: false),
                () => views != null && views.CurrentMode == captured);

            y += ViewItemHeight + Gap;
        }

        // Cosmic-web layers: three toggles side by side.
        Text layersTitle = DESIUI.AddText(
            DESIUI.CreateRect(canvas, "Layers Title", new Vector2(Padding, y), new Vector2(Width - 2f * Padding, 28f)),
            18, TextAnchor.LowerLeft, DESIUI.DimTextColor);
        layersTitle.text = "Cosmic-web layers";
        y += 30f;

        float third = (Width - 2f * Padding - 2f * Gap) / 3f;

        AddLayerToggle("Knots", "<color=#FFE9C0>Knots</color>", 0, y, third,
            () => webRenderer != null && webRenderer.showKnots,
            on => webRenderer.SetLayers(on, webRenderer.showFilaments, webRenderer.showWalls));
        AddLayerToggle("Filaments", "<color=#FFA842>Filaments</color>", 1, y, third,
            () => webRenderer != null && webRenderer.showFilaments,
            on => webRenderer.SetLayers(webRenderer.showKnots, on, webRenderer.showWalls));
        AddLayerToggle("Walls", "<color=#9C8CFF>Walls</color>", 2, y, third,
            () => webRenderer != null && webRenderer.showWalls,
            on => webRenderer.SetLayers(webRenderer.showKnots, webRenderer.showFilaments, on));

        y += SmallItemHeight + Gap;

        RectTransform divider = DESIUI.CreateRect(canvas, "Divider", new Vector2(Padding, y), new Vector2(Width - 2f * Padding, 2f));
        DESIUI.AddImage(divider, new Color(1f, 1f, 1f, 0.15f));
        y += 14f;

        AddItem(
            "Scale bar", y, SmallItemHeight,
            () => "Distance scale: " + (scaleBar != null && scaleBar.IsVisible ? "<b>on</b>" : "<b>off</b>"),
            () => scaleBar?.SetVisible(!scaleBar.IsVisible),
            () => scaleBar != null && scaleBar.IsVisible);

        y += SmallItemHeight + Gap;

        AddItem("Close", y, SmallItemHeight, () => "Close", Close, null);
    }

    private void AddLayerToggle(string name, string label, int column, float y, float width, Func<bool> isOn, Action<bool> set)
    {
        AddItem(
            "Layer: " + name, y, SmallItemHeight,
            () => label + (isOn() ? "  <b>on</b>" : "  off"),
            () => { if (webRenderer != null) set(!isOn()); },
            isOn,
            Padding + column * (width + Gap), width);
    }

    private void AddItem(
        string name, float y, float itemHeight, Func<string> label, Action onClick, Func<bool> isSelected,
        float x = Padding, float width = Width - 2f * Padding)
    {
        RectTransform rect = DESIUI.CreateRect(
            canvas, name, new Vector2(x, y), new Vector2(width, itemHeight));

        Image background = DESIUI.AddImage(rect, ItemColor);

        Image accent = DESIUI.AddImage(
            DESIUI.CreateRect(rect, "Selected", Vector2.zero, new Vector2(6f, itemHeight)),
            DESIUI.AccentColor);

        RectTransform labelRect = DESIUI.Fill(DESIUI.CreateRect(rect, "Label", Vector2.zero, Vector2.zero));
        labelRect.offsetMin = new Vector2(22f, 6f);
        labelRect.offsetMax = new Vector2(-12f, -6f);

        Text text = DESIUI.AddText(labelRect, 24, TextAnchor.MiddleLeft, DESIUI.TextColor);
        text.text = label();

        items.Add(new Item
        {
            Name = name,
            Rect = rect,
            Background = background,
            Accent = accent,
            Label = text,
            OnClick = onClick,
            IsSelected = isSelected,
            LabelText = label,
        });
    }
}
