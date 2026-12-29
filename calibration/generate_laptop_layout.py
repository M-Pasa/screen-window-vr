"""Generate a pixel-aligned fullscreen digital ArUco layout and WindowProfile for the laptop.

Default hardware parameters match the student's measured internal display:
  - Panel: BOE0CFD (EDID 344 x 194 mm, ruler-measured 346.0 x 195.0 mm)
  - Native resolution: 1920 x 1080 px
  - Windows display scaling: 125% (accounted for by DPI-aware viewer / 100% browser zoom)

Outputs:
  1. calibration/output/laptop_digital_markers_1920x1080.png
  2. configs/window_laptop_digital.json
  3. calibration/output/laptop_marker_viewer.html
  4. calibration/output/laptop_physical_fallback_a4_300dpi.png
  5. calibration/output/print_laptop_fallback.html
"""

from __future__ import annotations

import argparse
import json
from pathlib import Path
import cv2
import numpy as np


REPO_ROOT = Path(__file__).resolve().parent.parent
DEFAULT_OUTPUT_DIR = Path(__file__).resolve().parent / "output"
DEFAULT_CONFIG_PATH = REPO_ROOT / "configs" / "window_laptop_digital.json"
DEFAULT_FULLSCREEN_CONFIG_PATH = REPO_ROOT / "configs" / "window_laptop_fullscreen.json"
DEFAULT_MARKER_MASK_PADDING_MM = 5.5

DEFAULT_WIDTH_PX = 1920
DEFAULT_HEIGHT_PX = 1080
DEFAULT_WIDTH_MM = 346.0
DEFAULT_HEIGHT_MM = 195.0
DEFAULT_EDID_WIDTH_MM = 344.0
DEFAULT_EDID_HEIGHT_MM = 194.0
DEFAULT_WINDOWS_SCALING_PCT = 125
DEFAULT_MARKER_PX = 120   # 20 px per 6x6 ArUco bit (DICT_4X4_50 + 1-bit border), zero interpolation
DEFAULT_QUIET_PX = 20
DEFAULT_MARGIN_PX = 10


def px_to_window_mm(
    px_x: float,
    px_y: float,
    display_width_px: int,
    display_height_px: int,
    display_width_mm: float,
    display_height_mm: float,
) -> tuple[float, float]:
    """Convert top-left pixel coordinates (center-referenced) to W-frame millimetres."""
    mm_per_px_x = display_width_mm / display_width_px
    mm_per_px_y = display_height_mm / display_height_px
    wx = (px_x - display_width_px * 0.5) * mm_per_px_x
    wy = (display_height_px * 0.5 - px_y) * mm_per_px_y
    return wx, wy


