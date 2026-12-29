"""DPI-aware fullscreen viewer for the laptop digital ArUco marker layout.

Usage:
    python calibration/show_laptop_markers.py

Sets Windows Per-Monitor DPI Awareness v2 before creating the OpenCV window so
125% Windows display scaling does not stretch or blur the 1920x1080 image.
Space cycles modes. Arrow keys adjust green markers. Esc or Q closes.
"""

from __future__ import annotations

import argparse
import ctypes
import json
from pathlib import Path

import cv2
import numpy as np

from generate_laptop_layout import compute_layout_geometry, render_digital_layout_png


DEFAULT_IMAGE = Path(__file__).resolve().parent / "output" / "laptop_digital_markers_1920x1080.png"
WINDOW_NAME = "FishTankVR Laptop Digital Markers"


def enable_windows_dpi_awareness() -> str:
    try:
        user32 = ctypes.windll.user32
        # DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
        if user32.SetProcessDpiAwarenessContext(ctypes.c_void_p(-4)):
            return "PER_MONITOR_AWARE_V2"
    except Exception:
        pass
    try:
        shcore = ctypes.windll.shcore
        # PROCESS_PER_MONITOR_DPI_AWARE = 2
        if shcore.SetProcessDpiAwareness(2) == 0:
            return "PROCESS_PER_MONITOR_DPI_AWARE"
    except Exception:
        pass
    try:
        ctypes.windll.user32.SetProcessDPIAware()
        return "SYSTEM_DPI_AWARE"
    except Exception:
        return "UNAVAILABLE"


def green_aperture(image):
    """Color only the calibrated opening, preserving marker quiet zones."""
    path = Path(__file__).resolve().parents[1] / "configs" / "window_laptop_digital.json"
    panel = json.loads(path.read_text(encoding="utf-8"))["display_hardware"]
    if list(image.shape[1::-1]) != panel["native_resolution_px"]:
        raise ValueError("Green screen requires the calibrated laptop layout size.")
    x0, y0, x1, y1 = panel["virtual_window_rect_px"]
    result = image.copy()
    result[y0:y1, x0:x1] = (0, 255, 0)
    return result


def marker_regions(image, config_path, include_quiet):
    path = config_path or (Path(__file__).resolve().parents[1] / "configs" / "window_laptop_fullscreen.json")
    panel = json.loads(path.read_text(encoding="utf-8"))["display_hardware"]
    w, h = panel["native_resolution_px"]
    if image.shape[:2] != (h, w):
        raise ValueError("Expected the calibrated laptop layout size.")
    size, quiet = panel["marker_px"], panel["quiet_px"]
    layout = compute_layout_geometry(display_width_px=w, display_height_px=h,
                                     marker_px=size, quiet_px=quiet, margin_px=panel["margin_px"])
    pad = quiet if include_quiet else 0
    for marker in layout["markers"]:
        x, y = marker["top_left_px"]
        yield np.s_[y-pad:y+size+pad, x-pad:x+size+pad]


def green_fullscreen(image, config_path: Path | None = None):
    """Preserve the eight black-and-white markers and their quiet zones."""
    result = np.full_like(image, (0, 255, 0))
    for region in marker_regions(image, config_path, include_quiet=True):
        result[region] = image[region]
    return result


def green_aruco(image, dark_green: int = 60, config_path: Path | None = None):
    """Keep the calibrated marker geometry and vary only green intensity."""
    if not 0 <= dark_green <= 254:
        raise ValueError("Dark green must be in [0, 254].")
    gray = cv2.cvtColor(image, cv2.COLOR_BGR2GRAY) if image.ndim == 3 else image
    result = np.full((*gray.shape, 3), (0, 255, 0), dtype=np.uint8)
    for region in marker_regions(gray, config_path, include_quiet=False):
        result[region][gray[region] < 128] = (0, dark_green, 0)
    return result


MODES = ("markerless", "white", "green-fullscreen", "green-aruco")
TONES = (40, 60, 80)
TONE_FILE = DEFAULT_IMAGE.parent / "last_green_tone.txt"
# waitKeyEx returns Win32 virtual keys in the high word, or Qt extended codes.
ARROWS = {0x250000: -1, 0x280000: -1, 0x260000: 1, 0x270000: 1,
          0x01000012: -1, 0x01000015: -1, 0x01000013: 1, 0x01000014: 1}


