"""
Export the cosmic-web geometry (structure/web_geometry.py) for Unity.

web.bin, little-endian:

    header   uint32 magic "DSIW", version,
             knotCount, filamentVertexCount, filamentSegmentCount,
             sheetVertexCount, sheetTriangleCount
    knots              knotCount            x float32[5]: x, y, z, radius, peakDelta
    filament vertices  filamentVertexCount  x float32[5]: x, y, z, radius, delta
    filament segments  filamentSegmentCount x uint32[2]:  vertex indices
    sheet vertices     sheetVertexCount     x float32[6]: x, y, z, nx, ny, nz
    sheet triangles    sheetTriangleCount   x uint32[3]:  vertex indices

Positions and radii are in Unity dataset-local units (as galaxies.bin);
normals are unit vectors in Unity axes.
"""

import struct

import numpy as np

from structure.config import OUTPUT_DIR
from structure.export.unity import (
    DATASET_ORIGIN_MPC,
    UNITY_AXIS_FROM_CATALOG,
    get_export_directory,
    get_metadata_directory,
    load_analysis_metadata,
    mpc_to_unity,
    unity_scale,
    write_json,
)
from structure.web_geometry import (
    extract_filaments,
    extract_knots,
    extract_sheets,
    survey_interior,
)

MAGIC = 0x57495344  # "DSIW" read as uint32
VERSION = 1
HEADER_FORMAT = "<7I"
HEADER_SIZE = struct.calcsize(HEADER_FORMAT)

WEB_FILENAME = "web.bin"


def index_to_unity(index_positions, analysis, scale):
    """Fractional voxel indices [ix, iy, iz] -> Unity dataset-local positions."""
    grid_min = np.asarray(analysis["grid_minimum_mpc"], dtype=np.float64)
    voxel = float(analysis["voxel_size_mpc"])
    mpc = grid_min + (np.asarray(index_positions, dtype=np.float64) + 0.5) * voxel
    return mpc_to_unity(mpc, DATASET_ORIGIN_MPC, scale)


def write_web(path, knots, filaments, sheets):
    """Write already-converted (Unity space) geometry; see module docstring."""

    knot_records = np.column_stack([knots[0], knots[1], knots[2]]).astype("<f4")
    filament_records = np.column_stack([filaments[0], filaments[1], filaments[2]]).astype("<f4")
    segment_records = np.asarray(filaments[3], dtype="<u4").reshape(-1, 2)
    sheet_records = np.column_stack([sheets[0], sheets[1]]).astype("<f4")
    triangle_records = np.asarray(sheets[2], dtype="<u4").reshape(-1, 3)

    if len(segment_records) and segment_records.max() >= len(filament_records):
        raise ValueError("Filament segment refers to a missing vertex.")
    if len(triangle_records) and triangle_records.max() >= len(sheet_records):
        raise ValueError("Sheet triangle refers to a missing vertex.")

    temporary = path.with_suffix(path.suffix + ".tmp")

    with open(temporary, "wb") as f:
        f.write(struct.pack(
            HEADER_FORMAT, MAGIC, VERSION,
            len(knot_records), len(filament_records), len(segment_records),
            len(sheet_records), len(triangle_records),
        ))
        for block in (knot_records, filament_records, segment_records, sheet_records, triangle_records):
            np.ascontiguousarray(block).tofile(f)

    temporary.replace(path)
    return path


def read_web(path):
    """Inverse of write_web (used by tests)."""
    data = open(path, "rb").read()
    magic, version, nk, nv, ns, nsv, nt = struct.unpack_from(HEADER_FORMAT, data)
    if magic != MAGIC or version != VERSION:
        raise ValueError("Not a web.bin file of this version.")

    offset = HEADER_SIZE

    def take(count, width, dtype):
        nonlocal offset
        size = count * width * np.dtype(dtype).itemsize
        block = np.frombuffer(data, dtype=dtype, count=count * width, offset=offset).reshape(count, width)
        offset += size
        return block

    result = {
        "knots": take(nk, 5, "<f4"),
        "filament_vertices": take(nv, 5, "<f4"),
        "filament_segments": take(ns, 2, "<u4"),
        "sheet_vertices": take(nsv, 6, "<f4"),
        "sheet_triangles": take(nt, 3, "<u4"),
    }

    if offset != len(data):
        raise ValueError("web.bin size does not match its header.")

    return result


def export_web():

    print("\n=== BUILDING COSMIC-WEB GEOMETRY ===\n")

    analysis = load_analysis_metadata()
    scale = unity_scale()
    voxel_unity = float(analysis["voxel_size_mpc"]) * scale

    classes = np.load(OUTPUT_DIR / "structure_map.npy")
    delta = np.load(OUTPUT_DIR / "density_contrast.npy")
    interior = survey_interior(np.load(OUTPUT_DIR / "survey_mask.npy"))

    knots = extract_knots(classes, delta, interior)
    print(f"Knots: {len(knots.radii):,}")

    filaments = extract_filaments(classes, delta, interior)
    print(f"Filament spines: {len(filaments.radii):,} points, {len(filaments.segments):,} segments")

    sheets = extract_sheets(classes, interior)
    print(f"Sheet walls: {len(sheets.positions):,} vertices, {len(sheets.triangles):,} triangles")

    path = write_web(
        get_export_directory() / WEB_FILENAME,
        (index_to_unity(knots.positions, analysis, scale),
         knots.radii * voxel_unity,
         knots.peak_delta),
        (index_to_unity(filaments.positions, analysis, scale),
         filaments.radii * voxel_unity,
         filaments.delta,
         filaments.segments),
        (index_to_unity(sheets.positions, analysis, scale),
         sheets.normals[:, list(UNITY_AXIS_FROM_CATALOG)],
         sheets.triangles),
    )

    write_json(get_metadata_directory() / "web_metadata.json", {
        "method": (
            "Knots: connected T-web knot regions. Filaments: skeleton of the "
            "filament + knot region (skimage.morphology.skeletonize), spurs "
            "pruned, smoothed. Sheets: marching-cubes boundary of the "
            "non-void region (smoothed indicator, level 0.5)."
        ),
        "knots": int(len(knots.radii)),
        "filament_vertices": int(len(filaments.radii)),
        "filament_segments": int(len(filaments.segments)),
        "sheet_vertices": int(len(sheets.positions)),
        "sheet_triangles": int(len(sheets.triangles)),
        "file_size_bytes": path.stat().st_size,
    })

    print(f"Output: {path} ({path.stat().st_size / 1e6:.1f} MB)")
    return path


if __name__ == "__main__":
    export_web()
