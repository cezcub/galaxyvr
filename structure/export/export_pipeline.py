"""
Build every Unity product into StreamingAssets/DESI_DR1.

    python -m structure.export.export_pipeline              # analysis + export
    python -m structure.export.export_pipeline --skip-analysis

Running the analysis first guarantees the density volume, the T-web
volume and the galaxy positions all come from the same grid.
"""

import argparse

from structure.export.density import export_density
from structure.export.galaxies import export_galaxies
from structure.export.metadata import export_metadata
from structure.export.tweb import export_tweb
from structure.export.web import export_web


def run_pipeline(skip_analysis=False):

    if not skip_analysis:
        from structure.pipeline import run_pipeline as run_analysis
        run_analysis()

    print("\n========================================")
    print("       DESI VR EXPORT PIPELINE")
    print("========================================")

    exporters = [
        ("Density Field", export_density),
        ("T-Web Classification", export_tweb),
        ("Cosmic-Web Geometry", export_web),
        ("Galaxy Catalog", export_galaxies),
        # Last: Unity treats this file as the scene description.
        ("Spatial Metadata", export_metadata),
    ]

    for name, exporter in exporters:

        print("\n----------------------------------------")
        print(f" EXPORTING: {name.upper()}")
        print("----------------------------------------")

        try:
            exporter()
        except Exception as error:
            raise RuntimeError(f"Export failed: {name}") from error

        print(f"\n{name} export successful.")

    print("\n========================================")
    print("       EXPORT PIPELINE COMPLETE")
    print("========================================")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--skip-analysis",
        action="store_true",
        help="Reuse existing output/ analysis products.",
    )
    run_pipeline(parser.parse_args().skip_analysis)