def compute_layout_geometry(
    display_width_px: int = DEFAULT_WIDTH_PX,
    display_height_px: int = DEFAULT_HEIGHT_PX,
    display_width_mm: float = DEFAULT_WIDTH_MM,
    display_height_mm: float = DEFAULT_HEIGHT_MM,
    marker_px: int = DEFAULT_MARKER_PX,
    quiet_px: int = DEFAULT_QUIET_PX,
    margin_px: int = DEFAULT_MARGIN_PX,
) -> dict:
    if marker_px <= 0 or marker_px % 6 != 0:
        raise ValueError(f"marker_px ({marker_px}) must be a positive multiple of 6 for DICT_4X4_50.")
    if quiet_px < 12 or margin_px < 0:
        raise ValueError("quiet_px must be >= 12 and margin_px >= 0.")

    band_px = margin_px + quiet_px + marker_px + quiet_px
    win_x0 = band_px
    win_y0 = band_px
    win_x1 = display_width_px - band_px
    win_y1 = display_height_px - band_px
    win_w_px = win_x1 - win_x0
    win_h_px = win_y1 - win_y0
    if win_w_px <= 0 or win_h_px <= 0:
        raise ValueError("Marker border band exceeds display dimensions.")

    mm_per_px_x = display_width_mm / display_width_px
    mm_per_px_y = display_height_mm / display_height_px
    win_w_mm = round(win_w_px * mm_per_px_x, 4)
    win_h_mm = round(win_h_px * mm_per_px_y, 4)
    half_w_mm = round(win_w_mm * 0.5, 4)
    half_h_mm = round(win_h_mm * 0.5, 4)
    marker_size_mm = round(marker_px * 0.5 * (mm_per_px_x + mm_per_px_y), 4)

    left_cx = margin_px + quiet_px + marker_px * 0.5
    mid_cx = display_width_px * 0.5
    right_cx = display_width_px - margin_px - quiet_px - marker_px * 0.5
    top_cy = margin_px + quiet_px + marker_px * 0.5
    mid_cy = display_height_px * 0.5
    bottom_cy = display_height_px - margin_px - quiet_px - marker_px * 0.5

    marker_specs = [
        (0, "top_left_digital", left_cx, top_cy),
        (1, "top_center_digital", mid_cx, top_cy),
        (2, "top_right_digital", right_cx, top_cy),
        (3, "right_mid_digital", right_cx, mid_cy),
        (4, "bottom_right_digital", right_cx, bottom_cy),
        (5, "bottom_center_digital", mid_cx, bottom_cy),
        (6, "bottom_left_digital", left_cx, bottom_cy),
        (7, "left_mid_digital", left_cx, mid_cy),
    ]

    markers = []
    for marker_id, label, cx_px, cy_px in marker_specs:
        wx, wy = px_to_window_mm(
            cx_px, cy_px,
            display_width_px, display_height_px,
            display_width_mm, display_height_mm,
        )
        markers.append({
            "id": marker_id,
            "label": label,
            "center_px": [float(cx_px), float(cy_px)],
            "top_left_px": [int(round(cx_px - marker_px * 0.5)), int(round(cy_px - marker_px * 0.5))],
            "center_W_mm": [round(wx, 4), round(wy, 4), 0.0],
            "size_mm": marker_size_mm,
        })

    return {
        "display_width_px": display_width_px,
        "display_height_px": display_height_px,
        "display_width_mm": display_width_mm,
        "display_height_mm": display_height_mm,
        "mm_per_px_x": mm_per_px_x,
        "mm_per_px_y": mm_per_px_y,
        "marker_px": marker_px,
        "quiet_px": quiet_px,
        "margin_px": margin_px,
        "band_px": band_px,
        "window_rect_px": [win_x0, win_y0, win_x1, win_y1],
        "window_width_px": win_w_px,
        "window_height_px": win_h_px,
        "window_width_mm": win_w_mm,
        "window_height_mm": win_h_mm,
        "half_w_mm": half_w_mm,
        "half_h_mm": half_h_mm,
        "marker_size_mm": marker_size_mm,
        "markers": markers,
    }


def render_digital_layout_png(geometry: dict, out_path: Path) -> np.ndarray:
    w = geometry["display_width_px"]
    h = geometry["display_height_px"]
    marker_px = geometry["marker_px"]
    image = np.full((h, w), 255, dtype=np.uint8)

    aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
    for m in geometry["markers"]:
        mx0, my0 = m["top_left_px"]
        # Generate at exact 6x6 native bits then nearest-neighbor expand to prevent any interpolation.
        raw_6x6 = cv2.aruco.generateImageMarker(aruco_dict, m["id"], 6, borderBits=1)
        scale = marker_px // 6
        sharp_marker = np.repeat(np.repeat(raw_6x6, scale, axis=0), scale, axis=1)
        image[my0:my0 + marker_px, mx0:mx0 + marker_px] = sharp_marker

    # Subtle 1 px light-gray hairline just outside the central virtual window for ruler checks.
    x0, y0, x1, y1 = geometry["window_rect_px"]
    cv2.rectangle(image, (x0 - 1, y0 - 1), (x1, y1), 200, 1)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    cv2.imwrite(str(out_path), image)
    return image


def verify_digital_layout(image: np.ndarray, geometry: dict) -> list[tuple[int, float]]:
    aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
    detector = cv2.aruco.ArucoDetector(aruco_dict)
    corners, ids, _ = detector.detectMarkers(image)
    if ids is None:
        raise RuntimeError("No ArUco markers detected in generated laptop digital layout.")

    detected = {}
    for c, mid in zip(corners, ids.flatten()):
        pts = c[0]
        detected[int(mid)] = (float(pts[:, 0].mean()), float(pts[:, 1].mean()))

    errors = []
    for m in geometry["markers"]:
        mid = m["id"]
        if mid not in detected:
            raise RuntimeError(f"Marker ID {mid} missing from detected digital layout.")
        dx = detected[mid][0] - m["center_px"][0]
        dy = detected[mid][1] - m["center_px"][1]
        err = float(np.hypot(dx, dy))
        if err > 0.75:
            raise RuntimeError(f"Marker ID {mid} center error {err:.3f} px exceeds 0.75 px.")
        errors.append((mid, err))
    return errors


