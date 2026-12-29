"""
Export the T-web classification (output/structure_map.npy) for Unity.

One uint8 per voxel: 0 void, 1 sheet, 2 filament, 3 knot,
4 outside the survey (render as empty).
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

MAGIC = 0x54454257  # "TWEB"
VERSION = 3         # adds class 4 = outside survey

TWEB_INPUT = OUTPUT_DIR / "structure_map.npy"

CLASS_LABELS = {
    0: "Void",
    1: "Sheet",
    2: "Filament",
    3: "Knot",
    4: "Outside survey",
}


def validate_tweb(tweb, grid_size):

    if tweb.shape != (grid_size,) * 3:
        raise ValueError(
            f"T-web shape {tweb.shape} does not match the analysis "
            f"grid ({grid_size}^3)."
        )

    if not np.issubdtype(tweb.dtype, np.integer):
        raise TypeError("T-web classification must contain integers.")

    counts = np.bincount(np.asarray(tweb).ravel(), minlength=len(CLASS_LABELS))

    if len(counts) > len(CLASS_LABELS):
        raise ValueError("Unexpected T-web classification values.")

    statistics = {}

    for class_id, label in CLASS_LABELS.items():
        statistics[label.lower().replace(" ", "_")] = {
            "class_id": class_id,
            "voxel_count": int(counts[class_id]),
            "volume_fraction": float(counts[class_id] / tweb.size),
        }
        print(
            f"  {label:<10} {counts[class_id]:>12,} "
            f"({100 * counts[class_id] / tweb.size:.2f}%)"
        )

    return statistics


def export_tweb():

    print("\n=== DESI T-WEB EXPORT ===\n")

    analysis = load_analysis_metadata()

    if not TWEB_INPUT.exists():
        raise FileNotFoundError(
            f"{TWEB_INPUT} not found. Run the analysis pipeline first."
        )

    tweb = np.load(TWEB_INPUT)

    statistics = validate_tweb(tweb, int(analysis["grid_size"]))

    volume = grid_to_unity_texture_order(tweb).astype(np.uint8)

    output = write_volume(
        get_export_directory() / "tweb.bin",
        volume,
        MAGIC,
        VERSION,
    )

    write_json(
        get_metadata_directory() / "tweb_metadata.json",
        {
            "format": "DESI_TWEB",
            "version": VERSION,
            "binary_file": output.name,
            "header": "uint32 magic, version, width, height, depth",
            "data_type": "uint8",
            "texture_layout": (
                "Unity Texture3D order: u (Unity x) fastest, then "
                "v (Unity y), then w (Unity z)"
            ),
            "dimensions": list(volume.shape[::-1]),
            "classes": {str(k): v for k, v in CLASS_LABELS.items()},
            "statistics": statistics,
        },
    )

    print(f"T-web volume: {output}")

    return output


if __name__ == "__main__":
    export_tweb()
