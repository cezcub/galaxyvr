# DESI VR

A VR view of the DESI DR1 galaxy survey and the cosmic web it traces, for Meta Quest headsets.

- **Cosmic web**: T-web classification (void / sheet / filament / knot) of the selection-corrected galaxy overdensity from the DESI DR1 large-scale-structure (LSS) catalogs, BGS_BRIGHT, 0.01 < z ≤ 0.2.
- **Galaxies**: the LSS galaxies inside that volume, plus galaxies from the full redshift catalog beyond it.
- **Frame**: Earth is at the dataset origin, and the north celestial pole points up (+Y).

The repository has two parts:

| Folder | What it is |
|---|---|
| `DESI-VR/` | The Unity project, ready to open. It includes the exported data, so it needs no Python or DESI catalogs. |
| everything else | The Python pipeline that turns the DESI catalogs into that data (`preprocessing/`, `structure/`, `tests/`, `config.yaml`). |

## Choose a setup

| I want to… | Computer | Download | Install | Go to |
|---|---|---|---|---|
| **A. Run the app on the Quest** (standalone, no PC needed afterwards) | Mac or Windows | Unity project only | Unity + Android module | [Option A](#option-a-build-and-install-on-the-quest) |
| **B. Stream from a PC** (press Play in Unity, see it in the headset, no build) | Windows only | Unity project only | Unity + Meta Quest Link app | [Option B](#option-b-stream-from-a-windows-pc-quest-link) |
| **A + B** | Windows | Unity project only | both of the above | do A's install steps, then B's |
| **C. Regenerate the data** from the DESI catalogs | Mac, Linux or Windows, about 12 GB of RAM | whole repository | Python 3.13 (+ Unity to view it) | [Option C](#option-c-full-pipeline) |

## Download

The whole repository is about 25 MB, so either way is quick.

**Unity project only** (options A and B). This leaves out the Python pipeline:

```bash
git clone --filter=blob:none --sparse https://github.com/cezcub/galaxyvr.git
```

```bash
cd galaxyvr && git sparse-checkout init --cone && git sparse-checkout set DESI-VR
```

You get `galaxyvr/DESI-VR/` plus the few top-level files such as this README. `git pull` still works for updates.

**Whole repository** (option C, or if you're unsure):

```bash
git clone https://github.com/cezcub/galaxyvr.git
```

**Without Git:** on the GitHub page, **Code → Download ZIP**, then unzip it. You only need the `DESI-VR` folder for options A and B. You'll have to download it again to get updates.

The data files are ordinary Git files, so you don't need Git LFS.

## Install Unity (options A, B and viewing C)

1. Install **Unity Hub**.
2. In Unity Hub, install **Unity 6000.3.28f1**. Other 6000.3 patch versions should work, but this is the version the project was built and tested with.
   - **Option A:** tick the **Android Build Support** module, including both of its sub-items, **OpenJDK** and **Android SDK & NDK Tools**.
   - **Option B only:** no extra modules. Windows build support is included.
3. Open the project: in Unity Hub, **Add → Add project from disk**, select the **`DESI-VR`** folder (not the repository root), then open it. The first import downloads packages and takes several minutes. The project shows up in Unity Hub as **DESI-VR**.

Everything else is already set: URP, the Quest player settings, OpenXR for the Quest build and for desktop Play mode, the `DESI_VR` scene and its data. If anything looks wrong, run **DESI → Set Up Project For Quest** (see [If something is off](#if-something-is-off)).

## Option A: build and install on the Quest

The app is installed on the headset and runs on its own. You rebuild only when the project changes.

**One-time headset setup (Developer Mode):**

1. In the Meta Horizon phone app, go to **Devices → your headset → Headset settings → Developer mode** and turn it on. This needs a free Meta developer account.
2. Connect the headset to the computer by USB-C.
3. Put the headset on and accept **Allow USB debugging** (tick **Always allow from this computer**).

**Build and run:**

1. **Switch the platform to Android:** **File → Build Profiles → Android → Switch Platform**. A fresh download opens as Windows/Mac, because the active platform isn't stored in Git. (**DESI → Build Quest APK** also switches automatically.)
2. With the headset connected: **File → Build Profiles → Android**, choose the Quest under **Run Device** (click **Refresh** if it's missing), then **Build And Run**. The first build takes 5–15 minutes; later builds are faster. The app opens on the headset.
3. To launch it again later, go to the headset's **App Library**, filter by **Unknown Sources**, and choose **DESI VR**.

**No-cable alternative:** run **DESI → Build Quest APK**, which writes `DESI-VR/Builds/DESI_VR.apk`. Then install it with Meta Quest Developer Hub (drag the APK onto the device), or with `adb install -r DESI-VR/Builds/DESI_VR.apk`.

## Option B: stream from a Windows PC (Quest Link)

Press **Play** in Unity and the scene runs in the headset, rendered by the PC. Code and Inspector changes take effect the next time you press Play, with no build. The Meta Quest Link app runs only on Windows, so this doesn't work on a Mac. Developer Mode isn't needed.

**One-time setup:**

1. Install the **Meta Quest Link** app on the PC and sign in with the same Meta account as the headset.
2. In the app, go to **Settings → General → OpenXR Runtime** and click **Set Meta Quest Link as active**.
3. Pair the headset: **Devices → Add Headset**, then follow the steps for a cable (**Link**) or **Air Link**.

**Each session:**

1. Connect the headset with a USB 3 data cable (or use Air Link).
2. **Start Link from the headset:** open **Quick Settings** (tap the clock on the menu bar), choose **Quest Link**, pick your PC and select **Launch**. Newer headset software often doesn't prompt you automatically. If **Quest Link** isn't there, turn it on under **Settings → System → Quest Link**.
3. Wait until the headset shows the grey Link home space.
4. In Unity, open `Assets/DESI_DR1/Scenes/DESI_VR.unity` and press **Play**. You don't need to switch the platform.

The controls are the same as in the Quest build. The PC's GPU does the rendering, so Play-mode frame rates don't tell you how the Quest build performs; use option A to check that.

**If Play doesn't appear in the headset** (Link is connected, but Play only shows on the monitor):

- **Edit → Project Settings → XR Plug-in Management**, **monitor icon** tab: **OpenXR** must be ticked. If it isn't, run **DESI → Set Up Project For Quest**.
- **XR Plug-in Management → OpenXR**, monitor icon tab: set **Play Mode OpenXR Runtime** to **Oculus**. This goes to Link even if another runtime, such as SteamVR, is the system default.
- Check the Unity **Console** after pressing Play for lines mentioning **OpenXR**. *"Unable to start OpenXR"* means Unity found no runtime: repeat one-time step 2, then restart Unity.
- **Cable problems:** in the Link app, **Devices → your headset → USB Connection Test** should report USB 3. Many USB‑C cables that come with phones only charge.

## Option C: full pipeline

Regenerates `DESI-VR/Assets/StreamingAssets/DESI_DR1/` from the DESI catalogs. You only need this to change the analysis or the data; options A and B use the committed data.

### Python setup

```bash
python3.13 -m venv .venv
```

```bash
.venv/bin/python -m pip install -r requirements.txt
```

### Data (`data/`, git-ignored)

| File | Source | Used for |
|---|---|---|
| `data/desiDR1.fits` | DESI DR1 redshift catalog (`ZCATALOG` HDU) | galaxies shown beyond the cosmic-web volume |
| `data/lss/BGS_BRIGHT_{NGC,SGC}_clustering.dat.fits` | [LSScats v1.5](https://data.desi.lbl.gov/public/dr1/survey/catalogs/dr1/LSS/iron/LSScats/v1.5/) | cosmic web (data) |
| `data/lss/BGS_BRIGHT_{NGC,SGC}_0_clustering.ran.fits` | same | cosmic web (randoms) |

The LSS files total about 2.8 GB. To fetch them:

```bash
mkdir -p data/lss && cd data/lss && for f in BGS_BRIGHT_NGC_clustering.dat.fits BGS_BRIGHT_SGC_clustering.dat.fits BGS_BRIGHT_NGC_0_clustering.ran.fits BGS_BRIGHT_SGC_0_clustering.ran.fits; do curl -fLO https://data.desi.lbl.gov/public/dr1/survey/catalogs/dr1/LSS/iron/LSScats/v1.5/$f; done
```

### Run the pipeline

```bash
.venv/bin/python -m preprocessing.preprocessing          # FITS -> data/processed_galaxies.parquet
```

```bash
.venv/bin/python -m structure.export.export_pipeline     # analysis + Unity export
```

`export_pipeline` runs `structure.pipeline` (the analysis, about 45 s and about 12 GB of RAM) and then writes `DESI-VR/Assets/StreamingAssets/DESI_DR1/`. Pass `--skip-analysis` to reuse the analysis results already in `output/`. Then open the Unity project and use option A or B to view the result.

How the analysis works (`structure/density.py`, `structure/tweb.py`, `structure/web_geometry.py`):

1. Weighted data and randoms are assigned to the grid with cloud-in-cell and smoothed with the same Gaussian (5 Mpc). The density contrast is `delta = D / (alpha R) - 1`. This removes the survey's footprint, completeness and n(z).
2. Survey mask: a voxel is inside when at least 50% of its smoothing kernel lies within the footprint and the redshift range. Outside the mask, delta = 0.
3. T-web: eigenvalues of the tidal tensor, threshold 0.2. Class 4 marks voxels outside the survey.
4. Web geometry, for drawing (`web.bin`):
   - Knots: one point per connected knot region, with its size and peak density.
   - Filaments: the centre lines of the filament regions (skeletonized, pruned of short spurs and smoothed), with their thickness.
   - Walls: the smoothed surface around the voids (marching cubes).

All settings live in `config.yaml`.

### Python tests

```bash
.venv/bin/python -m tests.test_density
```

```bash
.venv/bin/python -m tests.test_export
```

```bash
.venv/bin/python -m tests.test_tweb
```

```bash
.venv/bin/python -m tests.test_web
```

## In the headset

- You start at **Earth**, at the centre of the map. Scale: 1 m = 100 Mpc. North celestial pole is up.
- Around you is the cosmic web out to z = 0.2 (about 830 Mpc): glowing white-gold **knots** (dense clusters), amber **filaments** (threads joining them) and faint violet **walls** (the sheets around the empty voids). Galaxies beyond it extend to about 4,700 Mpc.
- Galaxies are coloured by redshift: violet-blue nearby, through sky blue to mint green at z = 0.2 (the edge of the cosmic web), then yellow and orange to red at the survey's edge.

| Control | Action |
|---|---|
| Left stick | Fly in the direction you're looking (**hold X**: 5× faster) |
| Right stick | Snap turn, 30° per flick |
| Grip (one hand) | Grab and drag the universe |
| Both grips | Scale and turn the universe about your hands (north stays up) |
| Right trigger | Select the galaxy you're pointing at: TARGETID, redshift, distance, cosmic-web environment |
| A | Open or close the **views menu** (see below) |
| B | Show or hide the wrist panel (on your left controller) |
| Y | Reset the view |

**Views menu (A).** Opens in front of you. Point the right controller at an item and pull the trigger; the current choice is marked with a blue bar. While the menu is open the trigger works the menu, not galaxy selection.

- **Cosmic web + galaxies**: knots, filaments and walls with the galaxies.
- **Galaxy density + galaxies**: the smoothed galaxy density instead of the web classes; brighter means denser.
- **Galaxies only**: coloured by redshift, blue near to red far.
- **Cosmic web only**.
- **Cosmic-web layers**: **Knots**, **Filaments** and **Walls** switch each layer on or off.
- **Distance scale: on / off**, and **Close**.

**Distance scale** (bottom of your view, on by default):

```
|========|  200 Mpc
652 million light-years
Looking at: 1,240 Mpc away  ·  z = 0.310
You: at Earth  ·  1 m = 100 Mpc
```

- The **bar** is a map scale for what you're looking at. It covers the labelled distance at the depth of the galaxy nearest the centre of your view. With no galaxy there, it shows the scale at arm's length, where the bar itself is.
- **Looking at** gives that galaxy's distance from you and its redshift, or *empty space* when there's none.
- **You** gives your distance from Earth, and the zoom: how much of the universe one real metre spans. Zooming with both grips changes it.
- The panel follows your head loosely, which is more comfortable than a panel fixed to your view.

Comfort and performance:
- The view narrows briefly while you fly (a comfort vignette).
- Foveated rendering is on in the Quest build.
- The galaxy-density volume lowers its rendering detail automatically if the frame rate drops.

Several of these can be changed in the Inspector on the `DESI_VR` scene objects:

| Component | Setting |
|---|---|
| `DESIVRNavigation` | `snapTurn` (off = smooth turning), `movementSpeed` |
| `DESIComfortVignette` | `vignetteEnabled` |
| `DESIPerformance` | `foveationLevel`, `adaptiveRaySteps` |
| `DESIGalaxyRenderer` | `colorByRedshift`, `brightness` |
| `DESICosmicWebRenderer` (on the dataset) | layers on or off, and each layer's colour and intensity; `filamentWidth` |
| `DESIScaleBar` (on the XR Origin) | `startVisible`, `hudDistance`, `angleBelowCentre`, `gazeAngleDegrees` |
| `DESIViewMenu` (on the XR Origin) | `distance`, `dropBelowEyes` |

## If something is off

- **DESI → Set Up Project For Quest** re-applies every setting (Quest build and desktop Play mode) and rebuilds the scene. It's safe to run at any time.
- Under **Edit → Project Settings → XR Plug-in Management → Project Validation (Android tab)**, any red items block the build; use **Fix All**.
- **DESI → Validate Shaders** checks that the DESI shaders compile.
- **Window → General → Test Runner**: **PlayMode → Run All** loads the scene, then checks data loading, the cosmic-web geometry, galaxy selection, view modes, the views menu, the distance scale and the wiring. **EditMode → Run All** tests the grab, turn, picking, scale-bar, menu-pointing and performance maths, and reading the cosmic-web file.
- A *"DESI data loading failed"* error means `Assets/StreamingAssets/DESI_DR1/` is incomplete. Download again, or regenerate it with option C.
- For Quest Link problems, see [option B](#option-b-stream-from-a-windows-pc-quest-link).

### Headless (CI or scripted)

```bash
Unity -batchmode -projectPath DESI-VR -buildTarget Android -executeMethod DESIQuestProjectSetup.SetUpProject
Unity -batchmode -projectPath DESI-VR -runTests -testPlatform EditMode -testResults editmode.xml
Unity -batchmode -projectPath DESI-VR -runTests -testPlatform PlayMode -testResults playmode.xml
Unity -batchmode -projectPath DESI-VR -buildTarget Android -executeMethod DESIQuestProjectSetup.BuildQuestApk
```

`Unity` is the editor binary. On macOS that's `/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/MacOS/Unity`; on Windows, `C:\Program Files\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe`.

### DESI menu

| Item | Does |
|---|---|
| Set Up Project For Quest | Sets URP, the Android player settings, and OpenXR with Meta Quest, the Touch controllers and foveated rendering. Also enables desktop OpenXR with the Touch controllers, for Play mode through Quest Link. Creates the `DESI_VR` scene and puts it in the build. |
| Create VR Scene | Rebuilds only `Assets/DESI_DR1/Scenes/DESI_VR.unity` |
| Add Dataset To Open Scene | Adds the dataset (loader, volume, galaxies) to the current scene |
| Validate Shaders | Reports DESI shader compile errors |
| Build Quest APK | Builds `DESI-VR/Builds/DESI_VR.apk` |

## Limitations

- The density is in redshift space: no correction for redshift-space distortions, so clusters appear stretched along the line of sight.
- It traces galaxy density, not matter density.
- Only one random catalog file per region is used.
