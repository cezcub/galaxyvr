using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public class DESICosmicWebTests
{
    /// <summary>web.bin with one knot, a 3-point filament and one wall triangle.</summary>
    private static byte[] SampleFile(uint magic = DESICosmicWeb.Magic, int extraBytes = 0, uint badIndex = 0)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);

        writer.Write(magic);
        writer.Write(DESICosmicWeb.Version);
        writer.Write(1u); writer.Write(3u); writer.Write(2u); writer.Write(3u); writer.Write(1u);

        // Knot: xyz, radius, peak delta.
        foreach (float v in new[] { 1f, 2f, 3f, 0.05f, 12f }) writer.Write(v);

        // Filament vertices: xyz, radius, delta.
        for (int i = 0; i < 3; i++)
            foreach (float v in new[] { i * 0.1f, 0f, 0f, 0.02f * (i + 1), i }) writer.Write(v);

        writer.Write(0u); writer.Write(1u);
        writer.Write(1u); writer.Write(badIndex > 0 ? badIndex : 2u);

        // Wall vertices: xyz, normal.
        foreach (Vector3 p in new[] { Vector3.zero, Vector3.right, Vector3.up })
        {
            writer.Write(p.x); writer.Write(p.y); writer.Write(p.z);
            writer.Write(0f); writer.Write(0f); writer.Write(1f);
        }

        writer.Write(0u); writer.Write(1u); writer.Write(2u);

        for (int i = 0; i < extraBytes; i++) writer.Write((byte)0);

        return stream.ToArray();
    }

    [Test]
    public void ParsesEveryBlock()
    {
        DESICosmicWeb web = DESICosmicWeb.Parse(SampleFile());

        Assert.AreEqual(1, web.Knots.Length);
        Assert.AreEqual(new Vector4(1, 2, 3, 0.05f), web.Knots[0]);
        Assert.AreEqual(12f, web.KnotPeakDelta[0]);

        Assert.AreEqual(3, web.FilamentVertices.Length);
        Assert.AreEqual(2, web.SegmentCount);
        CollectionAssert.AreEqual(new[] { 0, 1, 1, 2 }, web.FilamentSegments);
        Assert.AreEqual(2f, web.FilamentDelta[2]);

        Assert.AreEqual(3, web.SheetVertices.Length);
        Assert.AreEqual(Vector3.forward, web.SheetNormals[1]);
        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, web.SheetTriangles);
    }

    [Test]
    public void RejectsBadFiles()
    {
        Assert.Throws<Exception>(() => DESICosmicWeb.Parse(SampleFile(magic: 1234)));
        Assert.Throws<Exception>(() => DESICosmicWeb.Parse(SampleFile(extraBytes: 4)));
        Assert.Throws<Exception>(() => DESICosmicWeb.Parse(SampleFile(badIndex: 7)));
        Assert.Throws<Exception>(() => DESICosmicWeb.Parse(new byte[10]));
    }

    [Test]
    public void BuildsMeshesForEachLayer()
    {
        DESICosmicWeb web = DESICosmicWeb.Parse(SampleFile());

        Mesh knots = web.BuildKnotMesh();
        Assert.AreEqual(4, knots.vertexCount, "one quad per knot");
        Assert.AreEqual(6, knots.GetIndices(0).Length);
        Assert.That(knots.vertices, Has.All.EqualTo(new Vector3(1, 2, 3)), "billboard corners start at the centre");

        Mesh filaments = web.BuildFilamentMesh();
        Assert.AreEqual(6, filaments.vertexCount, "two vertices per spine point");
        Assert.AreEqual(12, filaments.GetIndices(0).Length, "one quad per segment");
        // Segment 1-2 joins the strip vertices of points 1 and 2 (shared, no gaps).
        CollectionAssert.AreEqual(new[] { 2, 3, 5, 2, 5, 4 }, filaments.GetIndices(0).Skip(6).ToArray());

        var tangent = new System.Collections.Generic.List<Vector4>();
        filaments.GetUVs(1, tangent);
        // The spine runs along +x; each vertex carries its point's radius.
        Assert.That(Vector3.Distance(Vector3.right, (Vector3)tangent[2]), Is.LessThan(1e-5f));
        Assert.That(tangent[2].w, Is.EqualTo(0.04f).Within(1e-6f));
        Assert.That(tangent[5].w, Is.EqualTo(0.06f).Within(1e-6f));

        var data = new System.Collections.Generic.List<Vector2>();
        filaments.GetUVs(2, data);
        // Points 0 and 2 are loose ends of the thread; point 1 is not.
        CollectionAssert.AreEqual(new[] { 1f, 1f, 0f, 0f, 1f, 1f }, data.Select(d => d.y).ToArray());

        Mesh walls = web.BuildSheetMesh();
        Assert.AreEqual(3, walls.vertexCount);
        Assert.AreEqual(Vector3.forward, walls.normals[0]);

        // Padded bounds keep billboards near the edge from being culled.
        Assert.That(knots.bounds.extents.x, Is.GreaterThanOrEqualTo(0.25f));

        UnityEngine.Object.DestroyImmediate(knots);
        UnityEngine.Object.DestroyImmediate(filaments);
        UnityEngine.Object.DestroyImmediate(walls);
    }

    [Test]
    public void LargeMeshesUse32BitIndices()
    {
        var web = new DESICosmicWeb
        {
            Knots = new Vector4[20000],
            KnotPeakDelta = new float[20000],
        };

        Mesh knots = web.BuildKnotMesh();
        Assert.AreEqual(IndexFormat.UInt32, knots.indexFormat);
        Assert.AreEqual(80000, knots.vertexCount);
        UnityEngine.Object.DestroyImmediate(knots);
    }

    [Test]
    public void OnlyTrueDeadEndsFade()
    {
        // Two branches stored as separate chains, meeting at x = 1 with
        // their own copies of the junction point.
        var web = new DESICosmicWeb
        {
            FilamentVertices = new[]
            {
                new Vector4(0, 0, 0, 0.1f), new Vector4(1, 0, 0, 0.1f),
                new Vector4(1, 0, 0, 0.1f), new Vector4(2, 0, 0, 0.1f),
            },
            FilamentDelta = new float[4],
            FilamentSegments = new[] { 0, 1, 2, 3 },
        };

        Mesh mesh = web.BuildFilamentMesh();
        var data = new System.Collections.Generic.List<Vector2>();
        mesh.GetUVs(2, data);

        CollectionAssert.AreEqual(new[] { 1f, 1f, 0f, 0f, 0f, 0f, 1f, 1f }, data.Select(d => d.y).ToArray());
        UnityEngine.Object.DestroyImmediate(mesh);
    }
}
