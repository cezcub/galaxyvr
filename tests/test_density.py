"""
Checks for the selection-corrected density estimator.

Run: python -m tests.test_density
"""

import numpy as np

from preprocessing.coord_conversion import comoving_distance_mpc, radec_to_cartesian
from structure.config import CONFIG
from structure.density import build_density_field
from structure.grid import cic_assign, compute_grid_geometry, voxel_centers
from structure.lss import LSSCatalog


def survey_sample(n, rng):
    """
    Points uniform in volume inside a sky patch and the configured
    redshift range: a toy survey footprint.
    """

    lss = CONFIG["lss"]
    cosmology = CONFIG["cosmology"]

    d_min, d_max = comoving_distance_mpc(
        np.array([lss["min_redshift"], lss["max_redshift"]], float),
        H0=float(cosmology["H0"]),
        omega_m=float(cosmology["omega_m"]),
    )

    ra = rng.uniform(150.0, 210.0, n)
    dec = np.rad2deg(np.arcsin(rng.uniform(0.0, np.sin(np.deg2rad(50.0)), n)))
    distance = np.cbrt(rng.uniform(d_min ** 3, d_max ** 3, n))

    return LSSCatalog(
        ra=ra,
        dec=dec,
        redshift=np.zeros(n),
        weight=np.ones(n),
        positions=radec_to_cartesian(ra, dec, distance),
    )


def test_cic_conserves_weight_and_centroid():
    rng = np.random.default_rng(3)
    points = rng.uniform(-100.0, 100.0, size=(2000, 3))
    geometry = compute_grid_geometry(points, 32, padding_mpc=20.0)

    weights = rng.uniform(0.5, 2.0, len(points))
    grid = cic_assign(points, weights, geometry, chunk_size=700)

    assert np.isclose(grid.sum(), weights.sum())

    for axis in range(3):
        centers = voxel_centers(geometry, axis)
        shape = [1, 1, 1]
        shape[axis] = -1
        centroid = (grid * centers.reshape(shape)).sum() / grid.sum()
        expected = np.average(points[:, axis], weights=weights)

        # CIC preserves the first moment exactly away from edges.
        assert np.isclose(centroid, expected, atol=1e-6), (centroid, expected)


def test_uniform_survey_has_zero_mean_overdensity():
    rng = np.random.default_rng(5)

    randoms = survey_sample(600_000, rng)
    data = survey_sample(150_000, rng)

    geometry = compute_grid_geometry(randoms.positions, 64, padding_mpc=60.0)

    delta, mask, coverage, metadata = build_density_field(data, randoms, geometry)

    assert mask.any()
    assert np.all(delta[~mask] == 0.0)

    mean = float(delta[mask].mean())
    assert abs(mean) < 0.03, mean

    # No trend toward the footprint edge: low- and high-coverage
    # voxels have the same mean.
    edge = mask & (coverage < 0.8)
    interior = mask & (coverage >= 0.95)
    assert abs(float(delta[edge].mean()) - float(delta[interior].mean())) < 0.05


def test_injected_cluster_is_overdense():
    rng = np.random.default_rng(7)

    randoms = survey_sample(600_000, rng)
    data = survey_sample(150_000, rng)

    # A compact cluster at the middle of the footprint.
    centre = radec_to_cartesian([180.0], [25.0], [500.0])[0]
    cluster = centre + rng.normal(0.0, 4.0, size=(3000, 3))

    data = LSSCatalog(
        ra=np.concatenate([data.ra, np.full(3000, 180.0)]),
        dec=np.concatenate([data.dec, np.full(3000, 25.0)]),
        redshift=np.zeros(len(data) + 3000),
        weight=np.ones(len(data) + 3000),
        positions=np.vstack([data.positions, cluster]),
    )

    geometry = compute_grid_geometry(randoms.positions, 64, padding_mpc=60.0)
    delta, mask, _, _ = build_density_field(data, randoms, geometry)

    peak = np.unravel_index(np.argmax(delta), delta.shape)
    peak_position = np.array([voxel_centers(geometry, a)[peak[a]] for a in range(3)])

    assert np.linalg.norm(peak_position - centre) < 2 * geometry["voxel_size_mpc"]
    assert delta[peak] > 5.0


if __name__ == "__main__":
    tests = [
        test_cic_conserves_weight_and_centroid,
        test_uniform_survey_has_zero_mean_overdensity,
        test_injected_cluster_is_overdense,
    ]

    for test in tests:
        test()
        print(f"[PASS] {test.__name__}")

    print(f"\nALL {len(tests)} DENSITY TESTS PASSED")
