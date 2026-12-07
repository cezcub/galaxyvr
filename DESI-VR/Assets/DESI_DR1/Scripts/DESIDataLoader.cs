using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Loads every exported DESI product from StreamingAssets/DESI_DR1:
/// the scene description (Metadata/spatial_metadata.json), the T-web
/// and density volumes, and the galaxy sample.
///
/// Loading is asynchronous so it works on Quest, where StreamingAssets
/// are packed inside the APK. Renderers wait for <see cref="Loaded"/>.
/// </summary>
public class DESIDataLoader : MonoBehaviour
{
    private const string MetadataFile = "spatial_metadata.json";

    private const int VolumeHeaderSize = 20;

    private const uint TwebMagic = 0x54454257;
    private const uint TwebVersion = 3;

    /// <summary>T-web classes: 0 void, 1 sheet, 2 filament, 3 knot, 4 outside survey.</summary>
    public const byte OutsideSurveyClass = 4;

    private const uint DensityMagic = 0x44534944;
    private const uint DensityVersion = 4;

    private const uint GalaxyMagic = 0x47495344; // "DSIG" read as uint32
    private const uint GalaxyVersion = 3;
    private const int GalaxyHeaderSize = 12;
    private const int GalaxyRecordSize = 24;

    [Header("Textures")]
    public FilterMode densityFilter = FilterMode.Bilinear;

    public DESIUnityMetadata Metadata { get; private set; }

    public Texture3D TwebTexture { get; private set; }
    public Texture3D DensityTexture { get; private set; }

    /// <summary>Local position (xyz) and redshift (w) per galaxy.</summary>
    public Vector4[] GalaxyPositions { get; private set; }
    public ulong[] GalaxyTargetIDs { get; private set; }

    /// <summary>Knots, filament spines and walls (web.bin).</summary>
    public DESICosmicWeb CosmicWeb { get; private set; }

    /// <summary>Extent of all galaxies, in dataset local space.</summary>
    public Bounds GalaxyLocalBounds { get; private set; }

    // CPU copies of the volume files (header included) for point lookups.
    private byte[] twebBytes;
    private byte[] densityBytes;

    public bool IsLoaded { get; private set; }
    public bool HasFailed { get; private set; }

    public event Action Loaded;

    private void Start()
    {
        StartCoroutine(LoadAll());
    }

    private IEnumerator LoadAll()
    {
        string error = null;
        byte[] bytes = null;

        Action<byte[]> keep = b => bytes = b;
        Action<string> fail = e => error = e;

        // Scene description.
        yield return DESIStreamingAssets.ReadBytes(
            DESIStreamingAssets.GetPath("Metadata", MetadataFile), keep, fail);

        if (!Run(error, () => Metadata = DESISpatialMetadata.Parse(
                System.Text.Encoding.UTF8.GetString(bytes)).unity))
            yield break;

        // T-web classification.
        yield return DESIStreamingAssets.ReadBytes(
            DESIStreamingAssets.GetPath(Metadata.twebFile), keep, fail);

        if (!Run(error, () => { TwebTexture = BuildTwebTexture(bytes); twebBytes = bytes; }))
            yield break;

        // Density.
        yield return DESIStreamingAssets.ReadBytes(
            DESIStreamingAssets.GetPath(Metadata.densityFile), keep, fail);

        if (!Run(error, () => { DensityTexture = BuildDensityTexture(bytes); densityBytes = bytes; }))
            yield break;

        // Galaxies.
        yield return DESIStreamingAssets.ReadBytes(
            DESIStreamingAssets.GetPath(Metadata.galaxyFile), keep, fail);

        if (!Run(error, () => ParseGalaxies(bytes)))
            yield break;

        // Cosmic-web geometry.
        yield return DESIStreamingAssets.ReadBytes(
            DESIStreamingAssets.GetPath(Metadata.webFile), keep, fail);

        if (!Run(error, () => CosmicWeb = DESICosmicWeb.Parse(bytes)))
            yield break;

        IsLoaded = true;

        Debug.Log(
            $"DESI data loaded: {Metadata.gridResolution}^3 volumes, " +
            $"{GalaxyPositions.Length:N0} galaxies, {CosmicWeb.Knots.Length:N0} knots, " +
            $"{CosmicWeb.SegmentCount:N0} filament segments, " +
            $"{CosmicWeb.SheetTriangles.Length / 3:N0} wall triangles."
        );

        Loaded?.Invoke();
    }

    private bool Run(string readError, Action step)
    {
        if (readError != null)
        {
            Fail(readError);
            return false;
        }

        try
        {
            step();
            return true;
        }
        catch (Exception e)
        {
            Fail(e.Message);
            return false;
        }
    }

    private void Fail(string message)
    {
        HasFailed = true;
        Debug.LogError("DESI data loading failed: " + message);
    }

    private void ValidateVolumeHeader(
        byte[] bytes, uint magic, uint version, int bytesPerVoxel, string name)
    {
        if (bytes.Length < VolumeHeaderSize)
            throw new Exception($"{name}: file too small.");

        if (BitConverter.ToUInt32(bytes, 0) != magic)
            throw new Exception($"{name}: invalid magic number.");

        uint fileVersion = BitConverter.ToUInt32(bytes, 4);

        if (fileVersion != version)
            throw new Exception(
                $"{name}: version {fileVersion}, expected {version}. " +
                "Re-run the export pipeline.");

        int n = Metadata.gridResolution;

        for (int i = 0; i < 3; i++)
        {
            if (BitConverter.ToUInt32(bytes, 8 + 4 * i) != n)
                throw new Exception($"{name}: dimensions do not match metadata.");
        }

        long expected = VolumeHeaderSize + (long)n * n * n * bytesPerVoxel;

        if (bytes.Length != expected)
            throw new Exception($"{name}: data size incorrect.");
    }

