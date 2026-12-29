# Quantitative Evidence Verification Map

This supplementary document maps every quantitative result reported in the CSE462 final report (`report/CSE462_Final_Report.pdf`) to its underlying configuration file, recorded CSV log(s), reproducible analysis command, and exact test conditions.

## 1. Camera Calibration & Display Models

| Metric | Verified Value | Source File | Hardware & Conditions |
| --- | --- | --- | --- |
| Primary calibration (`camera_main.json`) | `0.61046 px` RMS, `22` retained views, `1920 × 1080`, `fx=2363.86`, `fy=2364.30`, `cx=974.83`, `cy=667.00` | [camera_main.json](../configs/camera_main.json) | Galaxy S25 + Camo USB, ChArUco 7×10 (`25.0 mm` square, `18.75 mm` `DICT_4X4_50`), `focus_locked=true`, `exposure_locked=false` |
| Retry calibration (`camera_retry.json`) | `0.52888 px` RMS, `15` retained views, `1920 × 1080`, `fx=2273.86`, `fy=2274.59`, `cx=969.73`, `cy=593.09` | [camera_retry.json](../configs/camera_retry.json) | Same lens/setup; retained for comparison only (`camera_main.json` scored better on independent alignment) |
| External monitor aperture | `476.0 × 269.0 mm`, corners `(±238.0, ±134.5, 0)` mm, 8 × `30.0 mm` paper markers at `z = +4.0 mm` | [window_config.json](../configs/window_config.json) | Ruler-measured lit area; printed markers on bezel |
| Laptop green ArUco aperture | `346.0 × 195.0 mm`, corners `(±173.0, ±97.5, 0)` mm, 8 × `21.6458 mm` coplanar markers at `z = 0.0 mm` | [window_laptop_green_aruco.json](../configs/window_laptop_green_aruco.json) | `BOE0CFD` `1920 × 1080` panel (`125%` scaling, DPI-aware viewer) |
| Laptop fullscreen / inset / markerless | `346.0 × 195.0 mm` (fullscreen & markerless); `284.73 × 133.61 mm` (inset) | [configs/](../configs/) | `BOE0CFD` `1920 × 1080`; markerless uses 0 markers |

## 2. Independent Screen-Corner Alignment (`metrics/analyze.py alignment`)

**Command:**
```powershell
.\calibration\.venv\Scripts\python.exe metrics\analyze.py alignment metrics\comparison-20261227-204808.csv
```

| Profile | Valid / Total Views | Corner Error (`n=64`) | Edge Bow (`n=68` clicks) | Notes |
| --- | --- | --- | --- | --- |
| `camera_main.json` (active) | `16 / 17` | Median **2.67 px**, mean **3.01 px**, p95 **5.68 px**, max **8.31 px** | Median **1.21 px**, mean **1.51 px**, p95 **3.66 px**, max **3.97 px** | Sample 15 diverged (`eye_z < 50 mm`, extreme grazing angle) and is excluded from valid-pose corner stats |
| `camera_retry.json` | `16 / 17` | Median **3.20 px**, mean **3.36 px**, p95 **6.66 px**, max **8.81 px** | Same 68 physical clicks | Also diverged on Sample 15 |

## 3. Stationary Jitter & Dynamic Filtering (`metrics/analyze.py jitter` & `motion`)

**Commands:**
```powershell
.\calibration\.venv\Scripts\python.exe metrics\analyze.py jitter metrics\tracking-20261227-202751-946.csv
.\calibration\.venv\Scripts\python.exe metrics\analyze.py jitter metrics\tracking-20261227-203851-205.csv
.\calibration\.venv\Scripts\python.exe metrics\analyze.py motion metrics\tracking-20261227-203645-538.csv
```

