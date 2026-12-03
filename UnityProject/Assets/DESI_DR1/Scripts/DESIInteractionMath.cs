using UnityEngine;

/// <summary>
/// Pure functions behind VR interaction, kept free of input and scene
/// state so they can be unit tested (Tests/EditMode).
/// </summary>
public static class DESIInteractionMath
{
    public struct Pose3
    {
        public Vector3 position;
        public Quaternion rotation;
        public float scale;

        public Pose3(Vector3 position, Quaternion rotation, float scale)
        {
            this.position = position;
            this.rotation = rotation;
            this.scale = scale;
        }
    }

    /// <summary>
    /// One-handed grab: the dataset follows the hand's translation.
    /// Rotation is not applied (one-handed world rotation is a common
    /// cause of motion sickness).
    /// </summary>
    public static Pose3 OneHandGrab(Pose3 dataset, Vector3 handBefore, Vector3 handAfter)
    {
        dataset.position += handAfter - handBefore;
        return dataset;
    }

    /// <summary>
    /// Two-handed grab: scale by the change in hand separation and yaw by
    /// the change in the horizontal direction between the hands, about the
    /// midpoint of the hands. Yaw only, so the north celestial pole stays
    /// up. Scale is clamped to [minScale, maxScale].
    /// </summary>
    public static Pose3 TwoHandGrab(
        Pose3 dataset,
        Vector3 leftBefore, Vector3 rightBefore,
        Vector3 leftAfter, Vector3 rightAfter,
        float minScale, float maxScale)
    {
        Vector3 spanBefore = rightBefore - leftBefore;
        Vector3 spanAfter = rightAfter - leftAfter;

        float distanceBefore = spanBefore.magnitude;
        float distanceAfter = spanAfter.magnitude;

        float newScale = dataset.scale;

        if (distanceBefore > 1e-4f && distanceAfter > 1e-4f)
            newScale = Mathf.Clamp(dataset.scale * distanceAfter / distanceBefore, minScale, maxScale);

        float ratio = newScale / dataset.scale;

        Vector3 flatBefore = Vector3.ProjectOnPlane(spanBefore, Vector3.up);
        Vector3 flatAfter = Vector3.ProjectOnPlane(spanAfter, Vector3.up);

        float yaw = 0f;

        if (flatBefore.sqrMagnitude > 1e-8f && flatAfter.sqrMagnitude > 1e-8f)
            yaw = Vector3.SignedAngle(flatBefore, flatAfter, Vector3.up);

        Quaternion turn = Quaternion.AngleAxis(yaw, Vector3.up);

        Vector3 pivotBefore = (leftBefore + rightBefore) * 0.5f;
        Vector3 pivotAfter = (leftAfter + rightAfter) * 0.5f;

        return new Pose3(
            pivotAfter + turn * (dataset.position - pivotBefore) * ratio,
            turn * dataset.rotation,
            newScale);
    }

    /// <summary>
    /// Snap turn with hysteresis: one step when the stick passes
    /// <paramref name="pressThreshold"/>, re-armed only after it returns
    /// below <paramref name="releaseThreshold"/>. Returns degrees to turn.
    /// </summary>
    public static float SnapTurn(
        float stickX, ref bool armed, float stepDegrees,
        float pressThreshold = 0.7f, float releaseThreshold = 0.3f)
    {
        float magnitude = Mathf.Abs(stickX);

        if (armed && magnitude >= pressThreshold)
        {
            armed = false;
            return Mathf.Sign(stickX) * stepDegrees;
        }

        if (!armed && magnitude <= releaseThreshold)
            armed = true;

        return 0f;
    }

    /// <summary>
    /// Index of the point (xyz of <paramref name="localPoints"/>, mapped by
    /// <paramref name="localToWorld"/>) closest in angle to the ray, within
    /// <paramref name="maxAngleDegrees"/> and in front of the ray origin.
    /// Returns -1 if none qualifies.
    /// </summary>
    public static int PickNearestToRay(
        Vector4[] localPoints, Matrix4x4 localToWorld, Ray ray,
        float maxAngleDegrees, float minDistance = 0f)
    {
        if (localPoints == null)
            return -1;

        Vector3 direction = ray.direction.normalized;
        float maxTan = Mathf.Tan(maxAngleDegrees * Mathf.Deg2Rad);

        int best = -1;
        float bestTan = float.MaxValue;
        float bestDistance = float.MaxValue;

        for (int i = 0; i < localPoints.Length; i++)
        {
            Vector4 p = localPoints[i];
            Vector3 world = localToWorld.MultiplyPoint3x4(new Vector3(p.x, p.y, p.z));
            Vector3 offset = world - ray.origin;

            float along = Vector3.Dot(offset, direction);

            if (along <= minDistance)
                continue;

            float across = (offset - along * direction).magnitude;
            float tan = across / along;

            if (tan > maxTan)
                continue;

            if (tan < bestTan - 1e-6f || (Mathf.Abs(tan - bestTan) <= 1e-6f && along < bestDistance))
            {
                best = i;
                bestTan = tan;
                bestDistance = along;
            }
        }

        return best;
    }
}

/// <summary>
/// Adjusts the volume's ray-march step count to hold the headset frame
/// rate: steps drop quickly when frames run long and recover slowly when
/// there is headroom.
/// </summary>
public class DESIRayStepGovernor
{
    public int MinSteps { get; }
    public int MaxSteps { get; }
    public int Steps { get; private set; }

    private readonly float smoothing;
    private float averageFrameTime;
    private float headroomTime;

    public DESIRayStepGovernor(int minSteps, int maxSteps, int startSteps, float smoothing = 0.1f)
    {
        MinSteps = minSteps;
        MaxSteps = maxSteps;
        Steps = Mathf.Clamp(startSteps, minSteps, maxSteps);
        this.smoothing = smoothing;
    }

    /// <summary>Feed one frame; returns the step count to use.</summary>
    public int Update(float frameTime, float targetFrameTime)
    {
        averageFrameTime = averageFrameTime <= 0f
            ? frameTime
            : Mathf.Lerp(averageFrameTime, frameTime, smoothing);

        if (averageFrameTime > targetFrameTime * 1.05f)
        {
            Steps = Mathf.Max(MinSteps, Steps - 8);
            averageFrameTime = targetFrameTime; // let the change take effect
            headroomTime = 0f;
        }
        else if (averageFrameTime < targetFrameTime * 0.85f)
        {
            headroomTime += frameTime;

            if (headroomTime > 2f)
            {
                Steps = Mathf.Min(MaxSteps, Steps + 4);
                headroomTime = 0f;
            }
        }
        else
        {
            headroomTime = 0f;
        }

        return Steps;
    }
}
