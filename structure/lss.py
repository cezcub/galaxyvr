"""
DESI DR1 large-scale-structure (LSS) clustering catalogs.

Data and random catalogs share the survey's angular footprint,
completeness and radial selection n(z). Weighted data divided by
weighted randoms therefore cancels the survey selection, leaving the
galaxy overdensity.

Files (LSScats v1.5), e.g. for tracer BGS_BRIGHT, region NGC:
    BGS_BRIGHT_NGC_clustering.dat.fits
    BGS_BRIGHT_NGC_0_clustering.ran.fits
"""

from dataclasses import dataclass

import numpy as np
from astropy.io import fits

from preprocessing.coord_conversion import (
    comoving_distance_mpc,
    radec_to_cartesian,
)
from structure.config import CONFIG, PROJECT_ROOT

COLUMNS = ("RA", "DEC", "Z")


@dataclass
class LSSCatalog:
    ra: np.ndarray
    dec: np.ndarray
    redshift: np.ndarray
    weight: np.ndarray
    positions: np.ndarray  # (N, 3) Mpc: x_mpc, y_mpc, z_cart_mpc
    targetid: np.ndarray = None

    def __len__(self):
        return len(self.redshift)


def lss_settings():
    return CONFIG["lss"]


def catalog_directory():
    path = PROJECT_ROOT / lss_settings()["catalog_directory"]

    if not path.exists():
        raise FileNotFoundError(
            f"LSS catalog directory not found: {path}. See README for "
            "the DESI DR1 LSS files to download."
        )

    return path


def data_files():
    settings = lss_settings()
    tracer = settings["tracer"]

    return [
        catalog_directory() / f"{tracer}_{region}_clustering.dat.fits"
        for region in settings["regions"]
    ]


def random_files():
    settings = lss_settings()
    tracer = settings["tracer"]

    return [
        catalog_directory() / f"{tracer}_{region}_{index}_clustering.ran.fits"
        for region in settings["regions"]
        for index in settings["random_indices"]
    ]


def read_catalog(paths, with_targetid=False):
    """
    Read RA, DEC, Z, weight (and optionally TARGETID) from LSS FITS
    files, keeping only the configured redshift range.
    """

    settings = lss_settings()

    weight_column = settings.get("weight_column", "WEIGHT")
    min_z = float(settings["min_redshift"])
    max_z = float(settings["max_redshift"])

    parts = {name: [] for name in ("ra", "dec", "z", "w", "tid")}

    for path in paths:
        if not path.exists():
            raise FileNotFoundError(f"Missing LSS file: {path}")

        with fits.open(path, memmap=True) as hdul:
            table = hdul[1].data

            names = set(table.names)
            missing = {*COLUMNS, weight_column} - names

            if missing:
                raise ValueError(f"{path.name} lacks columns {sorted(missing)}")

            z = np.asarray(table["Z"], dtype=np.float64)
            keep = np.isfinite(z) & (z > min_z) & (z <= max_z)

            parts["ra"].append(np.asarray(table["RA"], dtype=np.float64)[keep])
            parts["dec"].append(np.asarray(table["DEC"], dtype=np.float64)[keep])
            parts["z"].append(z[keep])
            parts["w"].append(
                np.asarray(table[weight_column], dtype=np.float64)[keep]
            )

            if with_targetid:
                parts["tid"].append(
                    np.asarray(table["TARGETID"], dtype=np.uint64)[keep]
                )

        print(f"  {path.name}: {int(keep.sum()):,} objects in z range")

    ra = np.concatenate(parts["ra"])
    dec = np.concatenate(parts["dec"])
    redshift = np.concatenate(parts["z"])
    weight = np.concatenate(parts["w"])

    if not np.all(np.isfinite(weight)) or np.any(weight < 0):
        raise ValueError("Invalid LSS weights.")

    cosmology = CONFIG["cosmology"]

    distance = comoving_distance_mpc(
        redshift,
        H0=float(cosmology["H0"]),
        omega_m=float(cosmology["omega_m"]),
    )

    return LSSCatalog(
        ra=ra,
        dec=dec,
        redshift=redshift,
        weight=weight,
        positions=radec_to_cartesian(ra, dec, distance),
        targetid=np.concatenate(parts["tid"]) if with_targetid else None,
    )


def load_data():
    print("Loading LSS data catalogs...")
    return read_catalog(data_files(), with_targetid=True)


def load_randoms():
    print("Loading LSS random catalogs...")
    return read_catalog(random_files())
