using System;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cosmic-web geometry from web.bin (structure/export/web.py): knots,
/// filament spines and the walls (sheets) around voids, all in dataset
/// local space. Also builds the meshes DESICosmicWebRenderer draws.
/// </summary>
public class DESICosmicWeb
{
    public const uint Magic = 0x57495344; // "DSIW" read as uint32
    public const uint Version = 1;
    private const int HeaderSize = 28;

    /// <summary>xyz: centre, w: radius.</summary>
    public Vector4[] Knots;
    public float[] KnotPeakDelta;

    /// <summary>xyz: point on a filament spine, w: filament radius.</summary>
    public Vector4[] FilamentVertices;
    public float[] FilamentDelta;

    /// <summary>Pairs of FilamentVertices indices.</summary>
    public int[] FilamentSegments;

    public Vector3[] SheetVertices;
    public Vector3[] SheetNormals;
    public int[] SheetTriangles;

    public int SegmentCount => FilamentSegments.Length / 2;

    public static DESICosmicWeb Parse(byte[] bytes)
    {
        if (bytes == null || bytes.Length < HeaderSize)
            throw new Exception("Cosmic web: file too small.");

        if (BitConverter.ToUInt32(bytes, 0) != Magic)
            throw new Exception("Cosmic web: invalid magic number.");

        uint version = BitConverter.ToUInt32(bytes, 4);

        if (version != Version)
            throw new Exception($"Cosmic web: version {version}, expected {Version}. Re-run the export pipeline.");

        int knots = checked((int)BitConverter.ToUInt32(bytes, 8));
        int vertices = checked((int)BitConverter.ToUInt32(bytes, 12));
        int segments = checked((int)BitConverter.ToUInt32(bytes, 16));
        int sheetVertices = checked((int)BitConverter.ToUInt32(bytes, 20));
        int triangles = checked((int)BitConverter.ToUInt32(bytes, 24));

        long expected = HeaderSize
            + 20L * knots + 20L * vertices + 8L * segments
            + 24L * sheetVertices + 12L * triangles;

        if (bytes.Length != expected)
            throw new Exception("Cosmic web: data size does not match the header.");

        int offset = HeaderSize;
        var web = new DESICosmicWeb();

        float[] knotData = ReadFloats(bytes, ref offset, knots * 5);
        web.Knots = new Vector4[knots];
        web.KnotPeakDelta = new float[knots];

        for (int i = 0; i < knots; i++)
        {
            int k = i * 5;
            web.Knots[i] = new Vector4(knotData[k], knotData[k + 1], knotData[k + 2], knotData[k + 3]);
            web.KnotPeakDelta[i] = knotData[k + 4];
        }

        float[] vertexData = ReadFloats(bytes, ref offset, vertices * 5);
        web.FilamentVertices = new Vector4[vertices];
        web.FilamentDelta = new float[vertices];

        for (int i = 0; i < vertices; i++)
        {
            int k = i * 5;
            web.FilamentVertices[i] = new Vector4(vertexData[k], vertexData[k + 1], vertexData[k + 2], vertexData[k + 3]);
            web.FilamentDelta[i] = vertexData[k + 4];
        }

        web.FilamentSegments = ReadIndices(bytes, ref offset, segments * 2, vertices);

        float[] sheetData = ReadFloats(bytes, ref offset, sheetVertices * 6);
        web.SheetVertices = new Vector3[sheetVertices];
        web.SheetNormals = new Vector3[sheetVertices];

        for (int i = 0; i < sheetVertices; i++)
        {
            int k = i * 6;
            web.SheetVertices[i] = new Vector3(sheetData[k], sheetData[k + 1], sheetData[k + 2]);
            web.SheetNormals[i] = new Vector3(sheetData[k + 3], sheetData[k + 4], sheetData[k + 5]);
        }

        web.SheetTriangles = ReadIndices(bytes, ref offset, triangles * 3, sheetVertices);

        return web;
    }

    private static float[] ReadFloats(byte[] bytes, ref int offset, int count)
    {
        float[] values = new float[count];
        Buffer.BlockCopy(bytes, offset, values, 0, count * 4);
        offset += count * 4;
        return values;
    }

    private static int[] ReadIndices(byte[] bytes, ref int offset, int count, int vertexCount)
    {
        int[] values = new int[count];
        Buffer.BlockCopy(bytes, offset, values, 0, count * 4);
        offset += count * 4;

        for (int i = 0; i < count; i++)
        {
            if ((uint)values[i] >= (uint)vertexCount)
                throw new Exception("Cosmic web: index out of range.");
        }

        return values;
    }

    /// <summary>
    /// One camera-facing quad per knot (DESI/WebKnots). Every vertex holds
    /// the knot centre; uv0 = corner (-1..1), uv1 = (radius, peak delta).
    /// </summary>
    public Mesh BuildKnotMesh()
    {
        int n = Knots.Length;
        var positions = new Vector3[n * 4];
        var corners = new Vector2[n * 4];
        var data = new Vector2[n * 4];
        var indices = new int[n * 6];

        Vector2[] quad = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };

