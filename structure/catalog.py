import numpy as np
from structure.config import CONFIG


def selection_mask(redshift, positions):
    """
    Selection for galaxies read from the full redshift catalog
    (config `selection`): finite position and redshift inside the
    configured range.
    """

    selection = CONFIG["selection"]

    min_z = float(selection["min_redshift"])
    max_z = float(selection["max_redshift"])

    if max_z <= min_z:
        raise ValueError("Invalid redshift selection.")

    return (
        np.isfinite(redshift)
        & np.isfinite(positions).all(axis=1)
        & (redshift > min_z)
        & (redshift <= max_z)
    )
