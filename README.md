# DESI VR

A Meta Quest (standalone) VR view of the DESI DR1 galaxy survey and the cosmic web it traces.

- **Cosmic web**: T-web classification (void / sheet / filament / knot) of the selection-corrected galaxy overdensity from the DESI DR1 large-scale-structure (LSS) catalogs, BGS_BRIGHT, 0.01 < z ≤ 0.2.
- **Galaxies**: the LSS galaxies inside that volume, plus galaxies from the full redshift catalog beyond it.
- **Frame**: Earth is at the dataset origin, and the north celestial pole points up (+Y).

## Setup

```bash
python3.13 -m venv .venv
.venv/bin/python -m pip install -r requirements.txt
```

## Data (`data/`, git-ignored)

| File | Source | Used for |
|---|---|---|
| `data/desiDR1.fits` | DESI DR1 redshift catalog (`ZCATALOG` HDU) | galaxies shown beyond the cosmic-web volume |
| `data/lss/BGS_BRIGHT_{NGC,SGC}_clustering.dat.fits` | [LSScats v1.5](https://data.desi.lbl.gov/public/dr1/survey/catalogs/dr1/LSS/iron/LSScats/v1.5/) | cosmic web (data) |
| `data/lss/BGS_BRIGHT_{NGC,SGC}_0_clustering.ran.fits` | same | cosmic web (randoms) |

The LSS files total about 2.8 GB. To fetch them:

```bash
mkdir -p data/lss && cd data/lss && for f in BGS_BRIGHT_NGC_clustering.dat.fits BGS_BRIGHT_SGC_clustering.dat.fits BGS_BRIGHT_NGC_0_clustering.ran.fits BGS_BRIGHT_SGC_0_clustering.ran.fits; do curl -fLO https://data.desi.lbl.gov/public/dr1/survey/catalogs/dr1/LSS/iron/LSScats/v1.5/$f; done
```

## Pipeline

```bash
.venv/bin/python -m preprocessing.preprocessing          # FITS -> data/processed_galaxies.parquet
.venv/bin/python -m structure.export.export_pipeline     # analysis + Unity export
```

`export_pipeline` runs `structure.pipeline` (the analysis, about 45 s and about 12 GB of RAM) and then writes `UnityProject/Assets/StreamingAssets/DESI_DR1/`. Pass `--skip-analysis` to reuse the analysis results already in `output/`.

How the analysis works (`structure/density.py`, `structure/tweb.py`):

1. Weighted data and randoms are assigned to the grid with cloud-in-cell and smoothed with the same Gaussian (5 Mpc). The density contrast is `delta = D / (alpha R) - 1`. This removes the survey's footprint, completeness and n(z).
2. Survey mask: a voxel is inside when at least 50% of its smoothing kernel lies within the footprint and the redshift range. Outside the mask, delta = 0.
3. T-web: eigenvalues of the tidal tensor, threshold 0.2. Class 4 marks voxels outside the survey.

All settings live in `config.yaml`.

## Tests

```bash
.venv/bin/python -m tests.test_density
.venv/bin/python -m tests.test_export
.venv/bin/python -m tests.test_tweb
```

## Unity (6000.3.28f1, URP, OpenXR)

1. Open `UnityProject`, then run **DESI → Configure Project For Quest**. This sets URP and the Android player settings.
2. Go to **Project Settings → XR Plug-in Management → Android**. Enable OpenXR and the Meta Quest feature group, then run **Project Validation → Fix All**.
3. Add **GameObject → XR → XR Origin (VR)**, then **DESI → Create Dataset In Scene**.
4. Build to the headset. **DESI → Validate Shaders** checks that the shaders compile.

## Limitations

- The density is in redshift space: no correction for redshift-space distortions, so clusters appear stretched along the line of sight.
- It traces galaxy density, not matter density.
- Only one random catalog file per region is used.
