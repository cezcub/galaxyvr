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
/// Pure helpers for the view menu and the scale readout (unit tested).
/// </summary>
public static class DESIHudMath
{
    /// <summary>Millions of light-years per megaparsec.</summary>
    public const float MillionLightYearsPerMpc = 3.2616f;

    /// <summary>
    /// Where a world-space ray meets the z = 0 plane of a rectangle (a UI
    /// panel or button), in the rectangle's local units. False if the ray
    /// is parallel to it, points away from it, or misses
    /// <paramref name="rect"/>.
    /// </summary>
    public static bool RayHitsRect(
        Ray ray, Matrix4x4 worldToLocal, Matrix4x4 localToWorld, Rect rect,
        out Vector2 localPoint, out float worldDistance)
    {
        localPoint = default;
        worldDistance = 0f;

        Vector3 origin = worldToLocal.MultiplyPoint3x4(ray.origin);
        Vector3 direction = worldToLocal.MultiplyVector(ray.direction);

        if (Mathf.Abs(direction.z) < 1e-8f)
            return false;

        float t = -origin.z / direction.z;

        if (t <= 0f)
            return false;

        Vector3 hit = origin + t * direction;
        localPoint = new Vector2(hit.x, hit.y);

        if (!rect.Contains(localPoint))
            return false;

        worldDistance = Vector3.Distance(ray.origin, localToWorld.MultiplyPoint3x4(hit));
        return true;
    }

    /// <summary>
    /// Largest "nice" length (1, 2 or 5 times a power of ten) that is at
    /// most <paramref name="maxValue"/>. Returns 0 for non-positive input.
    /// </summary>
    public static float NiceLength(float maxValue)
    {
        if (!(maxValue > 0f) || float.IsInfinity(maxValue))
            return 0f;

        float power = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(maxValue)));
        float mantissa = maxValue / power;

        // Guard against rounding just below an exact power of ten.
        if (mantissa >= 9.9999f)
            return 10f * power;

        float nice = mantissa >= 5f ? 5f : mantissa >= 2f ? 2f : 1f;
        return nice * power;
    }

    /// <summary>
    /// Scale bar: a bar drawn up to <paramref name="maxBarMetres"/> long at
    /// <paramref name="hudDistanceMetres"/> from the eye covers the same
    /// angle as a length at <paramref name="targetDistanceMetres"/>. Returns
    /// that length as a nice number of Mpc, and the bar length to draw.
    /// </summary>
    public static float ScaleBar(
        float metresPerMpc, float hudDistanceMetres, float targetDistanceMetres,
        float maxBarMetres, out float barMetres)
    {
        barMetres = 0f;

        if (metresPerMpc <= 0f || hudDistanceMetres <= 0f || targetDistanceMetres <= 0f)
            return 0f;

        float maxMpc = maxBarMetres * (targetDistanceMetres / hudDistanceMetres) / metresPerMpc;
        float niceMpc = NiceLength(maxMpc);

        barMetres = maxBarMetres * niceMpc / maxMpc;
        return niceMpc;
    }

    /// <summary>"152 Mpc", "1,520 Mpc", "0.5 Mpc".</summary>
    public static string FormatMpc(float mpc)
    {
        if (mpc >= 10f)
            return $"{mpc:N0} Mpc";

        return mpc >= 1f ? $"{mpc:0.#} Mpc" : $"{mpc:0.###} Mpc";
    }

    /// <summary>"490 million light-years", "5.0 billion light-years".</summary>
    public static string FormatLightYears(float mpc)
    {
        float millions = mpc * MillionLightYearsPerMpc;

        if (millions >= 1000f)
            return $"{millions / 1000f:0.0} billion light-years";

        if (millions >= 10f)
            return $"{millions:N0} million light-years";

        return $"{millions:0.##} million light-years";
    }
}

/// <summary>
/// Finds the point nearest in angle to a ray, spread over several frames
/// (a fixed number of points per call) so large catalogs don't cause a
/// frame spike. <see cref="Result"/> updates after each full pass.
/// </summary>
public class DESIGazeScanner
{
    public int Result { get; private set; } = -1;
    public bool HasCompletedPass { get; private set; }

    private int cursor;
    private int best = -1;
    private float bestTan = float.MaxValue;

    /// <summary>Scan up to <paramref name="budget"/> more points.</summary>
    public void Step(Vector4[] localPoints, Matrix4x4 localToWorld, Ray ray, float maxAngleDegrees, int budget)
    {
        if (localPoints == null || localPoints.Length == 0)
        {
            Result = -1;
            return;
        }

        Vector3 direction = ray.direction.normalized;
        float maxTan = Mathf.Tan(maxAngleDegrees * Mathf.Deg2Rad);
        int end = Mathf.Min(localPoints.Length, cursor + Mathf.Max(1, budget));

        for (int i = cursor; i < end; i++)
        {
            Vector4 p = localPoints[i];
            Vector3 offset = localToWorld.MultiplyPoint3x4(new Vector3(p.x, p.y, p.z)) - ray.origin;
            float along = Vector3.Dot(offset, direction);

            if (along <= 0f)
                continue;

            float tan = (offset - along * direction).magnitude / along;

            if (tan <= maxTan && tan < bestTan)
            {
                best = i;
                bestTan = tan;
            }
        }

        cursor = end;

        if (cursor >= localPoints.Length)
        {
            Result = best;
            HasCompletedPass = true;
            cursor = 0;
            best = -1;
            bestTan = float.MaxValue;
        }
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
