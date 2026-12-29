using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Quest performance:
///   - foveated rendering (lower resolution in the periphery), which
///     mostly helps the full-screen volume ray-march;
///   - a governor that lowers the volume's ray-march steps when frames
///     run over the headset's frame budget, and restores them when
///     there is headroom.
/// Both only act while an XR display is running (not in the editor
/// without a headset).
/// </summary>
public class DESIPerformance : MonoBehaviour
{
    public DESIVolumeRenderer volumeRenderer;

    [Header("Foveated rendering")]
    public bool foveatedRendering = true;

    [Range(0f, 1f)]
    [Tooltip("0 off, 1 strongest. Quest maps this to its discrete levels.")]
    public float foveationLevel = 1f;

    [Header("Adaptive ray-march steps")]
    public bool adaptiveRaySteps = true;
    public int minRaySteps = 24;
    public int maxRaySteps = 96;

    public int CurrentRaySteps => governor?.Steps ?? 0;

    private readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
    private XRDisplaySubsystem display;
    private DESIRayStepGovernor governor;
    private bool foveationApplied;

    private void Start()
    {
        int start = volumeRenderer != null ? volumeRenderer.raySteps : 64;
        governor = new DESIRayStepGovernor(minRaySteps, maxRaySteps, start);
    }

    private void Update()
    {
        if (display == null || !display.running)
        {
            display = FindRunningDisplay();
            foveationApplied = false;

            if (display == null)
                return;
        }

        if (!foveationApplied)
        {
            display.foveatedRenderingLevel = foveatedRendering ? foveationLevel : 0f;
            display.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed;
            foveationApplied = true;
        }

        if (!adaptiveRaySteps || volumeRenderer == null)
            return;

        float refreshRate = display.TryGetDisplayRefreshRate(out float rate) && rate > 1f ? rate : 72f;

        int before = governor.Steps;
        int steps = governor.Update(Time.unscaledDeltaTime, 1f / refreshRate);

        if (steps != before)
            volumeRenderer.SetRaySteps(steps);
    }

    private XRDisplaySubsystem FindRunningDisplay()
    {
        SubsystemManager.GetSubsystems(displays);

        foreach (XRDisplaySubsystem candidate in displays)
        {
            if (candidate.running)
                return candidate;
        }

        return null;
    }
}
