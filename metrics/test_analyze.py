import io
import unittest
from contextlib import redirect_stdout

from analyze import composite_health, alignment, jitter, latency, timing, paired_motion, matched_frames, post_warmup
import numpy as np


class MeasurementTests(unittest.TestCase):
    def test_composite_health_keeps_fallback_time_and_reports_recovery(self):
        rows = [dict(frame_id=i, pose_valid=str(int(i != 7)), composited=str(int(i != 7)),
                     result="INSUFFICIENT_EDGES" if i == 7 else "VALID", corner_test="0",
                     top_inliers="0" if i == 7 else "12") for i in range(12)]
        changed = np.ones(11, dtype=bool)
        changed[8] = False
        out = io.StringIO()
        with redirect_stdout(out):
            composite_health(rows, np.arange(12, dtype=float), changed)
        self.assertIn("valid changed FPS=0.83", out.getvalue())
        self.assertIn("recovered at 8", out.getvalue())
        self.assertIn("'top': 1", out.getvalue())

    def test_motion_skips_invalid_frames_and_reset_gaps(self):
        rows = [dict(frame_id=i, elapsed_s=t, valid=valid, mode="composite",
                     eye_x_mm=x, eye_y_mm=0, eye_z_mm=1000,
                     filtered_eye_x_mm=x, filtered_eye_y_mm=0, filtered_eye_z_mm=1000)
                for i, t, valid, x in [(1, 0, "1", 0), (2, .03, "1", 1), (3, .05, "0", 2),
                                       (4, .08, "1", 100), (5, .6, "1", 500), (6, .63, "1", 501)]]
        m = paired_motion(rows)
        self.assertEqual(m["pairs"], 2)
        np.testing.assert_allclose(m["p95"], [1, 1])
        np.testing.assert_allclose(m["resets"], [0])

    def test_composite_window_uses_matched_capture_times_only(self):
        tracking = [dict(frame_id=str(i), elapsed_s=i, valid="1") for i in range(25)]
        composite = [dict(frame_id=str(i), elapsed_s=i-7, pose_valid="1", composited="1")
                     for i in range(7, 19)]
        matched = matched_frames(tracking, composite)
        times = np.array([r["capture_elapsed_s"] for r in matched])
        duration, _, events, windows = post_warmup(times, np.ones(len(times)-1, dtype=bool))
        self.assertEqual(duration, 6)
        self.assertEqual(windows, [1.0])
        self.assertEqual(list(events), list(range(12, 19)))

    def setUp(self):
        self.tracking = [
            dict(frame_id="1", valid="0", mode="camera", result="CAMERA_BASELINE"),
            dict(frame_id="2", valid="1", mode="composite", result="VALID", pose_ms="1.5"),
            dict(frame_id="3", valid="0", mode="composite", result="INSUFFICIENT_MARKERS"),
        ]
        self.composite = [
            dict(frame_id=r["frame_id"], elapsed_s=str(i * 0.04), mode=r["mode"],
                 pose_valid=r["valid"], composited=r["valid"], corner_test="0",
                 update_to_submit_ms=str(ms))
            for i, (r, ms) in enumerate(zip(self.tracking, [3, 21, 4]))
        ]

    def test_separates_baseline_and_fallback_from_rendered_frames(self):
        with redirect_stdout(io.StringIO()) as out:
            timing(self.tracking, self.composite)
        camera, live = out.getvalue().split("composite frames")
        self.assertIn("CAMERA_BASELINE", camera)
        self.assertNotIn("CAMERA_BASELINE", live)
        self.assertIn("INSUFFICIENT_MARKERS", live)
        self.assertIn("update_to_submit_ms n=1 mean=21.00", live)
        self.assertIn("Processed FPS=25.00", live)

    def test_invalid_pose_cannot_be_composited(self):
        self.composite[-1]["composited"] = "1"
        with self.assertRaisesRegex(ValueError, "Invalid pose"):
            timing(self.tracking, self.composite)

    def test_capture_rate_uses_tracking_clock_and_counts_repeated_content(self):
        tracking = [
            dict(frame_id=str(i), elapsed_s=str(i * 0.05), valid="0", mode="camera",
                 result="CAMERA_BASELINE", capture_width="1920", capture_height="1080",
                 frame_signature=signature)
            for i, signature in enumerate(("a", "a", "b"))
        ]
        composite = [
            dict(frame_id=row["frame_id"], elapsed_s=str(i * 0.04), mode="camera",
                 pose_valid="0", composited="0", corner_test="0")
            for i, row in enumerate(tracking)
        ]
        with redirect_stdout(io.StringIO()) as out:
            timing(tracking, composite)
        self.assertIn("Processed FPS=25.00", out.getvalue())
        self.assertIn("Capture updates FPS=20.00, changed-content FPS=10.00, repeated updates=1", out.getvalue())

    def test_composite_capture_rate_and_warmup_windows(self):
        tracking = [
            dict(frame_id=str(i + 1), elapsed_s=f"{i * 0.5:.2f}", valid="1", mode="composite",
                 result="VALID", capture_width="1920", capture_height="1080",
                 frame_signature=f"sig{i // 2 if i < 10 else i}")
            for i in range(32)
        ]
        composite = [
            dict(frame_id=r["frame_id"], elapsed_s=r["elapsed_s"], mode="composite",
                 pose_valid="1", composited="1", corner_test="0")
            for r in tracking
        ]
        with redirect_stdout(io.StringIO()) as out:
            timing(tracking, composite)
        text = out.getvalue()
        self.assertIn("Capture updates FPS=2.00, changed-content FPS=", text)
        self.assertIn("Post-warmup (>5s,", text)
        self.assertIn("Complete 5s windows after warmup: 2", text)

    def test_jitter_excludes_baseline_and_computes_raw_and_filtered(self):
        rows = [
            dict(elapsed_s="0.0", valid="0", mode="camera", result="CAMERA_BASELINE",
                 eye_x_mm="999", eye_y_mm="999", eye_z_mm="999"),
            dict(elapsed_s="1.0", valid="1", mode="composite", result="VALID",
                 eye_x_mm="100", eye_y_mm="0", eye_z_mm="1000",
                 filtered_eye_x_mm="100", filtered_eye_y_mm="0", filtered_eye_z_mm="1000"),
            dict(elapsed_s="6.0", valid="1", mode="composite", result="VALID",
                 eye_x_mm="1", eye_y_mm="0", eye_z_mm="1000",
                 filtered_eye_x_mm="0.5", filtered_eye_y_mm="0", filtered_eye_z_mm="1000"),
            dict(elapsed_s="7.0", valid="1", mode="composite", result="VALID",
                 eye_x_mm="-1", eye_y_mm="0", eye_z_mm="1000",
                 filtered_eye_x_mm="-0.5", filtered_eye_y_mm="0", filtered_eye_z_mm="1000"),
        ]
        with redirect_stdout(io.StringIO()) as out:
            jitter(rows, warmup_s=5.0)
        text = out.getvalue()
        self.assertIn("Jitter n=2 over 1.00s (warmup=5.0s)", text)
        self.assertIn("Raw std_mm=(1.414, 0.000, 0.000) 3d_rms_mm=1.000 max_mm=1.000", text)
        self.assertIn("Filtered std_mm=(0.707, 0.000, 0.000) 3d_rms_mm=0.500 max_mm=0.500 reduction=50.0%", text)

    def test_mismatched_pair(self):
        self.composite[1]["pose_valid"] = "0"
        with self.assertRaisesRegex(ValueError, "pairing"):
            timing(self.tracking, self.composite)

    def test_latency(self):
        with redirect_stdout(io.StringIO()) as out:
            latency(30, ["813:824", "1152:1160", "2026:2035"])
        self.assertIn("mean=311.11 median=300.00", out.getvalue())
        with self.assertRaises(ValueError):
            latency(30, ["10:9"])

    def test_failed_alignment_excluded(self):
        with redirect_stdout(io.StringIO()) as out:
            alignment([dict(profile="a", fit_status="failed"),
                       dict(profile="a", fit_status="ok", TL_px=1, TR_px=3, BR_px=5, BL_px=7)])
        self.assertIn("usable views 1/2", out.getvalue())
        self.assertIn("n=4 mean=4.00", out.getvalue())

    def test_diverged_pnp_alignment_reported_separately(self):
        rows = [
            dict(sample="1", profile="a", fit_status="ok", eye_z_mm="900", marker_rms_px="3.0",
                 TL_px="2", TR_px="2", BR_px="4", BL_px="4"),
            dict(sample="2", profile="a", fit_status="ok", eye_z_mm="3", marker_rms_px="1000",
                 TL_px="5000", TR_px="5000", BR_px="5000", BL_px="5000"),
        ]
        with redirect_stdout(io.StringIO()) as out:
            alignment(rows)
        text = out.getvalue()
        self.assertIn("usable views 1/2", text)
        self.assertIn("Valid-pose views 1/2 (excluded 1 diverged PnP: sample 2)", text)
        self.assertIn("Valid-pose corner error (px) n=4 mean=3.00", text)


if __name__ == "__main__":
    unittest.main()