        for (int i = 0; i < n; i++)
        {
            Vector3 centre = Knots[i];
            Vector2 attributes = new Vector2(Knots[i].w, KnotPeakDelta[i]);

            for (int c = 0; c < 4; c++)
            {
                positions[i * 4 + c] = centre;
                corners[i * 4 + c] = quad[c];
                data[i * 4 + c] = attributes;
            }

            AddQuad(indices, i * 6, i * 4);
        }

        return MakeMesh("DESI Knots", positions, indices, mesh =>
        {
            mesh.SetUVs(0, corners);
            mesh.SetUVs(1, data);
        });
    }

    /// <summary>
    /// Filament threads as ribbon strips (DESI/WebFilaments): two vertices
    /// per spine point, turned to face the camera around the local
    /// direction in the vertex shader. Neighbouring segments share
    /// vertices, so threads have no gaps at bends.
    /// Vertices hold the spine point as position; uv0.x = side (-1/1);
    /// uv1 = (tangent.xyz, radius); uv2 = (density contrast, 1 at a loose
    /// end of a thread, else 0) so the shader can fade the ends out.
    /// </summary>
    public Mesh BuildFilamentMesh()
    {
        int n = FilamentVertices.Length;
        var tangents = new Vector3[n];
        var degree = new int[n];

        for (int i = 0; i < SegmentCount; i++)
        {
            int a = FilamentSegments[2 * i];
            int b = FilamentSegments[2 * i + 1];
            degree[a]++;
            degree[b]++;
            Vector3 direction = (Vector3)FilamentVertices[b] - (Vector3)FilamentVertices[a];

            if (direction.sqrMagnitude > 1e-12f)
            {
                direction.Normalize();
                tangents[a] += direction;
                tangents[b] += direction;
            }
        }

        // Branches are stored as separate chains that meet at junctions
        // with their own copies of the junction point. Count connections
        // per position, so only true dead ends (not junctions) fade out.
        var connections = new System.Collections.Generic.Dictionary<Vector3, int>();

        for (int i = 0; i < n; i++)
        {
            if (degree[i] == 0)
                continue;

            Vector3 p = FilamentVertices[i];
            connections.TryGetValue(p, out int count);
            connections[p] = count + degree[i];
        }

        for (int i = 0; i < n; i++)
        {
            if (degree[i] == 1)
                degree[i] = connections[(Vector3)FilamentVertices[i]];
        }

        var positions = new Vector3[n * 2];
        var side = new Vector2[n * 2];
        var tangent = new Vector4[n * 2];
        var data = new Vector2[n * 2];

        for (int i = 0; i < n; i++)
        {
            Vector3 t = tangents[i].sqrMagnitude > 1e-12f ? tangents[i].normalized : Vector3.up;
            Vector4 packed = new Vector4(t.x, t.y, t.z, FilamentVertices[i].w);
            Vector2 attributes = new Vector2(FilamentDelta[i], degree[i] == 1 ? 1f : 0f);

            for (int s = 0; s < 2; s++)
            {
                positions[2 * i + s] = FilamentVertices[i];
                side[2 * i + s] = new Vector2(s == 0 ? -1f : 1f, 0f);
                tangent[2 * i + s] = packed;
                data[2 * i + s] = attributes;
            }
        }

        var indices = new int[SegmentCount * 6];

        for (int i = 0; i < SegmentCount; i++)
        {
            int a = FilamentSegments[2 * i];
            int b = FilamentSegments[2 * i + 1];

            indices[6 * i] = 2 * a;
            indices[6 * i + 1] = 2 * a + 1;
            indices[6 * i + 2] = 2 * b + 1;
            indices[6 * i + 3] = 2 * a;
            indices[6 * i + 4] = 2 * b + 1;
            indices[6 * i + 5] = 2 * b;
        }

        return MakeMesh("DESI Filaments", positions, indices, mesh =>
        {
            mesh.SetUVs(0, side);
            mesh.SetUVs(1, tangent);
            mesh.SetUVs(2, data);
        });
    }

    /// <summary>Wall surfaces (DESI/WebSheets).</summary>
    public Mesh BuildSheetMesh()
    {
        return MakeMesh("DESI Walls", SheetVertices, SheetTriangles, mesh => mesh.SetNormals(SheetNormals));
    }

    private static void AddQuad(int[] indices, int at, int first)
    {
        indices[at] = first;
        indices[at + 1] = first + 1;
        indices[at + 2] = first + 2;
        indices[at + 3] = first;
        indices[at + 4] = first + 2;
        indices[at + 5] = first + 3;
    }

    private static Mesh MakeMesh(string name, Vector3[] positions, int[] indices, Action<Mesh> attributes)
    {
        var mesh = new Mesh
        {
            name = name,
            indexFormat = positions.Length > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
        };

        mesh.SetVertices(positions);
        attributes(mesh);
        mesh.SetIndices(indices, MeshTopology.Triangles, 0, calculateBounds: true);

        // Billboards grow in the vertex shader; pad the bounds so culling
        // doesn't drop quads near the edge.
        Bounds bounds = mesh.bounds;
        bounds.Expand(0.5f);
        mesh.bounds = bounds;

        mesh.UploadMeshData(markNoLongerReadable: false);
        return mesh;
    }
}
