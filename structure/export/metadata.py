"""
spatial_metadata.json: the single description of the exported scene.

Unity reads the "unity" section (JsonUtility-friendly) to place the
volume, the galaxies and the observer. Everything is derived from the
grid written by the analysis pipeline, so no catalog rescan is needed.
"""

import json

import numpy as np

from structure.config import CONFIG, INPUT_FILE, OUTPUT_DIR
from structure.export.density import encode_density
from structure.export.unity import (
    AXIS_MAPPING,
    DATASET_ORIGIN_MPC,
    as_vector3,
    get_metadata_directory,
    load_analysis_metadata,
    mpc_to_unity,
    unity_scale,
    vector_mpc_to_unity,
    write_json,
)

METADATA_VERSION = 5  # adds webFile

METADATA_FILENAME = "spatial_metadata.json"

DENSITY_DISPLAY_PERCENTILE = 99.5


def density_display_range():
    """
    Display range for the relative density (1 + delta), from voxels
    inside the survey, so a handful of peaks do not saturate the shader.
    """

    density = np.load(OUTPUT_DIR / "density_field.npy", mmap_mode="r")
    mask = np.load(OUTPUT_DIR / "survey_mask.npy", mmap_mode="r")

    inside = np.asarray(density[mask])

    if inside.size == 0:
        raise ValueError("Survey mask is empty.")

    return 0.0, float(np.percentile(inside, DENSITY_DISPLAY_PERCENTILE))


def exported_lss_galaxy_count():
    """
    Number of LSS (cosmic-web sample) galaxies at the start of
    galaxies.bin, from the galaxy exporter's manifest.
    """

    path = get_metadata_directory() / "galaxies_metadata.json"

    if not path.exists():
        raise FileNotFoundError(f"{path} not found. Export galaxies first.")

    with open(path, "r", encoding="utf-8") as f:
        sources = json.load(f)["sources"]

    lss = next(source for source in sources if source["name"] == "lss")

    if lss["first_record"] != 0:
        raise ValueError("LSS galaxies must be the first records in galaxies.bin.")

    return int(lss["count"])


def build_metadata():

    analysis = load_analysis_metadata()

    scale = unity_scale()

    grid_size = int(analysis["grid_size"])
    grid_min = np.asarray(analysis["grid_minimum_mpc"], dtype=np.float64)
    grid_max = np.asarray(analysis["grid_maximum_mpc"], dtype=np.float64)
    grid_center = np.asarray(analysis["grid_center_mpc"], dtype=np.float64)
    origin = DATASET_ORIGIN_MPC

    volume_size_unity = vector_mpc_to_unity(grid_max - grid_min) * scale
    volume_center_unity = mpc_to_unity(grid_center, origin, scale)
    observer_unity = mpc_to_unity(np.zeros(3), origin, scale)

    display_min, display_max = density_display_range()
    lss_galaxy_count = exported_lss_galaxy_count()
    _, density_log_max = encode_density(
        np.load(OUTPUT_DIR / "density_field.npy", mmap_mode="r")
    )

    selection = CONFIG["selection"]

    return {
        "format": "DESI_VR_SPATIAL_METADATA",
        "version": METADATA_VERSION,

        "cosmic_web": {
            "source": "DESI DR1 LSS clustering catalogs (LSScats v1.5)",
            "tracer": analysis["tracer"],
            "regions": analysis["regions"],
            "random_indices": analysis["random_indices"],
            "minimum_redshift": analysis["min_redshift"],
            "maximum_redshift": analysis["max_redshift"],
            "galaxies": int(analysis["galaxy_count"]),
            "randoms": int(analysis["random_count"]),
            "estimator": analysis["estimator"],
            "mask_coverage_threshold": analysis["mask_coverage_threshold"],
            "survey_volume_fraction_of_box": analysis["mask_volume_fraction"],
        },

        "survey_galaxies": {
            "catalog": INPUT_FILE.name,
            "minimum_redshift": float(selection["min_redshift"]),
            "maximum_redshift": float(selection["max_redshift"]),
            "shown_beyond_redshift": analysis["max_redshift"],
        },

        "grid": {
            "resolution": grid_size,
            "box_size_mpc": float(analysis["box_size_mpc"]),
            "voxel_size_mpc": float(analysis["voxel_size_mpc"]),
            "smoothing_scale_mpc": float(analysis["smoothing_scale_mpc"]),
            "grid_min_mpc": grid_min.tolist(),
            "grid_max_mpc": grid_max.tolist(),
            "center_mpc": grid_center.tolist(),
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
            "origin_definition": "Observer (Earth).",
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
            "volumeCenter": as_vector3(volume_center_unity),
            "volumeSize": as_vector3(volume_size_unity),
            "observerPosition": as_vector3(observer_unity),
            "densityDisplayMin": display_min,
            "densityDisplayMax": display_max,
            "densityLogMax": density_log_max,
            "lssGalaxyCount": lss_galaxy_count,
            "galaxyFile": "galaxies.bin",
            "densityFile": "density.bin",
            "twebFile": "tweb.bin",
            "webFile": "web.bin",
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
