using UnityEngine;

/// <summary>
/// Tunnelling vignette while flying or smooth turning: narrows the field
/// of view in proportion to stick motion, which reduces VR motion
/// sickness. Sits on a small sphere parented to the head camera and is
/// disabled entirely when there is no motion.
/// </summary>
[RequireComponent(typeof(MeshRenderer))]
public class DESIComfortVignette : MonoBehaviour
{
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");

    public DESIVRNavigation navigation;

    [Tooltip("Turn the vignette off entirely.")]
    public bool vignetteEnabled = true;

    [Range(0f, 1f)]
    public float maxIntensity = 0.7f;

    [Tooltip("How fast the vignette closes and opens (per second).")]
    public float fadeSpeed = 4f;

    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock properties;
    private float intensity;

    private void Awake()
    {
        meshRenderer = GetComponent<MeshRenderer>();
        properties = new MaterialPropertyBlock();
        meshRenderer.enabled = false;
    }

    private void LateUpdate()
    {
        float target = vignetteEnabled && navigation != null
            ? navigation.ComfortMotion * maxIntensity
            : 0f;

        intensity = Mathf.MoveTowards(intensity, target, fadeSpeed * Time.deltaTime);

        bool visible = intensity > 0.001f;
        meshRenderer.enabled = visible;

        if (visible)
        {
            properties.SetFloat(IntensityId, intensity);
            meshRenderer.SetPropertyBlock(properties);
        }
    }
}
