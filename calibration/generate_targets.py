"""Generate exact-scale printable calibration and tracking targets (300 DPI).

Outputs (inside calibration/output/):
  1. charuco_a4_300dpi.png     - 7x10 ChArUco board (25 mm squares, 18.75 mm markers) on A4.
  2. aruco_bezel_a4_300dpi.png - 8 ArUco markers (IDs 0..7, 30 mm each + white quiet zone) on A4.
  3. print_targets.html       - browser print layout with both sheets at A4 dimensions.

IMPORTANT: Print at 100% / "Actual Size" (disable "Fit to Page"), then verify the
printed square and marker widths with a ruler in millimetres!
"""

from pathlib import Path
import cv2
import numpy as np

DPI = 300
MM_PER_INCH = 25.4
A4_WIDTH_MM = 210.0
A4_HEIGHT_MM = 297.0


def mm_to_px(mm: float, dpi: int = DPI) -> int:
    return int(round(mm * dpi / MM_PER_INCH))


def get_aruco_dict():
    return cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)


def generate_charuco_a4(out_path: Path, squares_x: int = 7, squares_y: int = 10,
                        square_mm: float = 25.0, marker_mm: float = 18.75) -> None:
    aruco_dict = get_aruco_dict()
    board = cv2.aruco.CharucoBoard(
        (squares_x, squares_y), square_mm, marker_mm, aruco_dict
    )

    board_w_px = mm_to_px(squares_x * square_mm)
    board_h_px = mm_to_px(squares_y * square_mm)
    board_img = board.generateImage((board_w_px, board_h_px), marginSize=0, borderBits=1)

    page_w = mm_to_px(A4_WIDTH_MM)
    page_h = mm_to_px(A4_HEIGHT_MM)
    page = np.full((page_h, page_w), 255, dtype=np.uint8)

    x0 = (page_w - board_w_px) // 2
    y0 = (page_h - board_h_px) // 2
    page[y0:y0 + board_h_px, x0:x0 + board_w_px] = board_img

    label = (
        f"CSE462 ChArUco {squares_x}x{squares_y} | DICT_4X4_50 | "
        f"Square={square_mm:.1f}mm Marker={marker_mm:.2f}mm | Print at 100% (300 DPI)"
    )
    cv2.putText(page, label, (mm_to_px(12), page_h - mm_to_px(8)),
                cv2.FONT_HERSHEY_SIMPLEX, 1.0, 0, 2, cv2.LINE_AA)

    cv2.imwrite(str(out_path), page)
    print(f"Saved ChArUco A4 sheet: {out_path}")


def generate_bezel_markers_a4(out_path: Path, marker_ids=range(8),
                              marker_mm: float = 30.0, quiet_mm: float = 6.0) -> None:
    aruco_dict = get_aruco_dict()
    page_w = mm_to_px(A4_WIDTH_MM)
    page_h = mm_to_px(A4_HEIGHT_MM)
    page = np.full((page_h, page_w), 255, dtype=np.uint8)

    marker_px = mm_to_px(marker_mm)
    quiet_px = mm_to_px(quiet_mm)
    cell_px = marker_px + 2 * quiet_px
    gap_px = mm_to_px(12.0)

    cols = 3
    start_x = mm_to_px(18.0)
    start_y = mm_to_px(25.0)

    title = (
        f"CSE462 Bezel ArUco Markers (DICT_4X4_50) | Black square = {marker_mm:.1f} mm | "
        "Keep white quiet border around each marker! Print at 100% (300 DPI)"
    )
    cv2.putText(page, title, (mm_to_px(12), mm_to_px(14)),
                cv2.FONT_HERSHEY_SIMPLEX, 0.9, 0, 2, cv2.LINE_AA)

    for idx, marker_id in enumerate(marker_ids):
        row = idx // cols
        col = idx % cols
        cx0 = start_x + col * (cell_px + gap_px)
        cy0 = start_y + row * (cell_px + gap_px + mm_to_px(10.0))

        # Subtle dashed/light-gray cut guide around the quiet zone
        cv2.rectangle(page, (cx0, cy0), (cx0 + cell_px, cy0 + cell_px), 180, 2)

        marker_img = cv2.aruco.generateImageMarker(aruco_dict, int(marker_id), marker_px, borderBits=1)
        mx0 = cx0 + quiet_px
        my0 = cy0 + quiet_px
        page[my0:my0 + marker_px, mx0:mx0 + marker_px] = marker_img

        # Label below cut box (outside quiet zone so it never interferes with detection)
        cv2.putText(page, f"ID {marker_id} ({marker_mm:.0f}mm) ^ UP",
                    (cx0, cy0 + cell_px + mm_to_px(6.5)),
                    cv2.FONT_HERSHEY_SIMPLEX, 0.9, 0, 2, cv2.LINE_AA)

    # 100 mm ruler verification bar at bottom
    bar_x0 = mm_to_px(20.0)
    bar_y = page_h - mm_to_px(20.0)
    bar_w = mm_to_px(100.0)
    cv2.line(page, (bar_x0, bar_y), (bar_x0 + bar_w, bar_y), 0, 4)
    cv2.line(page, (bar_x0, bar_y - 25), (bar_x0, bar_y + 25), 0, 4)
    cv2.line(page, (bar_x0 + bar_w, bar_y - 25), (bar_x0 + bar_w, bar_y + 25), 0, 4)
    cv2.putText(page, "Scale check: exact 100.0 mm",
                (bar_x0 + bar_w + mm_to_px(6.0), bar_y + 10),
                cv2.FONT_HERSHEY_SIMPLEX, 1.0, 0, 2, cv2.LINE_AA)

    cv2.imwrite(str(out_path), page)
    print(f"Saved ArUco bezel marker A4 sheet: {out_path}")


def main() -> None:
    out_dir = Path(__file__).resolve().parent / "output"
    out_dir.mkdir(parents=True, exist_ok=True)
    generate_charuco_a4(out_dir / "charuco_a4_300dpi.png")
    generate_bezel_markers_a4(out_dir / "aruco_bezel_a4_300dpi.png")
    print_layout = out_dir / "print_targets.html"
    print_layout.write_text("""<!doctype html>
<html lang="en">
<meta charset="utf-8">
<title>CSE 462 calibration and bezel targets</title>
<style>
  @page { size: A4 portrait; margin: 0; }
  body { margin: 0; }
  img { display: block; width: 210mm; height: 297mm; }
  img + img { break-before: page; }
</style>
<img src="charuco_a4_300dpi.png" alt="ChArUco camera calibration board">
<img src="aruco_bezel_a4_300dpi.png" alt="Eight ArUco bezel markers and a 100 mm scale bar">
</html>
""", encoding="utf-8")
    print(f"Open {print_layout}. Print on A4 at 100%, turn off headers and footers, "
          "and verify the 100 mm bar with a ruler.")


if __name__ == "__main__":
    main()
