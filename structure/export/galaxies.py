"""
Galaxies shown in VR, from two sources:

1. LSS galaxies: the DESI LSS sample the cosmic web was computed from
   (output/lss_galaxies.npz), so galaxies and the web volume agree.
2. Survey galaxies: the full redshift catalog beyond the LSS redshift
   range, so the rest of DESI stays visible around the web volume.

Positions are Unity local coordinates relative to the observer (Earth).
"""

import struct

import numpy as np
import pyarrow.parquet as pq

from structure.catalog import selection_mask
from structure.config import CONFIG, INPUT_FILE, OUTPUT_DIR
from structure.export.unity import (
    AXIS_MAPPING,
    DATASET_ORIGIN_MPC,
    get_export_directory,
    get_metadata_directory,
    mpc_to_unity,
    unity_scale,
    write_json,
)

MAGIC = b"DSIG"

# Version 3: positions relative to the observer (dataset origin).
VERSION = 3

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

LSS_INPUT = OUTPUT_DIR / "lss_galaxies.npz"


def to_records(positions_mpc, redshift, targetid, scale):

    unity = mpc_to_unity(positions_mpc, DATASET_ORIGIN_MPC, scale)

    records = np.empty(len(unity), dtype=RECORD_DTYPE)
    records["x"] = unity[:, 0]
    records["y"] = unity[:, 1]
    records["z"] = unity[:, 2]
    records["redshift"] = redshift
    records["targetid"] = targetid

    return records


def sample_indices(count, budget, rng):

    if budget is None or budget <= 0 or budget >= count:
        return np.arange(count)

    return np.sort(rng.choice(count, size=int(budget), replace=False))


def collect_lss_galaxies(scale, budget, rng):

    if not LSS_INPUT.exists():
        raise FileNotFoundError(
            f"{LSS_INPUT} not found. Run the analysis pipeline first."
        )

    lss = np.load(LSS_INPUT)
    positions = lss["positions"]

    chosen = sample_indices(len(positions), budget, rng)

    records = to_records(
        positions[chosen],
        lss["redshift"][chosen],
        lss["targetid"][chosen],
        scale,
    )

    return records, len(positions)


def iter_survey_batches(parquet_file, columns, min_redshift):

    for batch in parquet_file.iter_batches(
        batch_size=BATCH_SIZE,
        columns=columns,
    ):
        redshift = batch.column("Z").to_numpy(zero_copy_only=False)

        positions = np.column_stack([
            batch.column(name).to_numpy(zero_copy_only=False)
            for name in ("x_mpc", "y_mpc", "z_cart_mpc")
        ]).astype(np.float64, copy=False)

        # Beyond the LSS range, so the two sources never overlap.
        valid = selection_mask(redshift, positions) & (redshift > min_redshift)

        yield batch, redshift, positions, valid


def collect_survey_galaxies(scale, budget, rng, min_redshift):

    parquet_file = pq.ParquetFile(INPUT_FILE)

    columns = ["TARGETID", "Z", "x_mpc", "y_mpc", "z_cart_mpc"]

    missing = [c for c in columns if c not in parquet_file.schema_arrow.names]

    if missing:
        raise ValueError(f"Missing Parquet columns: {missing}")

    valid_count = sum(
        int(np.count_nonzero(valid))
        for _, _, _, valid in iter_survey_batches(
            parquet_file, ["Z", "x_mpc", "y_mpc", "z_cart_mpc"], min_redshift
        )
    )

    chosen = sample_indices(valid_count, budget, rng)

    parts = []
    seen = 0

    for batch, redshift, positions, valid in iter_survey_batches(
        parquet_file, columns, min_redshift
    ):
        n_valid = int(np.count_nonzero(valid))

        lo = np.searchsorted(chosen, seen)
        hi = np.searchsorted(chosen, seen + n_valid)
        local = chosen[lo:hi] - seen

        seen += n_valid

        if len(local) == 0:
            continue

        rows = np.flatnonzero(valid)[local]

        targetid = batch.column("TARGETID").to_numpy(
            zero_copy_only=False
        ).astype(np.uint64, copy=False)

        parts.append(
            to_records(positions[rows], redshift[rows], targetid[rows], scale)
        )

    records = np.concatenate(parts) if parts else np.empty(0, RECORD_DTYPE)

    if len(records) != len(chosen):
        raise RuntimeError("Survey galaxy sampling did not complete.")

    return records, valid_count


