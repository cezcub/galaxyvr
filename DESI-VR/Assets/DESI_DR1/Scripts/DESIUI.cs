using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Small builders for the world-space UGUI panels (view menu, scale bar).
/// They use the built-in font, so no TextMeshPro resources are needed, and
/// an overlay material so galaxies and the volume never hide the panels.
/// </summary>
public static class DESIUI
{
    public static readonly Color PanelColor = new Color(0.02f, 0.03f, 0.08f, 1f);
    public static readonly Color TextColor = new Color(0.92f, 0.95f, 1f, 1f);
    public static readonly Color DimTextColor = new Color(0.65f, 0.72f, 0.85f, 1f);
    public static readonly Color AccentColor = new Color(0.3f, 0.75f, 1f, 1f);

    private static Material overlayMaterial;
    private static Font font;

    public static Font Font =>
        font != null ? font : font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

    /// <summary>UI material that draws on top of the scene (no depth test).</summary>
    public static Material OverlayMaterial
    {
        get
        {
            if (overlayMaterial == null)
            {
                overlayMaterial = new Material(Canvas.GetDefaultCanvasMaterial())
                {
                    name = "DESI UI Overlay",
                };
                overlayMaterial.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                // After the galaxies and volume (Transparent, 3000), before the
                // comfort vignette (Overlay, 4000).
                overlayMaterial.renderQueue = 3500;
            }

            return overlayMaterial;
        }
    }

    /// <summary>
    /// World-space canvas: <paramref name="sizePixels"/> canvas units, each
    /// <paramref name="metresPerPixel"/> metres. Higher
    /// <paramref name="sortingOrder"/> draws on top.
    /// </summary>
    public static RectTransform CreateCanvas(
        Transform parent, string name, Vector2 sizePixels, float metresPerPixel, int sortingOrder = 100)
    {
        GameObject canvasObject = new GameObject(name, typeof(RectTransform));
        canvasObject.transform.SetParent(parent, false);

        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = sortingOrder;

        RectTransform rect = (RectTransform)canvasObject.transform;
        rect.sizeDelta = sizePixels;
        rect.localScale = Vector3.one * metresPerPixel;

        return rect;
    }

    /// <summary>Child rectangle anchored to the parent's top-left corner.</summary>
    public static RectTransform CreateRect(Transform parent, string name, Vector2 topLeft, Vector2 size)
    {
        GameObject child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);

        RectTransform rect = (RectTransform)child.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(topLeft.x, -topLeft.y);
        rect.sizeDelta = size;

        return rect;
    }

    /// <summary>Rectangle filling its parent, inset by <paramref name="padding"/>.</summary>
    public static RectTransform Fill(RectTransform rect, float padding = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(padding, padding);
        rect.offsetMax = new Vector2(-padding, -padding);
        return rect;
    }

    public static Image AddImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.material = OverlayMaterial;
        image.raycastTarget = false;
        return image;
    }

    public static Text AddText(RectTransform rect, int fontSize, TextAnchor alignment, Color color)
    {
        Text text = rect.gameObject.AddComponent<Text>();
        text.font = Font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.supportRichText = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.material = OverlayMaterial;
        text.raycastTarget = false;
        return text;
    }
}
