"""
Shared spatial grid used by every analysis and export product.

All volumes (density, T-web) and all exported galaxy positions are
defined relative to this one cubic grid, so they line up in Unity.
"""

import numpy as np


def compute_grid_geometry(positions, grid_size, padding_mpc=0.0):
    """
    Build a cubic grid that encloses all positions, plus padding_mpc
    of empty margin on every side (so smoothing kernels and periodic
    FFTs do not wrap survey structure around the box).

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

    box_size = float((maximum - minimum).max()) + 2.0 * float(padding_mpc)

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
        "padding_mpc": float(padding_mpc),
    }


def voxel_centers(geometry, axis):
    """
    Voxel-centre coordinates (Mpc) along one grid axis.
    """

    grid_size = geometry["grid_size"]
    grid_min = np.asarray(geometry["grid_minimum_mpc"], dtype=np.float64)
    voxel = float(geometry["voxel_size_mpc"])

    return grid_min[axis] + (np.arange(grid_size) + 0.5) * voxel


def cic_assign(positions, weights, geometry, chunk_size=5_000_000):
    """
    Cloud-in-cell mass assignment on the shared grid.

    Each object spreads its weight over the 8 nearest voxel centres,
    trilinearly. Total weight is conserved for objects at least half a
    voxel inside the grid; objects nearer the edge are clamped.

    Returns float64 array indexed [ix, iy, iz].
    """

    grid_size = int(geometry["grid_size"])
    grid_min = np.asarray(geometry["grid_minimum_mpc"], dtype=np.float64)
    voxel = float(geometry["voxel_size_mpc"])

    positions = np.asarray(positions, dtype=np.float64)

    if weights is None:
        weights = np.ones(len(positions), dtype=np.float64)
    else:
        weights = np.asarray(weights, dtype=np.float64)

    if len(weights) != len(positions):
        raise ValueError("Weights and positions differ in length.")

    total = np.zeros(grid_size ** 3, dtype=np.float64)

    for start in range(0, len(positions), chunk_size):
        p = positions[start:start + chunk_size]
        w = weights[start:start + chunk_size]

        # Position in units of voxels, measured from voxel centres.
        u = (p - grid_min) / voxel - 0.5
        i0 = np.floor(u).astype(np.int64)
        frac = u - i0

        for dx in (0, 1):
            wx = frac[:, 0] if dx else 1.0 - frac[:, 0]
            ix = np.clip(i0[:, 0] + dx, 0, grid_size - 1)

            for dy in (0, 1):
                wy = frac[:, 1] if dy else 1.0 - frac[:, 1]
                iy = np.clip(i0[:, 1] + dy, 0, grid_size - 1)

                for dz in (0, 1):
                    wz = frac[:, 2] if dz else 1.0 - frac[:, 2]
                    iz = np.clip(i0[:, 2] + dz, 0, grid_size - 1)

                    flat = (ix * grid_size + iy) * grid_size + iz

                    total += np.bincount(
                        flat,
                        weights=w * wx * wy * wz,
                        minlength=grid_size ** 3,
                    )

    return total.reshape(grid_size, grid_size, grid_size)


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
