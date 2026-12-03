"""
spatial_metadata.json: the single description of the exported scene.

Unity reads the "unity" section (JsonUtility-friendly) to place the
volume, the galaxies and the observer. Everything is derived from the
grid written by the analysis pipeline, so no catalog rescan is needed.
"""

import numpy as np

from structure.config import CONFIG, INPUT_FILE, OUTPUT_DIR
from structure.export.unity import (
    AXIS_MAPPING,
    as_vector3,
    get_metadata_directory,
    load_analysis_metadata,
    mpc_to_unity,
    unity_scale,
    vector_mpc_to_unity,
    write_json,
)

METADATA_VERSION = 3

METADATA_FILENAME = "spatial_metadata.json"

DENSITY_DISPLAY_PERCENTILE = 99.5


def density_display_range():
    """
    Display range for the density volume, from occupied voxels, so the
    shader is not saturated by a handful of extreme peaks.
    """

    density = np.load(OUTPUT_DIR / "density_field.npy", mmap_mode="r")
    occupied = np.asarray(density[density > 0])

    if occupied.size == 0:
        raise ValueError("Density field is empty.")

    return 0.0, float(np.percentile(occupied, DENSITY_DISPLAY_PERCENTILE))


def build_metadata():

    analysis = load_analysis_metadata()

    scale = unity_scale()

    grid_size = int(analysis["grid_size"])
    grid_min = np.asarray(analysis["grid_minimum_mpc"], dtype=np.float64)
    grid_max = np.asarray(analysis["grid_maximum_mpc"], dtype=np.float64)
    origin = np.asarray(analysis["grid_center_mpc"], dtype=np.float64)

    volume_size_unity = vector_mpc_to_unity(grid_max - grid_min) * scale
    observer_unity = mpc_to_unity(np.zeros(3), origin, scale)

    display_min, display_max = density_display_range()

    selection = CONFIG["selection"]

    return {
        "format": "DESI_VR_SPATIAL_METADATA",
        "version": METADATA_VERSION,

        "source": {
            "catalog": INPUT_FILE.name,
            "catalog_format": "Parquet",
            "valid_galaxies": int(analysis["galaxy_count"]),
        },

        "selection": {
            "minimum_redshift": float(selection["min_redshift"]),
            "maximum_redshift": float(selection["max_redshift"]),
            "redshift_column": "Z",
            "redshift_interpretation": "Observed catalog redshift.",
        },

        "grid": {
            "resolution": grid_size,
            "box_size_mpc": float(analysis["box_size_mpc"]),
            "voxel_size_mpc": float(analysis["voxel_size_mpc"]),
            "smoothing_scale_mpc": float(analysis["smoothing_scale_mpc"]),
            "grid_min_mpc": grid_min.tolist(),
            "grid_max_mpc": grid_max.tolist(),
            "center_mpc": origin.tolist(),
        },

        "cosmology": {
            "H0": float(CONFIG["cosmology"]["H0"]),
            "omega_m": float(CONFIG["cosmology"]["omega_m"]),
            "distance_type": "Comoving distance",
        },

        "coordinates": {
            "source_unit": "Mpc",
            "unity_units_per_mpc": scale,
            "origin_mpc": origin.tolist(),
            "origin_definition": "Center of the shared cubic analysis grid.",
            "axis_mapping": AXIS_MAPPING,
            "handedness": (
                "Catalog is right-handed; swapping y and z makes it "
                "correct in Unity's left-handed frame. North celestial "
                "pole is Unity +Y."
            ),
            "transform": (
                "unity = (catalog_mpc - origin_mpc)[x, z_cart, y] "
                "* unity_units_per_mpc"
            ),
        },

        # Read by Unity (DESIMetadata.cs). Keep field names in sync.
        "unity": {
            "unitsPerMpc": scale,
            "gridResolution": grid_size,
            "volumeCenter": as_vector3([0.0, 0.0, 0.0]),
            "volumeSize": as_vector3(volume_size_unity),
            "observerPosition": as_vector3(observer_unity),
            "densityDisplayMin": display_min,
            "densityDisplayMax": display_max,
            "galaxyFile": "galaxies.bin",
            "densityFile": "density.bin",
            "twebFile": "tweb.bin",
        },
    }


def export_metadata():

    print("\n=== BUILDING DESI VR METADATA ===\n")

    metadata = build_metadata()

    output = write_json(
        get_metadata_directory() / METADATA_FILENAME,
        metadata,
    )

    unity = metadata["unity"]

    print(f"Grid resolution: {unity['gridResolution']}")
    print(f"Volume size (Unity): {unity['volumeSize']}")
    print(f"Observer (Unity): {unity['observerPosition']}")
    print(
        f"Density display range: "
        f"{unity['densityDisplayMin']:.3f} - {unity['densityDisplayMax']:.3f}"
    )
    print(f"Output: {output}")

    return output


if __name__ == "__main__":
    export_metadata()
