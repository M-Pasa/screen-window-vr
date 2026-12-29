"""Generate report-ready SVG evaluation figures for M5 from recorded CSV logs."""
import csv
import html
from pathlib import Path

import numpy as np

from analyze import corner_errors, matched_frames, paired_motion, post_warmup, valid_fit

ROOT = Path(__file__).resolve().parent.parent
METRICS = ROOT / "metrics"
FIGURES = ROOT / "report" / "figures"

FONT = "Segoe UI, Arial, sans-serif"


def read_csv(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def svg_header(width, height, title):
    return [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" '
        f'viewBox="0 0 {width} {height}" style="background:#ffffff;font-family:{FONT};">',
        f'<title>{html.escape(title)}</title>',
        '<rect width="100%" height="100%" fill="white"/>',
    ]


def text(x, y, s, size=12, fill="#1f2937", anchor="start", weight="normal", rotate=None):
    tf = f' transform="rotate({rotate} {x} {y})"' if rotate is not None else ""
    return (f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" font-weight="{weight}" '
            f'fill="{fill}" text-anchor="{anchor}"{tf}>{html.escape(str(s))}</text>')


def rect(x, y, w, h, fill, stroke="none", sw=1, rx=0, opacity=1.0):
    op = f' fill-opacity="{opacity:.2f}"' if opacity < 1.0 else ""
    return (f'<rect x="{x:.1f}" y="{y:.1f}" width="{max(0.5, w):.1f}" height="{max(0.5, h):.1f}" '
            f'fill="{fill}" stroke="{stroke}" stroke-width="{sw}" rx="{rx}"{op}/>')


def line(x1, y1, x2, y2, stroke="#d1d5db", sw=1, dash=""):
    da = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{stroke}" stroke-width="{sw}"{da}/>'


def polyline(pts, stroke, sw=1.5, dash=""):
    da = f' stroke-dasharray="{dash}"' if dash else ""
    p = " ".join(f"{x:.1f},{y:.1f}" for x, y in pts)
    return f'<polyline fill="none" stroke="{stroke}" stroke-width="{sw}"{da} points="{p}"/>'


def circle(cx, cy, r, fill, stroke="none", sw=1):
    return f'<circle cx="{cx:.1f}" cy="{cy:.1f}" r="{r:.1f}" fill="{fill}" stroke="{stroke}" stroke-width="{sw}"/>'


def build_latency_chart():
    camo_rows = read_csv(METRICS / "latency-20261226-editor-cues.csv")
    dc30_rows = read_csv(METRICS / "latency-20261226-droidcam-cues.csv")
    dc60_prev = read_csv(METRICS / "latency-20261227-droidcam60-preview-cues.csv")
    dc60_unit = read_csv(METRICS / "latency-20261227-droidcam60-unity-cues.csv")
    opt_cam = read_csv(METRICS / "latency-20261227-camo-opt-camera-cues.csv")
    opt_view = read_csv(METRICS / "latency-20261227-camo-opt-view-cues.csv")

    groups = [
        ("Camo Opt. Camera Path, F OFF (60 Hz, n=5)",
         [float(r["latency_ms"]) for r in opt_cam if r["mode"] == "camo_opt_composite_filter_off"], "#1d4ed8"),
        ("Camo Opt. Camera Path, F ON (60 Hz, n=5)",
         [float(r["latency_ms"]) for r in opt_cam if r["mode"] == "camo_opt_composite_filter_on"], "#2563eb"),
        ("Camo Opt. View Response R->L, F OFF (60 Hz, n=4)",
         [float(r["latency_ms"]) for r in opt_view if r["mode"] == "camo_opt_view_rl_filter_off"], "#7c3aed"),
        ("Camo Opt. View Response R->L, F ON (60 Hz, n=4)",
         [float(r["latency_ms"]) for r in opt_view if r["mode"] == "camo_opt_view_rl_filter_on"], "#8b5cf6"),
        ("Camo USB Preview (30 Hz rec, n=4)",
         [float(r["latency_ms"]) for r in camo_rows if r["mode"] == "camo_preview"], "#60a5fa"),
        ("Camo Unity Editor Baseline (30 Hz rec, n=5)",
         [float(r["latency_ms"]) for r in camo_rows if r["mode"] == "editor_camera_baseline"], "#3b82f6"),
        ("Historical pre-opt Camo composite (30 Hz, n=5)",
         [float(r["latency_ms"]) for r in camo_rows if r["mode"] == "editor_raw_composite"], "#94a3b8"),
        ("DroidCam 30 FPS Preview (30 Hz rec, n=5)",
         [float(r["latency_ms"]) for r in dc30_rows], "#0d9488"),
        ("DroidCam 60 FPS Preview (60 Hz rec, n=5)",
         [float(r["latency_ms"]) for r in dc60_prev], "#14b8a6"),
        ("DroidCam Unity Baseline (60 Hz rec, n=5)",
         [float(r["latency_ms"]) for r in dc60_unit], "#0f766e"),
    ]

    W, H = 900, 500
    x0, x1, y0, y1 = 335, 845, 70, 440
    max_ms = 380.0
    svg = svg_header(W, H, "End-to-End Filmed Latency & Virtual View Response")
    svg.append(text(W / 2, 30, "End-to-End Filmed Latency & Virtual View Response (Camo vs. DroidCam)", size=17, weight="bold", anchor="middle"))
    svg.append(text(W / 2, 50, "Bars show medians, whiskers show ranges and dots show cues. Manual uncertainty is 1-2 recording frames.",
                    size=11, fill="#4b5563", anchor="middle"))

    for tick in range(0, 400, 50):
        tx = x0 + (tick / max_ms) * (x1 - x0)
        svg.append(line(tx, y0, tx, y1, "#e5e7eb"))
        svg.append(text(tx, y1 + 18, f"{tick}", size=11, fill="#4b5563", anchor="middle"))
    svg.append(line(x0, y1, x1, y1, "#6b7280", 1.2))
    svg.append(line(x0, y0, x0, y1, "#6b7280", 1.2))
    svg.append(text((x0 + x1) / 2, H - 15, "Measured Sensor-to-Display Latency (ms)", size=12, weight="bold", anchor="middle"))

    row_h = (y1 - y0) / len(groups)
    for idx, (label, vals, color) in enumerate(groups):
        yc = y0 + (idx + 0.5) * row_h
        med = float(np.median(vals))
        lo, hi = min(vals), max(vals)
        bw = (med / max_ms) * (x1 - x0)
        svg.append(text(x0 - 10, yc + 4, label, size=11.5, anchor="end"))
        svg.append(rect(x0, yc - 12, bw, 24, color, rx=3, opacity=0.88))
        x_lo = x0 + (lo / max_ms) * (x1 - x0)
        x_hi = x0 + (hi / max_ms) * (x1 - x0)
        svg.append(line(x_lo, yc, x_hi, yc, "#111827", 1.6))
        svg.append(line(x_lo, yc - 5, x_lo, yc + 5, "#111827", 1.6))
        svg.append(line(x_hi, yc - 5, x_hi, yc + 5, "#111827", 1.6))
        for v in vals:
            svg.append(circle(x0 + (v / max_ms) * (x1 - x0), yc, 3.0, "#f59e0b", "#111827", 0.8))
        svg.append(text(x_hi + 8, yc + 4, f"{med:.0f} ms", size=11.5, weight="bold", fill="#111827"))

    svg.append("</svg>")
    (FIGURES / "m5_latency_comparison.svg").write_text("\n".join(svg), encoding="utf-8")


def post_warmup_changed_fps(tracking_id, composite_id):
    rows = matched_frames(read_csv(METRICS / f"tracking-{tracking_id}.csv"),
                          read_csv(METRICS / f"composite-{composite_id}.csv"))
    times = np.array([float(r["capture_elapsed_s"]) for r in rows])
    signatures = np.array([r["frame_signature"] for r in rows])
    duration, _, events, windows = post_warmup(times, signatures[1:] != signatures[:-1])
    return len(events) / duration, min(windows), max(windows)


def median_stages(tracking_path, composite_path):
    joined = [r for r in matched_frames(read_csv(tracking_path), read_csv(composite_path))
              if r["composited"] == "1" and r["corner_test"] == "0"]
    fields = [
        ("Read & Orient", "read_orient_ms", "#60a5fa"),
        ("Gray & ArUco", "gray_detect_ms", "#f97316"),
        ("PnP Pose", "pose_ms", "#a78bfa"),
        ("GPU Upload", "upload_ms", "#34d399"),
        ("Render Wait", "render_wait_ms", "#fbbf24"),
        ("Blit Submit", "blit_submit_ms", "#9ca3af"),
    ]
    return [(lbl, float(np.median([float(r[f]) for r in joined if r.get(f)])), col) for lbl, f, col in fields]


def build_fps_and_stages_chart():
    fps_items = [
        ("DroidCam 30 (Cam-only)", *post_warmup_changed_fps("20261226-173107-463", "20261226-173109-116"), "#94a3b8"),
        ("DroidCam Dec27 (Cam-only)", *post_warmup_changed_fps("20261227-195229-055", "20261227-195230-153"), "#94a3b8"),
        ("DroidCam 60 (Cam-only)", *post_warmup_changed_fps("20261226-174036-162", "20261226-174037-428"), "#14b8a6"),
        ("Camo Raw (Moving Comp.)", *post_warmup_changed_fps("20261227-202204-284", "20261227-202207-541"), "#f97316"),
        ("Camo Opt. (Stationary)", *post_warmup_changed_fps("20261227-203851-205", "20261227-203854-978"), "#2563eb"),
        ("Camo Opt. (Moving Comp.)", *post_warmup_changed_fps("20261227-203645-538", "20261227-203650-434"), "#1d4ed8"),
    ]
    before = median_stages(METRICS / "tracking-20261227-202204-284.csv", METRICS / "composite-20261227-202207-541.csv")
    after = median_stages(METRICS / "tracking-20261227-203645-538.csv", METRICS / "composite-20261227-203650-434.csv")

    W, H = 960, 430
    svg = svg_header(W, H, "Sustained Changed-Content FPS and CPU Stage Breakdown")
    svg.append(text(W / 2, 28, "Sustained Changed-Content Throughput and CPU Stage Optimization", size=17, weight="bold", anchor="middle"))

    # Panel A: Changed-content FPS
    ax0, ax1, ay0, ay1 = 70, 505, 80, 330
    max_fps = 50.0
    svg.append(text((ax0 + ax1) / 2, 58, "(a) Post-Warmup Changed-Content FPS (5s window range)", size=13, weight="bold", anchor="middle"))
    for tick in range(0, 55, 10):
        ty = ay1 - (tick / max_fps) * (ay1 - ay0)
        svg.append(line(ax0, ty, ax1, ty, "#e5e7eb"))
        svg.append(text(ax0 - 8, ty + 4, str(tick), size=11, fill="#4b5563", anchor="end"))
    y30 = ay1 - (30.0 / max_fps) * (ay1 - ay0)
    svg.append(line(ax0, y30, ax1, y30, "#dc2626", 1.8, "6,4"))
    svg.append(text(ax0 + 4, 410, "Red dashed line = 30 FPS target. Bars include camera fallback.", size=11, weight="bold", fill="#b91c1c"))
    svg.append(line(ax0, ay1, ax1, ay1, "#6b7280", 1.2))
    svg.append(line(ax0, ay0, ax0, ay1, "#6b7280", 1.2))

    bw = (ax1 - ax0) / len(fps_items)
    for i, (lbl, val, wmin, wmax, col) in enumerate(fps_items):
        xc = ax0 + (i + 0.5) * bw
        bh = (val / max_fps) * (ay1 - ay0)
        svg.append(rect(xc - 18, ay1 - bh, 36, bh, col, rx=3, opacity=0.88))
        y_lo = ay1 - (wmin / max_fps) * (ay1 - ay0)
        y_hi = ay1 - (wmax / max_fps) * (ay1 - ay0)
        svg.append(line(xc, y_lo, xc, y_hi, "#111827", 1.5))
        svg.append(line(xc - 5, y_lo, xc + 5, y_lo, "#111827", 1.5))
        svg.append(line(xc - 5, y_hi, xc + 5, y_hi, "#111827", 1.5))
        svg.append(text(xc, y_hi - 7, f"{val:.2f}", size=11, weight="bold", anchor="middle"))
        svg.append(text(xc, ay1 + 14, lbl, size=9.5, fill="#374151", anchor="end", rotate=-24))

    # Panel B: CPU stage breakdown
    bx0, bx1, by0, by1 = 595, 920, 80, 330
    max_ms = 32.0
    svg.append(text((bx0 + bx1) / 2, 58, "(b) Median Composite CPU Stages (ms)", size=13, weight="bold", anchor="middle"))
    for tick in range(0, 35, 5):
        ty = by1 - (tick / max_ms) * (by1 - by0)
        svg.append(line(bx0, ty, bx1, ty, "#e5e7eb"))
        svg.append(text(bx0 - 8, ty + 4, str(tick), size=11, fill="#4b5563", anchor="end"))
    svg.append(line(bx0, by1, bx1, by1, "#6b7280", 1.2))
    svg.append(line(bx0, by0, bx0, by1, "#6b7280", 1.2))

    for idx, (title_b, stages) in enumerate([(f"Full resolution\n({fps_items[3][1]:.2f} FPS)", before), (f"Half scale + SubPix\n({fps_items[5][1]:.2f} FPS)", after)]):
        xc = bx0 + (idx + 0.5) * 110
        cur_y = by1
        total = 0.0
        for lbl, ms, col in stages:
            sh = (ms / max_ms) * (by1 - by0)
            svg.append(rect(xc - 28, cur_y - sh, 56, sh, col, stroke="#ffffff", sw=0.8))
            if ms >= 2.0:
                svg.append(text(xc, cur_y - sh / 2 + 4, f"{ms:.1f}", size=10, weight="bold", fill="#111827", anchor="middle"))
            cur_y -= sh
            total += ms
        svg.append(text(xc, cur_y - 7, f"Sum {total:.1f} ms", size=11.5, weight="bold", anchor="middle"))
        for k, part in enumerate(title_b.split("\n")):
            svg.append(text(xc, by1 + 16 + k * 14, part, size=10.5, fill="#374151", anchor="middle"))

    # Legend for Panel B
    lx, ly = 805, 100
    for k, (lbl, _, col) in enumerate(before):
        svg.append(rect(lx, ly + k * 22, 12, 12, col, rx=2))
        svg.append(text(lx + 18, ly + k * 22 + 10, lbl, size=10.5, fill="#374151"))

    svg.append("</svg>")
    (FIGURES / "m5_fps_and_stages.svg").write_text("\n".join(svg), encoding="utf-8")


def build_jitter_and_filtering_chart():
    stationary = read_csv(METRICS / "tracking-20261227-203851-205.csv")
    still = paired_motion(stationary, warmup_s=5)
    stat_rows = [r for r in stationary if r["valid"] == "1" and r["mode"] == "composite"]
    t_s = np.array([float(r["elapsed_s"]) for r in stat_rows])
    mask_s = (t_s >= t_s[0] + 10.0) & (t_s <= t_s[0] + 25.0)
    ts = t_s[mask_s] - (t_s[0] + 10.0)
    raw_z = np.array([float(r["eye_z_mm"]) for r in stat_rows])[mask_s]
    flt_z = np.array([float(r["filtered_eye_z_mm"]) for r in stat_rows])[mask_s]
    z0 = np.mean(raw_z)
    raw_dz, flt_dz = raw_z - z0, flt_z - z0

    mov_rows = [r for r in read_csv(METRICS / "tracking-20261227-203645-538.csv") if r["mode"] == "composite"]
    t_m = np.array([float(r["elapsed_s"]) for r in mov_rows])
    moving = paired_motion(mov_rows)
    t_rel = t_m - t_m[0]


    W, H = 960, 420
    svg = svg_header(W, H, "Eye Position Jitter and One Euro Filtering")
    svg.append(text(W / 2, 28, "Stationary Jitter Suppression and Dynamic Recovery (One Euro Filter)", size=17, weight="bold", anchor="middle"))

    # Panel A: Stationary Z deviation
    ax0, ax1, ay0, ay1 = 70, 460, 80, 355
    svg.append(text((ax0 + ax1) / 2, 58, "(a) Stationary Eye Z Deviation (15 s slice, ±0.35 mm)", size=12.5, weight="bold", anchor="middle"))
    ylim = 0.35
    for tick in (-0.3, -0.2, -0.1, 0.0, 0.1, 0.2, 0.3):
        ty = ay1 - ((tick + ylim) / (2 * ylim)) * (ay1 - ay0)
        svg.append(line(ax0, ty, ax1, ty, "#e5e7eb"))
        svg.append(text(ax0 - 8, ty + 4, f"{tick:+.1f}", size=10.5, fill="#4b5563", anchor="end"))
    for s_tick in (0, 5, 10, 15):
        tx = ax0 + (s_tick / 15.0) * (ax1 - ax0)
        svg.append(line(tx, ay0, tx, ay1, "#f3f4f6"))
        svg.append(text(tx, ay1 + 16, f"{s_tick}s", size=10.5, fill="#4b5563", anchor="middle"))
    svg.append(line(ax0, ay1, ax1, ay1, "#6b7280", 1.2))
    svg.append(line(ax0, ay0, ax0, ay1, "#6b7280", 1.2))
    svg.append(text(18, (ay0 + ay1) / 2, "Delta Z (mm)", size=11.5, weight="bold", anchor="middle", rotate=-90))

    raw_pts = [(ax0 + (t / 15.0) * (ax1 - ax0), ay1 - ((np.clip(v, -ylim, ylim) + ylim) / (2 * ylim)) * (ay1 - ay0))
               for t, v in zip(ts, raw_dz)]
    flt_pts = [(ax0 + (t / 15.0) * (ax1 - ax0), ay1 - ((np.clip(v, -ylim, ylim) + ylim) / (2 * ylim)) * (ay1 - ay0))
               for t, v in zip(ts, flt_dz)]
    svg.append(polyline(raw_pts, "#94a3b8", 1.2))
    svg.append(polyline(flt_pts, "#2563eb", 2.0))
    raw_step, filtered_step = still["median"]
    raw_rms, filtered_rms = still["rms"]
    svg.append(text(ax0 + 8, ay0 + 16, f"Median 3D step {raw_step:.3f} to {filtered_step:.3f} mm ({100*(1-filtered_step/raw_step):.1f}% lower)", size=11, weight="bold", fill="#1e40af"))
    svg.append(text(ax0 + 8, ay0 + 32, f"Full stationary interval RMS {raw_rms:.3f} to {filtered_rms:.3f} mm ({100*(1-filtered_rms/raw_rms):.1f}% lower)", size=11, fill="#374151"))

    # Panel B: Moving X + lens cover recovery
    bx0, bx1, by0, by1 = 540, 930, 80, 355
    svg.append(text((bx0 + bx1) / 2, 58, "(b) Moving Eye X & Lens-Cover Recovery (16 s slice)", size=12.5, weight="bold", anchor="middle"))
    xmin, xmax = -550.0, 550.0
    for tick in (-500, -250, 0, 250, 500):
        ty = by1 - ((tick - xmin) / (xmax - xmin)) * (by1 - by0)
        svg.append(line(bx0, ty, bx1, ty, "#e5e7eb"))
        svg.append(text(bx0 - 8, ty + 4, str(tick), size=10.5, fill="#4b5563", anchor="end"))
    for s_tick in (0, 4, 8, 12, 16):
        tx = bx0 + (s_tick / 16.0) * (bx1 - bx0)
        svg.append(line(tx, by0, tx, by1, "#f3f4f6"))
        svg.append(text(tx, by1 + 16, f"{s_tick}s", size=10.5, fill="#4b5563", anchor="middle"))
    svg.append(line(bx0, by1, bx1, by1, "#6b7280", 1.2))
    svg.append(line(bx0, by0, bx0, by1, "#6b7280", 1.2))
    svg.append(text(490, (by0 + by1) / 2, "Eye X (mm)", size=11.5, weight="bold", anchor="middle", rotate=-90))

    # Plot contiguous valid segments and shade loss gap
    seg_r, seg_f = [], []
    gap_start = None
    for r, tr_val in zip(mov_rows, t_rel):
        if tr_val < 12.0 or tr_val > 28.0:
            continue
        x_px = bx0 + ((tr_val - 12.0) / 16.0) * (bx1 - bx0)
        if r["valid"] == "1":
            if gap_start is not None:
                if x_px - gap_start > 4:
                    svg.append(rect(gap_start, by0, x_px - gap_start, by1 - by0, "#fecaca", opacity=0.45))
                gap_start = None
            yr = by1 - ((np.clip(float(r["eye_x_mm"]), xmin, xmax) - xmin) / (xmax - xmin)) * (by1 - by0)
            yf = by1 - ((np.clip(float(r["filtered_eye_x_mm"]), xmin, xmax) - xmin) / (xmax - xmin)) * (by1 - by0)
            seg_r.append((x_px, yr))
            seg_f.append((x_px, yf))
        else:
            if gap_start is None:
                gap_start = x_px
            if len(seg_r) > 1:
                svg.append(polyline(seg_r, "#94a3b8", 1.4))
                svg.append(polyline(seg_f, "#2563eb", 2.0))
            seg_r, seg_f = [], []
    if len(seg_r) > 1:
        svg.append(polyline(seg_r, "#94a3b8", 1.4))
        svg.append(polyline(seg_f, "#2563eb", 2.0))

    svg.append(text(bx0 + 8, by0 + 16, f"Median raw-to-filtered separation {moving['separation']:.2f} mm", size=11, weight="bold", fill="#1e40af"))
    svg.append(text(bx0 + 8, by0 + 32, "Shading indicates loss of tracking", size=11, fill="#991b1b"))

    # Bottom shared legend
    svg.append(line(320, 396, 350, 396, "#94a3b8", 2.0))
    svg.append(text(358, 400, "Raw Eye Pose", size=11.5, fill="#374151"))
    svg.append(line(480, 396, 510, 396, "#2563eb", 2.5))
    svg.append(text(518, 400, "One Euro Filtered Eye", size=11.5, fill="#374151"))

    svg.append("</svg>")
    (FIGURES / "m5_jitter_and_filtering.svg").write_text("\n".join(svg), encoding="utf-8")


def build_alignment_chart():
    rows = read_csv(METRICS / "comparison-20261227-204808.csv")
    profiles = ("camera_main.json", "camera_retry.json")
    by_prof = {p: {int(r["sample"]): r for r in rows if r["profile"] == p} for p in profiles}
    all_ids = sorted(set().union(*by_prof.values()))
    valid_samples = [s for s in all_ids if all(s in by_prof[p] and valid_fit(by_prof[p][s]) for p in profiles)]
    omitted = sorted(set(all_ids) - set(valid_samples))
    medians = [np.median(corner_errors([by_prof[p][s] for s in valid_samples])) for p in profiles]
    W, H = 960, 420
    title = f"Independent screen alignment in {len(valid_samples)} of {len(all_ids)} views"
    svg = svg_header(W, H, title)
    svg.append(text(W / 2, 28, title, size=17, weight="bold", anchor="middle"))
    note = f"Excluded sample {', '.join(map(str, omitted))} (failed pose). " if omitted else ""
    svg.append(text(W / 2, 47, note + f"Median across {4*len(valid_samples)} corners per profile — main {medians[0]:.2f} px, retry {medians[1]:.2f} px",
                    size=11, fill="#4b5563", anchor="middle"))

    # Panel A: Per-viewpoint mean corner error
    ax0, ax1, ay0, ay1 = 65, 585, 80, 340
    ymax = 7.5
    svg.append(text((ax0 + ax1) / 2, 66, "(a) Mean Corner Error per Viewpoint (px)", size=12.5, weight="bold", anchor="middle"))
    for tick in (0, 2, 4, 6):
        ty = ay1 - (tick / ymax) * (ay1 - ay0)
        svg.append(line(ax0, ty, ax1, ty, "#e5e7eb"))
        svg.append(text(ax0 - 8, ty + 4, str(tick), size=11, fill="#4b5563", anchor="end"))
    svg.append(line(ax0, ay1, ax1, ay1, "#6b7280", 1.2))
    svg.append(line(ax0, ay0, ax0, ay1, "#6b7280", 1.2))
    svg.append(text(20, (ay0 + ay1) / 2, "Mean Corner Error (px)", size=11.5, weight="bold", anchor="middle", rotate=-90))

    gw = (ax1 - ax0) / len(valid_samples)
    for i, s in enumerate(valid_samples):
        xc = ax0 + (i + 0.5) * gw
        m_val = float(by_prof["camera_main.json"][s]["mean_corner_px"])
        r_val = float(by_prof["camera_retry.json"][s]["mean_corner_px"])
        hm = (m_val / ymax) * (ay1 - ay0)
        hr = (r_val / ymax) * (ay1 - ay0)
        svg.append(rect(xc - 11, ay1 - hm, 10, hm, "#2563eb", rx=1.5))
        svg.append(rect(xc + 1, ay1 - hr, 10, hr, "#f97316", rx=1.5))
        svg.append(text(xc, ay1 + 16, str(s), size=10, fill="#374151", anchor="middle"))
    svg.append(text((ax0 + ax1) / 2, ay1 + 36, "Viewpoint Sample ID", size=11.5, weight="bold", anchor="middle"))

    # Panel B: Observed vs Predicted edge bow (camera_main, valid views)
    bx0, bx1, by0, by1 = 655, 925, 80, 340
    bmax = 10.0
    svg.append(text((bx0 + bx1) / 2, 66, "(b) Edge Bow: Predicted vs. Clicked (px)", size=12.5, weight="bold", anchor="middle"))
    for tick in (0, 2, 4, 6, 8, 10):
        tx = bx0 + (tick / bmax) * (bx1 - bx0)
        ty = by1 - (tick / bmax) * (by1 - by0)
        svg.append(line(bx0, ty, bx1, ty, "#e5e7eb"))
        svg.append(line(tx, by0, tx, by1, "#e5e7eb"))
        svg.append(text(tx, by1 + 16, str(tick), size=10.5, fill="#4b5563", anchor="middle"))
        svg.append(text(bx0 - 8, ty + 4, str(tick), size=10.5, fill="#4b5563", anchor="end"))
    svg.append(line(bx0, by1, bx1, by0, "#9ca3af", 1.2, "4,4"))
    svg.append(line(bx0, by1, bx1, by1, "#6b7280", 1.2))
    svg.append(line(bx0, by0, bx0, by1, "#6b7280", 1.2))
    svg.append(text((bx0 + bx1) / 2, by1 + 36, "Model Predicted Bow (px)", size=11.5, weight="bold", anchor="middle"))

    for s in valid_samples:
        r = by_prof["camera_main.json"][s]
        for edge in ("top", "right", "bottom", "left"):
            obs = abs(float(r[f"{edge}_observed_bow_px"]))
            pred = abs(float(r[f"{edge}_predicted_bow_px"]))
            px = bx0 + (min(pred, bmax) / bmax) * (bx1 - bx0)
            py = by1 - (min(obs, bmax) / bmax) * (by1 - by0)
            svg.append(circle(px, py, 3.2, "#2563eb", "#ffffff", 0.6))
    bow = [abs(float(v)) for r in by_prof["camera_main.json"].values()
           for k, v in r.items() if k.endswith("_observed_bow_px") and v]
    svg.append(text(bx0 + 8, by0 + 16, f"All {len(bow)} clicks, median {np.median(bow):.2f} px", size=11, weight="bold", fill="#1e40af"))
    svg.append(text(bx0 + 8, by0 + 32, f"Max {max(bow):.2f} px. Plot uses valid poses only.", size=10.5, fill="#374151"))
    svg.append(text(bx0 - 36, (by0+by1)/2, "Observed bow (px)", anchor="middle", rotate=-90, size=11))

    svg.append(rect(240, 390, 12, 12, "#2563eb", rx=2))
    svg.append(text(258, 400, "camera_main.json (Active)", size=11.5, fill="#374151"))
    svg.append(rect(450, 390, 12, 12, "#f97316", rx=2))
    svg.append(text(468, 400, "camera_retry.json", size=11.5, fill="#374151"))

    svg.append("</svg>")
    (FIGURES / "m5_alignment_errors.svg").write_text("\n".join(svg), encoding="utf-8")


def main():
    FIGURES.mkdir(parents=True, exist_ok=True)
    build_latency_chart()
    build_fps_and_stages_chart()
    build_jitter_and_filtering_chart()
    build_alignment_chart()
    print(f"Generated 4 M5 SVG figures in {FIGURES}")


if __name__ == "__main__":
    main()
