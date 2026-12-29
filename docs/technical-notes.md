# Technical notes and evaluation history

See the [demonstration guide](demo-guide.md) for the current demo. Commands below run from the repository root. Results are specific to each recorded configuration.

## Run the existing tools

Start PowerShell in the repository root, **screen-window-vr**. The commands below assume Windows x64. For a fresh checkout, install Python with the Windows launcher and run this setup once. Skip it if the project environment already works.

```powershell
py -m venv calibration\.venv
.\calibration\.venv\Scripts\python.exe -m pip install -r calibration\requirements.txt
```

### 1. Verify Unity and OpenCV

Open **FishTankVR/** in Unity Hub with [Unity 6000.7.0f1](../FishTankVR/ProjectSettings/ProjectVersion.txt).

1. Allow Unity to resolve [NuGetForUnity](../FishTankVR/Packages/manifest.json). Restore the packages in [packages.config](../FishTankVR/Assets/packages.config) if needed. The managed OpenCvSharp4 package and its Windows runtime are both pinned to 4.14.0.20261127. Local NuGet binaries are ignored by Git.
2. Open [SampleScene](../FishTankVR/Assets/Scenes/SampleScene.unity), press Play and inspect the Console.
3. Check for an OpenCV version, a 3×3 matrix, a successful ArUco dictionary load and the intended camera name. Save the exact device name for calibration. Stop Play before opening the Python preview below to verify actual frames.

### 2. Select a camera and generate targets

```powershell
$python = '.\calibration\.venv\Scripts\python.exe'
& $python .\calibration\generate_targets.py
& $python .\calibration\test_camera.py --probe
& $python .\calibration\test_camera.py --preview --camera 0 --width 1920 --height 1080
```

Use an index from the Python probe. Unity and OpenCV enumerate cameras separately. Confirm the intended lens by briefly covering it. Hold up a printed word to check rotation and mirroring. Record the device name, Python camera index, actual resolution, displayed FPS and any orientation settings, then press Q to release the camera. Use the same device, lens, image orientation, crop, zoom, focus and resolution during calibration and the demo. Lock focus and exposure in the device or camera app and verify them manually.

The tested Camo setup uses a Galaxy S25 on OpenCV index 2. Its **Streaming** preset delivered 1920 × 1080 frames with a preview readout of about 60 FPS. The student selected manual focus. Confirm that the board is sharp before capturing calibration views.

Print both targets on A4 paper. Use the local `calibration/output/calibration_targets_a4.pdf` if available. To recreate the print sheets, run `generate_targets.py` and open the generated `calibration/output/print_targets.html` in a browser. Select **100%** or **Actual Size** and turn off headers and footers. Check the 100 mm scale bar and target dimensions with a ruler before mounting. Measuring across several squares and dividing by the count improves the board scale measurement.

| File | Expected dimensions |
| --- | --- |
| charuco_a4_300dpi.png | 7 × 10 squares, 25 mm per square, 18.75 mm internal markers |
| aruco_bezel_a4_300dpi.png | Eight upright markers, IDs 0–7, 30 mm black squares excluding white margins |

The printed sheets were checked with a ruler. The scale bar and four checkerboard squares each measured 100 mm. The board markers measured about 18.75 mm and the bezel markers about 30 mm.

### 3. Calibrate the camera

Mount the board flat on rigid backing. Substitute the measured lengths, camera index, actual resolution and exact Unity device name below. Include each lock flag only if you verified that lock.

```powershell
.\calibration\.venv\Scripts\python.exe .\calibration\calibrate_camera.py --camera 0 --name main --device-name 'Exact name from Unity Console' --width 1920 --height 1080 --square-mm 25 --marker-mm 18.75 --focus-locked --exposure-locked
```

Press **Space** to capture, **D** to undo, **C** to calibrate and save, or **Q** to quit. Aim for 25–40 sharp views across the image, varying tilt, distance and position. The script requires at least 10 captures and can prune outliers.

Inspect **configs/camera_main.json** for the actual resolution, intrinsic matrix K, distortion coefficients, retained view count and RMS reprojection error. Aim for **below 0.5 px**. Reusing the same name overwrites that profile. Remove the board before tracking because its marker IDs overlap with the bezel set.

Two Camo calibrations were saved at 1920 × 1080. The first used 22 views at 0.61046 px RMS. The separate retry used 15 views at 0.52888 px RMS. Use a distinct `--name` to preserve earlier profiles when repeating calibration. Capture sharp views that cover the top and bottom of the frame as well as the sides, with varied tilt and distance.

### 4. Measure the monitor

Create the working file once. Preserve existing measurements.

```powershell
if (-not (Test-Path .\configs\window_config.json)) {
    Copy-Item .\configs\window_config.template.json .\configs\window_config.json
}
```

Measure the illuminated width and height of the active display, excluding the bezel. Mount all eight markers upright with their white margins clear of the active image. Use tape and flat backing to extend the bezel if needed. Replace the example dimensions, corners, marker sizes and centers in the [window template](../configs/window_config.template.json) copy. Photograph the mounted layout head-on for the report.

OpenCV detected all eight IDs in the student's front photo of the individually mounted cardstock markers. Turn the monitor on and use a solid white full-screen image to see where the lit area ends before taking measurements.

```text
   0            1            2
      +-------------------+
   7  |    W origin +     |  3
      +-------------------+
   6            5            4
```

For width w and height h, the corners in clockwise order from top left are (-w/2, +h/2, 0), (+w/2, +h/2, 0), (+w/2, -h/2, 0), (-w/2, -h/2, 0). Use millimetres throughout.

The measured active area is approximately 476 × 269 mm. The four W corners in that order are (-238, 134.5, 0), (238, 134.5, 0), (238, -134.5, 0) and (-238, -134.5, 0) mm.

The mounted marker faces sit approximately 4–6 mm in front of the panel. The working profile uses +4 mm for all eight markers because most are near that depth. Check the screen outline during the tracking sweep and refine individual depths if required.

For each marker, measure to the center of its black square from the active area’s left and top edges. Subtract w/2 from the horizontal distance and subtract the vertical distance from h/2. Measurements to the left of or above those edges are negative distances. Use positive z when the printed face sits closer to the camera than the screen plane.

### 5. Verify both profiles

In the Editor, the sample scene reads `configs/camera_main.json` and `configs/window_config.json` from the repository root. For a Windows standalone build, place both files in a `configs` folder next to the executable. Earlier camera exports can be loaded after calibration. Add `camera_device` with the exact Unity device name to bind one of those profiles to its camera.

### Portable laptop setup

Follow the [launcher guide](demo-guide.md) for the current green ArUco, fullscreen, inset and markerless options. To regenerate the reference PNG and the inset and fullscreen profiles, run `calibration\.venv\Scripts\python.exe calibration\generate_laptop_layout.py`. This rewrites the two JSON files. If changing dimensions or marker layout, update the corresponding green and markerless profiles as well.

#### Laptop rehearsal results · December 28

Verified with the Galaxy S25 + Camo USB (`1920 × 1080`, `camera_main.json`) observing the laptop panel (`BOE0CFD`, `346 × 195 mm`, `1920 × 1080`, `125%` scaling, `window_laptop_digital.json`) while the external monitor stood in for the classroom projector in Windows Extend mode. Rates below use capture timestamps (`tracking-*.csv`) with a five-second warm-up exclusion, separating changed camera throughput, valid composited throughput, and feature-enabled intervals:

- **White-aperture all-worlds session** ([tracking](../metrics/tracking-20261228-201806-119.csv), [composite](../metrics/composite-20261228-201858-063.csv), `5,063` matched frames, `0` skipped IDs, `123.09 s` total / `118.09 s` post-warmup): `41.13` processed FPS, `39.06` changed camera FPS, **`32.18` valid changed FPS** (`16/23` complete 5 s windows `>= 30`, range `11.8–44.0 FPS`), median `update_to_submit_ms` `17.21 ms`, `4,179 / 5,063` (`82.5%`) valid composited frames (`0` valid poses without warp; fallbacks: `425` `NO_USABLE_POSE`, `332` `INSUFFICIENT_MARKERS`, `74` `EXCESSIVE_RMS`, `50` `CONTINUITY_REJECTED`, `3` `AWAITING_CONFIRMATION`).
  - **Clock Tower** (`frames 4618–6247`, `39.62 s` / `34.62 s` post-warmup): `39.51` changed camera FPS, **`37.92` valid changed FPS** (`6/6` complete 5 s windows `>= 30`, `31.4–42.2 FPS`).
  - **White Istanbul** (`frames 3394–4617`, `28.72 s` / `23.72 s` post-warmup): `39.33` changed camera FPS, **`19.98` valid changed FPS** (`2/4` complete 5 s windows `>= 30`, `0.0–31.4 FPS`).
  - **Final Tunnel** (`frames 6248–6946`, `17.32 s` / `12.32 s` post-warmup, `699` frames): `39.77` changed camera & valid changed FPS (`2/2` complete 5 s windows `>= 30`, `38.4–43.6 FPS`), containing `266` foreground-rendered frames and `433` foreground-disabled frames.
- **Green-key + Istanbul tea shelf session** (`show_laptop_markers.py --green`, [tracking](../metrics/tracking-20261228-203110-437.csv), [composite](../metrics/composite-20261228-203113-724.csv), `4,523` matched frames, `0` skipped IDs, `111.38 s` total / `106.38 s` post-warmup): `40.60` processed FPS, `39.59` changed camera FPS, **`30.31` valid changed FPS** (`11/21` complete 5 s windows `>= 30`, range `7.2–40.0 FPS`), median `update_to_submit_ms` `18.32 ms`, `3,502 / 4,523` (`77.4%`) valid composited frames (`0` valid poses without warp; fallbacks: `590` `INSUFFICIENT_MARKERS`, `211` `EXCESSIVE_RMS`, `123` `CONTINUITY_REJECTED`, `84` `NO_USABLE_POSE`, `13` `AWAITING_CONFIRMATION`).
  - **Simultaneous Istanbul `G + K`** (`frames 915–3990`, `77.08 s` total / `72.08 s` post-warmup): `38.81` changed camera FPS, **`30.33` valid changed FPS** (`7/14` complete 5 s windows `>= 30`, range `10.4–40.2 FPS`, `2,375` foreground-rendered frames).
- **Standalone classroom build** — Use [Run Unity.bat](../Run%20Unity.bat) after building the Windows player.
- **Live standalone rehearsal (`Run Unity.bat → 4`, December 28)**: `Player.log` confirmed `window_laptop_digital.json`, `camera_main.json` (`Camo 1920 × 1080`), OpenCV `4.14.0`, and clean shutdown (`Input System: Shutdown`). Two controlled marker-visible segments ([tracking](../metrics/tracking-20261228-205308-005.csv), [composite 1](../metrics/composite-20261228-205328-521.csv), [composite 2](../metrics/composite-20261228-205452-641.csv)):
  - **Composite 1** (`frames 796–2395`, `1,600` frames, `100.0%` valid): `49.93` processed FPS, **`49.48` post-warmup changed-content FPS** (`5` complete 5 s windows `48.2–50.6 FPS`), median `update_to_submit_ms` `16.29 ms`. Clock Tower (`372` frames, `7.29 s`, `fg=0, key=0`) measured `50.09` valid changed FPS; the Istanbul segment (`frames 1403–2395`, `993` frames, `19.71 s`) averaged `49.42` valid changed FPS as a **mixed-toggle average** (`791` frames `fg=0, key=0`; `74` frames `fg=1, key=0`; `128` frames `fg=0, key=1`; **`0` simultaneous `G+K` frames**).
  - **Composite 2** (`frames 5256–6420`, `1,165` frames, `100.0%` valid): `51.55` processed FPS, **`49.64` post-warmup changed-content FPS** (`3` complete 5 s windows `48.6–51.6 FPS`), median `update_to_submit_ms` `15.72 ms`. The Tunnel segment (`frames 5766–6420`, `655` frames, `12.87 s`) averaged `49.09` valid changed FPS as a **mixed-toggle average** (`531` frames `fg=0, key=0`; `95` frames `fg=1, key=0`; `29` frames `fg=0, key=1`; **`0` simultaneous `G+K` frames**).
- **Fullscreen digital-window standalone rehearsal (`Run Unity.bat → 2`, December 28)**: `Player.log` confirmed `window_laptop_fullscreen.json`, `camera_main.json` (`Camo 1920 × 1080`), OpenCV `4.14.0`, **`0` `SampleAnimation`/`Animator` warnings**, and clean shutdown. Three standalone runs with `S25` + `Camo` (`346 × 195 mm` bezel-to-bezel compositing):
  - **White fullscreen** ([tracking](../metrics/tracking-20261228-214514-117.csv), [composite](../metrics/composite-20261228-214522-275.csv), `2,800` frames, `55.48 s`): `77.7%` valid (`2,175/2,800`), `2.05 px` median marker RMS, `49.58` changed camera FPS, **`38.04` valid changed FPS** (Istanbul `38.81`, Tunnel `37.95`).
  - **Green fullscreen, hard marker mask** ([tracking](../metrics/tracking-20261228-214647-617.csv), [composite](../metrics/composite-20261228-214651-408.csv), `2,236` frames, `47.09 s`): `92.8%` valid (`2,076/2,236`), `1.50 px` median marker RMS, `46.69` changed camera FPS, **`43.00` valid changed FPS**; simultaneous Istanbul `G + K` (`1,705` frames over `38.92 s`) measured **`43.02` valid changed FPS**.
  - **Green fullscreen, chroma-gated marker mask** ([tracking](../metrics/tracking-20261228-215710-305.csv), [composite](../metrics/composite-20261228-215714-338.csv), `2,204` frames, `49.36 s`): `100.0%` valid (`2,204/2,204`), `1.61 px` median marker RMS, **`42.48` changed camera & valid changed FPS**; simultaneous Istanbul `G + K` (`786` frames over `16.84 s`) measured **`44.17` valid changed FPS**.
  - **Chroma-key trade-off note:** With the hard marker mask, digital markers disappear completely, but a real hand crossing one of the 8 marker boxes gets clipped by that box. Gating suppression on achromatic pixels preserves the hand over marker regions, but thin LCD subpixel / Bayer demosaicing chromatic fringes along the white-black/green marker borders can remain faintly visible under chroma keying. Normal (non-keyed) fullscreen compositing has zero marker bleed.

Play SampleScene again. Check the **[M1]** Console lines for the selected profile, screen dimensions, corners, marker IDs, retained views and RMS. Verify device identity and actual resolution in the live preview.

## Compare the two camera profiles

Stop Unity Play Mode, keep Camo at the calibrated settings and put a plain white image on the marked display. Use another display for the preview. Change index 2 if needed.

The two saved Camo profiles are for 1920 × 1080. Verify the actual frame size and device index in the Python preview. The latest desktop preview showed 1920 × 1080 on index 1. A different actual capture mode needs its own camera profile. The measured window profile can be reused.

```powershell
.\calibration\.venv\Scripts\python.exe .\calibration\compare_profiles.py --camera 1 --edge-samples
```

Press **Space** to freeze a frame. Click the active screen corners in **TL, TR, BR, BL** order. With `--edge-samples`, also click the white-to-black boundary near the middle of the **top, right, bottom and left** edges. Press **Enter** to score. Use **D** to undo, **R** to resume without saving and **Q** to quit. Capture two centered views and one from each side with all four corners and at least three markers visible. Measure the perpendicular lens-to-screen distance for the centered views and note the sample numbers.

Each sample in `metrics/comparison-*.csv` records the clicks and scores both profiles against the same observations. Check `fit_status`, compare `mean_corner_px` and the individual corner errors across views, and compare `eye_z_mm` with the ruler. Marker RMS measures fit to markers. `max_bow_px` is the model's maximum edge deviation from a straight chord. The `observed_bow_px` and `predicted_bow_px` columns compare measured and modeled curvature at the clicked edge locations. Positive bow is inward, toward the lit area. Look for consistent curvature across views because individual clicks have uncertainty. The Unity recovery sweep measures live tracking reliability separately.

Keep `camera_main.json` for the M5 baseline. The three physical samples averaged 2.09 px corner error for main and 2.24 px for retry. The retry estimated the two side distances more closely and matched the clicked edge bow better. Stop Play Mode before editing **Main Camera → Tracking Preview → Camera Profile File**. Save the scene and repeat the live sweep. Future calibration runs also write pre-pruning correspondences, per-view counts, retained indices and initial errors to `calibration/captures/camera_<name>.npz` locally. Earlier runs cannot be reconstructed from JSON alone.

Run the Edit Mode `ProfilesTests` suite from **Window → General → Test Runner** to test the config shapes, geometry and camera matching using synthetic inputs.

## Run the M2 tracking preview

1. Close the Python preview or calibration window. Keep Camo Studio running at **1920 × 1080** with the calibrated lens, zoom and focus.
2. Put a plain white image on the marked monitor. Keep Unity visible on a second display. Open **SampleScene** and press **Play**. The **Game** tab should show the live feed.
3. Check that text held in front of the camera reads normally and each marker ID appears on its own marker. With a valid pose, the cyan outline should meet the active screen edges. The top bar displays the raw eye position in W millimetres, the marker count and the fitting RMS. When a single marker prevents a good fit, the tracker can exclude it and refit with at least three markers. If the fit still fails and at least six markers were detected within 100 ms of a valid pose, one additional exclusion is tried. The refit needs four remaining markers and must pass the same residual and motion limits. The status bar names excluded IDs and their overlays turn gray.
4. Hold the phone centered and compare eye z with the ruler distance from the rear lens area to the screen plane. Slowly sweep right, then left, keeping most markers visible. Briefly cover one marker, then the lens, and uncover it. The outline should drop out on total loss and return when the markers come back.
5. Stop Play Mode to finish the timestamped CSV in `metrics/`. The Console prints its exact path. Save a short recording of the Game view and note where the outline drifts or jumps. The CSV timestamps measure elapsed time in Unity at frame processing.

The smoke test and preview identify the active profile. New tracking CSVs append result and profile. A failed solver or physically invalid pose yields NO_USABLE_POSE. Other results distinguish insufficient markers, resolution mismatch, residual limits, motion rejection and pending confirmation. Use **Hide overlay** to skip marker and screen drawing.

The M4 preview reads the borrowed top-down RGBA Mat through `TrackingPreview.TryGetCurrentFrame` in LateUpdate. It processes each new ID once, using only the raw pose and screen quadrilateral from that frame. The 180 ms hold belongs to the standalone tunnel preview.

## Run the M3 tunnel preview

The [block shader](../FishTankVR/Assets/Resources/TunnelBlock.shader) uses a fixed light direction in tunnel coordinates. It softens edge normals without changing the cube silhouettes, dimensions or depth labels. The three grounded blocks have [soft projected shadows](../FishTankVR/Assets/Resources/TunnelShadow.shader) on small translucent patches above the floor grid. The floating green block has face shading only. These cues use no shadow maps or extra camera pass. The historical phone measurements predate this visual change.

1. Open **SampleScene**, press **Play**, and click **Tunnel** at the bottom left of the Game view.
2. Compare **Center**, **Left**, and **Right**. The tunnel entrance should stay at the viewport edges as the interior view changes. **High** and **Close** test vertical and distance changes.
3. Click **Live eye** and move the phone to connect the same projection to the tracked eye. Click **Tracking** to return to the camera overlay.

The Live eye preview can keep its last rendered view during a tracking gap of up to 180 ms. Longer loss shows the unavailable message. The camera feed and raw pose CSV still record tracking loss on the frames where it occurs.

The render coordinates are `(x, y, −z)` from W to Unity. The render camera faces Unity +z with fixed orientation, and the camera view places visible points along negative view-space z. The asymmetric matrix uses near and far planes at 10 mm and 8000 mm and produces CPU clip depth from −1 to +1. Unity adjusts the GPU projection for the render texture. The preview uses the texture's normal Unity orientation. The camera-image warp uses the corresponding TL, TR, BR and BL corner order.

For a virtual point p, the line from the eye e to p reaches the physical screen at `e + s(p − e)`, where `s = e.z / (e.z − p.z)`. Dividing the resulting x and y positions by the physical screen dimensions gives their viewport coordinates. In a laterally moving, fixed-axis camera, nearer points change viewing angle more. On the window plane, the entrance stays fixed and deeper virtual points shift farther relative to that entrance.

## Run the M4 composite preview

1. Open **SampleScene**, press **Play**, then click **Composite** at the bottom right of the Game view.
2. Click **Corner colors**. The lit screen should show red at the top left, green at the top right, blue at the bottom right and yellow at the bottom left. Check that the room and bezel stay visible around the colors.
3. Click **Show tunnel** and move slowly sideways. Look for visible spill onto the bezel or white slivers along the screen edges. Briefly cover and uncover the lens. The feed should appear by itself while tracking is lost and the tunnel should return when the pose is valid again.
4. Stop Play Mode to save `metrics/composite-*.csv`. The Game view displays the rate of processed fresh frame IDs during continuous capture and restarts its estimate after an interruption. The CSV keeps the elapsed timestamps and records CPU upload, render callback wait and GPU blit submission times.
5. Focus the Game view and press **P** or click **Hide controls** for clean presentation. Press **P** again or **Esc** to restore the controls. This works in composite and baseline views. Switch off Corner colors before recording the tunnel.
6. Press **F** or click **Filter: ON (F)** in composite mode to toggle the adaptive 3D One Euro eye filter. Filtering applies only to the virtual rendering eye; raw screen corners still drive the compositor homography.
7. In the calibration tunnel (`1: Tunnel`), press **G** or click **Foreground: OFF (G)** to toggle an optional green foreground block at `W (0, 0, +100) mm` (disabled by default). In Composite mode, foreground geometry on `IForegroundWorld` renders through a dedicated full-camera projection (`FullCameraProjection`) and composites over the monitor bezel and surrounding camera image (`art/foreground/unity/`), while hiding only the foreground block if `eye.z <= 127 mm` (`near = 10 mm` + half-depth + 5 mm margin).

The compositor uses a four-corner warp on the distorted camera frame. In the independent offline comparison, 16 of 17 viewpoints passed the pose checks. Sample 15 diverged for both profiles. Across 64 valid corners, median error was 2.67 px for main and 3.20 px for retry. All 68 manually observed edge deviations are usable even when a pose fails. Their absolute median was 1.21 px and maximum was 3.97 px. These clicks characterize offline geometry, not every live frame.

## Final latency comparison

The Galaxy S25 supplied the Camo USB feed at 1920 × 1080 with `camera_main.json`. The Note 20 Ultra recorded the physical event and display together at 60 FPS. Manual cue selection is uncertain by roughly one to two frames (17–33 ms). The video filenames contain `droidcam60`, but the cue modes identify Camo and the Unity logs record the Camo profile. The filenames alone do not identify the camera source.

| Experiment | Filter | Cues | Median (ms) | Mean (ms) | Range (ms) |
| --- | --- | ---: | ---: | ---: | ---: |
| A · Camera path | Off | 5 | 283 | 290.0 | 283–300 |
| A · Camera path | On | 5 | 283 | 290.0 | 283–300 |
| B · Virtual view, right to left | Off | 4 | 283 | 287.5 | 283–300 |
| B · Virtual view, right to left | On | 4 | 317 | 312.5 | 300–317 |
| B · Left-to-right cross-check | On | 4 | 317 | 316.7 | 317–317 |

- [Experiment A cues](../metrics/latency-20261227-camo-opt-camera-cues.csv) show no detectable difference in median background video delay. The earlier 333 ms median came from a different run at a different recording rate. The observed 50 ms decrease cannot be attributed solely to detector optimization.
- [Experiment B cues](../metrics/latency-20261227-camo-opt-view-cues.csv) show about 33 ms higher median response time and 25 ms higher mean with filtering on, calculated before rounding. One pass per condition left the recording frame before the mark. The small sample and manual uncertainty limit precision. This comparison does not establish an upper bound on smoothing delay. The reverse direction has no matching filter-off trial.
- Post-warm-up changed-content rates were **35.84 FPS** for the full A session and **34.09 FPS** for B. These rates combine both filter states and include camera fallback. Of 2,772 A frames, 232 lacked valid poses. Of 6,270 B frames, 103 lacked valid poses. The cue files do not link video timestamps to Unity frame IDs, so individual cues cannot be classified as rendered or fallback from the CSVs alone.
- The [control check](../metrics/tracking-20261227-214142-140.csv) contains 14 consecutive runs of constant filter state, or **13 transitions**. It records the resulting states. It does not distinguish the F key from the toolbar or log presentation hotkeys.

```powershell
$python = '.\calibration\.venv\Scripts\python.exe'
& $python metrics/analyze.py timing metrics/tracking-20261227-220124-809.csv metrics/composite-20261227-220129-412.csv
& $python metrics/analyze.py timing metrics/tracking-20261227-232908-279.csv metrics/composite-20261227-232918-111.csv
```

## Historical latency investigation

### M5 baseline status

The project at `bd898b3` compiles against Unity's Editor compiler inputs, and the five Python analysis tests pass. Desktop Play Mode verified the presentation button, Camera baseline, Resume composite and recovery. The P and Esc shortcuts still need confirmation. On the desktop smoke test, Camera baseline processed 56.38 FPS and the two raw composite segments processed 27.37 and 27.08 FPS. The baseline median Update-to-submit time was 5.50 ms, compared with 29.13 and 29.62 ms on the composite segments. These Editor smoke-test figures do not measure sensor-to-display delay. The archived 14:27 Editor run matched 3,435 consecutive tracking and compositor frame IDs at 34.32 FPS. Its median interval was 29.06 ms, with a 95th percentile of 34.43 ms. On successful tunnel frames, median CPU upload, render callback wait and blit submission took 0.94, 6.01 and 0.04 ms. These logs predate the new acquisition-adjacent and tracking stage timings. The historical filmed cue gaps were 8–11 tablet frames at about 30 FPS, with a median of 300 ms. The following comparisons informed camera selection.

The recorded Editor comparison processed 53.96 FPS in Camera baseline and 30.87 FPS in the final raw composite pass. Median CPU Update-to-submit was 5.90 and 25.60 ms, respectively. These are full mode-segment statistics. The filmed measurements below use the actual presentation timestamps.

### First filmed comparison

The student mounted the Galaxy S25, connected it over USB, and fixed the Tab S9 in one position for the comparison. The tablet filmed the real tape measure and the laptop together. The matching cue was the early rise of the blue housing, while it was still outside the composite mask. The original 1920 × 1080 recording has 6,525 frames at nominal 30 FPS. We scored four distinct Camo lifts and five in each Unity mode. The source file stays local. The [cue CSV](../metrics/latency-20261226-editor-cues.csv) records the zero-based frame selections and the actual presentation timestamps. Manual matching uncertainty is approximately 1–2 tablet frames (33–67 ms). Visible cue size, camera perspective and UI occlusion limit frame selection precision.

| Condition | Cues | Median (ms) | Mean (ms) | Range (ms) |
| --- | ---: | ---: | ---: | ---: |
| Camo Studio preview | 4 | 267 | 275 | 267–300 |
| Unity Editor Camera baseline | 5 | 300 | 280 | 200–333 |
| Unity Editor raw composite | 5 | 333 | 313 | 267–333 |

Most of the observed delay is already present in the Camo preview condition, before Unity work. This measure includes the S25, transport, buffering, Camo preview and laptop display. It cannot separate their contributions. The differences between adjacent medians are each one tablet frame. The recorded median CPU Update-to-submit was 5.90 ms for Camera baseline and 25.60 ms for the raw composite. Grayscale conversion and marker detection was the largest measured raw-composite CPU stage at 11.95 ms median. Use the standalone runs and matched transport trials before choosing an optimization.

For a frame-gap cross-check with `metrics/analyze.py latency 30`, use the real:preview frame numbers from the cue CSV. To reproduce the exact delays, extract frame timestamps in presentation order with `ffprobe -v error -select_streams v:0 -show_entries frame=best_effort_timestamp_time -of csv=p=0 footage3_30fps.mp4`. Subtract the real-event timestamp from the displayed-event timestamp and convert to milliseconds. The nominal-rate cross-check differs from these measured gaps by at most 0.14 ms.

### DroidCam USB preview comparison

Five early tape-measure rises in `footage4_30fps.mp4` measured 200, 233, 200, 200 and 233 ms. The median was 200 ms, the mean 213 ms and the range 200–233 ms. Compared with Camo Studio over USB (267 ms median), DroidCam's median was 67 ms lower, about two frames at the tablet's recording rate. The [DroidCam cue CSV](../metrics/latency-20261226-droidcam-cues.csv) preserves the zero-based frame selections and presentation timestamps. The DroidCam client requested 1080p with AVC/H.264 over USB. The laptop preview was rotated and enlarged for visibility. The two recordings used slightly different stand positions. Cue matching and the preview setup limit the precision of the comparison.

DroidCam's Unity camera-only test delivered 1920 × 1080. Across 52.74 s, Unity received 29.88 updates per second, submitted 29.92 FPS to the compositor and measured 28.67 changed-content FPS, with 64 repeated sampled signatures. After omitting the first five seconds, the rates were 30.00 updates and 28.76 changed-content FPS. At the initial 30 FPS client setting, the source was below the 30 FPS target by this repeat-content check.

After setting both DroidCam's phone Target FPS and Windows Video FPS to 60, Unity still received 1920 × 1080. The camera-only run matched all 3,334 frame IDs across 63.56 s. It received 52.44 updates per second, with 1,275 repeated sampled signatures and 32.38 changed-content FPS. After a five-second warm-up it measured 32.60 changed-content FPS, with eleven complete five-second windows at 31.2–33.6 FPS. The median changed-frame interval was 33.06 ms and p95 was 52.09 ms after warm-up.

To quantify 60 FPS DroidCam latency with lower quantization error, we filmed five tape-measure lifts at 60 FPS on a Note 20 Ultra (16.7 ms/frame; ~1–2 frames or ~17–33 ms manual cue uncertainty):
- **DroidCam 60 FPS USB preview** (`footage5_droidcam60_preview_note20_60fps.mp4`, [cue CSV](../metrics/latency-20261227-droidcam60-preview-cues.csv)): **183 ms** median and mean (all 5 cues = 11 frames @ 60.00 FPS), ~83 ms lower than Camo's 30 FPS USB preview (267 ms median).
- **DroidCam Unity Editor camera-only** (`footage6_droidcam60_unity_note20_60fps.mp4`, [cue CSV](../metrics/latency-20261227-droidcam60-unity-cues.csv)): **234 ms** median, **227 ms** mean (217–234 ms, 13–14 frames @ 59.82 FPS), ~66 ms lower than Camo's Editor Camera baseline (300 ms median). However, in that Unity session (`tracking-20261227-195229-055.csv` / `composite-20261227-195230-153.csv`), DroidCam delivered 29.82 updates/s and **28.57 changed-content FPS** (below the 30 FPS target), and even at 60 FPS camera-only had only 32.60 changed-content FPS headroom before adding tracking and compositing.

**Camera selection decision.** We retained Camo with camera_main.json. DroidCam had lower preview and baseline medians, but the December 27 Unity run delivered 28.57 changed-content FPS. We observed different delivered rates across restarts. The logs cannot identify the cause. The 60 FPS recording rate describes the measuring phone and does not establish the Unity input rate.

Sampled `frame_signature` logging is now enabled in **all modes** (including full composite) so `metrics/analyze.py timing` reports `changed-content FPS` and post-warm-up 5-second windows for live tracking and composite runs as well as camera-only benchmarks. Clear **Camera Only Device** on **Main Camera → Tracking Preview** for normal calibrated Camo tracking.

```powershell
.\calibration\.venv\Scripts\python.exe metrics/analyze.py timing metrics/tracking-20261226-173107-463.csv metrics/composite-20261226-173109-116.csv
.\calibration\.venv\Scripts\python.exe metrics/analyze.py timing metrics/tracking-20261226-174036-162.csv metrics/composite-20261226-174037-428.csv
.\calibration\.venv\Scripts\python.exe metrics/analyze.py timing metrics/tracking-20261227-195229-055.csv metrics/composite-20261227-195230-153.csv
```

### Film comparable runs

Keep the S25 fixed, the Camo settings unchanged and all markers visible. Use a bright moving object beside the screen so the virtual window cannot hide it. With the tablet, film the real event and its displayed copy **in the same shot**. Use the same cue each time, such as crossing a fixed line. Repeat at least five times per condition after warm-up. Use a high recording frame rate if available.

1. Film Camo Studio's preview alone. Record transport (USB or wireless), resolution, requested FPS and camera settings.
2. In Unity select **Composite → Camera baseline**. This retains camera acquisition, orientation, upload and blit while skipping marker detection, pose and tunnel rendering. This mode intentionally clears the tracker. Its CAMERA_BASELINE rows are separate from lost poses.
3. Click **Resume composite** and repeat with the raw eye. Repeat both Unity modes in a Windows build to isolate Editor overhead. Stop Play or close the build before analyzing its files.
4. Compare medians and spread. If Camo is already slow, compare USB and wireless where available. If Unity baseline adds most delay, investigate capture buffering and display settings. If only the tunnel adds substantial delay, inspect the stage timings first. Change one variable per trial. Recheck at least 30 processed FPS and visible alignment after every change.

Use the same laptop panel and the same approximate on-screen height for the moving object in each preview. Keep the phone, tablet and physical cue fixed. Place a bright card or strip beside the marked monitor and sweep it in one direction past a fixed reference mark. Start from the same side each time and leave about two seconds between crossings. Five or more clear crossings per clip let us compare the median and spread. Record separate clips for Camo, Editor baseline, Editor raw composite, standalone baseline and standalone raw composite. If the tablet offers 60 FPS in ordinary video mode, use it for every clip. Record the actual file frame rate and use per-frame timestamps if the video is variable-rate.

For the Windows comparison, build the enabled SampleScene from **File → Build Profiles** using Windows x64 with **Development Build** unchecked. An output folder under `FishTankVR/Builds/` keeps generated files out of Git. Place `configs/camera_main.json` and `configs/window_config.json` in a `configs` folder next to the executable. Stop the Editor session before opening the build. Keep Camo's lens, focus, crop, transport and capture settings fixed through both Unity comparisons. Repeat USB versus wireless if both are available and Camo accounts for much of the observed delay. If a resolution comparison is warranted, use a separate calibrated profile for that mode and verify that Unity receives the intended frame size.

Use PowerShell from the repository root. Substitute the matching files for each run. The examples reproduce M5 results and the historical M4 frame-gap check. For a constant-rate recording, supply its frame rate followed by real and displayed frame numbers. For variable-rate footage use presentation timestamps instead.

```powershell
$python = '.\calibration\.venv\Scripts\python.exe'
& $python metrics/analyze.py timing metrics/tracking-20261227-203645-538.csv metrics/composite-20261227-203650-434.csv
& $python metrics/analyze.py jitter metrics/tracking-20261227-203851-205.csv
& $python metrics/analyze.py latency 30 813:824 1152:1160 2026:2035
& $python metrics/analyze.py alignment metrics/comparison-20261227-204808.csv
& $python metrics/analyze.py motion metrics/tracking-20261227-203645-538.csv
& $python metrics/generate_m5_plots.py
& $python metrics/test_analyze.py
```

Editor logs are under metrics/. Standalone logs are under Application.persistentDataPath/metrics. The Console prints paths. Pair a composite file with the tracking file from the same Play session. Their elapsed clocks have different origins. The analyzer joins frame IDs and checks validity and mode. Full segment FPS includes camera fallback. Stage statistics separate successful tunnel frames, corner tests and deliberate camera baselines.

New tracking CSVs include mode, read_orient_ms, gray_detect_ms and pose_ms. Composite logs add mode and update_to_submit_ms. The latter spans the start of processing a fresh Unity frame through CPU submission of the blit. It excludes time before Unity sees the frame and subsequent GPU/display latency. The render wait includes scheduling. Do not add the total to its component times. Earlier CSVs lack these fields.

For the FPS figure and timing command, match tracking and composite IDs before removing five seconds of warm-up. Count changes in sampled frame signatures, including fallback frames. This estimates changed image content. Stage medians use successful tunnel renders only. The plotted stack totals are sums of stage medians.

For stationary jitter, use the full tracking log after a five-second warm-up. The 2.7% improvement in overall RMS and 69.9% reduction in median step describe different effects. The motion analysis uses valid composite poses and counts only adjacent frame IDs with positive time differences below the 0.4 s reset threshold. Its 3.82 mm median separation is a distance. The 48.9% reduction in p95 step includes genuine movement. Neither statistic measures latency.

## Runtime architecture

| Frame | Origin and axes |
| --- | --- |
| Camera C | Optical center. Right, down, forward (OpenCV). |
| Window W | Active screen center. Right, up, toward viewer. |
| Virtual V | Fixed to W. Use V = W, with negative z behind the glass. |
| Unity scene | Map W points to (x, y, −z) at one explicit conversion boundary. Use one scene unit per mm. |

1. **Capture** a fresh frame with its timestamp. Normalize orientation and mirroring to match calibration.
2. **Track** known ArUco corners using DICT_4X4_50. Estimate the W-to-C pose with PnP. Account for lens distortion exactly once.
3. **Calculate the eye** from X_C = R X_W + t using e_W = −Rᵀt. Validate the pose before smoothing the eye. Preserve raw measurements for evaluation.
4. **Render** from the eye through the physical screen bounds with a manually constructed asymmetric projection matrix. Keep the view axes parallel to the window axes and render to a texture with the screen aspect ratio.
5. **Composite** the texture into the current camera frame using the four screen corners and a homography. Keep the exterior untouched. Use the current valid screen geometry for placement so smoothing the eye does not drag the mask behind the bezel.
6. **Measure** corner alignment, raw and filtered jitter, throughput and latency. Target 30 or more distinct processed camera frames per second.

## M6 worlds

Start Play mode, select **Tunnel** or **Composite**, then press **2** or choose **Clock Tower**. **1** restores the calibration tunnel. **Space** pauses the animation while tracking continues. **F** toggles filtering. In Composite, **P** toggles presentation and **Esc** restores the controls. **3** opens Istanbul.

For a phone-free preview, select **Tunnel → 2 → Natural**. This preset uses the median of 3,959 valid composite poses from the S25 session starting at 12:26:56 on December 28. The eye is 88.6 mm left of center, 173.4 mm above it and 824.6 mm from the screen. Composite always uses live tracking.

![Unity Clock Tower at the Natural viewpoint](../art/clocktower/unity/natural.png)

Compare the [previous placement at the same pose](../art/clocktower/unity/before-natural.png), [frame 4363 viewpoint](../art/clocktower/unity/frame4363.png) and [centered view](../art/clocktower/unity/center.png). These are simulated Unity views without the camera background.

The tower is an open cutaway of the [Blender belfry](../art/clocktower/Belfry.blend). The near two walls and part of the roof are hidden to expose the bell and the two opposite dials. The mechanism is staged closer to the window for parallax. All ten gears use signed tooth ratios and the silent hammer strikes every five seconds. The Unity shader approximates the Blender materials and lighting. The tower and Istanbul share a supersampled 1920-wide render target with mipmaps. The tunnel keeps its original 960-wide target. All three use the selected aperture profile and the same projection and GPU compositor.

Compare the [left](../art/clocktower/unity/left.png), [right](../art/clocktower/unity/right.png), [high](../art/clocktower/unity/high.png) and [close](../art/clocktower/unity/close.png) views. **FishTank → Render belfry previews** writes new images to `FishTankVR/Library/BelfryPreview`.

The active model uses [BelfryWorld.cs](../FishTankVR/Assets/Scripts/Tracking/Worlds/BelfryWorld.cs) and [these Unity resources](../FishTankVR/Assets/Resources/Belfry). The earlier procedural Clockmaker is inactive. See the [asset rebuild guide](../art/clocktower/Belfry.md) and [demonstration controls](demo-guide.md). The three-block tunnel is still the baseline.

### Clock Tower rendering check

Unity 6000.7.0f1 batch mode on the RTX 3050 Laptop GPU with two job workers and Burst compilation disabled measured the following averages over 360 frames per test after warm-up.

| Test | Time | Rate |
| --- | ---: | ---: |
| Animated off-axis draws with changing simulated eye | 2.031 s | 177.27 FPS |
| Synthetic 1920 × 1080 markers, detection, pose, filtering, upload, drawing and composite | 4.760 s | 75.62 FPS |

Run Unity with the project closed or in a separate copy using `-batchmode -job-worker-count 2 --burst-disable-compilation -projectPath <absolute-path-to-FishTankVR> -executeMethod BelfryPreview.Run -quit`. Keep GPU rendering enabled and the sibling `configs` directory available. The synthetic test uses a translated marker board with a simplified background. It omits camera delivery, webcam readback, live input content checks and display pacing. See the [final standalone measurements](../metrics/m7/results.csv) for live Camo throughput.

### Istanbul

Select **Tunnel → 3 → Natural** for a preview without the phone. In Composite mode press **3**. Pause with **Space** when the ferry passes behind Kız Kulesi, then move sideways to reveal it. The ferry repeats every 24 seconds of running world time.

![Istanbul from the Natural viewpoint in Unity](../art/istanbul/unity/natural.png)

Compare the [laptop Natural view](../art/istanbul/unity/laptop-natural.png), [center](../art/istanbul/unity/center.png), [close](../art/istanbul/unity/close.png), [left](../art/istanbul/unity/left.png) and [right](../art/istanbul/unity/right.png). The two side views use the same animation time. The laptop layout scales the coast separately and shortens the scene depth to fit its smaller opening. Both retain the calibrated off-axis camera.

[The Unity implementation](../FishTankVR/Assets/Scripts/Tracking/Worlds/IstanbulWorld.cs) samples the [Blender animation](../art/istanbul/README.md) and extends the ferry route. The desktop URP shaders approximate the sunset, glass and water. Reflections use mirrored geometry and the URP opaque texture. Keep Opaque Texture enabled on the desktop pipeline.

Use **FishTank → Render Istanbul previews** to regenerate both sets in `FishTankVR/Library/IstanbulPreview`. For timings run Unity with `-batchmode -projectPath <absolute-path-to-FishTankVR> -executeMethod IstanbulPreview.Run -quit` with GPU rendering enabled. On Unity 6000.7.0f1 and the RTX 3050 Laptop GPU, 360 warmed-up off-axis draws took 1.470 s (244.93 FPS). The synthetic 1080p composite took 3.969 s for 360 valid frames (90.71 FPS). After extending the shoreline, a separate run with three job workers and Burst compilation disabled measured 215.28 draw FPS and 85.16 synthetic composite FPS. The same exclusions as the Clock Tower benchmark apply. Check live changed-content FPS with the S25 before accepting the 30 FPS target.

### First phone check and off-angle retest

The December 28 run paired tracking `152427-397` with composite `152445-565` by frame ID. This was one mixed session with no world or pause labels. It included 9,469 frames over 241.8 seconds at 1920 × 1080 with filtering on. After five seconds of warm-up, changed camera content averaged 38.33 FPS including fallback. Counting changed frames with a successful warp yielded 5,498 / 236.8 s = 23.22 FPS. Neither rate establishes Istanbul-only performance.

Across the full run 5,763 frames were composited. Of 3,706 camera-only frames, 2,761 had fewer than two known markers and 799 exceeded the reprojection RMS limit. Around frame 7444, 20 of 81 frames failed that limit. The original logs lack detected corners, so the new retry needs live verification.

Repeat 60 seconds each stationary and moving after warm-up, with the animation running. Keep the extreme-angle and lens-cover tests separate. The composite CSV now records `world`, `paused` and `foreground_rendered`. A zero in the last column means the overlay was not submitted, including during fallback. For the foreground test keep six or more markers visible and watch for camera-only flashes as you raise the phone. The hand is part of the camera background and has no separate occlusion mask.

Unity previews from the [recorded eye at frame 3556](../art/istanbul/unity/frame3556.png), [opposite eye](../art/istanbul/unity/opposite.png), [high](../art/istanbul/unity/high.png) and [low](../art/istanbul/unity/low.png) show the extended set. The ferry phase is simulated.

### December 28 phone retest

[Tracking log](../metrics/tracking-20261228-174622-897.csv) and [composite log](../metrics/composite-20261228-174650-990.csv) cover 7,663 matched frames with no missing IDs, 193.32 s of composite output, Camo 1920 × 1080 and camera_main.json. Processed rate was 39.63 FPS. After the first five seconds, changed camera content averaged 39.20 FPS (37 complete five-second windows at 32.2–46.4 FPS). Counting only changed frames that also received a valid warp gives **28.50 FPS** over the same elapsed time. Capture continued during tracking loss.

| Segment | Frame IDs | Duration | Valid / total | Changed camera FPS | Changed and composited FPS |
| --- | --- | ---: | ---: | ---: | ---: |
| Istanbul | 1114–4783 | 92.44 s | 2758 / 3670 | 39.28 | 29.14 |
| Clock Tower | 4784–5487 | 17.74 s | 563 / 704 | 39.09 | 29.20 |
| Final unpaused tunnel segment | 5901–8614 | 67.28 s | 1721 / 2714 | 40.09 | 24.41 |

Rates above compare consecutive camera signatures, dropping five seconds per segment and retaining all elapsed time in the denominator. Valid counts include warm-up. The tunnel segment includes time before G was enabled. Between frames 5959 and 8511 every valid frame included the foreground overlay (1,663 submissions). This verifies submission, not perceptual stability.

All 5,617 valid poses produced a warp. Of the 2,046 fallback frames, 1,877 had fewer than two known markers, 89 failed continuity, 67 exceeded the RMS limit and 13 awaited confirmation. The second exclusion was used on 121 successful poses. For Istanbul alone, 800 of 912 fallbacks had insufficient markers. This mixed off-angle test does not establish sustained 30 valid changed frames per second. Repeat each world stationary and moving with the markers visible per M6.4.

### Experimental green screen

The green key starts off. Use an extended desktop with Unity on a separate display. For a physical bezel with paper markers, open [green-screen.html](../calibration/green-screen.html) on the marked monitor and click the page for full screen. For the calibrated laptop, run `calibration\.venv\Scripts\python.exe calibration\show_laptop_markers.py --green` with the laptop profile in Unity. The laptop window turns green while the marker margins stay white.

In **Play → Composite** focus the Game view, press **1** and **K**, then move your hand across the aperture without covering the markers. **G** should bring the green block in front of your hand. Keying works in all three worlds. Camera fallback, camera baseline and corner diagnostics bypass the key. The composite CSV records `chroma_key_applied`.

The shader replaces green-dominant camera pixels only inside the tracked aperture and draws the virtual foreground last. It cannot determine whether a real object is closer than the green block. Green objects can disappear and reflected green light can soften edges. Switch **K** off to restore normal compositing.

**FishTank → Render foreground previews** checks a synthetic [hand](../art/foreground/unity/key-hand.png), [foreground overlay](../art/foreground/unity/key-block.png), exterior green patch and exact restoration. On the S25, a bright green monitor washed out to pale cyan when viewed head-on. Lowering the monitor brightness restored the key. Check straight on first, then from both sides.

### Istanbul tea shelf

In **Composite → 3**, press **G** to put the tea service on a shelf attached to the lower right of the window. Press it again for the original balcony table. The external monitor places the glass center 66 mm in front of the screen. The shelf scales down on the laptop. The full-camera pass allows the tray to extend across the bezel. The simulated Tunnel view clips at the aperture. At very close range the original table returns until the shelf clears the camera near plane.

**K** is optional. With the green key active the hand occludes the background while the shelf and tea remain in front. This is a fixed layer order. See the [Unity preview](../art/istanbul/unity/tea-framed.png) and [side view](../art/istanbul/unity/tea-angle.png) with a simulated monitor. Regenerate with **FishTank → Render foreground previews**.

#### Live tea shelf test · December 28

The S25 and Camo USB at 1920 × 1080 captured the external monitor in Unity Editor. At frame 7638 the hand covered the water and the tea remained visible across the bezel. Tracking used seven markers with 2.72 px reprojection RMS. The filter, shelf and green key were on.

[Tracking log](../metrics/tracking-20261228-195932-488.csv) and [composite log](../metrics/composite-20261228-195941-083.csv) include two Istanbul segments with the shelf and key rendered on valid frames.

| Frames | Duration | Valid poses | Changed camera FPS | Valid changed FPS | Valid FPS in 5 s windows |
|---|---:|---:|---:|---:|---:|
| 3365–5642 | 63.91 s | 1964 / 2278 | 35.85 | 30.62 | 12.2–36.6 |
| 6270–7971 | 50.14 s | 1663 / 1702 | 33.49 | 32.63 | 29.2–35.0 |

Rates exclude the first five seconds of each segment and include fallback time. Valid changed FPS counts a changed camera signature only when tracking yielded a valid composite. The second segment averaged 33.92 processed and 33.56 changed camera FPS including warm-up. Eight of its nine complete post-warm-up windows reached 30 valid changed FPS. In the first segment, 275 of 314 fallbacks had insufficient markers. Keep the marker border visible during the demo. Controlled M6.4 runs remain open.

### Markerless green-screen tracking experiment (`feature/markerless-screen`)

Implemented on branch `feature/markerless-screen` (branched from `de23b33`, preserving `feature/fullscreen-digital-window` as fallback). The laptop displays a uniform pure-green `(0, 255, 0)` `1920 × 1080` screen without ArUco markers, borders, or corner fiducials, while [MarkerlessScreenTracker.cs](../FishTankVR/Assets/Scripts/Tracking/MarkerlessScreenTracker.cs) tracks the `346.0 × 195.0 mm` panel edge-to-edge and reuses the same green display for chroma-key hand occlusion (`_MarkerMaskCount = 0`).

- **Launch:** Run `.\calibration\.venv\Scripts\python.exe calibration\show_laptop_markers.py --markerless` on the laptop display and `Run Unity.bat → 3` (`--window-profile window_laptop_markerless.json`) on the projector/external monitor.
- **Pipeline:** Quarter-resolution HSV green segmentation + 3×3 open / 5×5 close + largest connected component (`3%–92%` area) + convex hull coarse quad → full-resolution 4-side subpixel green-to-non-green edge sampling (48 stations/edge, rejecting warm skin) → deterministic 2-point RANSAC + orthogonal total-least-squares 4-line fit → adjacent line intersection → `IPPE`/`Iterative` PnP + continuity gating (`25 mm + 1000 mm/s`).
- **Fallback:** To use digital markers, close the player and green viewer, run the viewer with `--green-fullscreen` instead of `--markerless`, then launch `Run Unity.bat → 2`. The display pattern and player profile must match.
- **Limits:** The tracker requires all four fitted sides. Each needs at least 6 accepted samples out of 48 spanning at least 12% of the estimated side length. These thresholds do not guarantee a particular occlusion tolerance. If one side fails, the player shows the camera feed until tracking recovers. Keep the whole bezel in frame. Under K, green clothing and objects may disappear.
- **Diagnostics:** The tracker reuses the segmentation buffers and constant PnP matrices. Point extraction and pose estimation still use temporary arrays and matrices. New tracking logs append `top_inliers,right_inliers,bottom_inliers,left_inliers`. For `INSUFFICIENT_EDGES`, zero identifies a rejected fitted side. The older logs record only the number of fitted sides in `known_markers`. Line-fit RMS describes how closely accepted samples follow the lines. Independent bezel alignment requires a separate corner check.

#### Standalone markerless rehearsal · December 28

[Tracking](../metrics/tracking-20261228-223225-951.csv) and [composite](../metrics/composite-20261228-223304-778.csv) cover two composite segments separated by 86 camera-baseline frames. No invalid pose was warped. Fallback frames still count toward elapsed time. Rates use capture timestamps, compare consecutive frame signatures and exclude five seconds per segment. Valid changed FPS counts changes with a successful virtual composite.

| Frames | Measured time | Valid composites after warm-up | Changed camera FPS | Valid changed FPS | Complete 5 s windows ≥30 | Median line RMS on valid poses |
|---|---:|---:|---:|---:|---:|---:|
| 1760–6491 | 97.39 s | 4,124 / 4,527 (91.1%) | 45.56 | 41.47 | 18/19 | 0.75 px |
| 6578–37787 | 672.82 s | 23,649 / 30,979 (76.3%) | 45.14 | 34.50 | 101/134 | 0.81 px |

- In the first Istanbul G+K interval (4863–5448), both flags were set on 515 of 586 frames. Including intervening fallbacks, 503 changed composites over the full 12.93 s yielded **38.90 FPS**. Dropping five seconds from this interval yields **36.69 FPS**.
- The longest loss lasted **82.35 s** from frame 12717 through 16850. All 4,134 frames had only three accepted sides. Frame 16851 recovered. The original log cannot identify the missing side or the physical cause.
- The later Istanbul G+K interval (20444–37182) had 16,739 consecutive valid frames over 377.48 s. After its own five-second warm-up, **43.58 valid changed FPS** and 74/74 complete windows ≥30. The estimated eye moved within a roughly 16 × 12 × 6 mm range, so this primarily tests stationary stability.
- Stationary sample (3998–4177, 3.72 s) measured raw to filtered eye RMS of **0.67 → 0.41 mm** and median step **0.377 → 0.061 mm**.

Reproduce the segment rates and recovery events from the repository root.

```powershell
.\calibration\.venv\Scripts\python.exe metrics\analyze.py timing metrics\tracking-20261228-223225-951.csv metrics\composite-20261228-223304-778.csv
```

For the next check, keep Istanbul, G, K and filtering active. Allow five seconds to settle, then hold still for 60 s, move for 60 s while keeping all edges visible, partially cover sides for 30 s and deliberately obscure and reveal a full edge for 30 s. Note the approximate time and side of any unexpected dropout. Evaluate the intentional loss separately from normal movement.

## Final standalone evaluation (December 29)

Nine standalone Windows x64 runs (`RTX 3050 Laptop GPU`, `OpenCV 4.14.0`, `camera_main.json`, `window_laptop_green_aruco.json`, `1920 × 1080` Camo USB, One Euro filter on) are archived under [metrics/m7/](../metrics/m7/) and summarized in [results.csv](../metrics/m7/results.csv). Reproduce both the summary table and [m7_final_performance.svg](../report/figures/m7_final_performance.svg) from the repository root:

```powershell
.\calibration\.venv\Scripts\python.exe metrics\m7\summarize.py
.\calibration\.venv\Scripts\python.exe metrics\m7\generate_m7_plot.py
```

- **Primary baseline (Runs 1–6, unpaused, foreground/key off):** All three worlds exceeded `42` valid changed-content FPS in both stationary (`43.50`, `47.69`, `48.04` FPS; `100%` valid) and moving (`42.92`, `47.13`, `42.11` FPS; `92.3–97.8%` valid) conditions, passing `88/89` complete 5 s windows ≥ 30 FPS (one dip in moving Tunnel at `28.6` FPS). Stationary laptop 3D RMS (raw → filtered) improved from `0.357 → 0.329 mm` (Tunnel), `0.445 → 0.427 mm` (Clock Tower), and `0.273 → 0.227 mm` (Istanbul), with median step dropping from `0.072 / 0.069 / 0.077 mm` to `0.016 / 0.014 / 0.015 mm`.
- **Supplementary foreground + chroma key (Runs 7–8):** Continuous tails starting at frames `38377` and `41678` (minus 5 s warm-up, keeping all fallbacks) measured `41.48` valid changed FPS in Tunnel (`10/10` windows ≥ 30, `90.8%` valid) and `39.70` in Istanbul (`9/11` windows ≥ 30, `86.3%` valid). Because these shorter demonstrations used different motions and occlusions, they do not establish a causal FPS cost.
- **Stress & recovery (Run 9):** Averaged `39.73` valid changed FPS (`82.4%` valid, `15/20` windows ≥ 30) across Tunnel and Istanbul with `44` post-warm-up loss spans (longest `3.94 s`, ending valid).
