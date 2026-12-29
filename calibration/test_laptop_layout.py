import json
from pathlib import Path
import tempfile
import unittest
import cv2
import numpy as np

from generate_laptop_layout import (
    DEFAULT_HEIGHT_MM,
    DEFAULT_HEIGHT_PX,
    DEFAULT_MARKER_PX,
    DEFAULT_WIDTH_MM,
    DEFAULT_WIDTH_PX,
    compute_layout_geometry,
    px_to_window_mm,
    render_digital_layout_png,
    verify_digital_layout,
    write_fullscreen_window_profile_json,
    write_window_profile_json,
)


class LaptopLayoutTests(unittest.TestCase):
    def test_viewer_cycles_and_keeps_tone(self):
        from show_laptop_markers import next_view
        state = ("green-aruco", 60)
        for expected in ("markerless", "white", "green-fullscreen", "green-aruco"):
            state = next_view(*state, 32)
            self.assertEqual(state, (expected, 60))
        self.assertEqual(next_view(*state, 0x270000), ("green-aruco", 80))
        self.assertEqual(next_view(*state, 0x250000), ("green-aruco", 40))
        self.assertEqual(next_view("green-aruco", 80, 0x260000)[1], 40)
        self.assertEqual(next_view("green-aruco", 40, 0x280000)[1], 80)
        self.assertEqual(next_view("white", 40, 0x270000), ("white", 40))
        self.assertEqual(next_view("white", 60, 32, True), ("green-inset", 60))

    def test_fresh_viewer_and_tone_recovery(self):
        import show_laptop_markers as viewer
        from unittest.mock import patch
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "output" / "layout.png"
            with patch.object(viewer, "DEFAULT_IMAGE", path):
                image = viewer.load_image(path)
            self.assertTrue(path.exists())
            self.assertEqual(viewer.render_view("white", 60, image).shape, (1080, 1920, 3))
            self.assertTrue(np.all(viewer.render_view("markerless", 60, image) == [0, 255, 0]))
            self.assertTrue(np.array_equal(viewer.render_view("green-fullscreen", 60, image),
                                           viewer.green_fullscreen(image)))
            tone = Path(tmp) / "tone.txt"
            self.assertEqual(viewer.saved_tone(tone), 60)
            tone.write_text("80")
            self.assertEqual(viewer.saved_tone(tone), 80)
            tone.write_text("bad")
            self.assertEqual(viewer.saved_tone(tone), 60)

    def test_viewer_loop_persists_arrow_choice_and_returns_to_green(self):
        import show_laptop_markers as viewer
        from unittest.mock import patch
        with tempfile.TemporaryDirectory() as tmp:
            path = Path(tmp) / "chosen.txt"
            with (patch.object(viewer, "TONE_FILE", path),
                  patch.object(viewer, "DEFAULT_IMAGE", Path(tmp) / "layout.png"),
                  patch.object(viewer, "enable_windows_dpi_awareness"),
                  patch("sys.argv", ["viewer", "--green-aruco"]),
                  patch("builtins.print"),
                  patch.object(cv2, "namedWindow"),
                  patch.object(cv2, "setWindowProperty"),
                  patch.object(cv2, "getWindowProperty", return_value=1),
                  patch.object(cv2, "imshow") as show,
                  patch.object(cv2, "destroyAllWindows") as close,
                  patch.object(cv2, "waitKeyEx", side_effect=[0x270000, 32, 32, 32, 32, 27])):
                viewer.main()
            self.assertEqual(show.call_count, 6)
            self.assertEqual(viewer.saved_tone(path), 80)
            self.assertTrue(np.array_equal(show.call_args_list[1].args[1], show.call_args.args[1]))
            close.assert_called_once()

    def test_green_window_preserves_markers(self):
        from show_laptop_markers import green_aperture
        geometry = compute_layout_geometry()
        with tempfile.TemporaryDirectory() as folder:
            mono = render_digital_layout_png(geometry, Path(folder) / "markers.png")
        original = cv2.cvtColor(mono, cv2.COLOR_GRAY2BGR)
        green = green_aperture(original)
        expected = original.copy()
        x0, y0, x1, y1 = geometry["window_rect_px"]
        expected[y0:y1, x0:x1] = (0, 255, 0)
        np.testing.assert_array_equal(green, expected)
        self.assertEqual(len(verify_digital_layout(cv2.cvtColor(green, cv2.COLOR_BGR2GRAY), geometry)), 8)
        with self.assertRaises(ValueError):
            green_aperture(original[1:])

    def test_pixel_to_window_mm_center_and_edges(self):
        cx, cy = px_to_window_mm(960.0, 540.0, 1920, 1080, 346.0, 195.0)
        self.assertAlmostEqual(cx, 0.0, places=6)
        self.assertAlmostEqual(cy, 0.0, places=6)

        tlx, tly = px_to_window_mm(0.0, 0.0, 1920, 1080, 346.0, 195.0)
        self.assertAlmostEqual(tlx, -173.0, places=6)
        self.assertAlmostEqual(tly, 97.5, places=6)

        brx, bry = px_to_window_mm(1920.0, 1080.0, 1920, 1080, 346.0, 195.0)
        self.assertAlmostEqual(brx, 173.0, places=6)
        self.assertAlmostEqual(bry, -97.5, places=6)

    def test_geometry_is_pixel_aligned_and_coplanar(self):
        geom = compute_layout_geometry(
            display_width_px=DEFAULT_WIDTH_PX,
            display_height_px=DEFAULT_HEIGHT_PX,
            display_width_mm=DEFAULT_WIDTH_MM,
            display_height_mm=DEFAULT_HEIGHT_MM,
            marker_px=DEFAULT_MARKER_PX,
        )
        self.assertEqual(geom["window_width_px"], 1580)
        self.assertEqual(geom["window_height_px"], 740)
        self.assertAlmostEqual(geom["window_width_mm"], 284.7292, places=3)
        self.assertAlmostEqual(geom["window_height_mm"], 133.6111, places=3)
        self.assertEqual(len(geom["markers"]), 8)
        for idx, marker in enumerate(geom["markers"]):
            self.assertEqual(marker["id"], idx)
            self.assertEqual(marker["center_W_mm"][2], 0.0)

    def test_rendered_png_has_binary_markers_and_detects_all_eight_ids(self):
        geom = compute_layout_geometry()
        with tempfile.TemporaryDirectory() as tmp:
            tmp_dir = Path(tmp)
            png_path = tmp_dir / "layout.png"
            json_path = tmp_dir / "window.json"

            image = render_digital_layout_png(geom, png_path)
            self.assertEqual(image.shape, (1080, 1920))
            self.assertTrue(png_path.exists())

            # Every pixel inside each marker box must be strictly binary (0 or 255).
            for m in geom["markers"]:
                mx0, my0 = m["top_left_px"]
                patch = image[my0:my0 + DEFAULT_MARKER_PX, mx0:mx0 + DEFAULT_MARKER_PX]
                unique_vals = set(np.unique(patch).tolist())
                self.assertEqual(unique_vals, {0, 255})

            errors = verify_digital_layout(image, geom)
            self.assertEqual(len(errors), 8)
            for _, err in errors:
                self.assertLessEqual(err, 0.75)

            payload = write_window_profile_json(geom, json_path)
            loaded = json.loads(json_path.read_text(encoding="utf-8"))
            self.assertEqual(loaded["monitor_name"], payload["monitor_name"])
            self.assertEqual(loaded["tracker"]["dictionary"], "DICT_4X4_50")

    def test_fullscreen_profile_and_green_fullscreen(self):
        from show_laptop_markers import green_fullscreen

        geom = compute_layout_geometry()
        with tempfile.TemporaryDirectory() as tmp:
            tmp_dir = Path(tmp)
            png_path = tmp_dir / "layout.png"
            fs_json_path = tmp_dir / "window_laptop_fullscreen.json"
            inset_json_path = tmp_dir / "window_laptop_digital.json"

            mono = render_digital_layout_png(geom, png_path)
            fs_payload = write_fullscreen_window_profile_json(geom, fs_json_path)
            inset_payload = write_window_profile_json(geom, inset_json_path)

            self.assertEqual(fs_payload["monitor_name"], "laptop_boe0cfd_fullscreen")
            self.assertAlmostEqual(fs_payload["screen_width_mm"], 346.0, places=4)
            self.assertAlmostEqual(fs_payload["screen_height_mm"], 195.0, places=4)
            self.assertEqual(fs_payload["screen_corners_W_mm"]["top_left"], [-173.0, 97.5, 0.0])
            self.assertEqual(fs_payload["screen_corners_W_mm"]["top_right"], [173.0, 97.5, 0.0])
            self.assertEqual(fs_payload["screen_corners_W_mm"]["bottom_right"], [173.0, -97.5, 0.0])
            self.assertEqual(fs_payload["screen_corners_W_mm"]["bottom_left"], [-173.0, -97.5, 0.0])
            self.assertEqual(fs_payload["display_hardware"]["virtual_window_rect_px"], [0, 0, 1920, 1080])
            self.assertGreater(fs_payload["tracker"]["marker_mask_padding_mm"], 0.0)
            self.assertEqual(fs_payload["tracker"]["markers"], inset_payload["tracker"]["markers"])

            # Every marker lies strictly inside the 346 x 195 mm aperture.
            for m in fs_payload["tracker"]["markers"]:
                cx, cy, cz = m["center_W_mm"]
                self.assertEqual(cz, 0.0)
                self.assertLess(abs(cx) + m["size_mm"] * 0.5, 173.0)
                self.assertLess(abs(cy) + m["size_mm"] * 0.5, 97.5)

            bgr = cv2.cvtColor(mono, cv2.COLOR_GRAY2BGR)
            green_fs = green_fullscreen(bgr, config_path=fs_json_path)
            # Center of the display must be pure green.
            np.testing.assert_array_equal(green_fs[540, 960], np.array([0, 255, 0], dtype=np.uint8))
            # All 8 markers + 20 px quiet zones must still be detected accurately.
            errors = verify_digital_layout(cv2.cvtColor(green_fs, cv2.COLOR_BGR2GRAY), geom)
            self.assertEqual(len(errors), 8)
            for _, err in errors:
                self.assertLessEqual(err, 0.75)

    def test_green_aruco_candidates_detect_all_eight_under_degradations(self):
        from show_laptop_markers import green_aruco

        geom = compute_layout_geometry()
        with tempfile.TemporaryDirectory() as tmp:
            mono = render_digital_layout_png(geom, Path(tmp) / "layout.png")
            bgr = cv2.cvtColor(mono, cv2.COLOR_GRAY2BGR)

        detector = cv2.aruco.ArucoDetector(
            cv2.aruco.getPredefinedDictionary(cv2.aruco.DICT_4X4_50)
        )
        expected_ids = set(range(8))

        def detected_ids(img_bgr):
            gray = cv2.cvtColor(img_bgr, cv2.COLOR_BGR2GRAY)
            _, ids, _ = detector.detectMarkers(gray)
            return set() if ids is None else set(int(i) for i in ids.flatten())

        # Perspective warp (~25 deg oblique view) keeping all 8 markers inside 1920x1080.
        src = np.float32([[0, 0], [1920, 0], [1920, 1080], [0, 1080]])
        dst = np.float32([[220, 110], [1740, 190], [1810, 950], [160, 890]])
        h_mat = cv2.getPerspectiveTransform(src, dst)

        for dark_green in (40, 60, 80):
            img = green_aruco(bgr, dark_green=dark_green)
            # Center & quiet zones are pure RGB(0, 255, 0) (BGR [0, 255, 0]).
            np.testing.assert_array_equal(img[540, 960], np.array([0, 255, 0], dtype=np.uint8))
            np.testing.assert_array_equal(img[15, 15], np.array([0, 255, 0], dtype=np.uint8))
            # Only pure green channel values {dark_green, 255} and zero R/B.
            self.assertEqual(int(img[:, :, 0].max()), 0)
            self.assertEqual(int(img[:, :, 2].max()), 0)
            self.assertEqual(set(np.unique(img[:, :, 1]).tolist()), {dark_green, 255})

            # 1. Clean 1920x1080 detection + subpixel corner accuracy.
            errors = verify_digital_layout(cv2.cvtColor(img, cv2.COLOR_BGR2GRAY), geom)
            self.assertEqual(len(errors), 8, f"clean failed for dark_green={dark_green}")
            for _, err in errors:
                self.assertLessEqual(err, 0.75)

            # 2. Half-resolution downsampling (960x540, matching WindowPoseTracker.Detect).
            half = cv2.resize(img, (960, 540), interpolation=cv2.INTER_AREA)
            self.assertEqual(detected_ids(half), expected_ids, f"half-res failed for {dark_green}")

            # 3. Perspective transformation.
            warped = cv2.warpPerspective(img, h_mat, (1920, 1080), borderValue=(25, 25, 28))
            self.assertEqual(detected_ids(warped), expected_ids, f"perspective failed for {dark_green}")

            # 4. Moderate Gaussian blur.
            blurred = cv2.GaussianBlur(img, (5, 5), 1.2)
            self.assertEqual(detected_ids(blurred), expected_ids, f"blur failed for {dark_green}")

            # 5. Brightness variations (darker & brighter).
            darker = np.clip(img.astype(np.float32) * 0.65, 0, 255).astype(np.uint8)
            brighter = np.clip(img.astype(np.float32) * 1.15, 0, 255).astype(np.uint8)
            self.assertEqual(detected_ids(darker), expected_ids, f"darker failed for {dark_green}")
            self.assertEqual(detected_ids(brighter), expected_ids, f"brighter failed for {dark_green}")

            # 6. Simulated LCD black-level lift + camera white-balance/color shift.
            shifted = img.astype(np.float32)
            shifted[:, :, 0] = np.clip(shifted[:, :, 0] * 1.05 + 18.0, 0, 255)
            shifted[:, :, 1] = np.clip(shifted[:, :, 1] * 0.90 + 12.0, 0, 255)
            shifted[:, :, 2] = np.clip(shifted[:, :, 2] * 1.10 + 18.0, 0, 255)
            self.assertEqual(detected_ids(shifted.astype(np.uint8)), expected_ids, f"color shift failed for {dark_green}")


if __name__ == "__main__":
    unittest.main()
