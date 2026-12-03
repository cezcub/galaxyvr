import numpy as np
import pandas as pd
from structure.config import CONFIG, INPUT_FILE

COLUMNS = ["Z", "x_mpc", "y_mpc", "z_cart_mpc"]


def selection_mask(redshift, positions):
    """
    The one galaxy selection used by analysis and export.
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


def load_galaxies():

    print(f"Loading catalog: {INPUT_FILE}")

    df = pd.read_parquet(INPUT_FILE, columns=COLUMNS)

    valid = selection_mask(
        df["Z"].to_numpy(dtype=np.float64),
        get_positions(df),
    )

    df = df.loc[valid].reset_index(drop=True)

    print(f"Retained galaxies: {len(df):,}")

    return df


def get_positions(df):

    return df[
        ["x_mpc", "y_mpc", "z_cart_mpc"]
    ].to_numpy(dtype=np.float64)