def write_window_profile_json(
    geometry: dict,
    out_path: Path,
    windows_scaling_pct: int = DEFAULT_WINDOWS_SCALING_PCT,
    edid_width_mm: float = DEFAULT_EDID_WIDTH_MM,
    edid_height_mm: float = DEFAULT_EDID_HEIGHT_MM,
) -> dict:
    hw = geometry["half_w_mm"]
    hh = geometry["half_h_mm"]
    payload = {
        "monitor_name": "laptop_boe0cfd_digital",
        "units": "mm",
        "frame_convention": "W origin is the central virtual window center. Positive x is right, positive y is up, and positive z is toward the camera.",
        "display_hardware": {
            "panel_id": "BOE0CFD",
            "native_resolution_px": [geometry["display_width_px"], geometry["display_height_px"]],
            "edid_active_mm": [edid_width_mm, edid_height_mm],
            "measured_active_mm": [geometry["display_width_mm"], geometry["display_height_mm"]],
            "windows_scaling_percent": windows_scaling_pct,
            "marker_px": geometry["marker_px"],
            "quiet_px": geometry["quiet_px"],
            "margin_px": geometry["margin_px"],
            "virtual_window_rect_px": geometry["window_rect_px"],
        },
        "screen_width_mm": geometry["window_width_mm"],
        "screen_height_mm": geometry["window_height_mm"],
        "screen_corners_W_mm": {
            "top_left": [-hw, hh, 0.0],
            "top_right": [hw, hh, 0.0],
            "bottom_right": [hw, -hh, 0.0],
            "bottom_left": [-hw, -hh, 0.0],
        },
        "tracker": {
            "mode": "aruco_bezel",
            "dictionary": "DICT_4X4_50",
            "marker_size_mm": geometry["marker_size_mm"],
            "comment": "Digitally displayed coplanar markers (z = 0 mm) on BOE0CFD 1920x1080 panel.",
            "markers": [
                {
                    "id": m["id"],
                    "label": m["label"],
                    "center_W_mm": m["center_W_mm"],
                    "size_mm": m["size_mm"],
                }
                for m in geometry["markers"]
            ],
        },
    }
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return payload


def write_fullscreen_window_profile_json(
    geometry: dict,
    out_path: Path,
    windows_scaling_pct: int = DEFAULT_WINDOWS_SCALING_PCT,
    edid_width_mm: float = DEFAULT_EDID_WIDTH_MM,
    edid_height_mm: float = DEFAULT_EDID_HEIGHT_MM,
    marker_mask_padding_mm: float = DEFAULT_MARKER_MASK_PADDING_MM,
) -> dict:
    full_w_mm = round(float(geometry["display_width_mm"]), 4)
    full_h_mm = round(float(geometry["display_height_mm"]), 4)
    hw = round(full_w_mm * 0.5, 4)
    hh = round(full_h_mm * 0.5, 4)
    payload = {
        "monitor_name": "laptop_boe0cfd_fullscreen",
        "units": "mm",
        "frame_convention": "W origin is the full physical display center. Positive x is right, positive y is up, and positive z is toward the camera.",
        "display_hardware": {
            "panel_id": "BOE0CFD",
            "native_resolution_px": [geometry["display_width_px"], geometry["display_height_px"]],
            "edid_active_mm": [edid_width_mm, edid_height_mm],
            "measured_active_mm": [full_w_mm, full_h_mm],
            "windows_scaling_percent": windows_scaling_pct,
            "marker_px": geometry["marker_px"],
            "quiet_px": geometry["quiet_px"],
            "margin_px": geometry["margin_px"],
            "virtual_window_rect_px": [0, 0, geometry["display_width_px"], geometry["display_height_px"]],
        },
        "screen_width_mm": full_w_mm,
        "screen_height_mm": full_h_mm,
        "screen_corners_W_mm": {
            "top_left": [-hw, hh, 0.0],
            "top_right": [hw, hh, 0.0],
            "bottom_right": [hw, -hh, 0.0],
            "bottom_left": [-hw, -hh, 0.0],
        },
        "tracker": {
            "mode": "aruco_bezel",
            "dictionary": "DICT_4X4_50",
            "marker_size_mm": geometry["marker_size_mm"],
            "marker_mask_padding_mm": round(float(marker_mask_padding_mm), 4),
            "comment": "Digitally displayed coplanar markers (z = 0 mm) inside the full 346 x 195 mm BOE0CFD display aperture.",
            "markers": [
                {
                    "id": m["id"],
                    "label": m["label"],
                    "center_W_mm": m["center_W_mm"],
                    "size_mm": m["size_mm"],
                }
                for m in geometry["markers"]
            ],
        },
    }
    out_path.parent.mkdir(parents=True, exist_ok=True)
    out_path.write_text(json.dumps(payload, indent=2) + "\n", encoding="utf-8")
    return payload


