"""Generate report/figures/m7_final_performance.svg from metrics/m7/results.csv."""
import csv
import html
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
RESULTS_CSV = Path(__file__).resolve().parent / "results.csv"
OUT_SVG = ROOT / "report" / "figures" / "m7_final_performance.svg"
FONT = "Segoe UI, Arial, sans-serif"


def read_results():
    with RESULTS_CSV.open(encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f))


def text(x, y, s, size=11, fill="#1f2937", anchor="start", weight="normal"):
    return (
        f'<text x="{x:.1f}" y="{y:.1f}" font-size="{size}" font-weight="{weight}" '
        f'fill="{fill}" text-anchor="{anchor}">{html.escape(str(s))}</text>'
    )


def rect(x, y, w, h, fill, stroke="none", sw=1, rx=2, opacity=1.0):
    op = f' fill-opacity="{opacity:.2f}"' if opacity < 1.0 else ""
    return (
        f'<rect x="{x:.1f}" y="{y:.1f}" width="{w:.1f}" height="{max(0.5, h):.1f}" '
        f'fill="{fill}" stroke="{stroke}" stroke-width="{sw}" rx="{rx}"{op}/>'
    )


def line(x1, y1, x2, y2, stroke="#cbd5e1", sw=1, dash=""):
    da = f' stroke-dasharray="{dash}"' if dash else ""
    return f'<line x1="{x1:.1f}" y1="{y1:.1f}" x2="{x2:.1f}" y2="{y2:.1f}" stroke="{stroke}" stroke-width="{sw}"{da}/>'


