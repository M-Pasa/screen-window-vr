"""Interactive ChArUco camera calibration script (OpenCV 4.8+).

Captures views of a printed ChArUco board, computes K and distortion coefficients,
reports per-frame and overall RMS reprojection error (target < 0.5 px), and exports
a Unity-ready JSON file in ../configs/camera_<name>.json.

Usage:
  python calibrate_camera.py --camera 0 --name phone_cam --width 1920 --height 1080 \
      --square-mm 25.0 --marker-mm 18.75

Controls during capture:
  SPACE : Capture current frame (when enough ChArUco corners are detected)
  D     : Delete last captured frame
  C     : Run calibration & save JSON (needs >= 10 captures; recommend 25-40)
  Q/ESC : Quit without saving
"""

import argparse
import json
from datetime import datetime
from pathlib import Path

import cv2
import numpy as np


def compute_per_view_errors(obj_points_list, img_points_list, rvecs, tvecs, K, dist):
    errors = []
    for obj_pts, img_pts, rvec, tvec in zip(obj_points_list, img_points_list, rvecs, tvecs):
        proj, _ = cv2.projectPoints(obj_pts, rvec, tvec, K, dist)
        diff = img_pts.reshape(-1, 2) - proj.reshape(-1, 2)
        rms = float(np.sqrt(np.mean(np.sum(diff ** 2, axis=1))))
        errors.append(rms)
    return errors


