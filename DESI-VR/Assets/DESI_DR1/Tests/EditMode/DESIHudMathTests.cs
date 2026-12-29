using NUnit.Framework;
using UnityEngine;

public class DESIHudMathTests
{
    [TestCase(7.3f, 5f)]
    [TestCase(19.9f, 10f)]
    [TestCase(0.034f, 0.02f)]
    [TestCase(1f, 1f)]
    [TestCase(100f, 100f)]
    [TestCase(250f, 200f)]
    [TestCase(4999f, 2000f)]
    public void NiceLengthIsOneTwoOrFiveTimesAPowerOfTen(float max, float expected)
    {
        Assert.That(DESIHudMath.NiceLength(max), Is.EqualTo(expected).Within(expected * 1e-4f));
    }

    [Test]
    public void NiceLengthRejectsNonPositive()
    {
        Assert.AreEqual(0f, DESIHudMath.NiceLength(0f));
        Assert.AreEqual(0f, DESIHudMath.NiceLength(-3f));
        Assert.AreEqual(0f, DESIHudMath.NiceLength(float.NaN));
    }

    [Test]
    public void ScaleBarAtArmsLength()
    {
        // 1 m = 100 Mpc; a 0.156 m bar at 1 m covers 15.6 Mpc -> 10 Mpc.
        float mpc = DESIHudMath.ScaleBar(0.01f, 1f, 1f, 0.156f, out float bar);

        Assert.That(mpc, Is.EqualTo(10f).Within(1e-3f));
        Assert.That(bar, Is.EqualTo(0.1f).Within(1e-4f));
    }

    [Test]
    public void ScaleBarGrowsWithTargetDistance()
    {
        // Ten times farther: the same angle spans ten times the distance.
        float mpc = DESIHudMath.ScaleBar(0.01f, 1f, 10f, 0.156f, out float bar);

        Assert.That(mpc, Is.EqualTo(100f).Within(1e-2f));
        Assert.That(bar, Is.EqualTo(0.1f).Within(1e-4f));
    }

    [Test]
    public void ScaleBarShrinksWhenZoomedIn()
    {
        // Ten times zoomed in (1 m = 10 Mpc), same depth: a tenth of the distance.
        float mpc = DESIHudMath.ScaleBar(0.1f, 1f, 1f, 0.156f, out _);

        Assert.That(mpc, Is.EqualTo(1f).Within(1e-4f));
    }

    [Test]
    public void ScaleBarStaysBetweenFortyAndOneHundredPercentOfMax()
    {
        for (float target = 0.3f; target < 300f; target *= 1.37f)
        {
            DESIHudMath.ScaleBar(0.01f, 1f, target, 0.156f, out float bar);
            Assert.That(bar, Is.InRange(0.156f * 0.399f, 0.156f * 1.0001f), $"target {target}");
        }
    }

    [Test]
    public void RayHitsRectInItsLocalUnits()
    {
        // A 1 x 1 rect, scaled to 0.5 m and placed 2 m ahead, facing the ray.
        Matrix4x4 localToWorld = Matrix4x4.TRS(new Vector3(0, 0, 2), Quaternion.identity, Vector3.one * 0.5f);
        Rect rect = new Rect(-0.5f, -0.5f, 1f, 1f);

        Assert.IsTrue(DESIHudMath.RayHitsRect(
            new Ray(Vector3.zero, Vector3.forward), localToWorld.inverse, localToWorld, rect,
            out Vector2 local, out float distance));
        Assert.That(local.magnitude, Is.LessThan(1e-5f));
        Assert.That(distance, Is.EqualTo(2f).Within(1e-5f));

        // 0.2 m to the side is 0.4 local units: inside. 0.3 m is 0.6: outside.
        Assert.IsTrue(DESIHudMath.RayHitsRect(
            new Ray(new Vector3(0.2f, 0, 0), Vector3.forward), localToWorld.inverse, localToWorld, rect, out local, out _));
        Assert.That(local.x, Is.EqualTo(0.4f).Within(1e-5f));
        Assert.IsFalse(DESIHudMath.RayHitsRect(
            new Ray(new Vector3(0.3f, 0, 0), Vector3.forward), localToWorld.inverse, localToWorld, rect, out _, out _));

        // Pointing away, or parallel: no hit.
        Assert.IsFalse(DESIHudMath.RayHitsRect(
            new Ray(Vector3.zero, Vector3.back), localToWorld.inverse, localToWorld, rect, out _, out _));
        Assert.IsFalse(DESIHudMath.RayHitsRect(
            new Ray(Vector3.zero, Vector3.right), localToWorld.inverse, localToWorld, rect, out _, out _));
    }

    [Test]
    public void LightYearFormatting()
    {
        StringAssert.Contains("million light-years", DESIHudMath.FormatLightYears(200f));
        StringAssert.StartsWith("652", DESIHudMath.FormatLightYears(200f));
        StringAssert.Contains("billion light-years", DESIHudMath.FormatLightYears(1500f));
        StringAssert.EndsWith("Mpc", DESIHudMath.FormatMpc(0.5f));
    }

    [Test]
    public void GazeScannerMatchesFullSearchAfterOnePass()
    {
        Vector4[] points =
        {
            new Vector4(0, 0, -5, 0),     // behind
            new Vector4(1, 0, 10, 0),     // 5.7 degrees off
            new Vector4(0.2f, 0, 10, 0),  // 1.1 degrees off: best
            new Vector4(0, 0.5f, 5, 0),   // 5.7 degrees off
            new Vector4(3, 0, 3, 0),      // 45 degrees off
        };

        Ray ray = new Ray(Vector3.zero, Vector3.forward);
        var scanner = new DESIGazeScanner();

        scanner.Step(points, Matrix4x4.identity, ray, 4f, 2);
        Assert.IsFalse(scanner.HasCompletedPass);
        scanner.Step(points, Matrix4x4.identity, ray, 4f, 2);
        scanner.Step(points, Matrix4x4.identity, ray, 4f, 2);

        Assert.IsTrue(scanner.HasCompletedPass);
        Assert.AreEqual(2, scanner.Result);
        Assert.AreEqual(DESIInteractionMath.PickNearestToRay(points, Matrix4x4.identity, ray, 4f), scanner.Result);

        // Nothing within 0.5 degrees: -1 after the next pass.
        for (int i = 0; i < 3; i++)
            scanner.Step(points, Matrix4x4.identity, ray, 0.5f, 2);

        Assert.AreEqual(-1, scanner.Result);
    }
}
