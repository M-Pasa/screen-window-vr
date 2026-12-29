# Screen as a Window to a Virtual World

**CSE462 · Augmented Reality · Fall 2026**

[Watch the extended demo (5:10)](https://youtu.be/bACke4-U2dw) · [Final report (PDF)](report/CSE462_Final_Report.pdf) · [Evaluation evidence](docs/evidence-map.md) · [Demonstration guide](docs/demo-guide.md)

This project implements video see-through augmented reality in Unity. A physical display defines a window into a 3D scene. As a phone camera moves around the display, Unity renders the scene from the camera’s estimated position and composites it into the live video. The surrounding room stays visible, and objects at different depths exhibit motion parallax.

| Calibration tunnel | Clock Tower | Istanbul |
| --- | --- | --- |
| ![Tunnel at an oblique viewpoint](art/fullscreen_laptop/unity/tunnel-offangle.png) | ![Clock faces and machinery](art/fullscreen_laptop/unity/clocktower-natural.png) | ![Istanbul waterfront](art/fullscreen_laptop/unity/istanbul-natural.png) |
| Three blocks at depths of 100, 500 and 2,000 mm | Animated gears, clock faces and a suspended bell | A Bosphorus waterfront with a moving ferry and an optional foreground tea shelf |

*Unity previews rendered from simulated viewpoints.*

## System design

OpenCV detects ArUco markers with known physical coordinates and estimates the screen pose using perspective-n-point (PnP). The screen center defines the origin, with positive Z pointing toward the camera. An optional One Euro filter smooths the estimated viewpoint. An experimental markerless mode instead fits the four edges of a uniformly green display.

Unity renders an off-axis perspective through the screen corners. A GPU homography maps the rendered image onto the display in the camera frame. Green-screen keying preserves real objects such as a hand in front of the virtual background. A separate foreground pass draws virtual objects across the bezel. These objects always appear above the hand because the system uses a fixed layer order without measuring hand depth.

## Getting started

Install Git for Unity Package Manager and restart Unity Hub if already open. The reference setup uses Windows x64, Unity **6000.7.0f1**, Python **3.14** and a Galaxy S25 connected through Camo USB at 1920 × 1080. The laptop displays a tracking pattern, and a second display shows the composited video.

### Installation

Run the following commands from the repository root in PowerShell to install OpenCV with the contrib modules and NumPy.

```powershell
py -m venv calibration\.venv
.\calibration\.venv\Scripts\python.exe -m pip install -r calibration\requirements.txt
```

Open [FishTankVR](FishTankVR/) in Unity Hub. Restore [OpenCvSharp4 and its Windows runtime](FishTankVR/Assets/packages.config) through NuGetForUnity, then open [SampleScene](FishTankVR/Assets/Scenes/SampleScene.unity).

### Camera and display calibration

The [camera profile](configs/camera_main.json) stores lens intrinsics and distortion. The [window profiles](configs/) store display geometry and tracking parameters. Changing the display alone requires a matching window profile. The same camera calibration can be reused while the lens, focus, framing and capture resolution remain unchanged.

- **Camera.** For a new capture setup, generate and print the ChArUco board with [generate_targets.py](calibration/generate_targets.py). Measure the printed squares and markers. Run [calibrate_camera.py](calibration/calibrate_camera.py) with these dimensions and the capture resolution. Press **Space** to collect 25–40 sharp views across the frame and **C** to fit the model. Use a distinct profile name to preserve the reference calibration.
- **Display.** Measure the active area in millimetres, excluding the bezel. The supplied laptop and external monitor profiles use 346 × 195 mm and 476 × 269 mm respectively. Set the four corners at half the measured width and height on either side of the origin at Z = 0. Match marker IDs, centers and sizes to the actual pattern. Use the [layout generator](calibration/generate_laptop_layout.py) for digital markers or the [window template](configs/window_config.template.json) for printed markers.

The [calibration instructions](docs/technical-notes.md#run-the-existing-tools) include commands and measurement conventions.

### Running the application

1. Connect the camera and select the calibrated capture settings. For the reference laptop, extend the Windows desktop and start [Run Display.bat](Run%20Display.bat) on the laptop at native resolution. The default pattern uses green ArUco markers.
2. Choose one of the following launch methods.
   - **Unity Editor** — Under **Main Camera → Tracking Preview**, select the camera profile and set **Window Profile File** to `window_laptop_green_aruco.json` for this pattern. The scene defaults to the external monitor profile. Enter Play mode.
   - **Standalone** — Build Windows x64 with SampleScene enabled to `FishTankVR/Builds/Classroom-Windows/FishTankVR.exe`. Run [Run Unity.bat](Run%20Unity.bat) and select **1**. The launcher copies the selected window profile and `camera_main.json` from `configs/` on each launch. The executable is excluded from version control.
3. In Tracking mode, use **Show overlay** to inspect marker detection. On the second display, select **Composite** with the camera facing the pattern. Verify that the tunnel border follows the display edges during motion.

See the [demonstration guide](docs/demo-guide.md) for alternative profiles, controls and troubleshooting.

## Evaluation

| Measurement | Result | Test conditions |
| --- | ---: | --- |
| Camera calibration reprojection RMS | 0.61 px | 22 ChArUco views, above the 0.5 px target. The 0.53 px retry gave worse median screen alignment (3.20 px). |
| Median screen-corner alignment error | 2.67 px | External monitor, 64 corners across 16 of 17 views with valid poses |
| Median camera-to-display latency | 283 ms | Optimized Editor composite, [filmed at 60 FPS](docs/technical-notes.md#final-latency-comparison) |

Final standalone evaluation (December 29, Windows x64, RTX 3050 Laptop GPU, 1920 × 1080 Camo USB, `camera_main.json`, `window_laptop_green_aruco.json`, One Euro filter on) measured **42.11–48.04 valid changed FPS** across all three worlds in stationary and moving baseline runs (**88/89** complete 5 s windows ≥ 30 FPS). **Valid changed FPS** counts changed camera signatures with a successful warp per second after five seconds of warm-up, retaining fallback time in the denominator.

| Baseline run (FG/Key off) | Post-warm-up (s) | Changed camera FPS | Valid changed FPS | Complete 5 s windows ≥30 | Valid % |
| --- | ---: | ---: | ---: | ---: | ---: |
| Tunnel stationary | 72.75 | 43.50 | **43.50** | 14/14 | 100.0% |
| Tunnel moving | 75.79 | 46.53 | **42.92** | 14/15 | 92.3% |
| Clock Tower stationary | 78.40 | 47.69 | **47.69** | 15/15 | 100.0% |
| Clock Tower moving | 75.70 | 48.20 | **47.13** | 15/15 | 97.8% |
| Istanbul stationary | 77.69 | 48.04 | **48.04** | 15/15 | 100.0% |
| Istanbul moving | 75.60 | 45.66 | **42.11** | 15/15 | 92.4% |

Supplementary foreground + chroma-key tails (`G + K`, distinct motions/occlusions) sustained **41.48** valid changed FPS in Tunnel (`10/10` windows ≥ 30, `90.8%` valid) and **39.70** in Istanbul (`9/11` windows ≥ 30, `86.3%` valid). A separate stress and recovery run averaged **39.73** valid changed FPS (`82.4%` valid, `44` post-warm-up loss spans up to `3.94 s`, ending valid). Earlier standalone rehearsals also compared [Green ArUco](metrics/tracking-20261229-003802-231.csv) (`45.42` valid changed FPS, `96.4%` valid) with [experimental markerless tracking](metrics/tracking-20261229-000924-712.csv) (`16.00` valid changed FPS, up to `54.53 s` loss) under separate sequences.

## Verification

```powershell
$python = '.\calibration\.venv\Scripts\python.exe'
& $python -m unittest discover -s calibration -p test_laptop_layout.py
& $python -m unittest discover -s metrics -p test_analyze.py
& $python metrics\m7\summarize.py
& $python metrics\analyze.py timing metrics\tracking-20261229-003802-231.csv metrics\composite-20261229-003814-617.csv
```

Run Unity tests under **Window → General → Test Runner → EditMode → Run All**. See the [technical notes](docs/technical-notes.md) for the evaluation methodology and the [figures](report/figures/) for the recorded results.

To rebuild the report from [HTML](report/report.html) on Windows, install Chrome or Edge and run `py report/build_report.py` from the repository root.

## Repository structure

[Unity source](FishTankVR/Assets/Scripts/) · [Calibration tools](calibration/) · [Configuration profiles](configs/) · [Scene assets](art/) · [Measurements and analysis](metrics/)
