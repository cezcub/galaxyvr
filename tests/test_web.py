import tempfile
import traceback
from pathlib import Path

import numpy as np

from structure.export.unity import mpc_to_unity
from structure.export.web import index_to_unity, read_web, write_web
from structure.web_geometry import (
    FILAMENT,
    KNOT,
    SHEET,
    VOID,
    extract_filaments,
    extract_knots,
    extract_sheets,
    survey_interior,
)

N = 48
CENTRE = N // 2

passed = 0
failed = 0


def run_test(name, test_function):

    global passed, failed

    print(f"\nRunning: {name}")

    try:
        test_function()
        print("[PASS]", name)
        passed += 1

    except Exception as error:
        print("[FAIL]", name)
        print(f"Reason: {error}")
        traceback.print_exc()
        failed += 1


def empty_grid():
    classes = np.full((N, N, N), VOID, dtype=np.uint8)
    delta = np.zeros((N, N, N), dtype=np.float32)
    interior = survey_interior(np.ones((N, N, N), dtype=bool))
    return classes, delta, interior


def add_tube_x(classes, y, z, x0, x1, radius=1.5):
    """Filament along x from x0 to x1 (inclusive)."""
    _, yy, zz = np.indices(classes.shape)
    tube = (yy - y) ** 2 + (zz - z) ** 2 <= radius ** 2
    tube[:x0] = False
    tube[x1 + 1:] = False
    classes[tube] = FILAMENT


def test_knot_centre_and_radius():
    classes, delta, interior = empty_grid()

    xx, yy, zz = np.indices(classes.shape)
    ball = (xx - 20) ** 2 + (yy - 22) ** 2 + (zz - 25) ** 2 <= 3 ** 2
    classes[ball] = KNOT
    delta[ball] = 5.0

    knots = extract_knots(classes, delta, interior)

    assert len(knots.radii) == 1, f"expected 1 knot, got {len(knots.radii)}"
    assert np.allclose(knots.positions[0], [20, 22, 25], atol=1e-6)
    assert abs(knots.radii[0] - np.cbrt(3 * ball.sum() / (4 * np.pi))) < 1e-6
    assert knots.peak_delta[0] == 5.0


def test_straight_filament_becomes_one_line():
    classes, delta, interior = empty_grid()
    add_tube_x(classes, CENTRE, CENTRE, 6, 41)

    f = extract_filaments(classes, delta, interior)

    assert len(f.segments) > 0, "no filament found"
    # Every point lies on the tube's axis.
    assert np.abs(f.positions[:, 1] - CENTRE).max() < 1.01
    assert np.abs(f.positions[:, 2] - CENTRE).max() < 1.01
    # One branch spanning (nearly) the whole tube.
    assert len(f.radii) - len(f.segments) == 1, "expected a single branch"
    length = np.linalg.norm(f.positions[f.segments[:, 0]] - f.positions[f.segments[:, 1]], axis=1).sum()
    assert length > 0.8 * 35, f"filament too short: {length:.1f}"
    # Radius ~ distance to the tube's edge.
    assert 1.0 <= np.median(f.radii) <= 2.5


def test_short_twigs_are_pruned_long_branches_kept():
    classes, delta, interior = empty_grid()
    add_tube_x(classes, CENTRE, CENTRE, 6, 41)

    # A long side branch along y (kept) and a short one along z (pruned).
    classes[24, CENTRE:CENTRE + 16, CENTRE - 1:CENTRE + 2] = FILAMENT
    classes[32, CENTRE - 1:CENTRE + 2, CENTRE:CENTRE + 4] = FILAMENT

    f = extract_filaments(classes, delta, interior, spur_voxels=4)

    branches = len(f.radii) - len(f.segments)
    assert branches == 3, f"expected 3 branches (main split by the junction + side), got {branches}"
    assert f.positions[:, 1].max() > CENTRE + 10, "long side branch should be kept"
    assert f.positions[:, 2].max() < CENTRE + 2, "short twig should be pruned"


def test_sheet_walls_surround_the_non_void_region():
    classes, delta, interior = empty_grid()
    classes[:, :, 20:28] = SHEET   # slab, 8 voxels thick

    s = extract_sheets(classes, interior, step=1)

    assert len(s.triangles) > 0
    z = s.positions[:, 2]
    # Iso-surface at the slab faces (between voxel 19|20 and 27|28).
    assert np.all((np.abs(z - 19.5) < 1.0) | (np.abs(z - 27.5) < 1.0)), (z.min(), z.max())
    assert np.allclose(np.linalg.norm(s.normals, axis=1), 1.0, atol=1e-5)


def test_survey_edge_is_excluded():
    classes, delta, interior = empty_grid()
    classes[:] = FILAMENT
    mask = np.zeros_like(interior)
    mask[10:30, 10:30, 10:30] = True

    knots = extract_knots(np.full_like(classes, KNOT), delta, survey_interior(mask))
    assert len(knots.radii) == 1
    assert np.all(knots.positions[0] > 10) and np.all(knots.positions[0] < 29)


def test_web_file_round_trip_and_coordinates():
    analysis = {"grid_minimum_mpc": [-100.0, -50.0, 10.0], "voxel_size_mpc": 5.0}
    scale = 0.01

    # Voxel (2, 3, 4) has its centre at grid_min + 2.5, 3.5, 4.5 voxels.
    expected = mpc_to_unity(np.array([[-87.5, -32.5, 32.5]]), np.zeros(3), scale)
    assert np.allclose(index_to_unity(np.array([[2, 3, 4]]), analysis, scale), expected)

    knots = (np.array([[1.0, 2.0, 3.0]]), np.array([0.5]), np.array([7.0]))
    filaments = (np.array([[0, 0, 0], [1, 0, 0], [2, 0, 0]], float), np.array([0.1, 0.2, 0.3]),
                 np.array([1.0, 2.0, 3.0]), np.array([[0, 1], [1, 2]]))
    sheets = (np.array([[0, 0, 0], [1, 0, 0], [0, 1, 0]], float), np.array([[0, 0, 1]] * 3, float),
              np.array([[0, 1, 2]]))

    with tempfile.TemporaryDirectory() as directory:
        path = write_web(Path(directory) / "web.bin", knots, filaments, sheets)
        data = read_web(path)

    assert np.allclose(data["knots"], [[1, 2, 3, 0.5, 7]])
    assert np.allclose(data["filament_vertices"][:, 3], [0.1, 0.2, 0.3])
    assert data["filament_segments"].tolist() == [[0, 1], [1, 2]]
    assert data["sheet_triangles"].tolist() == [[0, 1, 2]]
    assert np.allclose(data["sheet_vertices"][:, 5], 1.0)


if __name__ == "__main__":
    tests = [
        test_knot_centre_and_radius,
        test_straight_filament_becomes_one_line,
        test_short_twigs_are_pruned_long_branches_kept,
        test_sheet_walls_surround_the_non_void_region,
        test_survey_edge_is_excluded,
        test_web_file_round_trip_and_coordinates,
    ]

    for test in tests:
        run_test(test.__name__, test)

    print("\n======================================")
    print(f"PASSED: {passed}   FAILED: {failed}")
    print("======================================")

    if failed:
        raise SystemExit(1)
    print("ALL WEB TESTS PASSED")
