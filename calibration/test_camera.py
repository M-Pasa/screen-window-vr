"""Camera probe and sanity-check script for CSE 462/562 Fish-Tank VR.

Modes:
  --probe
      Scans camera indices 0..4 using DirectShow (falling back to default backend),
      prints detected resolution, measures actual FPS over ~2 seconds (or 30 frames),
      and tests locking autofocus (0) and auto-exposure (0.25).

  --preview --camera <idx> --width <w> --height <h>
      Opens a live OpenCV preview window displaying live FPS and resolution.
      Press Q or ESC to quit.
"""

import argparse
import time
import cv2


def open_camera(index: int):
    cap = cv2.VideoCapture(index, cv2.CAP_DSHOW)
    backend = "CAP_DSHOW"
    if not cap.isOpened():
        cap.release()
        cap = cv2.VideoCapture(index)
        backend = "DEFAULT"
    if not cap.isOpened():
        cap.release()
        return None, None
    return cap, backend


def measure_fps(cap: cv2.VideoCapture, max_frames: int = 30, max_seconds: float = 2.0) -> tuple[int, float]:
    frames = 0
    t0 = time.perf_counter()
    while frames < max_frames and (time.perf_counter() - t0) < max_seconds:
        ret, _ = cap.read()
        if not ret:
            break
        frames += 1
    elapsed = time.perf_counter() - t0
    fps = frames / elapsed if elapsed > 0 and frames > 0 else 0.0
    return frames, fps


def probe_cameras(max_index: int = 4) -> None:
    print(f"Scanning camera indices 0..{max_index} ...")
    found = 0
    for idx in range(max_index + 1):
        cap, backend = open_camera(idx)
        if cap is None:
            print(f"  [index {idx}] Not available")
            continue

        found += 1
        w = int(cap.get(cv2.CAP_PROP_FRAME_WIDTH))
        h = int(cap.get(cv2.CAP_PROP_FRAME_HEIGHT))
        reported_fps = cap.get(cv2.CAP_PROP_FPS)

        af_before = cap.get(cv2.CAP_PROP_AUTOFOCUS)
        ae_before = cap.get(cv2.CAP_PROP_AUTO_EXPOSURE)

        af_ok = cap.set(cv2.CAP_PROP_AUTOFOCUS, 0)
        ae_ok = cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.25)

        af_after = cap.get(cv2.CAP_PROP_AUTOFOCUS)
        ae_after = cap.get(cv2.CAP_PROP_AUTO_EXPOSURE)

        frames, measured_fps = measure_fps(cap)
        cap.release()

        print(f"  [index {idx}] Opened via {backend}: {w}x{h} | reported_fps={reported_fps:.1f} | measured_fps={measured_fps:.1f} ({frames} frames)")
        print(f"             AUTOFOCUS: before={af_before}, set(0)={af_ok}, after={af_after}")
        print(f"             AUTO_EXPOSURE: before={ae_before}, set(0.25)={ae_ok}, after={ae_after}")

    if found == 0:
        print("No cameras detected on indices 0..4.")
        print("Connect a USB webcam or start your phone webcam app (e.g. Camo / DroidCam / Iriun) and re-run.")


def preview_camera(index: int, width: int, height: int) -> None:
    cap, backend = open_camera(index)
    if cap is None:
        raise RuntimeError(f"Could not open camera index {index}.")

    cap.set(cv2.CAP_PROP_FRAME_WIDTH, width)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, height)
    af_ok = cap.set(cv2.CAP_PROP_AUTOFOCUS, 0)
    ae_ok = cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.25)

    print(f"Previewing camera {index} ({backend}) | AF set accepted={af_ok}, AE set accepted={ae_ok}")
    print("Press Q or ESC in the preview window to quit.")

    prev_t = time.perf_counter()
    fps_smooth = 0.0

    while True:
        ret, frame = cap.read()
        if not ret:
            print("Warning: failed to read frame.")
            continue
        actual_h, actual_w = frame.shape[:2]

        now = time.perf_counter()
        dt = now - prev_t
        prev_t = now
        if dt > 0:
            inst_fps = 1.0 / dt
            fps_smooth = inst_fps if fps_smooth == 0.0 else (0.9 * fps_smooth + 0.1 * inst_fps)

        vis = frame.copy()
        cv2.putText(
            vis,
            f"Cam {index} ({actual_w}x{actual_h}) | FPS: {fps_smooth:.1f} | Q/ESC to quit",
            (20, 40),
            cv2.FONT_HERSHEY_SIMPLEX,
            0.85,
            (0, 255, 0),
            2,
            cv2.LINE_AA,
        )

        if actual_w > 1280:
            scale = 1280.0 / actual_w
            vis = cv2.resize(vis, (int(actual_w * scale), int(actual_h * scale)))

        cv2.imshow("CSE462 Camera Sanity Check", vis)
        key = cv2.waitKey(1) & 0xFF
        if key in (ord("q"), ord("Q"), 27):
            break

    cap.release()
    cv2.destroyAllWindows()


def main() -> None:
    parser = argparse.ArgumentParser(description="Camera probe and sanity-check tool")
    parser.add_argument("--probe", action="store_true", help="Scan camera indices 0..4 and report capabilities")
    parser.add_argument("--preview", action="store_true", help="Open live preview window with FPS overlay")
    parser.add_argument("--camera", type=int, default=0, help="Camera index for --preview (default: 0)")
    parser.add_argument("--width", type=int, default=1920, help="Requested width for --preview (default: 1920)")
    parser.add_argument("--height", type=int, default=1080, help="Requested height for --preview (default: 1080)")
    args = parser.parse_args()

    if args.preview:
        preview_camera(args.camera, args.width, args.height)
    else:
        probe_cameras()


if __name__ == "__main__":
    main()