def write_browser_viewer_html(geometry: dict, out_path: Path) -> None:
    html = f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<title>Laptop Digital Markers ({geometry['display_width_px']}x{geometry['display_height_px']})</title>
<style>
  html, body {{
    margin: 0;
    padding: 0;
    width: 100%;
    height: 100%;
    overflow: hidden;
    background: #ffffff;
    cursor: none;
  }}
  img {{
    display: block;
    width: 100vw;
    height: 100vh;
    object-fit: fill;
    image-rendering: pixelated;
  }}
  #hint {{
    position: fixed;
    left: 50%;
    bottom: 12px;
    transform: translateX(-50%);
    background: rgba(15, 23, 42, 0.85);
    color: #f8fafc;
    font: 13px/1.4 system-ui, sans-serif;
    padding: 6px 12px;
    border-radius: 6px;
    pointer-events: none;
  }}
</style>
</head>
<body>
  <img src="laptop_digital_markers_{geometry['display_width_px']}x{geometry['display_height_px']}.png" alt="Digital ArUco bezel layout">
  <div id="hint">Press F11 for fullscreen (set browser zoom to 100%). Press H to hide/show this hint.</div>
  <script>
    const hint = document.getElementById('hint');
    window.addEventListener('keydown', (e) => {{
      if (e.key === 'h' || e.key === 'H') {{
        hint.style.display = hint.style.display === 'none' ? 'block' : 'none';
      }}
    }});
  </script>
</body>
</html>
"""
    out_path.write_text(html, encoding="utf-8")


def generate_physical_fallback_a4(out_png: Path, out_html: Path, marker_mm: float = 22.0) -> None:
    dpi = 300
    mm_per_inch = 25.4
    to_px = lambda mm: int(round(mm * dpi / mm_per_inch))
    page_w = to_px(210.0)
    page_h = to_px(297.0)
    page = np.full((page_h, page_w), 255, dtype=np.uint8)

    aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
    marker_px = to_px(marker_mm)
    quiet_px = to_px(5.0)
    cell_px = marker_px + 2 * quiet_px
    gap_px = to_px(10.0)
    start_x = to_px(20.0)
    start_y = to_px(26.0)

    cv2.putText(
        page,
        f"Laptop Physical Fallback Markers (DICT_4X4_50) | {marker_mm:.1f} mm | Print at 100%",
        (to_px(12), to_px(14)),
        cv2.FONT_HERSHEY_SIMPLEX,
        0.85,
        0,
        2,
        cv2.LINE_AA,
    )

    for idx in range(8):
        row = idx // 3
        col = idx % 3
        cx0 = start_x + col * (cell_px + gap_px)
        cy0 = start_y + row * (cell_px + gap_px + to_px(10.0))
        cv2.rectangle(page, (cx0, cy0), (cx0 + cell_px, cy0 + cell_px), 180, 2)
        m_img = cv2.aruco.generateImageMarker(aruco_dict, idx, marker_px, borderBits=1)
        page[cy0 + quiet_px:cy0 + quiet_px + marker_px, cx0 + quiet_px:cx0 + quiet_px + marker_px] = m_img
        cv2.putText(
            page,
            f"ID {idx} ({marker_mm:.0f}mm) ^ UP",
            (cx0, cy0 + cell_px + to_px(6.0)),
            cv2.FONT_HERSHEY_SIMPLEX,
            0.8,
            0,
            2,
            cv2.LINE_AA,
        )

    bar_x0 = to_px(20.0)
    bar_y = page_h - to_px(20.0)
    bar_w = to_px(100.0)
    cv2.line(page, (bar_x0, bar_y), (bar_x0 + bar_w, bar_y), 0, 4)
    cv2.line(page, (bar_x0, bar_y - 25), (bar_x0, bar_y + 25), 0, 4)
    cv2.line(page, (bar_x0 + bar_w, bar_y - 25), (bar_x0 + bar_w, bar_y + 25), 0, 4)
    cv2.putText(
        page,
        "Scale check: exact 100.0 mm",
        (bar_x0 + bar_w + to_px(6.0), bar_y + 10),
        cv2.FONT_HERSHEY_SIMPLEX,
        0.95,
        0,
        2,
        cv2.LINE_AA,
    )

    cv2.imwrite(str(out_png), page)
    out_html.write_text(
        f"""<!doctype html>