def next_view(mode, tone, key, inset=False):
    if key == 32:
        cycle = ("white", "green-inset") if inset else MODES
        return cycle[(cycle.index(mode) + 1) % len(cycle)], tone
    if mode == "green-aruco":
        if key in ARROWS:
            steps = sorted(set(TONES + (tone,)))
            tone = steps[(steps.index(tone) + ARROWS[key]) % len(steps)]
        elif 0 <= key < 128:
            for value, keys in zip(TONES, ("1aA", "2bB", "3cC")):
                if chr(key) in keys:
                    tone = value
                    break
    return mode, tone


def saved_tone(path):
    try:
        value = int(path.read_text(encoding="ascii"))
        if 0 <= value <= 254:
            return value
    except (OSError, ValueError):
        pass
    return 60


def load_image(path):
    if path == DEFAULT_IMAGE and not path.exists():
        # A fresh checkout has no ignored PNG. Never overwrite calibrated JSON.
        return cv2.cvtColor(render_digital_layout_png(compute_layout_geometry(), path),
                            cv2.COLOR_GRAY2BGR)
    image = cv2.imread(str(path), cv2.IMREAD_COLOR)
    if image is None:
        raise ValueError(f"Cannot read {path}")
    if image.shape[:2] != (1080, 1920):
        raise ValueError("The calibrated laptop layout requires a 1920 x 1080 image.")
    return image


def render_view(mode, tone, image):
    if mode == "green-aruco":
        return green_aruco(image, tone)
    if mode == "green-fullscreen":
        return green_fullscreen(image)
    if mode == "green-inset":
        return green_aperture(image)
    if mode == "markerless":
        return np.full_like(image, (0, 255, 0))
    return image


def main() -> None:
    parser = argparse.ArgumentParser(description="Display digital ArUco layout fullscreen at 1:1 native pixels.")
    parser.add_argument("--image", type=Path, default=DEFAULT_IMAGE)
    mode_group = parser.add_mutually_exclusive_group()
    mode_group.add_argument("--green", action="store_true", help="Use a green inset window for Unity chroma keying.")
    mode_group.add_argument(
        "--green-fullscreen",
        action="store_true",
        help="Fill the full display green outside marker quiet zones for fullscreen chroma keying.",
    )
    mode_group.add_argument(
        "--markerless",
        action="store_true",
        help="Display a uniform pure green (0, 255, 0) 1920x1080 screen with zero markers or borders.",
    )
    mode_group.add_argument(
        "--green-aruco",
        action="store_true",
        help="Display two-tone green ArUco markers on a pure (0, 255, 0) screen.",
    )
    parser.add_argument(
        "--dark-green",
        type=int,
        default=None,
        help="Dark green cell intensity [0..254] for --green-aruco (default: last used or 60).",
    )
    args = parser.parse_args()

    tone = saved_tone(TONE_FILE) if args.dark_green is None else args.dark_green
    if not 0 <= tone <= 254:
        parser.error("--dark-green must be between 0 and 254")
    mode = ("green-aruco" if args.green_aruco else "markerless" if args.markerless
            else "green-inset" if args.green else "green-fullscreen" if args.green_fullscreen
            else "white")
    print("DPI awareness:", enable_windows_dpi_awareness())
    print("Space cycles patterns. Arrows or 1/2/3 set the green tone. Esc or Q exits.")
    print("Restart Unity with the matching profile when changing tracking methods.")
    normal = load_image(args.image)
    try:
        cv2.namedWindow(WINDOW_NAME, cv2.WINDOW_NORMAL)
        cv2.setWindowProperty(WINDOW_NAME, cv2.WND_PROP_FULLSCREEN, cv2.WINDOW_FULLSCREEN)
        shown = None
        while True:
            if shown != (mode, tone):
                cv2.imshow(WINDOW_NAME, render_view(mode, tone, normal))
                shown = mode, tone
                print(f"Pattern: {mode}" + (f"  RGB(0, {tone}, 0)" if mode == "green-aruco" else ""),
                      flush=True)
                if mode == "green-aruco":
                    try:
                        TONE_FILE.parent.mkdir(parents=True, exist_ok=True)
                        TONE_FILE.write_text(str(tone), encoding="ascii")
                    except OSError as exc:
                        print(f"Could not remember the tone: {exc}")
            key = cv2.waitKeyEx(50)
            if key in (27, ord("q"), ord("Q"), 0x01000000):
                break
            if cv2.getWindowProperty(WINDOW_NAME, cv2.WND_PROP_VISIBLE) < 1:
                break
            mode, tone = next_view(mode, tone, key, inset=args.green)
    finally:
        cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
