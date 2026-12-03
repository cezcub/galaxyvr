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

## Running in VR on a new computer

The Unity project is committed **ready to build**. That includes the URP pipeline, the Android/Quest player settings, OpenXR with Meta Quest support, the `DESI_VR` scene and the exported data in `StreamingAssets`. You don't need Python or the DESI catalogs just to view it.

### One-time installs

1. **Git**, then clone the repository. The data files are ordinary Git files (no Git LFS needed).
2. **Unity Hub**, then **Unity 6000.3.28f1** with the **Android Build Support** module, including both of its sub-items, **OpenJDK** and **Android SDK & NDK Tools**. Other 6000.3 patch versions should work, but this is the version the project was built and tested with.
3. **Meta Quest Developer Mode**, so the headset accepts apps from your computer:
   1. In the Meta Horizon phone app, go to **Devices → your headset → Headset settings → Developer mode** and turn it on. This needs a free Meta developer account.
   2. Connect the headset to the computer by USB-C.
   3. Put the headset on and accept **Allow USB debugging** (tick **Always allow from this computer**).

### Open and run

1. In Unity Hub: **Add → Add project from disk** → select the `UnityProject` folder (not the repository root), then open it. The first import downloads packages and takes several minutes.
2. **Switch the platform to Android.** The active platform is stored in `Library/`, which isn't in git, so a fresh clone opens as Windows/Mac. Go to **File → Build Profiles → Android → Switch Platform**. Alternatively, **DESI → Build Quest APK** switches automatically.
3. With the headset connected: **File → Build Profiles → Android**, choose the Quest under **Run Device** (click **Refresh** if it's missing), then **Build And Run**. The first build takes 5–15 minutes. The app opens on the headset.
4. To launch it again later, go to the headset's **App Library**, filter by **Unknown Sources**, and choose **DESI VR**.

**No-cable alternative:** run **DESI → Build Quest APK**, which writes `UnityProject/Builds/DESI_VR.apk`. Then install it with Meta Quest Developer Hub (drag the APK onto the device), or with `adb install -r UnityProject/Builds/DESI_VR.apk`.

### In the headset

- You start at **Earth**, at the centre of the map. Scale: 1 m = 100 Mpc. North celestial pole is up.
- The coloured volume around you is the cosmic web out to z = 0.2 (about 830 Mpc). Galaxies beyond it extend to about 4,700 Mpc.
- Galaxies are coloured by redshift: pale blue nearby, white and gold farther out, red at the survey's edge.

| Control | Action |
|---|---|
| Left stick | Fly in the direction you're looking (**hold X**: 5× faster) |
| Right stick | Snap turn, 30° per flick |
| Grip (one hand) | Grab and drag the universe |
| Both grips | Scale and turn the universe about your hands (north stays up) |
| Right trigger | Select the galaxy you're pointing at: TARGETID, redshift, distance, cosmic-web environment |
| A | Cycle views: cosmic web + galaxies → density + galaxies → galaxies only → cosmic web only |
| B | Show or hide the wrist panel (on your left controller) |
| Y | Reset the view |

Comfort and performance:
- The view narrows briefly while you fly (a comfort vignette).
- Foveated rendering is on.
- The cosmic-web volume lowers its rendering detail automatically if the frame rate drops.

Several of these can be changed in the Inspector on the `DESI_VR` scene objects:

| Component | Setting |
|---|---|
| `DESIVRNavigation` | `snapTurn` (off = smooth turning), `movementSpeed` |
| `DESIComfortVignette` | `vignetteEnabled` |
| `DESIPerformance` | `foveationLevel`, `adaptiveRaySteps` |
| `DESIGalaxyRenderer` | `colorByRedshift` |

### If something is off

- **DESI → Set Up Project For Quest** re-applies every setting and rebuilds the scene. It's safe to run at any time.
- Under **Edit → Project Settings → XR Plug-in Management → Project Validation (Android tab)**, any red items block the build; use **Fix All**.
- **DESI → Validate Shaders** checks that both DESI shaders compile.
- **Window → General → Test Runner**: **PlayMode → Run All** loads the scene, then checks data loading, galaxy selection, view modes and the wiring. **EditMode → Run All** tests the grab, turn, picking and performance maths.
- A *"DESI data loading failed"* error means `Assets/StreamingAssets/DESI_DR1/` is incomplete. Re-clone, or regenerate it with the pipeline above.

### Headless (CI or scripted)

```bash
Unity -batchmode -projectPath UnityProject -buildTarget Android -executeMethod DESIQuestProjectSetup.SetUpProject
Unity -batchmode -projectPath UnityProject -runTests -testPlatform EditMode -testResults editmode.xml
Unity -batchmode -projectPath UnityProject -runTests -testPlatform PlayMode -testResults playmode.xml
Unity -batchmode -projectPath UnityProject -buildTarget Android -executeMethod DESIQuestProjectSetup.BuildQuestApk
```

`Unity` is the editor binary. On macOS that's `/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity`; on Windows, `C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe`.

### DESI menu

| Item | Does |
|---|---|
| Set Up Project For Quest | Sets URP, the Android player settings, and OpenXR with Meta Quest, the Touch controllers and foveated rendering. Creates the `DESI_VR` scene and puts it in the build. |
| Create VR Scene | Rebuilds only `Assets/DESI_DR1/Scenes/DESI_VR.unity` |
| Add Dataset To Open Scene | Adds the dataset (loader, volume, galaxies) to the current scene |
| Validate Shaders | Reports DESI shader compile errors |
| Build Quest APK | Builds `UnityProject/Builds/DESI_VR.apk` |

## Limitations

- The density is in redshift space: no correction for redshift-space distortions, so clusters appear stretched along the line of sight.
- It traces galaxy density, not matter density.
- Only one random catalog file per region is used.