| Measurement | Verified Result | Source CSV | Condition |
| --- | --- | --- | --- |
| Pre-SubPix stationary raw jitter | `n=2048` (`75.74 s`), `std=(0.261, 0.431, 0.408) mm`, 3D RMS **0.648 mm**, max `4.077 mm` | `tracking-20261227-202751-946.csv` | Editor, Camo `1920×1080`, external monitor, 5 s warmup |
| Post-SubPix stationary raw jitter | `n=3536` (`101.02 s`), `std=(0.099, 0.140, 0.038) mm`, 3D RMS **0.176 mm**, max `0.472 mm`, median step **0.0200 mm**, p95 step `0.0651 mm` | `tracking-20261227-203851-205.csv` | Editor, half-scale ArUco + full-res `CornerSubPix`, 5 s warmup |
| Post-SubPix stationary One Euro filtered | `std=(0.096, 0.137, 0.038) mm`, 3D RMS **0.171 mm** (−2.7%), max `0.443 mm`, median step **0.0060 mm** (**−69.9%**), p95 step `0.0148 mm` (**−77.2%**) | `tracking-20261227-203851-205.csv` | Same run (`EyeFilter`: `minCutoff=1.2 Hz`, `beta=0.008`, `dCutoff=1.0 Hz`); mean of 20 complete 5 s window RMS: `0.06955 → 0.05624 mm` |
| Dynamic moving + lens-cover recovery | `1,965` valid poses (`1,945` consecutive pairs), median separation **3.82 mm** (`3.815 mm`), median step `1.952 → 1.678 mm` (−14.0%), p95 step `8.914 → 4.556 mm` (−48.9%), post-gap (`>=0.4 s`) separation `[0.0, 0.0] mm` | `tracking-20261227-203645-538.csv` | Editor moving composite with two deliberate lens-cover losses |

## 4. Editor Throughput, Stage Optimization & DroidCam Comparison (`metrics/analyze.py timing`)

| Run / Mode | Frames | Processed FPS | Post-Warmup Changed FPS | Valid Changed FPS (5 s win ≥30) | Median `gray_detect_ms` | Median `update_to_submit_ms` | Source CSV Pair |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| Camo pre-opt moving (Editor) | 1,807 | 29.06 | 28.87 | 28.56 (`0/11`, `27.8–29.4`) | 15.11 ms | 28.17 ms | `20261227-202204-284` / `202207-541` |
| Camo opt moving + loss (Editor) | 2,299 | 41.73 | 41.16 | 34.65 (`7/10`, `15.4–40.4`) | 5.28 ms | 18.06 ms | `20261227-203645-538` / `203650-434` |
| Camo opt stationary (Editor) | 3,621 | 34.98 | 34.72 | 34.72 (`19/19`, `32.0–37.8`) | 6.83 ms | 21.45 ms | `20261227-203851-205` / `203854-978` |
| DroidCam 30 FPS cam-only (Editor) | 1,577 | 29.92 | 28.76 | N/A (`CAMERA_BASELINE`) | — | 4.50 ms | `20261226-173107-463` / `173109-116` |
| DroidCam 60 FPS cam-only (Editor) | 3,334 | 52.49 | 32.60 | N/A (`CAMERA_BASELINE`) | — | 5.94 ms | `20261226-174036-162` / `174037-428` |
| DroidCam Dec 27 cam-only (Editor) | 28,904 | 29.82 | 28.59 | N/A (`CAMERA_BASELINE`) | — | 4.62 ms | `20261227-195229-055` / `195230-153` |

## 5. Filmed End-to-End Latency (`metrics/latency-*.csv`)

All cue files store zero-based frame indices and `ffprobe` presentation timestamps; manual cue uncertainty is ±1–2 recording frames (±33–67 ms at 30 Hz; ±17–33 ms at 60 Hz).

