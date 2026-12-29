import numpy as np
import astropy.units as u
from astropy.cosmology import FlatLambdaCDM


def comoving_distance_mpc(redshift, H0=70.0, omega_m=0.3):
    """
    Comoving distance in Mpc.

    Evaluated exactly on a fine redshift grid and interpolated, which is
    accurate to far below a voxel and fast for tens of millions of
    objects (randoms).
    """

    redshift = np.asarray(redshift, dtype=np.float64)

    if redshift.size == 0:
        return redshift.copy()

    cosmology = FlatLambdaCDM(H0=H0 * u.km / u.s / u.Mpc, Om0=omega_m)

    z_max = max(float(np.nanmax(redshift)), 1e-6)
    z_grid = np.linspace(0.0, z_max * 1.0001, 8192)

    distance_grid = cosmology.comoving_distance(z_grid).to_value(u.Mpc)

    return np.interp(redshift, z_grid, distance_grid)


def radec_to_cartesian(ra_deg, dec_deg, distance_mpc):
    """
    Right-handed equatorial Cartesian coordinates (Mpc):
    x toward RA=0, z toward the north celestial pole.
    """

    ra = np.deg2rad(np.asarray(ra_deg, dtype=np.float64))
    dec = np.deg2rad(np.asarray(dec_deg, dtype=np.float64))
    distance = np.asarray(distance_mpc, dtype=np.float64)

    cos_dec = np.cos(dec)

    return np.column_stack([
        distance * cos_dec * np.cos(ra),
        distance * cos_dec * np.sin(ra),
        distance * np.sin(dec),
    ])


def add_3d_positions(catalog, H0=70.0, omega_m=0.3):

    required = {"RA", "DEC", "Z"}
    missing = required.difference(catalog.columns)
    if missing:
        raise ValueError(f"Missing required columns: {sorted(missing)}")

    ra = catalog["RA"].to_numpy(dtype=np.float64)
    dec = catalog["DEC"].to_numpy(dtype=np.float64)
    redshift = catalog["Z"].to_numpy(dtype=np.float64)

    valid = (
        np.isfinite(ra)
        & np.isfinite(dec)
        & np.isfinite(redshift)
        & (ra >= 0.0)
        & (ra < 360.0)
        & (dec >= -90.0)
        & (dec <= 90.0)
        & (redshift >= 0.0)
    )

    if not np.all(valid):
        raise ValueError(
            f"Input contains {(~valid).sum()} invalid coordinate/redshift rows.")

    distance_mpc = comoving_distance_mpc(redshift, H0=H0, omega_m=omega_m)
    xyz = radec_to_cartesian(ra, dec, distance_mpc)

    result = catalog.copy()

    result["comoving_distance_mpc"] = distance_mpc
    result["x_mpc"] = xyz[:, 0]
    result["y_mpc"] = xyz[:, 1]
    result["z_cart_mpc"] = xyz[:, 2]

    return result