def main():
    parser = argparse.ArgumentParser(description="ChArUco camera calibration -> Unity JSON")
    parser.add_argument("--camera", type=int, default=0, help="OpenCV camera index (default: 0)")
    parser.add_argument("--name", type=str, default="phone_cam", help="Camera profile name")
    parser.add_argument("--device-name", help="Exact device name listed by the Unity smoke test")
    parser.add_argument("--focus-locked", action="store_true", help="Record that focus lock was verified")
    parser.add_argument("--exposure-locked", action="store_true", help="Record that exposure lock was verified")
    parser.add_argument("--width", type=int, default=1920, help="Requested capture width")
    parser.add_argument("--height", type=int, default=1080, help="Requested capture height")
    parser.add_argument("--squares-x", type=int, default=7, help="ChArUco squares along X")
    parser.add_argument("--squares-y", type=int, default=10, help="ChArUco squares along Y")
    parser.add_argument("--square-mm", type=float, default=25.0, help="Measured square size in mm")
    parser.add_argument("--marker-mm", type=float, default=18.75, help="Measured marker size in mm")
    parser.add_argument("--min-corners", type=int, default=12, help="Minimum ChArUco corners per capture")
    parser.add_argument("--prune-threshold", type=float, default=0.8,
                        help="Drop outlier views with per-view RMS > threshold px and re-calibrate")
    args = parser.parse_args()

    aruco_dict = cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
    board = cv2.aruco.CharucoBoard(
        (args.squares_x, args.squares_y), args.square_mm, args.marker_mm, aruco_dict
    )
    detector = cv2.aruco.CharucoDetector(board)

    cap = cv2.VideoCapture(args.camera, cv2.CAP_DSHOW)
    if not cap.isOpened():
        cap = cv2.VideoCapture(args.camera)
    if not cap.isOpened():
        raise RuntimeError(f"Could not open camera index {args.camera}.")

    cap.set(cv2.CAP_PROP_FRAME_WIDTH, args.width)
    cap.set(cv2.CAP_PROP_FRAME_HEIGHT, args.height)
    # Try locking autofocus & auto-exposure (also lock directly in phone webcam app!)
    cap.set(cv2.CAP_PROP_AUTOFOCUS, 0)
    cap.set(cv2.CAP_PROP_AUTO_EXPOSURE, 0.25)

    frame_size = None
    print(f"Opened camera {args.camera}.")
    print("Controls: [SPACE]=capture, [D]=undo last, [C]=calibrate & save, [Q/ESC]=quit")

    obj_points_all = []
    img_points_all = []

    while True:
        ret, frame = cap.read()
        if not ret:
            print("Warning: empty frame from camera.")
            continue

        actual_h, actual_w = frame.shape[:2]
        if frame_size is None:
            frame_size = (actual_w, actual_h)
            print(f"Camera frames are {actual_w}x{actual_h}.")
        elif frame_size != (actual_w, actual_h):
            print(f"Camera resolution changed to {actual_w}x{actual_h}. Restart calibration at a fixed resolution.")
            break

        gray = cv2.cvtColor(frame, cv2.COLOR_BGR2GRAY)
        charuco_corners, charuco_ids, marker_corners, marker_ids = detector.detectBoard(gray)

        vis = frame.copy()
        if marker_ids is not None and len(marker_ids) > 0:
            cv2.aruco.drawDetectedMarkers(vis, marker_corners, marker_ids)

        n_corners = 0 if charuco_ids is None else len(charuco_ids)
        if n_corners > 0:
            # OpenCV 5 returns an N×2 array, while the drawing API needs N two-channel points.
            corners_for_drawing = charuco_corners.reshape(-1, 1, 2)
            cv2.aruco.drawDetectedCornersCharuco(vis, corners_for_drawing, charuco_ids, (0, 255, 0))

        status = f"Captured: {len(obj_points_all)} (target 25-40) | Detected corners: {n_corners}"
        color = (0, 220, 0) if n_corners >= args.min_corners else (0, 140, 255)
        cv2.putText(vis, status, (20, 40), cv2.FONT_HERSHEY_SIMPLEX, 0.9, color, 2, cv2.LINE_AA)
        cv2.putText(vis, "SPACE: capture | D: undo | C: calibrate & save | Q: quit",
                    (20, actual_h - 20), cv2.FONT_HERSHEY_SIMPLEX, 0.7, (255, 255, 255), 2, cv2.LINE_AA)

        # Resize preview if screen is smaller than capture resolution
        preview = vis
        if actual_w > 1280:
            scale = 1280.0 / actual_w
            preview = cv2.resize(vis, (int(actual_w * scale), int(actual_h * scale)))
        cv2.imshow("CSE462 Camera Calibration (ChArUco)", preview)

        key = cv2.waitKey(1) & 0xFF
        if key in (ord("q"), 27):
            break
        elif key == ord(" "):
            if n_corners < args.min_corners:
                print(f"Need at least {args.min_corners} ChArUco corners (currently {n_corners}).")
                continue
            obj_pts, img_pts = board.matchImagePoints(charuco_corners, charuco_ids)
            if obj_pts is None or len(obj_pts) < args.min_corners:
                print("matchImagePoints returned too few correspondences; try a clearer view.")
                continue
            obj_points_all.append(obj_pts)
            img_points_all.append(img_pts)
            print(f"Captured frame #{len(obj_points_all)} ({len(obj_pts)} corners).")
        elif key in (ord("d"), ord("D")):
            if obj_points_all:
                obj_points_all.pop()
                img_points_all.pop()
                print(f"Removed last frame. Total captured: {len(obj_points_all)}")
        elif key in (ord("c"), ord("C")):
            if len(obj_points_all) < 10:
                print(f"Capture at least 10 views first (currently {len(obj_points_all)}; recommend 25-40).")
                continue

            print("\nRunning initial calibration...")
            rms, K, dist, rvecs, tvecs = cv2.calibrateCamera(
                obj_points_all, img_points_all, (actual_w, actual_h), None, None
            )
            per_view = compute_per_view_errors(obj_points_all, img_points_all, rvecs, tvecs, K, dist)
            print(f"Initial RMS reprojection error: {rms:.4f} px across {len(obj_points_all)} views")

            # Optional outlier pruning pass if any frame is blurry / bad
            keep = [i for i, e in enumerate(per_view) if e <= args.prune_threshold]
            if 10 <= len(keep) < len(obj_points_all):
                print(f"Pruning {len(obj_points_all) - len(keep)} outlier view(s) (> {args.prune_threshold} px)...")
                obj_clean = [obj_points_all[i] for i in keep]
                img_clean = [img_points_all[i] for i in keep]
                rms, K, dist, rvecs, tvecs = cv2.calibrateCamera(
                    obj_clean, img_clean, (actual_w, actual_h), None, None
                )
                used_views = len(obj_clean)
            else:
                used_views = len(obj_points_all)

            print(f"Final RMS reprojection error: {rms:.4f} px (target < 0.50 px)")
            print("Intrinsic matrix K:\n", K)
            print("Distortion coefficients:\n", dist.ravel())

            out_dir = Path(__file__).resolve().parent.parent / "configs"
            out_dir.mkdir(parents=True, exist_ok=True)
            out_path = out_dir / f"camera_{args.name}.json"
            # Preserve pre-pruning observations for refitting without storing camera images.
            captures = Path(__file__).resolve().parent / "captures"
            captures.mkdir(parents=True, exist_ok=True)
            retained = keep if 10 <= len(keep) < len(obj_points_all) else list(range(len(obj_points_all)))
            np.savez_compressed(
                captures / f"{out_path.stem}.npz", image_size=[actual_w, actual_h],
                counts=[len(points) for points in obj_points_all], retained=retained,
                object_points=np.concatenate(obj_points_all).reshape(-1, 3),
                image_points=np.concatenate(img_points_all).reshape(-1, 2),
                initial_errors=per_view,
            )

            payload = {
                "camera_name": args.name,
                "image_width": actual_w,
                "image_height": actual_h,
                "units": "mm",
                "focus_locked": args.focus_locked,
                "exposure_locked": args.exposure_locked,
                "calibration_date": datetime.now().isoformat(timespec="seconds"),
                "calibration_board": {
                    "type": "charuco",
                    "squares_x": args.squares_x,
                    "squares_y": args.squares_y,
                    "square_length_mm": args.square_mm,
                    "marker_length_mm": args.marker_mm,
                    "dictionary": "DICT_4X4_50",
                },
                "rms_reprojection_error_px": round(float(rms), 5),
                "num_frames_used": used_views,
                "K": [[float(v) for v in row] for row in K],
                "dist_coeffs": [float(v) for v in dist.ravel()],
            }
            if args.device_name:
                payload["camera_device"] = args.device_name
            out_path.write_text(json.dumps(payload, indent=2), encoding="utf-8")
            print(f"\nSaved calibration profile to: {out_path}")
            if rms >= 0.5:
                print("WARNING: RMS >= 0.5 px! Check focus lock, print scale, motion blur, and board flatness.")
            break

    cap.release()
    cv2.destroyAllWindows()


if __name__ == "__main__":
    main()