def write_binary(records, output):

    temporary = output.with_suffix(output.suffix + ".tmp")

    with open(temporary, "wb") as f:
        f.write(struct.pack(HEADER_FORMAT, MAGIC, VERSION, len(records)))
        records.tofile(f)

    if temporary.stat().st_size != HEADER_SIZE + len(records) * RECORD_SIZE:
        raise IOError("Galaxy binary file size verification failed.")

    temporary.replace(output)


def redshift_stats(records):
    if len(records) == 0:
        return None

    return {
        "minimum": float(records["redshift"].min()),
        "maximum": float(records["redshift"].max()),
        "mean": float(records["redshift"].mean()),
    }


def export_galaxies():

    print("\n=== DESI GALAXY EXPORT ===\n")

    settings = CONFIG["visualization"]
    scale = unity_scale()
    rng = np.random.default_rng(int(settings.get("random_seed", 42)))

    lss_max_z = float(CONFIG["lss"]["max_redshift"])

    print("LSS galaxies (cosmic-web sample)...")
    lss_records, lss_total = collect_lss_galaxies(
        scale, settings.get("max_lss_galaxies"), rng
    )

    print(f"Survey galaxies beyond z = {lss_max_z}...")
    survey_records, survey_total = collect_survey_galaxies(
        scale, settings.get("max_survey_galaxies"), rng, lss_max_z
    )

    # LSS galaxies first: index < lss_count identifies the source.
    records = np.concatenate([lss_records, survey_records])

    if not np.isfinite(
        np.column_stack([records["x"], records["y"], records["z"]])
    ).all():
        raise ValueError("Invalid transformed galaxy coordinates.")

    binary_output = get_export_directory() / "galaxies.bin"
    write_binary(records, binary_output)

    write_json(
        get_metadata_directory() / "galaxies_metadata.json",
        {
            "format": "DESI_GALAXIES",
            "version": VERSION,
            "binary_file": binary_output.name,
            "header": "char[4] magic 'DSIG', uint32 version, uint32 count",
            "record_size_bytes": RECORD_SIZE,
            "header_size_bytes": HEADER_SIZE,
            "endianness": "little",
            "fields": [
                {"name": "x", "type": "float32", "offset": 0},
                {"name": "y", "type": "float32", "offset": 4},
                {"name": "z", "type": "float32", "offset": 8},
                {"name": "redshift", "type": "float32", "offset": 12},
                {"name": "targetid", "type": "uint64", "offset": 16},
            ],
            "position_space": (
                "Unity local coordinates relative to the observer; "
                "see spatial_metadata.json"
            ),
            "unity_units_per_mpc": scale,
            "origin_mpc": DATASET_ORIGIN_MPC.tolist(),
            "axis_mapping": AXIS_MAPPING,
            "sources": [
                {
                    "name": "lss",
                    "description": "DESI DR1 LSS galaxies used for the cosmic web",
                    "first_record": 0,
                    "count": int(len(lss_records)),
                    "available": int(lss_total),
                    "redshift_statistics": redshift_stats(lss_records),
                },
                {
                    "name": "survey",
                    "description": f"Full redshift catalog, z > {lss_max_z}",
                    "first_record": int(len(lss_records)),
                    "count": int(len(survey_records)),
                    "available": int(survey_total),
                    "redshift_statistics": redshift_stats(survey_records),
                },
            ],
            "exported_galaxies": int(len(records)),
        },
    )

    print("\n=== GALAXY EXPORT COMPLETE ===")
    print(f"LSS: {len(lss_records):,} of {lss_total:,}")
    print(f"Survey: {len(survey_records):,} of {survey_total:,}")
    print(f"Binary: {binary_output}")


if __name__ == "__main__":
    export_galaxies()
