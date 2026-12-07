using System;
using UnityEngine;

/// <summary>
/// Mirrors the "unity" section of Metadata/spatial_metadata.json,
/// written by structure/export/metadata.py. Keep field names in sync.
///
/// All positions are in the dataset's local space: the volume is
/// centred on the local origin, north celestial pole is +Y.
/// </summary>
[Serializable]
public class DESIUnityMetadata
{
    public float unitsPerMpc;
    public int gridResolution;

    public Vector3 volumeCenter;
    public Vector3 volumeSize;

    /// <summary>Earth (z = 0) in dataset local space.</summary>
    public Vector3 observerPosition;

    public float densityDisplayMin;
    public float densityDisplayMax;

    /// <summary>density.bin decode: rho = exp(byte / 255 * densityLogMax) - 1.</summary>
    public float densityLogMax;

    /// <summary>
    /// galaxies.bin records [0, lssGalaxyCount) are the DESI LSS
    /// (cosmic-web) sample; the rest are full-catalog survey galaxies.
    /// </summary>
    public int lssGalaxyCount;

    public string galaxyFile;
    public string densityFile;
    public string twebFile;

    /// <summary>Cosmic-web geometry: knots, filament spines, walls (DESICosmicWeb).</summary>
    public string webFile;
}

[Serializable]
public class DESISpatialMetadata
{
    public const int SupportedVersion = 5;

    public string format;
    public int version;
    public DESIUnityMetadata unity;

    public static DESISpatialMetadata Parse(string json)
    {
        DESISpatialMetadata metadata =
            JsonUtility.FromJson<DESISpatialMetadata>(json);

        if (metadata == null || metadata.format != "DESI_VR_SPATIAL_METADATA")
            throw new Exception("Invalid spatial metadata file.");

        if (metadata.version != SupportedVersion)
            throw new Exception(
                $"Unsupported spatial metadata version {metadata.version} " +
                $"(expected {SupportedVersion}). Re-run the export pipeline."
            );

        if (metadata.unity == null || metadata.unity.gridResolution <= 0)
            throw new Exception("Spatial metadata is missing the unity section.");

        return metadata;
    }
}
