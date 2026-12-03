import json

import numpy as np

from structure.catalog import load_galaxies, get_positions
from structure.config import OUTPUT_DIR, CONFIG
from structure.density import build_density_field
from structure.grid import compute_grid_geometry
from structure.tweb import build_tweb, calculate_density_contrast


def run_pipeline():
    """
    Scientific analysis. Writes to output/:
        density_field.npy, density_contrast.npy, density_metadata.json,
        structure_map.npy, tweb_metadata.json, [tweb_eigenvalues.npy]

    density_metadata.json defines the shared grid that every Unity
    export product is aligned to.
    """

    print("\n=== COSMIC WEB PIPELINE ===\n")

    galaxies = load_galaxies()
    positions = get_positions(galaxies)
    del galaxies

    geometry = compute_grid_geometry(
        positions,
        CONFIG["density"]["grid_size"],
    )

    density, metadata = build_density_field(positions, geometry)
    del positions

    np.save(OUTPUT_DIR / "density_field.npy", density)
    np.save(
        OUTPUT_DIR / "density_contrast.npy",
        calculate_density_contrast(density),
    )

    tweb_settings = CONFIG["tweb"]

    structures, eigenvalues, tweb_metadata = build_tweb(
        density=density,
        voxel_size_mpc=metadata["voxel_size_mpc"],
        eigenvalue_threshold=tweb_settings["eigenvalue_threshold"],
        slice_depth=tweb_settings.get("slice_depth", 16),
    )

    np.save(OUTPUT_DIR / "structure_map.npy", structures)

    if tweb_settings.get("save_eigenvalues", False):
        np.save(OUTPUT_DIR / "tweb_eigenvalues.npy", eigenvalues)

    with open(OUTPUT_DIR / "tweb_metadata.json", "w") as f:
        json.dump(tweb_metadata, f, indent=4)

    # Written last: its presence marks a complete analysis run.
    with open(OUTPUT_DIR / "density_metadata.json", "w") as f:
        json.dump(metadata, f, indent=4)

    print("\n=== PIPELINE COMPLETE ===")
    print(f"Galaxies: {metadata['galaxy_count']:,}")
    print(f"Density shape: {density.shape}")
    print(f"Output: {OUTPUT_DIR}")


if __name__ == "__main__":
    run_pipeline()
