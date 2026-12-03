import struct

import numpy as np
import pyarrow.parquet as pq

from structure.catalog import selection_mask
from structure.config import CONFIG, INPUT_FILE
from structure.export.unity import (
    AXIS_MAPPING,
    get_export_directory,
    get_metadata_directory,
    load_analysis_metadata,
    mpc_to_unity,
    unity_scale,
    write_json,
)

MAGIC = b"DSIG"

# Version 2: positions are Unity local coordinates using the
# (x, z_cart, y) axis mapping in structure/export/unity.py.
VERSION = 2

HEADER_FORMAT = "<4sII"
HEADER_SIZE = struct.calcsize(HEADER_FORMAT)

RECORD_DTYPE = np.dtype([
    ("x", "<f4"),
    ("y", "<f4"),
    ("z", "<f4"),
    ("redshift", "<f4"),
    ("targetid", "<u8"),
], align=False)

RECORD_SIZE = RECORD_DTYPE.itemsize

BATCH_SIZE = 1_000_000

COLUMNS = ["TARGETID", "Z", "x_mpc", "y_mpc", "z_cart_mpc"]


def iter_valid_batches(parquet_file, columns):

    for batch in parquet_file.iter_batches(
        batch_size=BATCH_SIZE,
        columns=columns,
    ):
        redshift = batch.column("Z").to_numpy(zero_copy_only=False)

        positions = np.column_stack([
            batch.column(name).to_numpy(zero_copy_only=False)
            for name in ("x_mpc", "y_mpc", "z_cart_mpc")
        ]).astype(np.float64, copy=False)

        valid = selection_mask(redshift, positions)

        yield batch, redshift, positions, valid


def count_valid(parquet_file):

    total = 0

    for _, _, _, valid in iter_valid_batches(
        parquet_file,
        ["Z", "x_mpc", "y_mpc", "z_cart_mpc"],
    ):
        total += int(np.count_nonzero(valid))

    return total


def collect_galaxies(origin, scale, expected_count):

    print("Reading DESI galaxy catalog...")

    parquet_file = pq.ParquetFile(INPUT_FILE)

    missing = [
        c for c in COLUMNS
        if c not in parquet_file.schema_arrow.names
    ]

    if missing:
        raise ValueError(f"Missing Parquet columns: {missing}")

    valid_count = count_valid(parquet_file)

    if valid_count != expected_count:
        raise RuntimeError(
            f"Catalog has {valid_count:,} selected galaxies but the "
            f"analysis grid was built from {expected_count:,}. "
            "Re-run the analysis pipeline."
        )

    settings = CONFIG["visualization"]
    max_galaxies = settings.get("max_galaxies")
    rng = np.random.default_rng(int(settings.get("random_seed", 42)))

    if max_galaxies is None or max_galaxies <= 0 \
            or max_galaxies >= valid_count:
        chosen = np.arange(valid_count)
    else:
        chosen = np.sort(
            rng.choice(valid_count, size=int(max_galaxies), replace=False)
        )

    records = np.empty(len(chosen), dtype=RECORD_DTYPE)

    written = 0
    seen = 0

    for batch, redshift, positions, valid in iter_valid_batches(
        parquet_file,
        COLUMNS,
    ):
        n_valid = int(np.count_nonzero(valid))

        # Chosen indices that fall inside this batch's valid rows.
        lo = np.searchsorted(chosen, seen)
        hi = np.searchsorted(chosen, seen + n_valid)
        local = chosen[lo:hi] - seen

        seen += n_valid

        if len(local) == 0:
            continue

        rows = np.flatnonzero(valid)[local]

        unity = mpc_to_unity(positions[rows], origin, scale)

        targetid = batch.column("TARGETID").to_numpy(
            zero_copy_only=False
        ).astype(np.uint64, copy=False)

        block = records[written:written + len(rows)]
        block["x"] = unity[:, 0]
        block["y"] = unity[:, 1]
        block["z"] = unity[:, 2]
        block["redshift"] = redshift[rows]
        block["targetid"] = targetid[rows]

        written += len(rows)

        print(f"Selected {written:,}/{len(chosen):,}", end="\r")

    print()

    if written != len(chosen):
        raise RuntimeError("Galaxy sampling did not complete.")

    if not np.isfinite(
        np.column_stack([records["x"], records["y"], records["z"]])
    ).all():
        raise ValueError("Invalid transformed galaxy coordinates.")

    return records, valid_count


def write_binary(records, output):

    temporary = output.with_suffix(output.suffix + ".tmp")

    with open(temporary, "wb") as f:
        f.write(struct.pack(HEADER_FORMAT, MAGIC, VERSION, len(records)))
        records.tofile(f)

    if temporary.stat().st_size != HEADER_SIZE + len(records) * RECORD_SIZE:
        raise IOError("Galaxy binary file size verification failed.")

    temporary.replace(output)


def export_galaxies():

    print("\n=== DESI GALAXY EXPORT ===\n")

    analysis = load_analysis_metadata()
    origin = np.asarray(analysis["grid_center_mpc"], dtype=np.float64)
    scale = unity_scale()

    records, valid_count = collect_galaxies(
        origin,
        scale,
        int(analysis["galaxy_count"]),
    )

    binary_output = get_export_directory() / "galaxies.bin"
    write_binary(records, binary_output)

    write_json(
        get_metadata_directory() / "galaxies_metadata.json",
        {
            "format": "DESI_GALAXIES",
            "version": VERSION,
            "binary_file": binary_output.name,
            "source": INPUT_FILE.name,
            "total_valid_galaxies": int(valid_count),
            "exported_galaxies": int(len(records)),
            "sampled": len(records) < valid_count,
            "record_size_bytes": RECORD_SIZE,
            "header_size_bytes": HEADER_SIZE,
            "header": "char[4] magic 'DSIG', uint32 version, uint32 count",
            "endianness": "little",
            "fields": [
                {"name": "x", "type": "float32", "offset": 0},
                {"name": "y", "type": "float32", "offset": 4},
                {"name": "z", "type": "float32", "offset": 8},
                {"name": "redshift", "type": "float32", "offset": 12},
                {"name": "targetid", "type": "uint64", "offset": 16},
            ],
            "position_space": (
                "Unity local coordinates; see spatial_metadata.json"
            ),
            "unity_units_per_mpc": scale,
            "origin_mpc": origin.tolist(),
            "axis_mapping": AXIS_MAPPING,
            "redshift_statistics": {
                "minimum": float(records["redshift"].min()),
                "maximum": float(records["redshift"].max()),
                "mean": float(records["redshift"].mean()),
            },
        },
    )

    print("\n=== GALAXY EXPORT COMPLETE ===")
    print(f"Valid: {valid_count:,}")
    print(f"Exported: {len(records):,}")
    print(f"Binary: {binary_output}")


if __name__ == "__main__":
    export_galaxies()
