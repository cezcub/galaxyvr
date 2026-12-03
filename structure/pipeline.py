import json

import numpy as np

from structure.config import OUTPUT_DIR, CONFIG
from structure.density import build_density_field
from structure.grid import compute_grid_geometry
from structure.lss import load_data, load_randoms
from structure.tweb import build_tweb


def run_pipeline():
    """
    Cosmic-web analysis from DESI DR1 LSS data + randoms.

    Writes to output/:
        density_contrast.npy  delta (0 outside survey)
        density_field.npy     1 + delta (relative density)
        survey_mask.npy       bool, inside survey
        survey_coverage.npy   fraction of smoothing kernel in survey
        structure_map.npy     T-web class, 4 = outside survey
        tweb_metadata.json, [tweb_eigenvalues.npy]
        lss_galaxies.npz      the LSS galaxy sample (for display)
        density_metadata.json the shared grid (written last)
    """

    print("\n=== COSMIC WEB PIPELINE (DESI LSS) ===\n")

    settings = CONFIG["lss"]

    data = load_data()
    randoms = load_randoms()

    print(f"Galaxies: {len(data):,}  Randoms: {len(randoms):,}")

    # Grid encloses the randoms (the survey volume), plus padding.
    geometry = compute_grid_geometry(
        randoms.positions,
        settings["grid_size"],
        padding_mpc=float(settings["padding_mpc"]),
    )

    print(
        f"Grid: {geometry['grid_size']}^3, "
        f"box {geometry['box_size_mpc']:.1f} Mpc, "
        f"voxel {geometry['voxel_size_mpc']:.2f} Mpc"
    )

    delta, mask, coverage, metadata = build_density_field(
        data, randoms, geometry
    )
    del randoms

    np.save(OUTPUT_DIR / "density_contrast.npy", delta)
    np.save(OUTPUT_DIR / "density_field.npy", (1.0 + delta).astype(np.float32))
    np.save(OUTPUT_DIR / "survey_mask.npy", mask)
    np.save(OUTPUT_DIR / "survey_coverage.npy", coverage.astype(np.float32))

    np.savez(
        OUTPUT_DIR / "lss_galaxies.npz",
        positions=data.positions.astype(np.float64),
        redshift=data.redshift.astype(np.float32),
        targetid=data.targetid,
    )

    tweb_settings = CONFIG["tweb"]

    structures, eigenvalues, tweb_metadata = build_tweb(
        delta=delta,
        voxel_size_mpc=metadata["voxel_size_mpc"],
        eigenvalue_threshold=tweb_settings["eigenvalue_threshold"],
        slice_depth=tweb_settings.get("slice_depth", 16),
        mask=mask,
    )

    np.save(OUTPUT_DIR / "structure_map.npy", structures)

    if tweb_settings.get("save_eigenvalues", False):
        np.save(OUTPUT_DIR / "tweb_eigenvalues.npy", eigenvalues)

    with open(OUTPUT_DIR / "tweb_metadata.json", "w") as f:
        json.dump(tweb_metadata, f, indent=4)

    # Written last: its presence marks a complete analysis run.
    with open(OUTPUT_DIR / "density_metadata.json", "w") as f:
        json.dump(metadata, f, indent=4)

    stats = metadata["delta_statistics_in_mask"]

    print("\n=== PIPELINE COMPLETE ===")
    print(f"Survey volume fraction of box: {metadata['mask_volume_fraction']:.3f}")
    print(f"delta in survey: mean {stats['mean']:.4f}, std {stats['std']:.3f}")
    print(f"Output: {OUTPUT_DIR}")


if __name__ == "__main__":
    run_pipeline()