| Condition | Recording Rate | Cues (`n`) | Median (ms) | Mean (ms) | Range (ms) | Cue CSV & Paired Unity Session |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Camo USB Preview (historical) | 30 Hz | 4 | 267 | 274.9 | 267–300 | `latency-20261226-editor-cues.csv` |
| Camo Editor Camera Baseline | 30 Hz | 5 | 300 | 279.9 | 200–333 | `latency-20261226-editor-cues.csv` |
| Camo Editor Pre-Opt Composite | 30 Hz | 5 | 333 | 313.2 | 267–333 | `latency-20261226-editor-cues.csv` |
| DroidCam 30 FPS USB Preview | 30 Hz | 5 | 200 | 213.3 | 200–233 | `latency-20261226-droidcam-cues.csv` |
| DroidCam 60 FPS USB Preview | 60 Hz | 5 | 183 | 183.3 | 183–183 | `latency-20261227-droidcam60-preview-cues.csv` |
| DroidCam Unity Cam-Only | 60 Hz | 5 | 234 | 227.4 | 217–234 | `latency-20261227-droidcam60-unity-cues.csv` |
| **Camo Opt. Exp A (Camera Path, F OFF)** | 60 Hz | 5 | **283** | 290.0 | 283–300 | `latency-20261227-camo-opt-camera-cues.csv` (`220124` / `220129`, 35.84 changed FPS) |
| **Camo Opt. Exp A (Camera Path, F ON)** | 60 Hz | 5 | **283** | 290.0 | 283–300 | Same session |
| **Camo Opt. Exp B (View R→L, F OFF)** | 60 Hz | 4 | **283** | 287.5 | 283–300 | `latency-20261227-camo-opt-view-cues.csv` (`232908` / `232918`, 34.09 changed FPS) |
| **Camo Opt. Exp B (View R→L, F ON)** | 60 Hz | 4 | **317** | 312.5 | 300–317 | Same session |
| **Camo Opt. Exp B (View L→R, F ON)** | 60 Hz | 4 | **317** | 316.7 | 317–317 | Same session |

## 6. Standalone Laptop Rehearsals (Dec 28–29)

*Note: Individual sessions used different motion and deliberate occlusion sequences and are NOT controlled A/B comparisons.*

| Session | Matched Frames | Capture Span | Processed / Changed FPS | Valid Changed FPS | 5 s Windows ≥30 | Valid Composites | Median Fit RMS | Longest Loss | Source Pair |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | --- |
| Fullscreen green chroma-gated (Dec 28) | 2,203 (comp) | 49.30 s | 44.68 / 42.48 | **42.48** | 8/8 (`32.4–48.6`) | 2,203/2,203 (100%) | 1.61 px | 0 s | `20261228-215710-305` / `215714-338` |
| Markerless Seg 1 (Dec 28) | 4,732 | 102.39 s | 46.23 / 45.56 | **41.47** | 18/19 (`8.6–46.6`) | 4,124/4,527 (91.1% post-warmup) | 0.75 px (line) | 3.39 s | `20261228-223225-951` / `223304-778` |
| Markerless Seg 2 (Dec 28) | 31,209 | 677.82 s | 46.04 / 45.14 | **34.50** | 101/134 | 23,649/30,979 (76.3% post-warmup) | 0.81 px (line) | 82.35 s | Same pair |
| **Green ArUco mixed movement (Dec 29)** | 5,385 | 111.52 s | 48.29 / 47.17 | **45.42** | 19/21 (`29.8–49.6`) | 5,193/5,385 (96.4%) | 1.71 px | 1.57 s | `20261229-003802-231` / `003814-617` |
| **Markerless movement + loss (Dec 29)** | 9,433 (comp) | 204.46 s | 46.13 / 44.96 | **16.00** | 8/39 (`0.0–43.0`) | 3,250/9,433 (34.5%) | 0.78 px (line) | 54.53 s | `20261229-000924-712` / `000932-097` |

## 7. Final Per-World Standalone Performance (December 29, 2026)

**Commands:**
```powershell
.\calibration\.venv\Scripts\python.exe metrics\m7\summarize.py
.\calibration\.venv\Scripts\python.exe metrics\m7\generate_m7_plot.py
```

**Conditions:** Windows x64 standalone, RTX 3050 6 GB Laptop GPU, OpenCV `4.14.0`, `camera_main.json`, `window_laptop_green_aruco.json`, `1920 × 1080` Galaxy S25 Camo USB input, One Euro filter ON throughout. Tracking source: [tracking-20261229-110712-328.csv](../metrics/m7/tracking-20261229-110712-328.csv). Summary output: [results.csv](../metrics/m7/results.csv). Figure: [m7_final_performance.svg](../report/figures/m7_final_performance.svg).

