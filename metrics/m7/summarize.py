"""Reproduce final M7 standalone evaluation summary (metrics/m7/results.csv)."""
import csv
import sys
from collections import Counter
from pathlib import Path

import numpy as np

METRICS_DIR = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(METRICS_DIR))
from analyze import matched_frames, post_warmup, read


def main():
    m = Path(__file__).resolve().parent
    t = read(m / "tracking-20261229-110712-328.csv")
    pairs = sorted(m.glob("composite-20261229-11*.csv"))
    assert len(pairs) == 9
    labels = [
        "Tunnel still",
        "Tunnel moving",
        "Clock still",
        "Clock moving",
        "Istanbul still",
        "Istanbul moving",
        "Tunnel G+K",
        "Istanbul G+K",
        "Stress",
    ]
    results = []
    for i, f in enumerate(pairs, 1):
        r = matched_frames(t, read(f))
        a = lambda k: np.array([float(x[k] or "nan") for x in r])
        assert np.all(np.diff(a("frame_id")) == 1) and np.all(a("pose_valid") == a("composited"))
        orig = len(r)
        if i in [6, 8]:
            assert r[0]["mode"] == "tracking"
            r = r[1:]
        assert all(x["mode"] == "composite" and x["frame_signature"] and x["profile"] == "camera_main.json" for x in r)
        assert (a("capture_width") == 1920).all() and (a("capture_height") == 1080).all()
        assert (a("filter_enabled") == 1).all() and not a("corner_test").any() and not a("paused").any()
        if i in [7, 8]:
            r = r[next(j for j, x in enumerate(r) if int(x["frame_id"]) == {7: 38377, 8: 41678}[i]) :]
        u = a("capture_elapsed_s")
        v = a("composited") == 1
        sig = np.array([x["frame_signature"] for x in r])
        ch = sig[:-1] != sig[1:]
        d, n, e, w = post_warmup(u, ch & v[1:])
        c = post_warmup(u, ch)[2]
        post = u >= u[0] + 5
        ok = post & v
        if i < 9:
            world = ["tunnel", "clockmaker", "istanbul"][((i - 1) // 2) if i <= 6 else (0 if i == 7 else 2)]
            assert all(
                x["world"] == world and x["foreground_rendered"] == x["chroma_key_applied"] == str(int(i > 6))
                for x in r[-n:]
                if x["composited"] == "1"
            )
        dt = np.diff(a("elapsed_s"))
        row = dict(
            test=i,
            label=labels[i - 1],
            source=f.name,
            source_rows=orig,
            segment_first=r[0]["frame_id"],
            segment_last=r[-1]["frame_id"],
            post_first=r[-n]["frame_id"],
            seconds=d,
            processed_full_segment=1 / dt.mean(),
            camera_fps=len(c) / d,
            valid_fps=len(e) / d,
            valid=int(ok.sum()),
            frames=int(n),
            valid_pct=100 * ok.sum() / n,
            windows_pass=sum(x >= 30 for x in w),
            windows=len(w),
            min5=min(w),
            max5=max(w),
            marker_rms_median_px=np.median(a("marker_rms_px")[ok]),
            valid_interval_p95_ms=np.percentile(np.diff(e) * 1000, 95),
        )
        for k in (
            "read_orient_ms",
            "gray_detect_ms",
            "pose_ms",
            "upload_ms",
            "render_wait_ms",
            "blit_submit_ms",
            "update_to_submit_ms",
        ):
            row[k + "_median"] = np.median(a(k)[ok])
        bad = post & ~v
        starts = np.where(bad & ~np.r_[False, bad[:-1]])[0]
        ends = np.where(bad & ~np.r_[bad[1:], False])[0]
        row.update(
            fallbacks=int(bad.sum()),
            loss_spans=len(starts),
            longest_bad_span_s=max([u[b] - u[j] for j, b in zip(starts, ends)], default=0),
            end_valid=int(v[-1]),
            reasons=str(dict(Counter(x["result"] for x in r[-n:] if x["composited"] == "0"))),
        )
        if i == 9:
            print([(round(u[j] - u[0], 1), round(u[b] - u[j], 2)) for j, b in zip(starts, ends) if u[b] - u[j] > 0.5])
        for pre in ("", "filtered_"):
            x = np.array([a(pre + "eye_" + k + "_mm")[ok] for k in "xyz"]).T
            row[pre + "rms_mm"] = np.sqrt(x.var(axis=0).sum()) if i in [1, 3, 5] else ""
            row[pre + "median_step_mm"] = np.median(np.linalg.norm(np.diff(x, axis=0), axis=1)) if i in [1, 3, 5] else ""
        results.append({k: round(float(z), 5) if isinstance(z, float) else z for k, z in row.items()})

    with (m / "results.csv").open("w", newline="") as out:
        writer = csv.DictWriter(out, fieldnames=results[0])
        writer.writeheader()
        writer.writerows(results)
    for x in results:
        print(
            "{test} {seconds:.2f} {processed_full_segment:.2f} {camera_fps:.2f} {valid_fps:.2f} "
            "{valid}/{frames} {valid_pct:.1f}% {windows_pass}/{windows} {min5}-{max5} "
            "{marker_rms_median_px:.2f} {update_to_submit_ms_median:.2f} {longest_bad_span_s:.2f} "
            "{end_valid} {rms_mm} {filtered_rms_mm}".format(**x)
        )


if __name__ == "__main__":
    main()
