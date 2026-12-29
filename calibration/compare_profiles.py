"""Compare two camera profiles on identical frames with independently clicked corners."""
import argparse
import csv
import json
from datetime import datetime
from pathlib import Path

import cv2 as cv
import numpy as np

ROOT = Path(__file__).resolve().parents[1]
ORDER = ("TL", "TR", "BR", "BL")
EDGES = ("top", "right", "bottom", "left")
SCORE_FIELDS = ("eye_z_mm", "marker_rms_px", "mean_corner_px", "max_bow_px",
                *(name + "_px" for name in ORDER))


def marker_points(marker):
    half = marker["size_mm"] / 2
    offsets = np.array([[-1, 1, 0], [1, 1, 0], [1, -1, 0], [-1, -1, 0]])
    return np.asarray(marker["center_W_mm"]) + offsets * half


def chord_coordinates(points, start, end):
    """Return fractional position along the chord and signed pixel distance inward."""
    vector = end - start
    length = np.linalg.norm(vector)
    if length < 1:
        raise ValueError("Screen edge is too short. Check the click order.")
    delta = points - start
    return delta @ vector / length ** 2, delta @ np.array([-vector[1], vector[0]]) / length


def measure_edge_bow(observed_corners, observed_edges, projected_edges):
    """Compare the measured and modeled bow at the same fractional edge locations."""
    result = {}
    for i, name in enumerate(EDGES):
        position, measured = chord_coordinates(
            observed_edges[i], observed_corners[i], observed_corners[(i + 1) % 4])
        if not 0.2 <= position <= 0.8:
            raise ValueError(f"Click the {name} edge near its middle.")
        curve = projected_edges[i]
        fractions, offsets = chord_coordinates(curve, curve[0], curve[-1])
        if (np.diff(fractions) <= 0).any():
            raise ValueError("Projected edge doubles back. Check the pose and calibration.")
        predicted = np.interp(position, fractions, offsets)
        result[f"{name}_observed_bow_px"] = measured
        result[f"{name}_predicted_bow_px"] = predicted
    return result


