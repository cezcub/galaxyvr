import numpy as np
from scipy.ndimage import gaussian_filter

from structure.config import CONFIG
from structure.grid import bin_positions


def build_density_field(positions, geometry):
    """
    Smoothed relative galaxy density on the shared grid.

    This is the single density implementation: the T-web is computed
    from it and the Unity density volume is exported from it.
    """

    settings = CONFIG["density"]

    smoothing = float(settings["smoothing_scale_mpc"])

    if smoothing < 0:
        raise ValueError("Smoothing scale cannot be negative.")

    positions = np.asarray(positions, dtype=np.float64)

    if not np.all(np.isfinite(positions)):
        raise ValueError("Positions contain non-finite values.")

    voxel_size = float(geometry["voxel_size_mpc"])

    # 1. Count galaxies in voxels.
    counts = bin_positions(positions, geometry)

    # 2. Smooth.
    sigma = smoothing / voxel_size

    if sigma > 0:
        smoothed = gaussian_filter(counts, sigma=sigma, mode="constant")
    else:
        smoothed = counts

    # 3. Normalize by the mean of occupied voxels.
    occupied = counts > 0

    if not np.any(occupied):
        raise ValueError("No occupied voxels.")

    mean_density = float(smoothed[occupied].mean())

    if mean_density <= 0:
        raise ValueError("Invalid mean density.")

    relative_density = (smoothed / mean_density).astype(np.float32)

    metadata = {
        "grid_size": int(geometry["grid_size"]),
        "coordinate_system": "comoving_cartesian",
        "coordinate_unit": "Mpc",
        "axis_order": ["x_mpc", "y_mpc", "z_cart_mpc"],
        "array_index_order": "[ix, iy, iz]",
        "grid_minimum_mpc": np.asarray(geometry["grid_minimum_mpc"]).tolist(),
        "grid_maximum_mpc": np.asarray(geometry["grid_maximum_mpc"]).tolist(),
        "grid_center_mpc": np.asarray(geometry["grid_center_mpc"]).tolist(),
        "catalog_minimum_mpc": np.asarray(geometry["catalog_minimum_mpc"]).tolist(),
        "catalog_maximum_mpc": np.asarray(geometry["catalog_maximum_mpc"]).tolist(),
        "box_size_mpc": float(geometry["box_size_mpc"]),
        "voxel_size_mpc": voxel_size,
        "smoothing_scale_mpc": smoothing,
        "sigma_voxels": float(sigma),
        "galaxy_count": int(len(positions)),
        "occupied_voxels": int(occupied.sum()),
        "mean_smoothed_occupied_density": mean_density,
        "normalization": "occupied_voxel_mean",
        "selection_correction": False,
        "survey_mask_available": False,
        "density_interpretation": (
            "Provisional relative observed galaxy density. "
            "Not a selection-corrected matter density field."
        ),
    }

    return relative_density, metadata