    private Texture3D BuildTwebTexture(byte[] bytes)
    {
        ValidateVolumeHeader(bytes, TwebMagic, TwebVersion, 1, "T-web");

        for (int i = VolumeHeaderSize; i < bytes.Length; i++)
        {
            if (bytes[i] > OutsideSurveyClass)
                throw new Exception(
                    $"T-web: invalid classification at voxel {i - VolumeHeaderSize}.");
        }

        int n = Metadata.gridResolution;

        Texture3D texture = new Texture3D(n, n, n, TextureFormat.R8, false)
        {
            name = "DESI_Tweb_Volume",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };

        texture.SetPixelData(bytes, 0, VolumeHeaderSize);
        texture.Apply(false, true);

        return texture;
    }

    private Texture3D BuildDensityTexture(byte[] bytes)
    {
        ValidateVolumeHeader(bytes, DensityMagic, DensityVersion, 1, "Density");

        if (Metadata.densityLogMax <= 0f)
            throw new Exception("Density: missing densityLogMax in metadata.");

        int n = Metadata.gridResolution;

        // Log-encoded bytes (decoded in Volume.shader); R8 filters everywhere.
        Texture3D texture = new Texture3D(n, n, n, TextureFormat.R8, false)
        {
            name = "DESI_Density_Volume",
            filterMode = densityFilter,
            wrapMode = TextureWrapMode.Clamp,
        };

        texture.SetPixelData(bytes, 0, VolumeHeaderSize);
        texture.Apply(false, true);

        return texture;
    }

    private void ParseGalaxies(byte[] bytes)
    {
        if (bytes.Length < GalaxyHeaderSize)
            throw new Exception("Galaxies: file too small.");

        if (BitConverter.ToUInt32(bytes, 0) != GalaxyMagic)
            throw new Exception("Galaxies: invalid magic number.");

        uint fileVersion = BitConverter.ToUInt32(bytes, 4);

        if (fileVersion != GalaxyVersion)
            throw new Exception(
                $"Galaxies: version {fileVersion}, expected {GalaxyVersion}. " +
                "Re-run the export pipeline.");

        int count = checked((int)BitConverter.ToUInt32(bytes, 8));

        if (bytes.Length != GalaxyHeaderSize + (long)count * GalaxyRecordSize)
            throw new Exception("Galaxies: data size incorrect.");

        Vector4[] positions = new Vector4[count];
        ulong[] targetIDs = new ulong[count];

        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;

        for (int i = 0; i < count; i++)
        {
            int offset = GalaxyHeaderSize + i * GalaxyRecordSize;

            Vector3 position = new Vector3(
                BitConverter.ToSingle(bytes, offset),
                BitConverter.ToSingle(bytes, offset + 4),
                BitConverter.ToSingle(bytes, offset + 8)
            );

            positions[i] = new Vector4(
                position.x,
                position.y,
                position.z,
                BitConverter.ToSingle(bytes, offset + 12)
            );

            targetIDs[i] = BitConverter.ToUInt64(bytes, offset + 16);

            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }

        GalaxyPositions = positions;
        GalaxyTargetIDs = targetIDs;

        Bounds bounds = new Bounds();

        if (count > 0)
            bounds.SetMinMax(min, max);

        GalaxyLocalBounds = bounds;
    }

    /// <summary>
    /// T-web class (0 void, 1 sheet, 2 filament, 3 knot, 4 outside survey)
    /// and relative density 1 + delta at a point in dataset local space.
    /// False if the point lies outside the cosmic-web volume.
    /// </summary>
    public bool TrySampleVolume(Vector3 localPosition, out int twebClass, out float relativeDensity)
    {
        twebClass = OutsideSurveyClass;
        relativeDensity = 0f;

        if (!IsLoaded || twebBytes == null || densityBytes == null)
            return false;

        int n = Metadata.gridResolution;

        Vector3 uvw = new Vector3(
            (localPosition.x - Metadata.volumeCenter.x) / Metadata.volumeSize.x + 0.5f,
            (localPosition.y - Metadata.volumeCenter.y) / Metadata.volumeSize.y + 0.5f,
            (localPosition.z - Metadata.volumeCenter.z) / Metadata.volumeSize.z + 0.5f);

        int u = Mathf.FloorToInt(uvw.x * n);
        int v = Mathf.FloorToInt(uvw.y * n);
        int w = Mathf.FloorToInt(uvw.z * n);

        if (u < 0 || v < 0 || w < 0 || u >= n || v >= n || w >= n)
            return false;

        // Texture order: u fastest, then v, then w (see export/unity.py).
        long index = VolumeHeaderSize + u + (long)n * (v + (long)n * w);

        twebClass = twebBytes[index];
        relativeDensity = Mathf.Exp(densityBytes[index] / 255f * Metadata.densityLogMax) - 1f;

        return true;
    }

    private void OnDestroy()
    {
        if (TwebTexture != null)
            Destroy(TwebTexture);

        if (DensityTexture != null)
            Destroy(DensityTexture);
    }
}