def evaluate(profile, world, pixels, screen, observed, observed_edges=None):
    """Fit all common observations so both profiles are scored against the same points."""
    k = np.asarray(profile["K"], dtype=float)
    d = np.asarray(profile["dist_coeffs"], dtype=float)
    # Use an independent iterative fit for this offline alignment check.
    ok, r, t = cv.solvePnP(world, pixels, k, d, flags=cv.SOLVEPNP_ITERATIVE)
    if not ok:
        raise ValueError("PnP failed")
    rotation = cv.Rodrigues(r)[0]
    eye = (-rotation.T @ t).ravel()
    if not np.isfinite(eye).all() or eye[2] <= 0 or np.min(screen @ rotation[2] + t[2, 0]) <= 0:
        raise ValueError("Invalid pose")

    def project(points):
        return cv.projectPoints(points, r, t, k, d)[0].reshape(-1, 2)

    residual = project(world) - pixels
    errors = np.linalg.norm(project(screen) - observed, axis=1)
    # A straight four-corner warp misses any curvature along the distorted edges.
    u = np.linspace(0, 1, 101)[None, :, None]
    samples = screen[:, None] * (1 - u) + np.roll(screen, -1, axis=0)[:, None] * u
    edges = project(samples.reshape(-1, 3)).reshape(4, -1, 2)
    vectors = edges[:, -1] - edges[:, 0]
    normals = vectors[:, ::-1] * [1, -1] / np.linalg.norm(vectors, axis=1)[:, None]
    bow = np.abs(((edges - edges[:, :1]) * normals[:, None]).sum(axis=2)).max()
    score = dict(eye_z_mm=eye[2], marker_rms_px=np.sqrt(np.mean((residual ** 2).sum(axis=1))),
                 mean_corner_px=errors.mean(), max_bow_px=bow,
                 **dict(zip((name + "_px" for name in ORDER), errors)))
    if observed_edges is not None:
        score.update(measure_edge_bow(np.asarray(observed), np.asarray(observed_edges), edges))
    return score


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--camera", type=int, default=2)
    parser.add_argument("--profiles", nargs=2, default=["camera_main.json", "camera_retry.json"])
    parser.add_argument("--edge-samples", action="store_true",
                        help="After the four corners, click near the middle of each lit edge to measure bow")
    args = parser.parse_args()
    configs = ROOT / "configs"
    profiles = [json.loads((configs / name).read_text(encoding="utf-8-sig")) for name in args.profiles]
    window = json.loads((configs / "window_config.json").read_text(encoding="utf-8-sig"))
    model = {m["id"]: marker_points(m) for m in window["tracker"]["markers"]}
    screen = np.array([window["screen_corners_W_mm"][key] for key in
                       ("top_left", "top_right", "bottom_right", "bottom_left")], dtype=float)
    sizes = {(p["image_width"], p["image_height"]) for p in profiles}
    if len(sizes) != 1 or profiles[0].get("camera_device") != profiles[1].get("camera_device"):
        parser.error("Use profiles for the same camera and resolution")
    width, height = sizes.pop()
    detector = cv.aruco.ArucoDetector(cv.aruco.getPredefinedDictionary(cv.aruco.DICT_4X4_50))
    output = ROOT / "metrics" / datetime.now().strftime("comparison-%Y%m%d-%H%M%S.csv")
    cap = cv.VideoCapture(args.camera, cv.CAP_DSHOW)
    if not cap.isOpened():
        cap = cv.VideoCapture(args.camera)
    cap.set(cv.CAP_PROP_FRAME_WIDTH, width)
    cap.set(cv.CAP_PROP_FRAME_HEIGHT, height)
    title = "Physical screen corners"
    clicks = []
    frozen = None
    sample = 0
    writer = None
    labels = ORDER + tuple(f"{name} edge" for name in EDGES) if args.edge_samples else ORDER
    score_fields = list(SCORE_FIELDS)
    if args.edge_samples:
        score_fields.extend(f"{edge}_{kind}_bow_px" for edge in EDGES for kind in ("observed", "predicted"))
    click_fields = [f"clicked_{label.lower().replace(' ', '_')}_{axis}_px"
                    for label in labels for axis in ("x", "y")]

    def click(event, x, y, flags, param):
        if frozen is not None and event == cv.EVENT_LBUTTONDOWN and len(clicks) < len(labels):
            clicks.append((x, y))

    try:
        cv.namedWindow(title, cv.WINDOW_NORMAL | cv.WINDOW_KEEPRATIO)
        cv.resizeWindow(title, 1280, round(1280 * height / width))
        cv.setMouseCallback(title, click)
        with output.open("x", newline="", encoding="utf-8") as stream:
            print("Results:", output)
            while True:
                if frozen is None:
                    ok, frame = cap.read()
                    if not ok or frame.shape[:2] != (height, width):
                        raise RuntimeError(f"Check camera index and {width}x{height} resolution")
                view = (frame if frozen is None else frozen).copy()
                for xy in clicks:
                    cv.circle(view, xy, 4, (0, 255, 255), -1)
                message = "Space: freeze | Q: quit"
                if frozen is not None:
                    message = ("Click " + labels[len(clicks)] if len(clicks) < len(labels) else "Enter: score")
                    message += " | D: undo | R: resume | Q: quit"
                cv.putText(view, message, (12, 32), cv.FONT_HERSHEY_SIMPLEX, 0.85, (0, 255, 255), 2)
                cv.imshow(title, view)
                key = cv.waitKey(20) & 255
                if key in (27, ord("q")) or cv.getWindowProperty(title, cv.WND_PROP_VISIBLE) < 1:
                    break
                if frozen is None and key == 32:
                    frozen = frame.copy()
                elif key == ord("d") and clicks:
                    clicks.pop()
                elif key == ord("r"):
                    frozen = None
                    clicks.clear()
                elif key in (10, 13) and len(clicks) == len(labels):
                    corners, ids, _ = detector.detectMarkers(cv.cvtColor(frozen, cv.COLOR_BGR2GRAY))
                    found = {int(i): pts.reshape(4, 2) for i, pts in zip(
                        ids.ravel() if ids is not None else [], corners) if i in model}
                    if len(found) < 3:
                        print("Need three or more visible markers. Press R and retry.")
                        continue
                    world = np.vstack([model[i] for i in found]).astype(float)
                    pixels = np.vstack(list(found.values())).astype(float)
                    edge_clicks = clicks[4:] if args.edge_samples else None
                    sample += 1
                    annotations = dict(zip(click_fields, (value for point in clicks for value in point)))
                    for name, profile in zip(args.profiles, profiles):
                        row = dict(sample=sample, profile=name, markers=len(found), **annotations)
                        try:
                            score = evaluate(profile, world, pixels, screen, clicks[:4], edge_clicks)
                            row.update(score, fit_status="ok")
                            print(sample, name, {k: round(float(v), 2) for k, v in score.items()})
                        except (ValueError, cv.error) as error:
                            row["fit_status"] = str(error).splitlines()[0]
                            print(sample, name, "fit failed:", row["fit_status"])
                        if writer is None:
                            writer = csv.DictWriter(stream, fieldnames=[
                                "sample", "profile", "markers", *score_fields, "fit_status", *click_fields
                            ])
                            writer.writeheader()
                        writer.writerow(row)
                    stream.flush()
                    clicks.clear()
                    frozen = None
    finally:
        cap.release()
        cv.destroyAllWindows()


if __name__ == "__main__":
    main()
