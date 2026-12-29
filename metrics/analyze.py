"""Summarize matched Unity CSVs, physical corner samples or filmed latency cues."""
import argparse
import csv
from collections import Counter
from itertools import groupby
from pathlib import Path

import numpy as np


def read(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    if not rows:
        raise ValueError(f"No measurements in {path}")
    return rows


def stats(values):
    data = np.asarray(values, float)
    if not np.isfinite(data).all():
        raise ValueError("Non-finite measurement")
    return (f"n={len(data)} mean={data.mean():.2f} median={np.median(data):.2f} "
            f"p95={np.percentile(data, 95):.2f} max={data.max():.2f}")


def matched_frames(tracking, composite):
    by_id = {r["frame_id"]: r for r in tracking}
    if len(by_id) != len(tracking):
        raise ValueError("Duplicate tracking IDs")
    ids = [int(r["frame_id"]) for r in composite]
    times = [float(r["elapsed_s"]) for r in composite]
    if np.any(np.diff(ids) <= 0) or np.any(np.diff(times) <= 0):
        raise ValueError("Composite IDs and timestamps must increase")
    joined = []
    for row in composite:
        frame = row["frame_id"]
        pose = by_id.get(frame)
        if (not pose or pose["valid"] != row["pose_valid"] or
                pose.get("mode") != row.get("mode")):
            raise ValueError(f"Check session pairing at frame {frame}")
        if row["composited"] == "1" and pose["valid"] != "1":
            raise ValueError(f"Invalid pose composited at frame {frame}")
        joined.append({**pose, **row, "capture_elapsed_s": pose.get("elapsed_s")})
    return joined


def post_warmup(times, changed):
    start = times[0] + 5.0
    duration = times[-1] - start
    if duration <= 0:
        raise ValueError("No frames after warm-up")
    selected = times[1:] >= start
    events = times[1:][changed & selected]
    windows = [np.count_nonzero((events >= start + 5*k) & (events < start + 5*(k+1))) / 5
               for k in range(int(duration // 5))]
    return duration, selected.sum(), events, windows


def composite_health(rows, times, changed):
    # A fallback still consumes wall time. Never compress gaps by filtering rows first.
    valid = np.array([r["composited"] == "1" and r["corner_test"] == "0" for r in rows])
    duration, n, events, windows = post_warmup(times, changed & valid[1:])
    print(f"Post-warmup valid changed FPS={len(events)/duration:.2f}, "
          f"valid composites={valid[-n:].sum()}/{n}, "
          f"5s windows >=30 FPS={sum(w >= 30 for w in windows)}/{len(windows)}, "
          f"range={min(windows):.1f}-{max(windows):.1f}")
    lost = np.array([r["pose_valid"] == "0" for r in rows])
    if lost.any():
        starts = np.flatnonzero(lost & ~np.r_[False, lost[:-1]])
        ends = np.flatnonzero(lost & ~np.r_[lost[1:], False])
        i, j = max(zip(starts, ends), key=lambda pair: times[pair[1]] - times[pair[0]])
        recovery = (f"recovered at {rows[j+1]['frame_id']}" if j+1 < len(rows)
                    else "no recovery before segment end")
        print(f"Longest loss (including warm-up) frames {rows[i]['frame_id']}-{rows[j]['frame_id']}, "
              f"first to last invalid capture={times[j]-times[i]:.2f}s, {recovery}")
    missing = Counter(side for r in rows if r["result"] == "INSUFFICIENT_EDGES"
                      for side in ("top", "right", "bottom", "left")
                      if r.get(side + "_inliers") == "0")
    if missing:
        print("Rejected edge counts (including warm-up)", dict(missing))


def timing(tracking, composite):
    joined = matched_frames(tracking, composite)
    ids = [int(r["frame_id"]) for r in joined]
    print(f"{len(ids)} matched frames, {ids[-1] - ids[0] + 1 - len(ids)} skipped IDs")
    for mode, segment in groupby(joined, key=lambda r: r.get("mode", "composite")):
        rows = list(segment)
        print(f"\n{mode} frames {rows[0]['frame_id']} to {rows[-1]['frame_id']}")
        dt = np.diff([float(r["elapsed_s"]) for r in rows])
        if len(dt):
            print(f"Processed FPS={1/dt.mean():.2f}, interval_ms {stats(dt*1000)}")
        if len(rows) > 1 and all(r.get("frame_signature") for r in rows):
            sizes = Counter((r["capture_width"], r["capture_height"]) for r in rows)
            print("Delivered sizes", dict(sizes))
            signatures = [r["frame_signature"] for r in rows]
            changed = np.asarray(signatures[1:]) != np.asarray(signatures[:-1])
            if any(r["capture_elapsed_s"] is None for r in rows):
                raise ValueError("Missing capture timestamps for frame signatures")
            capture_times = np.asarray([float(r["capture_elapsed_s"]) for r in rows], float)
            capture_intervals = np.diff(capture_times)
            if not np.isfinite(capture_intervals).all() or np.any(capture_intervals <= 0):
                raise ValueError("Capture timestamps must increase")
            capture_s = float(capture_intervals.sum())
            print(f"Capture updates FPS={len(changed)/capture_s:.2f}, "
                  f"changed-content FPS={changed.sum()/capture_s:.2f}, "
                  f"repeated updates={len(changed)-changed.sum()}")
            if capture_s > 10.0:
                post_s, updates, events, win_fps = post_warmup(capture_times, changed)
                print(f"Post-warmup (>5s, {post_s:.2f}s) updates FPS={updates/post_s:.2f}, "
                      f"changed-content FPS={len(events)/post_s:.2f}")
                if len(events) > 1:
                    print(f"Post-warmup changed-frame interval_ms {stats(np.diff(events) * 1000)}")
                print(f"Complete 5s windows after warmup: {len(win_fps)}, "
                      f"changed-content FPS range {min(win_fps):.1f}-{max(win_fps):.1f}")
                if mode == "composite":
                    composite_health(rows, capture_times, changed)
        print(dict(Counter(r["result"] for r in rows)))
        if mode != "camera":
            print("Valid pose without warp", sum(r["pose_valid"] != r["composited"] for r in rows))
        for label, group in (("camera", [r for r in rows if mode == "camera"]),
                             ("tunnel", [r for r in rows if r["composited"] == "1" and r["corner_test"] == "0"]),
                             ("colors", [r for r in rows if r["corner_test"] == "1"])):
            if not group:
                continue
            print(f"{label} CPU timings (ms)")
            for field in ("read_orient_ms", "gray_detect_ms", "pose_ms", "upload_ms",
                          "render_wait_ms", "blit_submit_ms", "update_to_submit_ms"):
                values = [r[field] for r in group if r.get(field)]
                if values:
                    print(f"  {field} {stats(values)}")


def valid_fit(row):
    return (row.get("fit_status", "ok") == "ok"
            and (not row.get("marker_rms_px") or float(row["marker_rms_px"]) <= 50)
            and (not row.get("eye_z_mm") or float(row["eye_z_mm"]) >= 50))


def corner_errors(views):
    return [float(r[f"{c}_px"]) for r in views for c in ("TL", "TR", "BR", "BL")]


def alignment(rows):
    for name in sorted({r["profile"] for r in rows}):
        all_views = [r for r in rows if r["profile"] == name]
        views = [r for r in all_views if r.get("fit_status", "ok") == "ok"]
        print(f"{name} usable views {sum(map(valid_fit, views))}/{len(all_views)}")
        if views:
            diverged = [r for r in views if not valid_fit(r)]
            if diverged:
                valid_views = [r for r in views if r not in diverged]
                samples = ", ".join(str(r.get("sample", "?")) for r in diverged)
                print(f"Valid-pose views {len(valid_views)}/{len(all_views)} "
                      f"(excluded {len(diverged)} diverged PnP: sample {samples})")
                if valid_views:
                    print("Valid-pose corner error (px)", stats(corner_errors(valid_views)))
            else:
                print("Corner error (px)", stats(corner_errors(views)))
            bow = [abs(float(v)) for r in views for k, v in r.items() if k.endswith("_observed_bow_px") and v]
            if bow:
                print("Absolute observed edge deviation (px)", stats(bow))


def latency(fps, pairs):
    if not np.isfinite(fps) or fps <= 0:
        raise ValueError("Use a positive recording frame rate")
    gaps = []
    for pair in pairs:
        real, displayed = map(int, pair.split(":"))
        if real < 0 or displayed < real:
            raise ValueError(f"Invalid event frame pair {pair}")
        gaps.append(displayed - real)
    print("Frame gaps", gaps)
    print("Filmed delay (ms)", stats(np.array(gaps)*1000/fps))
    print(f"One recording frame = {1000/fps:.2f} ms")


def _jitter_stats(points):
    mean = points.mean(axis=0)
    ddof = 1 if len(points) > 1 else 0
    sx, sy, sz = points.std(axis=0, ddof=ddof)
    dist = np.linalg.norm(points - mean, axis=1)
    rms_3d = float(np.sqrt(np.mean(dist ** 2)))
    return sx, sy, sz, rms_3d, float(dist.max())


def paired_motion(rows, warmup_s=0.0):
    """Compare logged raw and filtered estimates, independent of which one was rendered."""
    valid = [r for r in rows if r["valid"] == "1" and r["mode"] != "camera"]
    if not valid:
        raise ValueError("No valid observations")
    start = float(valid[0]["elapsed_s"]) + warmup_s
    kept = [r for r in valid if float(r["elapsed_s"]) >= start]
    t = np.array([float(r["elapsed_s"]) for r in kept])
    ids = np.array([int(r["frame_id"]) for r in kept])
    dt = np.diff(t)
    adjacent = (np.diff(ids) == 1) & (dt > 0) & (dt < 0.4)
    if not adjacent.any():
        raise ValueError("No consecutive valid observations")
    raw, filtered = [np.array([[float(r[f"{prefix}eye_{k}_mm"]) for k in "xyz"] for r in kept])
                     for prefix in ("", "filtered_")]
    steps = np.array([np.linalg.norm(np.diff(x, axis=0), axis=1)[adjacent] for x in (raw, filtered)])
    separation = np.linalg.norm(raw - filtered, axis=1)
    return dict(samples=len(t), pairs=int(adjacent.sum()), median=np.median(steps, axis=1),
                p95=np.percentile(steps, 95, axis=1), separation=np.median(separation),
                rms=[_jitter_stats(x)[3] for x in (raw, filtered)],
                resets=separation[1:][dt >= 0.4])


def print_motion(measurements):
    print(f"Valid samples={measurements['samples']}, consecutive steps={measurements['pairs']}, "
          f"median separation={measurements['separation']:.3f} mm")
    for label in ("median", "p95"):
        before, after = measurements[label]
        change = f" reduction={(1-after/before)*100:.1f}%" if before else ""
        print(f"{label} step (mm) raw={before:.4f} filtered={after:.4f}{change}")
    print("Separation after gaps >=0.4 s (mm)", measurements["resets"])


def jitter(rows, warmup_s=5.0):
    if not np.isfinite(warmup_s) or warmup_s < 0:
        raise ValueError("Warmup must be non-negative")
    valid_rows = [
        r for r in rows
        if r.get("valid") == "1" and r.get("mode") != "camera" and r.get("result") != "CAMERA_BASELINE"
    ]
    if not valid_rows:
        raise ValueError("No valid tracking rows for jitter analysis")
    t0 = float(valid_rows[0]["elapsed_s"])
    kept = [r for r in valid_rows if float(r["elapsed_s"]) >= t0 + warmup_s]
    if len(kept) < 2:
        raise ValueError("Need at least two valid samples after warmup")
    duration_s = float(kept[-1]["elapsed_s"]) - float(kept[0]["elapsed_s"])
    raw = np.array([[float(r["eye_x_mm"]), float(r["eye_y_mm"]), float(r["eye_z_mm"])] for r in kept])
    if not np.isfinite(raw).all():
        raise ValueError("Non-finite eye coordinates")
    rx, ry, rz, r_rms, r_max = _jitter_stats(raw)
    print(f"Jitter n={len(kept)} over {duration_s:.2f}s (warmup={warmup_s:.1f}s)")
    print(f"Raw std_mm=({rx:.3f}, {ry:.3f}, {rz:.3f}) 3d_rms_mm={r_rms:.3f} max_mm={r_max:.3f}")
    has_filtered = all(
        r.get("filtered_eye_x_mm") and r.get("filtered_eye_y_mm") and r.get("filtered_eye_z_mm")
        for r in kept
    )
    if has_filtered:
        filt = np.array([
            [float(r["filtered_eye_x_mm"]), float(r["filtered_eye_y_mm"]), float(r["filtered_eye_z_mm"])]
            for r in kept
        ])
        if not np.isfinite(filt).all():
            raise ValueError("Non-finite filtered eye coordinates")
        fx, fy, fz, f_rms, f_max = _jitter_stats(filt)
        reduction = (1.0 - f_rms / r_rms) * 100.0 if r_rms > 0 else 0.0
        print(f"Filtered std_mm=({fx:.3f}, {fy:.3f}, {fz:.3f}) 3d_rms_mm={f_rms:.3f} "
              f"max_mm={f_max:.3f} reduction={reduction:.1f}%")
        if all(r.get("frame_id") for r in kept):
            print_motion(paired_motion(rows, warmup_s))
        times = np.array([float(r["elapsed_s"]) - t0 - warmup_s for r in kept])
        windows = []
        for k in range(int(times[-1] // 5)):
            mask = (times >= 5*k) & (times < 5*(k+1))
            if mask.sum() >= 2:
                windows.append([_jitter_stats(x[mask])[3] for x in (raw, filt)])
        if windows:
            before, after = np.mean(windows, axis=0)
            print(f"Mean of {len(windows)} complete 5 s window RMS values (mm) "
                  f"raw={before:.5f} filtered={after:.5f}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    timed = commands.add_parser("timing")
    timed.add_argument("tracking", type=Path)
    timed.add_argument("composite", type=Path)
    commands.add_parser("alignment").add_argument("comparison", type=Path)
    filmed = commands.add_parser("latency")
    filmed.add_argument("fps", type=float)
    filmed.add_argument("pairs", nargs="+", metavar="REAL:DISPLAYED")
    jit = commands.add_parser("jitter")
    jit.add_argument("tracking", type=Path)
    jit.add_argument("--warmup-s", type=float, default=5.0)
    commands.add_parser("motion").add_argument("tracking", type=Path)
    args = parser.parse_args()
    try:
        if args.command == "timing":
            timing(read(args.tracking), read(args.composite))
        elif args.command == "alignment":
            alignment(read(args.comparison))
        elif args.command == "jitter":
            jitter(read(args.tracking), args.warmup_s)
        elif args.command == "motion":
            print_motion(paired_motion([r for r in read(args.tracking) if r["mode"] == "composite"]))
        else:
            latency(args.fps, args.pairs)
    except (OSError, KeyError, ValueError) as error:
        parser.error(str(error))


if __name__ == "__main__":
    main()
