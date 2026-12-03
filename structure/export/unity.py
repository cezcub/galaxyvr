"""
Unity coordinate convention and binary helpers shared by every exporter.

Catalog coordinates are right-handed equatorial Cartesian (Mpc):
    x_mpc, y_mpc in the equatorial plane, z_cart_mpc toward the
    north celestial pole.

Unity is left-handed and Y-up. Swapping the catalog y and z axes both
flips handedness (so the sky is not mirrored) and puts the north
celestial pole on Unity +Y:

    unity_x = (x_mpc      - origin_x) * scale
    unity_y = (z_cart_mpc - origin_z) * scale
    unity_z = (y_mpc      - origin_y) * scale

The dataset origin is the observer (Earth, catalog position 0), so a
viewer standing at the dataset origin sees the sky as from Earth. The
analysis volume is placed at its own centre within that frame.
"""

import json
import struct

import numpy as np

from structure.config import CONFIG, OUTPUT_DIR, get_path

# Catalog column index for each Unity axis (x, y, z).
UNITY_AXIS_FROM_CATALOG = (0, 2, 1)

AXIS_MAPPING = {
    "unity_x": "x_mpc",
    "unity_y": "z_cart_mpc",
    "unity_z": "y_mpc",
}

VOLUME_HEADER_FORMAT = "<5I"  # magic, version, nx, ny, nz
VOLUME_HEADER_SIZE = struct.calcsize(VOLUME_HEADER_FORMAT)

ANALYSIS_METADATA_FILE = OUTPUT_DIR / "density_metadata.json"

# Dataset origin in catalog Mpc: the observer.
DATASET_ORIGIN_MPC = np.zeros(3)


def get_export_directory():
    directory = get_path("unity_export_directory")
    directory.mkdir(parents=True, exist_ok=True)
    return directory


def get_metadata_directory():
    directory = get_export_directory() / "Metadata"
    directory.mkdir(parents=True, exist_ok=True)
    return directory


def unity_scale():
    scale = float(CONFIG["visualization"]["unity_units_per_mpc"])

    if not np.isfinite(scale) or scale <= 0:
        raise ValueError("unity_units_per_mpc must be positive.")

    return scale


def mpc_to_unity(positions_mpc, origin_mpc, scale):
    """
    (N, 3) catalog Mpc -> (N, 3) Unity local coordinates.
    """

    positions_mpc = np.asarray(positions_mpc, dtype=np.float64)
    origin_mpc = np.asarray(origin_mpc, dtype=np.float64)

    shifted = positions_mpc - origin_mpc

    return shifted[..., list(UNITY_AXIS_FROM_CATALOG)] * scale


def vector_mpc_to_unity(vector_mpc):
    """
    Reorder a 3-vector (e.g. a size) into Unity axis order.
    """

    vector_mpc = np.asarray(vector_mpc, dtype=np.float64)
    return vector_mpc[list(UNITY_AXIS_FROM_CATALOG)]


def grid_to_unity_texture_order(grid):
    """
    Analysis grids are indexed [ix, iy, iz] over
    (x_mpc, y_mpc, z_cart_mpc).

    Unity Texture3D data is laid out with texture u fastest, then v,
    then w, where (u, v, w) follow Unity local (x, y, z) =
    (ix, iz, iy). In C order that is an array indexed [w, v, u] =
    [iy, iz, ix], i.e. grid.transpose(1, 2, 0).
    """

    grid = np.asarray(grid)

    if grid.ndim != 3:
        raise ValueError("Grid must be 3D.")

    return np.ascontiguousarray(grid.transpose(1, 2, 0))


def write_volume(path, data, magic, version):
    """
    Write a volume already in Unity texture order (indexed [w, v, u]).

    Header (little-endian uint32): magic, version, nx, ny, nz
    where nx, ny, nz are the Unity texture width, height, depth.
    """

    data = np.ascontiguousarray(data)
    depth, height, width = data.shape

    temporary = path.with_suffix(path.suffix + ".tmp")

    with open(temporary, "wb") as f:
        f.write(
            struct.pack(
                VOLUME_HEADER_FORMAT,
                magic,
                version,
                width,
                height,
                depth,
            )
        )
        data.tofile(f)

    expected = VOLUME_HEADER_SIZE + data.nbytes

    if temporary.stat().st_size != expected:
        raise IOError(f"Size verification failed for {path.name}.")

    temporary.replace(path)

    return path


def read_volume_header(path):
    with open(path, "rb") as f:
        return struct.unpack(
            VOLUME_HEADER_FORMAT,
            f.read(VOLUME_HEADER_SIZE),
        )


def load_analysis_metadata():
    """
    Grid definition written by structure/pipeline.py.
    """

    if not ANALYSIS_METADATA_FILE.exists():
        raise FileNotFoundError(
            f"{ANALYSIS_METADATA_FILE} not found. "
            "Run the analysis (python -m structure.pipeline) first."
        )

    with open(ANALYSIS_METADATA_FILE, "r", encoding="utf-8") as f:
        return json.load(f)


def write_json(path, payload):
    temporary = path.with_suffix(path.suffix + ".tmp")

    with open(temporary, "w", encoding="utf-8") as f:
        json.dump(payload, f, indent=4, allow_nan=False)

    temporary.replace(path)

    return path


def as_vector3(values):
    """
    Unity JsonUtility reads Vector3 as {"x":..,"y":..,"z":..}.
    """

    values = [float(v) for v in values]
    return {"x": values[0], "y": values[1], "z": values[2]}
