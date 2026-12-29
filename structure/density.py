"""
Selection-corrected galaxy overdensity from DESI LSS data + randoms.

    delta = D_s / (alpha * R_s) - 1

D_s, R_s: weighted data / random counts, cloud-in-cell assigned and
smoothed with the same Gaussian. alpha = sum(w_data) / sum(w_random).
Because randoms carry the survey's footprint, completeness and n(z),
the ratio removes the survey selection. Smoothing D and R with the same
kernel keeps the ratio unbiased near survey edges.

Survey mask: a voxel is inside when at least `mask_coverage_threshold`
of its smoothing kernel lies inside the survey (angular footprint x
redshift range). Outside the mask delta is set to 0 (mean density), so
empty space does not generate spurious tides in the T-web.

This is the single density implementation: the T-web is computed from
it and the Unity volume is exported from it.
"""

import numpy as np
from scipy.ndimage import gaussian_filter

from preprocessing.coord_conversion import comoving_distance_mpc
from structure.config import CONFIG
from structure.grid import cic_assign, voxel_centers

FOOTPRINT_RA_BINS = 720       # 0.5 deg in RA
FOOTPRINT_SINDEC_BINS = 360   # equal-area bins in sin(dec)


def angular_footprint(randoms):
    """
    Fractional angular coverage map from the randoms, on an equal-area
    (RA, sin dec) grid. 1 = fully inside the footprint.
    """

    counts, ra_edges, sindec_edges = np.histogram2d(
        randoms.ra,
        np.sin(np.deg2rad(randoms.dec)),
        bins=[FOOTPRINT_RA_BINS, FOOTPRINT_SINDEC_BINS],
        range=[[0.0, 360.0], [-1.0, 1.0]],
    )

    occupied = counts > 0

    if not np.any(occupied):
        raise ValueError("Randoms do not cover any sky area.")

    # Interior bins hold about the median count; edge bins less.
    reference = float(np.median(counts[occupied]))

    return np.clip(counts / reference, 0.0, 1.0)


def survey_coverage(randoms, geometry, sigma_voxels):
    """
    Fraction of each voxel's smoothing kernel inside the survey volume.
    """

    settings = CONFIG["lss"]
    cosmology = CONFIG["cosmology"]

    d_min, d_max = comoving_distance_mpc(
        np.array([settings["min_redshift"], settings["max_redshift"]], float),
        H0=float(cosmology["H0"]),
        omega_m=float(cosmology["omega_m"]),
    )

    footprint = angular_footprint(randoms)

    n = int(geometry["grid_size"])
    x = voxel_centers(geometry, 0)
    y = voxel_centers(geometry, 1)
    z = voxel_centers(geometry, 2)

    inside = np.empty((n, n, n), dtype=np.float32)

    yy, zz = np.meshgrid(y, z, indexing="ij")

    for i in range(n):
        r = np.sqrt(x[i] ** 2 + yy ** 2 + zz ** 2)
        ra = np.rad2deg(np.arctan2(yy, x[i])) % 360.0
        sindec = np.divide(zz, r, out=np.zeros_like(zz), where=r > 0)

        ra_bin = np.minimum((ra / 360.0 * FOOTPRINT_RA_BINS).astype(int),
                            FOOTPRINT_RA_BINS - 1)
        sd_bin = np.clip(((sindec + 1.0) / 2.0 * FOOTPRINT_SINDEC_BINS).astype(int),
                         0, FOOTPRINT_SINDEC_BINS - 1)

        radial = (r >= d_min) & (r <= d_max)

        inside[i] = footprint[ra_bin, sd_bin] * radial

    if sigma_voxels > 0:
        return gaussian_filter(inside, sigma=sigma_voxels, mode="constant")

    return inside


def build_density_field(data, randoms, geometry):
    """
    Returns (delta, mask, coverage, metadata). delta is float32 with
    delta = 0 outside the mask; mask is bool; all indexed [ix, iy, iz].
    """

    settings = CONFIG["lss"]

    smoothing = float(settings["smoothing_scale_mpc"])
    threshold = float(settings["mask_coverage_threshold"])

    voxel_size = float(geometry["voxel_size_mpc"])
    sigma = smoothing / voxel_size

    print("Assigning data (CIC)...")
    data_grid = cic_assign(data.positions, data.weight, geometry)

    print("Assigning randoms (CIC)...")
    random_grid = cic_assign(randoms.positions, randoms.weight, geometry)

    alpha = float(data.weight.sum() / randoms.weight.sum())

    print(f"Smoothing (sigma = {smoothing} Mpc = {sigma:.2f} voxels)...")
    data_smooth = gaussian_filter(data_grid, sigma=sigma, mode="constant")
    random_smooth = gaussian_filter(random_grid, sigma=sigma, mode="constant")
    del data_grid, random_grid

    print("Building survey mask...")
    coverage = survey_coverage(randoms, geometry, sigma)

    # Guard against voxels the angular map calls covered but which have
    # essentially no randoms (e.g. small holes below map resolution).
    expected = alpha * random_smooth
    floor = 1e-3 * float(np.median(expected[coverage >= threshold])) \
        if np.any(coverage >= threshold) else 0.0

    mask = (coverage >= threshold) & (expected > floor)

    if not np.any(mask):
        raise ValueError("Survey mask is empty; check catalog and grid.")

    delta = np.zeros(data_smooth.shape, dtype=np.float32)
    delta[mask] = (data_smooth[mask] / expected[mask] - 1.0).astype(np.float32)

    inside = delta[mask]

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
        "padding_mpc": float(geometry["padding_mpc"]),
        "box_size_mpc": float(geometry["box_size_mpc"]),
        "voxel_size_mpc": voxel_size,
        "smoothing_scale_mpc": smoothing,
        "sigma_voxels": float(sigma),
        "tracer": settings["tracer"],
        "regions": list(settings["regions"]),
        "random_indices": list(settings["random_indices"]),
        "min_redshift": float(settings["min_redshift"]),
        "max_redshift": float(settings["max_redshift"]),
        "weight_column": settings.get("weight_column", "WEIGHT"),
        "galaxy_count": int(len(data)),
        "random_count": int(len(randoms)),
        "alpha": alpha,
        "mask_coverage_threshold": threshold,
        "masked_voxels": int(mask.sum()),
        "mask_volume_fraction": float(mask.mean()),
        "delta_statistics_in_mask": {
            "mean": float(inside.mean()),
            "std": float(inside.std()),
            "min": float(inside.min()),
            "max": float(inside.max()),
        },
        "selection_correction": True,
        "estimator": "delta = D_s / (alpha R_s) - 1, CIC, Gaussian smoothing",
        "density_interpretation": (
            "Smoothed galaxy overdensity of the DESI DR1 LSS sample, "
            "corrected for survey selection with randoms. "
            "In redshift space (no RSD correction)."
        ),
    }

    return delta, mask, coverage, metadata
