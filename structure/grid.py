"""
Shared spatial grid used by every analysis and export product.

All volumes (density, T-web) and all exported galaxy positions are
defined relative to this one cubic grid, so they line up in Unity.
"""

import numpy as np


def compute_grid_geometry(positions, grid_size):
    """
    Build a cubic grid that encloses all positions.

    positions: (N, 3) comoving Cartesian coordinates in Mpc,
               columns (x_mpc, y_mpc, z_cart_mpc).
    """

    positions = np.asarray(positions, dtype=np.float64)

    if positions.ndim != 2 or positions.shape[1] != 3:
        raise ValueError("Positions must have shape (N, 3).")

    if len(positions) == 0:
        raise ValueError("No galaxy positions supplied.")

    grid_size = int(grid_size)

    if grid_size < 2:
        raise ValueError("Grid size must be at least 2.")

    minimum = positions.min(axis=0)
    maximum = positions.max(axis=0)

    box_size = float((maximum - minimum).max())

    if not np.isfinite(box_size) or box_size <= 0:
        raise ValueError("Invalid spatial extent.")

    center = (minimum + maximum) / 2.0

    grid_min = center - box_size / 2.0
    grid_max = center + box_size / 2.0

    return {
        "grid_size": grid_size,
        "box_size_mpc": box_size,
        "voxel_size_mpc": box_size / grid_size,
        "grid_center_mpc": center,
        "grid_minimum_mpc": grid_min,
        "grid_maximum_mpc": grid_max,
        "catalog_minimum_mpc": minimum,
        "catalog_maximum_mpc": maximum,
    }


def bin_positions(positions, geometry):
    """
    Nearest-grid-point galaxy counts on the shared grid.

    Returns a float32 array indexed [ix, iy, iz] over
    (x_mpc, y_mpc, z_cart_mpc).
    """

    grid_size = geometry["grid_size"]
    grid_min = np.asarray(geometry["grid_minimum_mpc"], dtype=np.float64)
    grid_max = np.asarray(geometry["grid_maximum_mpc"], dtype=np.float64)

    edges = [
        np.linspace(grid_min[i], grid_max[i], grid_size + 1)
        for i in range(3)
    ]

    counts, _ = np.histogramdd(
        np.asarray(positions, dtype=np.float64),
        bins=edges,
    )

    return counts.astype(np.float32)
