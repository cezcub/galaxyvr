using NUnit.Framework;
using UnityEngine;
using Pose3 = DESIInteractionMath.Pose3;

public class DESIInteractionMathTests
{
    private const float Tolerance = 1e-4f;

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.That(Vector3.Distance(expected, actual), Is.LessThan(Tolerance),
            $"expected {expected}, got {actual}");
    }

    [Test]
    public void OneHandGrabFollowsHandTranslation()
    {
        Pose3 start = new Pose3(new Vector3(1, 2, 3), Quaternion.identity, 2f);

        Pose3 moved = DESIInteractionMath.OneHandGrab(
            start, new Vector3(0, 1, 0), new Vector3(0.5f, 1.2f, -0.1f));

        AssertClose(new Vector3(1.5f, 2.2f, 2.9f), moved.position);
        Assert.AreEqual(start.rotation, moved.rotation);
        Assert.AreEqual(start.scale, moved.scale);
    }

    [Test]
    public void SpreadingHandsScalesAboutTheirMidpoint()
    {
        // Dataset origin sits exactly at the hands' midpoint.
        Vector3 mid = new Vector3(0, 1.2f, 0.4f);
        Pose3 start = new Pose3(mid, Quaternion.identity, 1f);

        Vector3 l0 = mid + Vector3.left * 0.1f, r0 = mid + Vector3.right * 0.1f;
        Vector3 l1 = mid + Vector3.left * 0.3f, r1 = mid + Vector3.right * 0.3f;

        Pose3 result = DESIInteractionMath.TwoHandGrab(start, l0, r0, l1, r1, 0.01f, 100f);

        Assert.That(result.scale, Is.EqualTo(3f).Within(Tolerance));
        AssertClose(mid, result.position);

        // A point off the pivot moves away from it by the same ratio.
        Pose3 offset = new Pose3(mid + Vector3.forward, Quaternion.identity, 1f);
        Pose3 offsetResult = DESIInteractionMath.TwoHandGrab(offset, l0, r0, l1, r1, 0.01f, 100f);
        AssertClose(mid + Vector3.forward * 3f, offsetResult.position);
    }

    [Test]
    public void TwistingHandsYawsOnlyAndKeepsPoleUp()
    {
        Pose3 start = new Pose3(new Vector3(0, 0, 2), Quaternion.identity, 1f);

        // Hands rotate 90 degrees about +Y around the origin, and one rises:
        // the vertical change must not tilt the dataset.
        Vector3 l0 = new Vector3(-0.2f, 1, 0), r0 = new Vector3(0.2f, 1, 0);
        Vector3 l1 = new Vector3(0, 1, 0.2f), r1 = new Vector3(0, 1.3f, -0.2f);

        Pose3 result = DESIInteractionMath.TwoHandGrab(start, l0, r0, l1, r1, 0.01f, 100f);

        Vector3 up = result.rotation * Vector3.up;
        AssertClose(Vector3.up, up);

        float yaw = Vector3.SignedAngle(Vector3.forward, result.rotation * Vector3.forward, Vector3.up);
        Assert.That(yaw, Is.EqualTo(90f).Within(0.01f));
    }

    [Test]
    public void ScaleIsClamped()
    {
        Pose3 start = new Pose3(Vector3.zero, Quaternion.identity, 1f);

        Pose3 result = DESIInteractionMath.TwoHandGrab(
            start,
            new Vector3(-0.01f, 0, 0), new Vector3(0.01f, 0, 0),
            new Vector3(-10f, 0, 0), new Vector3(10f, 0, 0),
            0.1f, 20f);

        Assert.That(result.scale, Is.EqualTo(20f).Within(Tolerance));
    }

    [Test]
    public void SnapTurnStepsOncePerFlickWithHysteresis()
    {
        bool armed = true;

        Assert.AreEqual(0f, DESIInteractionMath.SnapTurn(0.5f, ref armed, 30f));
        Assert.AreEqual(30f, DESIInteractionMath.SnapTurn(0.9f, ref armed, 30f));
        Assert.AreEqual(0f, DESIInteractionMath.SnapTurn(1.0f, ref armed, 30f), "held stick must not repeat");
        Assert.AreEqual(0f, DESIInteractionMath.SnapTurn(0.5f, ref armed, 30f), "not yet below release");
        Assert.AreEqual(0f, DESIInteractionMath.SnapTurn(0.1f, ref armed, 30f));
        Assert.AreEqual(-30f, DESIInteractionMath.SnapTurn(-0.8f, ref armed, 30f));
    }

    [Test]
    public void PickChoosesSmallestAngleInFront()
    {
        Vector4[] points =
        {
            new Vector4(0, 0, -5, 0),     // behind the ray
            new Vector4(0.5f, 0, 5, 0),   // ~5.7 degrees off
            new Vector4(0.05f, 0, 5, 0),  // ~0.6 degrees off
            new Vector4(0.1f, 0, 2, 0),   // ~2.9 degrees off
        };

        Ray ray = new Ray(Vector3.zero, Vector3.forward);

        Assert.AreEqual(2, DESIInteractionMath.PickNearestToRay(points, Matrix4x4.identity, ray, 10f));
        Assert.AreEqual(-1, DESIInteractionMath.PickNearestToRay(points, Matrix4x4.identity, ray, 0.1f));
    }

    [Test]
    public void PickRespectsDatasetTransform()
    {
        Vector4[] points = { new Vector4(1, 0, 0, 0) };

        // Dataset scaled x2 and moved 1 m forward: the point is at (2, 0, 1).
        Matrix4x4 transform = Matrix4x4.TRS(new Vector3(0, 0, 1), Quaternion.identity, Vector3.one * 2f);

        Ray toPoint = new Ray(Vector3.zero, new Vector3(2, 0, 1));
        Ray away = new Ray(Vector3.zero, Vector3.forward);

        Assert.AreEqual(0, DESIInteractionMath.PickNearestToRay(points, transform, toPoint, 1f));
        Assert.AreEqual(-1, DESIInteractionMath.PickNearestToRay(points, transform, away, 1f));
    }

    [Test]
    public void GovernorDropsStepsWhenSlowAndRecoversWithHeadroom()
    {
        var governor = new DESIRayStepGovernor(24, 96, 64);
        float target = 1f / 72f;

        for (int i = 0; i < 30; i++)
            governor.Update(target * 1.5f, target);

        Assert.Less(governor.Steps, 64);
        Assert.GreaterOrEqual(governor.Steps, 24);

        int lowered = governor.Steps;

        // ~3 s of fast frames.
        for (int i = 0; i < 300; i++)
            governor.Update(target * 0.5f, target);

        Assert.Greater(governor.Steps, lowered);
        Assert.LessOrEqual(governor.Steps, 96);
    }
}