def main():
    rows = read_results()
    assert len(rows) == 9

    W, H = 960, 365
    max_fps = 55.0

    svg = [
        f'<svg xmlns="http://www.w3.org/2000/svg" width="{W}" height="{H}" viewBox="0 0 {W} {H}" '
        f'style="background:#ffffff;font-family:{FONT};">',
        "<title>Final Standalone Per-World Performance (Green ArUco, 1920x1080)</title>",
        '<rect width="100%" height="100%" fill="#ffffff"/>',
        text(
            W / 2,
            24,
            "Final Standalone Per-World Valid Changed-Content FPS (Green ArUco, 1920x1080)",
            size=15.5,
            weight="bold",
            fill="#0f172a",
            anchor="middle",
        ),
        text(
            W / 2,
            42,
            "Bars show post-warmup valid changed FPS (fallback time retained). Whiskers show complete 5 s window min-max range.",
            size=10.8,
            fill="#475569",
            anchor="middle",
        ),
    ]

    # Panel A: Baseline Runs 1-6 (Stationary vs Moving across 3 worlds)
    ax0, ax1, ay0, ay1 = 68, 560, 78, 295
    svg.append(rect(16, 54, 560, 296, "#f8fafc", "#cbd5e1", 1, rx=6))
    svg.append(text((ax0 + ax1) / 2, 72, "(a) Primary Baseline Evaluation (Runs 1-6: FG/Key OFF)", size=12, weight="bold", fill="#1e3a5f", anchor="middle"))

    for tick in range(0, 56, 10):
        ty = ay1 - (tick / max_fps) * (ay1 - ay0)
        svg.append(line(ax0, ty, ax1, ty, "#e2e8f0", 1))
        svg.append(text(ax0 - 8, ty + 4, str(tick), size=10.5, fill="#475569", anchor="end"))
    svg.append(text(30, (ay0 + ay1) / 2, "FPS", size=11, weight="bold", fill="#334155", anchor="middle"))

    y30_a = ay1 - (30.0 / max_fps) * (ay1 - ay0)
    svg.append(line(ax0, y30_a, ax1, y30_a, "#dc2626", 1.8, "6,4"))
    svg.append(rect(362, y30_a - 14, 68, 13, "#f8fafc", rx=2))
    svg.append(text(396, y30_a - 4, "30 FPS target", size=9.5, weight="bold", fill="#dc2626", anchor="middle"))
    svg.append(line(ax0, ay1, ax1, ay1, "#64748b", 1.2))
    svg.append(line(ax0, ay0, ax0, ay1, "#64748b", 1.2))

    worlds = [
        ("Calibration Tunnel", rows[0], rows[1]),
        ("Clock Tower", rows[2], rows[3]),
        ("Istanbul", rows[4], rows[5]),
    ]
    grp_w = (ax1 - ax0) / len(worlds)
    for g, (wname, r_still, r_mov) in enumerate(worlds):
        gx = ax0 + (g + 0.5) * grp_w
        for idx, (r, col) in enumerate([(r_still, "#2563eb"), (r_mov, "#0d9488")]):
            val = float(r["valid_fps"])
            wmin = float(r["min5"])
            wmax = float(r["max5"])
            bx = gx - 42 + idx * 46
            bh = (val / max_fps) * (ay1 - ay0)
            svg.append(rect(bx, ay1 - bh, 38, bh, col, rx=2, opacity=0.90))
            xc = bx + 19
            y_lo = ay1 - (wmin / max_fps) * (ay1 - ay0)
            y_hi = ay1 - (wmax / max_fps) * (ay1 - ay0)
            svg.append(line(xc, y_lo, xc, y_hi, "#0f172a", 1.4))
            svg.append(line(xc - 5, y_lo, xc + 5, y_lo, "#0f172a", 1.4))
            svg.append(line(xc - 5, y_hi, xc + 5, y_hi, "#0f172a", 1.4))
            svg.append(text(xc, y_hi - 6, f"{val:.2f}", size=10.2, weight="bold", fill="#0f172a", anchor="middle"))
        svg.append(text(gx, ay1 + 17, wname, size=11, weight="bold", fill="#1e293b", anchor="middle"))

    # Legend & summary note for Panel A
    svg.append(rect(92, 323, 12, 12, "#2563eb", rx=2))
    svg.append(text(109, 333, "Stationary (100% valid)", size=10.2, fill="#334155"))
    svg.append(rect(238, 323, 12, 12, "#0d9488", rx=2))
    svg.append(text(255, 333, "Moving (92.3-97.8% valid)", size=10.2, fill="#334155"))
    svg.append(text(404, 333, "88/89 windows >= 30 FPS", size=10.2, weight="bold", fill="#1e3a5f"))

    # Panel B: Supplementary G+K (Runs 7-8) and Stress/Recovery (Run 9)
    bx0, bx1, by0, by1 = 626, 928, 78, 295
    svg.append(rect(588, 54, 356, 296, "#f8fafc", "#cbd5e1", 1, rx=6))
    svg.append(text((bx0 + bx1) / 2, 72, "(b) Supplementary G+K & Stress (Runs 7-9)", size=12, weight="bold", fill="#1e3a5f", anchor="middle"))

    for tick in range(0, 56, 10):
        ty = by1 - (tick / max_fps) * (by1 - by0)
        svg.append(line(bx0, ty, bx1, ty, "#e2e8f0", 1))
        svg.append(text(bx0 - 8, ty + 4, str(tick), size=10.5, fill="#475569", anchor="end"))
    y30_b = by1 - (30.0 / max_fps) * (by1 - by0)
    svg.append(line(bx0, y30_b, bx1, y30_b, "#dc2626", 1.8, "6,4"))
    svg.append(line(bx0, by1, bx1, by1, "#64748b", 1.2))
    svg.append(line(bx0, by0, bx0, by1, "#64748b", 1.2))

    supp = [
        ("Tunnel G+K", rows[6], "#d97706"),
        ("Istanbul G+K", rows[7], "#d97706"),
        ("Stress/Recov.", rows[8], "#64748b"),
    ]
    bw = (bx1 - bx0) / len(supp)
    for i, (lbl, r, col) in enumerate(supp):
        xc = bx0 + (i + 0.5) * bw
        val = float(r["valid_fps"])
        wmin = float(r["min5"])
        wmax = float(r["max5"])
        bh = (val / max_fps) * (by1 - by0)
        svg.append(rect(xc - 22, by1 - bh, 44, bh, col, rx=2, opacity=0.90))
        y_lo = by1 - (wmin / max_fps) * (by1 - by0)
        y_hi = by1 - (wmax / max_fps) * (by1 - by0)
        svg.append(line(xc, y_lo, xc, y_hi, "#0f172a", 1.4))
        svg.append(line(xc - 5, y_lo, xc + 5, y_lo, "#0f172a", 1.4))
        svg.append(line(xc - 5, y_hi, xc + 5, y_hi, "#0f172a", 1.4))
        svg.append(text(xc, y_hi - 6, f"{val:.2f}", size=10.2, weight="bold", fill="#0f172a", anchor="middle"))
        svg.append(text(xc, by1 + 17, lbl, size=10.5, weight="bold", fill="#1e293b", anchor="middle"))

    svg.append(text((bx0 + bx1) / 2, 333, "Distinct motions/occlusions (not causal comparison)", size=10, fill="#475569", anchor="middle"))

    svg.append("</svg>")
    OUT_SVG.parent.mkdir(parents=True, exist_ok=True)
    OUT_SVG.write_text("\n".join(svg), encoding="utf-8")
    print(f"Generated {OUT_SVG}")


if __name__ == "__main__":
    main()