<html lang="en">
<meta charset="utf-8">
<title>Laptop Physical Marker Fallback (A4 100%)</title>
<style>
  @page {{ size: A4 portrait; margin: 0; }}
  body {{ margin: 0; }}
  img {{ display: block; width: 210mm; height: 297mm; }}
</style>
<img src="{out_png.name}" alt="Laptop physical fallback ArUco markers">
</html>
""",
        encoding="utf-8",
    )


def main() -> None:
    parser = argparse.ArgumentParser(description="Generate laptop digital ArUco layout and WindowProfile.")
    parser.add_argument("--width-px", type=int, default=DEFAULT_WIDTH_PX)
    parser.add_argument("--height-px", type=int, default=DEFAULT_HEIGHT_PX)
    parser.add_argument("--width-mm", type=float, default=DEFAULT_WIDTH_MM)
    parser.add_argument("--height-mm", type=float, default=DEFAULT_HEIGHT_MM)
    parser.add_argument("--scaling-pct", type=int, default=DEFAULT_WINDOWS_SCALING_PCT)
    parser.add_argument("--marker-px", type=int, default=DEFAULT_MARKER_PX)
    parser.add_argument("--quiet-px", type=int, default=DEFAULT_QUIET_PX)
    parser.add_argument("--margin-px", type=int, default=DEFAULT_MARGIN_PX)
    parser.add_argument("--output-dir", type=Path, default=DEFAULT_OUTPUT_DIR)
    parser.add_argument("--config-out", type=Path, default=DEFAULT_CONFIG_PATH)
    parser.add_argument("--fullscreen-config-out", type=Path, default=DEFAULT_FULLSCREEN_CONFIG_PATH)
    args = parser.parse_args()

    geometry = compute_layout_geometry(
        display_width_px=args.width_px,
        display_height_px=args.height_px,
        display_width_mm=args.width_mm,
        display_height_mm=args.height_mm,
        marker_px=args.marker_px,
        quiet_px=args.quiet_px,
        margin_px=args.margin_px,
    )

    png_path = args.output_dir / f"laptop_digital_markers_{args.width_px}x{args.height_px}.png"
    image = render_digital_layout_png(geometry, png_path)
    errors = verify_digital_layout(image, geometry)
    write_window_profile_json(geometry, args.config_out, windows_scaling_pct=args.scaling_pct)
    write_fullscreen_window_profile_json(geometry, args.fullscreen_config_out, windows_scaling_pct=args.scaling_pct)
    write_browser_viewer_html(geometry, args.output_dir / "laptop_marker_viewer.html")
    generate_physical_fallback_a4(
        args.output_dir / "laptop_physical_fallback_a4_300dpi.png",
        args.output_dir / "print_laptop_fallback.html",
    )

    max_err = max(err for _, err in errors)
    print(f"Generated {png_path} ({args.width_px}x{args.height_px})")
    print(f"Generated {args.config_out}")
    print(f"Generated {args.fullscreen_config_out}")
    print(f"Virtual window: {geometry['window_width_px']}x{geometry['window_height_px']} px = "
          f"{geometry['window_width_mm']:.2f} x {geometry['window_height_mm']:.2f} mm")
    print(f"Marker size: {geometry['marker_px']} px = {geometry['marker_size_mm']:.2f} mm")
    print(f"Verified all 8 ArUco IDs (0-7); max center error = {max_err:.4f} px")


if __name__ == "__main__":
    main()
