"""
Round-trip checks for the Unity export convention.

Simulates how Unity reads a Texture3D and how the volume shader maps a
local position to texture coordinates, and checks a galaxy lands in
the voxel that was binned from it.

Run: python -m tests.test_export
"""

import struct
import tempfile
from pathlib import Path

import numpy as np

from structure.export.unity import (
    UNITY_AXIS_FROM_CATALOG,
    grid_to_unity_texture_order,
    mpc_to_unity,
    read_volume_header,
    vector_mpc_to_unity,
    write_volume,
)
from structure.export.density import decode_density, encode_density
from structure.grid import bin_positions, compute_grid_geometry

N = 16
SCALE = 0.01


def unity_texel_of_flat_index(index, width, height):
    """Unity Texture3D: u fastest, then v, then w."""
    u = index % width
    v = (index // width) % height
    w = index // (width * height)
    return u, v, w


def shader_texel(position_unity, volume_size_unity, n):
    """Volume.shader: uv = positionOS + 0.5 on a unit cube scaled to size."""
    uv = position_unity / volume_size_unity + 0.5
    return tuple(np.floor(uv * n).astype(int))


def make_geometry(rng):
    points = rng.uniform(
        [-900.0, -400.0, 100.0],
        [700.0, 800.0, 1500.0],
        size=(500, 3),
    )
    return points, compute_grid_geometry(points, N)


def test_galaxy_and_volume_agree():
    rng = np.random.default_rng(1)
    points, geometry = make_geometry(rng)

    origin = geometry["grid_center_mpc"]
    size_unity = vector_mpc_to_unity(
        geometry["grid_maximum_mpc"] - geometry["grid_minimum_mpc"]
    ) * SCALE

    for galaxy in points[:50]:
        counts = bin_positions(galaxy[None, :], geometry)
        texture = grid_to_unity_texture_order(counts).ravel()

        flat = int(np.flatnonzero(texture)[0])
        texel_from_texture = unity_texel_of_flat_index(flat, N, N)

        position_unity = mpc_to_unity(galaxy, origin, SCALE)
        texel_from_shader = shader_texel(position_unity, size_unity, N)

        assert texel_from_texture == texel_from_shader, (
            texel_from_texture,
            texel_from_shader,
        )


def test_handedness_and_pole():
    mapping = np.zeros((3, 3))

    for unity_axis, catalog_axis in enumerate(UNITY_AXIS_FROM_CATALOG):
        mapping[unity_axis, catalog_axis] = 1.0

    # A reflection: right-handed catalog -> left-handed Unity.
    assert np.isclose(np.linalg.det(mapping), -1.0)

    pole = mpc_to_unity(np.array([0.0, 0.0, 1000.0]), np.zeros(3), SCALE)
    assert np.allclose(pole, [0.0, 10.0, 0.0])


def test_volume_header_round_trip():
    data = np.arange(4 * 3 * 2, dtype=np.uint8).reshape(2, 3, 4)

    with tempfile.TemporaryDirectory() as directory:
        path = Path(directory) / "volume.bin"
        write_volume(path, data, 0x54454257, 2)

        magic, version, width, height, depth = read_volume_header(path)

        assert (magic, version) == (0x54454257, 2)
        assert (width, height, depth) == (4, 3, 2)

        raw = path.read_bytes()
        assert len(raw) == struct.calcsize("<5I") + data.size
        assert raw[20:] == data.tobytes()


def test_density_encoding_round_trip():
    rng = np.random.default_rng(2)
    rho = np.concatenate([[0.0, 1.0], rng.lognormal(0.0, 1.0, 10_000)])

    encoded, log_max = encode_density(rho)
    decoded = decode_density(encoded, log_max)

    assert encoded.dtype == np.uint8
    assert decoded[0] == 0.0
    assert np.isclose(decoded.max(), rho.max(), rtol=1e-6)

    # Half a quantization step in log space.
    step = log_max / 255.0
    assert np.all(np.abs(np.log1p(decoded) - np.log1p(rho)) <= step / 2 + 1e-12)


if __name__ == "__main__":
    tests = [
        test_density_encoding_round_trip,
        test_galaxy_and_volume_agree,
        test_handedness_and_pole,
        test_volume_header_round_trip,
    ]

    for test in tests:
        test()
        print(f"[PASS] {test.__name__}")

    print(f"\nALL {len(tests)} EXPORT TESTS PASSED")
