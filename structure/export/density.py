"""
Export the analysis density field (output/density_field.npy) for Unity.

Voxels hold the relative density rho = 1 + delta (selection corrected;
1, the mean, outside the survey). This does not rebuild the density:
the volume shown in VR is exactly the field the T-web was computed from.

Encoding (display only): one log-scaled byte per voxel,

    byte = round(255 * ln(1 + rho) / log_max),  log_max = ln(1 + rho_max)
    rho  = exp(byte / 255 * log_max) - 1        (decoded in Volume.shader)

so it uploads as an R8 Texture3D: a quarter of float32, trilinear
filtering everywhere, and small enough for Quest and GitHub.
"""

import numpy as np

from structure.config import OUTPUT_DIR
from structure.export.unity import (
    get_export_directory,
    get_metadata_directory,
    grid_to_unity_texture_order,
    load_analysis_metadata,
    write_json,
    write_volume,
)

MAGIC = 0x44534944  # "DSID"
VERSION = 4         # 20-byte header, uint8 log-encoded 1 + delta

DENSITY_INPUT = OUTPUT_DIR / "density_field.npy"


def encode_density(density):
    """
    Returns (bytes array, log_max).
    """

    density = np.asarray(density, dtype=np.float64)

    if np.any(density < 0):
        raise ValueError("Relative density must be non-negative.")

    log_max = float(np.log1p(density.max()))

    if log_max <= 0:
        raise ValueError("Density field is empty.")

    encoded = np.rint(np.log1p(density) / log_max * 255.0)

    return np.clip(encoded, 0, 255).astype(np.uint8), log_max


def decode_density(encoded, log_max):
    return np.expm1(np.asarray(encoded, dtype=np.float64) / 255.0 * log_max)


def export_density():

    print("\n=== DESI DENSITY EXPORT ===\n")

    analysis = load_analysis_metadata()

    if not DENSITY_INPUT.exists():
        raise FileNotFoundError(
            f"{DENSITY_INPUT} not found. Run the analysis pipeline first."
        )

    density = np.load(DENSITY_INPUT)

    grid_size = int(analysis["grid_size"])

    if density.shape != (grid_size,) * 3:
        raise ValueError(
            f"Density shape {density.shape} does not match the "
            f"analysis grid ({grid_size}^3)."
        )

    if not np.isfinite(density).all():
        raise ValueError("Density contains non-finite values.")

    encoded, log_max = encode_density(density)

    volume = grid_to_unity_texture_order(encoded)

    output = write_volume(
        get_export_directory() / "density.bin",
        volume,
        MAGIC,
        VERSION,
    )

    write_json(
        get_metadata_directory() / "density_metadata.json",
        {
            "format": "DESI_DENSITY",
            "version": VERSION,
            "binary_file": output.name,
            "header": "uint32 magic, version, width, height, depth",
            "data_type": "uint8",
            "quantity": "relative density rho = 1 + delta",
            "encoding": "byte = round(255 * ln(1 + rho) / log_max)",
            "decoding": "rho = exp(byte / 255 * log_max) - 1",
            "log_max": log_max,
            "texture_layout": (
                "Unity Texture3D order: u (Unity x) fastest, then "
                "v (Unity y), then w (Unity z)"
            ),
            "dimensions": list(volume.shape[::-1]),
            "minimum": float(density.min()),
            "maximum": float(density.max()),
            "analysis": analysis,
        },
    )

    print(f"Density volume: {output}")
    print(f"Range: {density.min():.4f} - {density.max():.4f} (log_max {log_max:.4f})")
    print(f"Size: {output.stat().st_size / 1024**2:.2f} MB")

    return output


if __name__ == "__main__":
    export_density()