| Test | Segment Frames | Post-Warm-Up (s) | Changed Camera FPS | Valid Changed FPS | 5 s Win ≥30 (Range) | Valid % | Med. RMS (px) | Med. CPU `update_to_submit_ms` | Composite CSV |
| --- | --- | ---: | ---: | ---: | --- | ---: | ---: | ---: | --- |
| 1. Tunnel stationary (baseline) | 1496–5068 | 72.75 | 43.50 | **43.50** | 14/14 (`36.0–48.2`) | 100.0% | 1.57 | 18.39 | [110753-921](../metrics/m7/composite-20261229-110753-921.csv) |
| 2. Tunnel moving (baseline) | 6309–10121 | 75.79 | 46.53 | **42.92** | 14/15 (`28.6–49.8`) | 92.3% | 1.48 | 17.81 | [110938-785](../metrics/m7/composite-20261229-110938-785.csv) |
| 3. Clock Tower stationary (baseline) | 11521–15555 | 78.40 | 47.69 | **47.69** | 15/15 (`45.2–50.2`) | 100.0% | 1.37 | 17.37 | [111128-934](../metrics/m7/composite-20261229-111128-934.csv) |
| 4. Clock Tower moving (baseline) | 16930–20874 | 75.70 | 48.20 | **47.13** | 15/15 (`39.8–50.8`) | 97.8% | 1.72 | 17.14 | [111321-724](../metrics/m7/composite-20261229-111321-724.csv) |
| 5. Istanbul stationary (baseline) | 22060–26083 | 77.69 | 48.04 | **48.04** | 15/15 (`46.0–49.6`) | 100.0% | 1.62 | 17.10 | [111506-640](../metrics/m7/composite-20261229-111506-640.csv) |
| 6. Istanbul moving (baseline, skip 1st row) | 26686–30466 | 75.60 | 45.66 | **42.11** | 15/15 (`34.8–49.8`) | 92.4% | 1.52 | 17.88 | [111641-505](../metrics/m7/composite-20261229-111641-505.csv) |
| 7. Tunnel G+K (supp. tail ≥38377) | 38377–41150 | 54.61 | 45.69 | 41.48 | 10/10 (`30.0–47.2`) | 90.8% | 1.74 | 18.74 | [112001-706](../metrics/m7/composite-20261229-112001-706.csv) |
| 8. Istanbul G+K (supp. tail ≥41678, skip 1st row) | 41678–44606 | 58.13 | 46.00 | 39.70 | 9/11 (`18.2–46.8`) | 86.3% | 1.56 | 18.53 | [112141-172](../metrics/m7/composite-20261229-112141-172.csv) |
| 9. Stress & recovery (Tunnel + Istanbul) | 45355–50593 | 102.76 | 48.21 | 39.73 | 15/20 (`14.0–49.4`) | 82.4% | 1.61 | 17.32 | [112307-663](../metrics/m7/composite-20261229-112307-663.csv) |

### Stationary Laptop Jitter (Runs 1, 3, 5 — Separate From M5 External Monitor)

| World | Raw 3D RMS (mm) | Filtered 3D RMS (mm) | Raw Median Step (mm) | Filtered Median Step (mm) |
| --- | ---: | ---: | ---: | ---: |
| Tunnel (Run 1) | 0.357 | 0.329 | 0.072 | 0.016 |
| Clock Tower (Run 3) | 0.445 | 0.427 | 0.069 | 0.014 |
| Istanbul (Run 5) | 0.273 | 0.227 | 0.077 | 0.015 |

**Notes:** `changed-content FPS` and `valid changed-content FPS` compare consecutive 64-bit FNV-1a signatures computed on a 32×32 RGB sampling grid (detecting image-content change between consecutive `WebCamTexture` updates rather than establishing global frame uniqueness or physical sensor exposure). These nine standalone runs (`tracking-20261229-110712-328.csv` and `composite-20261229-11*.csv`) were collected prior to the subsequent cosmetic Istanbul tea-glass seating/shading adjustment in commit `5bc2247`. Runs 6 and 8 skip one leading `tracking` transition row. Runs 7 and 8 analyze continuous tails starting at frames `38377` and `41678` (where every valid warp rendered foreground and applied chroma key) and are shorter demonstrations with different motions/occlusions (not causal FPS comparisons). Run 9 began with `7.04 s` of invalid captures before frame `45663` recovered, recorded `44` post-warm-up loss spans (longest `3.94 s` including obstruction time), ended valid, and included only Tunnel and Istanbul with no pause logged.
