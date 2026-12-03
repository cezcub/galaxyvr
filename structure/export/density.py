"""
Export the analysis density field (output/density_field.npy) for Unity.

This does not rebuild the density: the volume shown in VR is exactly
the field the T-web was computed from.

Stored as float16 so it can be uploaded directly as an RHalf Texture3D
(filterable on Quest; half the memory of RFloat).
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
VERSION = 2         # 20-byte volume header, float16 voxels

DENSITY_INPUT = OUTPUT_DIR / "density_field.npy"

FLOAT16_MAX = float(np.finfo(np.float16).max)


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

    peak = float(density.max())

    if peak > FLOAT16_MAX:
        raise ValueError(
            f"Density peak {peak:.1f} exceeds float16 range."
        )

    volume = grid_to_unity_texture_order(density).astype("<f2")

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
            "data_type": "float16",
            "endianness": "little",
            "texture_layout": (
                "Unity Texture3D order: u (Unity x) fastest, then "
                "v (Unity y), then w (Unity z)"
            ),
            "dimensions": list(volume.shape[::-1]),
            "minimum": float(density.min()),
            "maximum": peak,
            "analysis": analysis,
        },
    )

    print(f"Density volume: {output}")
    print(f"Range: {density.min():.4f} - {peak:.4f}")
    print(f"Size: {output.stat().st_size / 1024**2:.2f} MB")

    return output


if __name__ == "__main__":
    export_density()
