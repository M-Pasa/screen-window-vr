using System;
using System.IO;
using FishTank;
using NUnit.Framework;
using OpenCvSharp;
using UnityEngine;

public sealed class MarkerlessScreenTests
{
    [Test]
    public void MarkerlessProfileLoadsAndDisablesMarkerMask()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        WindowProfile markerless = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_markerless.json"));
        WindowProfile fullscreen = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_fullscreen.json"));
        WindowProfile inset = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_digital.json"));
        WindowProfile external = Profiles.LoadWindow(Path.Combine(configs, "window_config.json"));

        Assert.That(markerless.Name, Is.EqualTo("laptop_boe0cfd_markerless"));
        Assert.That(markerless.WidthMm, Is.EqualTo(346.0).Within(0.01));
        Assert.That(markerless.HeightMm, Is.EqualTo(195.0).Within(0.01));
        Assert.That(markerless.Tracker.IsMarkerless, Is.True);
        Assert.That(markerless.BuildInternalMarkerMaskRects().Length, Is.Zero);

        Assert.That(fullscreen.Tracker.IsMarkerless, Is.False);
        Assert.That(fullscreen.BuildInternalMarkerMaskRects().Length, Is.EqualTo(8));
        Assert.That(inset.Tracker.IsMarkerless, Is.False);
        Assert.That(external.Tracker.IsMarkerless, Is.False);
    }

    [Test]
    public void SyntheticCleanPosesRecoverCornersAndEye()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        CameraProfile camera = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        WindowProfile markerless = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_markerless.json"));

        using var tracker = new MarkerlessScreenTracker(camera, markerless);
        var viewpoints = new[]
        {
            new Point3d(0, 0, 850),
            new Point3d(-180, 30, 850),
            new Point3d(180, -25, 850),
            new Point3d(-88.58, 173.382, 824.603)
        };

        double timestamp = 0.033;
        foreach (Point3d eye in viewpoints)
        {
            tracker.Reset();
            using Mat frame = RenderSyntheticGreenScreen(camera, markerless, eye, out Point2f[] expectedCorners);
            WindowPose pose = tracker.Track(frame, timestamp, out MarkerlessMetrics metrics);
            timestamp += 0.033;

            Assert.That(pose, Is.Not.Null, $"Expected valid pose for eye ({eye.X}, {eye.Y}, {eye.Z}), got {tracker.LastResult}");
            Assert.That(metrics.ValidSides, Is.EqualTo(4));
            Assert.That(metrics.LineRmsPx, Is.LessThan(1.5));
            Assert.That(pose.EyeMm.X, Is.EqualTo(eye.X).Within(8.0));
            Assert.That(pose.EyeMm.Y, Is.EqualTo(eye.Y).Within(8.0));
            Assert.That(pose.EyeMm.Z, Is.EqualTo(eye.Z).Within(8.0));

            for (int i = 0; i < 4; i++)
            {
                Assert.That(pose.ScreenPixels[i].X, Is.EqualTo(expectedCorners[i].X).Within(2.0f));
                Assert.That(pose.ScreenPixels[i].Y, Is.EqualTo(expectedCorners[i].Y).Within(2.0f));
            }
        }
    }

    [Test]
    public void SyntheticSideAndCornerHandOcclusionRecoversPose()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        CameraProfile camera = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        WindowProfile markerless = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_markerless.json"));
        using var tracker = new MarkerlessScreenTracker(camera, markerless);

        var eye = new Point3d(-60, 80, 820);
        using Mat clean = RenderSyntheticGreenScreen(camera, markerless, eye, out Point2f[] expectedCorners);
        WindowPose seed = tracker.Track(clean, 0.033, out _);
        Assert.That(seed, Is.Not.Null);

        // Warm skin tone in RGBA (OpenCvSharp Scalar order is R, G, B, A for RGBA Mat).
        var handSkin = new Scalar(212, 162, 134, 255);

        // Occlude ~35% of each side in turn, plus a 60x60 corner patch on top-right.
        double t = 0.066;
        for (int scenario = 0; scenario < 5; scenario++)
        {
            using Mat occluded = clean.Clone();
            Point2f tl = expectedCorners[0];
            Point2f tr = expectedCorners[1];
            Point2f br = expectedCorners[2];
            Point2f bl = expectedCorners[3];

            if (scenario == 0) // Top edge mid occlusion
                DrawEdgePatch(occluded, tl, tr, 0.35f, 0.65f, 45, handSkin);
            else if (scenario == 1) // Right edge occlusion
                DrawEdgePatch(occluded, tr, br, 0.30f, 0.65f, 55, handSkin);
            else if (scenario == 2) // Bottom edge occlusion
                DrawEdgePatch(occluded, br, bl, 0.35f, 0.70f, 45, handSkin);
            else if (scenario == 3) // Left edge occlusion
                DrawEdgePatch(occluded, bl, tl, 0.30f, 0.65f, 55, handSkin);
            else // Top-right corner occlusion
                Cv2.Circle(occluded, new Point((int)tr.X, (int)tr.Y), 42, handSkin, -1);

            WindowPose pose = tracker.Track(occluded, t, out MarkerlessMetrics metrics);
            t += 0.033;

            Assert.That(pose, Is.Not.Null, $"Scenario {scenario} failed with {tracker.LastResult}");
            Assert.That(metrics.ValidSides, Is.EqualTo(4));
            for (int i = 0; i < 4; i++)
            {
                Assert.That(pose.ScreenPixels[i].X, Is.EqualTo(expectedCorners[i].X).Within(3.0f));
                Assert.That(pose.ScreenPixels[i].Y, Is.EqualTo(expectedCorners[i].Y).Within(3.0f));
            }
        }
    }

    [Test]
    public void MissingTopEdgeIsLoggedAndClearsOnRecovery()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        var camera = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        var window = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_markerless.json"));
        using var tracker = new MarkerlessScreenTracker(camera, window);
        using Mat clean = RenderSyntheticGreenScreen(camera, window, new Point3d(0, 0, 820), out var corners);
        Assert.That(tracker.Track(clean, 0, out _), Is.Not.Null);
        using Mat masked = clean.Clone();
        DrawEdgePatch(masked, corners[0], corners[1], 0f, 1f, 40, new Scalar(212, 162, 134, 255));
        Assert.That(tracker.Track(masked, 0.033, out var lost), Is.Null);
        Assert.That(tracker.LastResult, Is.EqualTo("INSUFFICIENT_EDGES"));
        Assert.That(lost.Top, Is.Zero);
        Assert.That(lost.MinSideInliers, Is.Zero);
        Assert.That(lost.ValidSides, Is.EqualTo(3));
        Assert.That(lost.Right + lost.Bottom + lost.Left, Is.EqualTo(lost.InlierCount));
        Assert.That(tracker.Track(clean, 0.6, out var ok), Is.Not.Null);
        Assert.That(ok.Top, Is.Positive);
        Assert.That(ok.MinSideInliers, Is.Positive);
        Assert.That(ok.Top + ok.Right + ok.Bottom + ok.Left, Is.EqualTo(ok.InlierCount));
    }

    [Test]
    public void TrackingLossRejectsAndReacquiresCleanly()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        CameraProfile camera = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        WindowProfile markerless = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_markerless.json"));
        using var tracker = new MarkerlessScreenTracker(camera, markerless);

        var eye = new Point3d(0, 0, 820);
        using Mat clean = RenderSyntheticGreenScreen(camera, markerless, eye, out _);
        using var dark = new Mat(camera.Height, camera.Width, MatType.CV_8UC4, new Scalar(25, 25, 28, 255));

        Assert.That(tracker.Track(clean, 0.033, out _), Is.Not.Null);
        Assert.That(tracker.Track(dark, 0.066, out _), Is.Null);
        Assert.That(tracker.LastResult, Is.Not.EqualTo("VALID"));

        // Immediate reacquisition after a brief occlusion.
        WindowPose reacquired = tracker.Track(clean, 0.100, out _);
        Assert.That(reacquired, Is.Not.Null);
        Assert.That(tracker.LastResult, Is.EqualTo("VALID"));
    }

    private static void DrawEdgePatch(Mat rgba, Point2f a, Point2f b, float t0, float t1, int thickness, Scalar color)
    {
        var p0 = new Point((int)Math.Round(a.X + (b.X - a.X) * t0), (int)Math.Round(a.Y + (b.Y - a.Y) * t0));
        var p1 = new Point((int)Math.Round(a.X + (b.X - a.X) * t1), (int)Math.Round(a.Y + (b.Y - a.Y) * t1));
        Cv2.Line(rgba, p0, p1, color, thickness, LineTypes.AntiAlias);
    }

    private static Mat RenderSyntheticGreenScreen(CameraProfile camera, WindowProfile window, Point3d eye, out Point2f[] cornersPx)
    {
        double[,] rot = FullCameraProjection.LookAtRotationWtoC(
            new Vector3((float)eye.X, (float)eye.Y, (float)eye.Z),
            Vector3.zero);
        double[] tvec =
        {
            -(rot[0, 0] * eye.X + rot[0, 1] * eye.Y + rot[0, 2] * eye.Z),
            -(rot[1, 0] * eye.X + rot[1, 1] * eye.Y + rot[1, 2] * eye.Z),
            -(rot[2, 0] * eye.X + rot[2, 1] * eye.Y + rot[2, 2] * eye.Z)
        };
        double[,] kMat =
        {
            { camera.K[0][0], camera.K[0][1], camera.K[0][2] },
            { camera.K[1][0], camera.K[1][1], camera.K[1][2] },
            { camera.K[2][0], camera.K[2][1], camera.K[2][2] }
        };

        using var rMat = Mat.FromArray(rot);
        using var rvecMat = new Mat();
        Cv2.Rodrigues(rMat, rvecMat);
        rvecMat.GetArray(out double[] rvec);

        double[][] wCorners = window.Corners.Clockwise;
        var obj = new Point3f[4];
        for (int i = 0; i < 4; i++)
            obj[i] = new Point3f((float)wCorners[i][0], (float)wCorners[i][1], (float)wCorners[i][2]);

        Cv2.ProjectPoints(obj, rvec, tvec, kMat, camera.Distortion, out cornersPx, out _);

        var frame = new Mat(camera.Height, camera.Width, MatType.CV_8UC4, new Scalar(22, 24, 28, 255));
        var poly = new Point[4];
        for (int i = 0; i < 4; i++)
            poly[i] = new Point((int)Math.Round(cornersPx[i].X), (int)Math.Round(cornersPx[i].Y));
        Cv2.FillConvexPoly(frame, poly, new Scalar(15, 245, 20, 255), LineTypes.AntiAlias);
        return frame;
    }
}
