using System;
using System.IO;
using System.Linq;
using FishTank;
using NUnit.Framework;
using OpenCvSharp;
using UnityEngine;

public sealed class PoseTrackerTests
{
    private string scratch;
    private WindowProfile window;
    private WindowPoseTracker tracker;

    [SetUp]
    public void SetUp()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        scratch = Path.Combine(Path.GetTempPath(), "FishTankTracking-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        string path = Path.Combine(scratch, "synthetic-camera.json");
        File.WriteAllText(path, File.ReadAllText(Path.Combine(configs, "camera_intrinsics.template.json"))
            .Replace("\"num_frames_used\": 0", "\"num_frames_used\": 25"));
        window = Profiles.LoadWindow(Path.Combine(configs, "window_config.template.json"));
        tracker = new WindowPoseTracker(Profiles.LoadCamera(path), window);
    }

    [TearDown]
    public void TearDown()
    {
        tracker.Dispose();
        File.Delete(Path.Combine(scratch, "synthetic-camera.json"));
        Directory.Delete(scratch);
    }

    [TestCase(0, 0, 900, 0)]
    [TestCase(120, 75, 700, 30)]
    [TestCase(-160, -40, 1100, -55)]
    [TestCase(170, -45, 1000, 65)]
    public void RecoversKnownEyeAndScreenOutline(double x, double y, double z, double yaw)
    {
        int[] ids = { 0, 2, 4, 6, 48 };
        var eye = new Point3d(x, y, z);
        WindowPose pose = tracker.Estimate(MakeFrame(eye, yaw, ids), ids, 0.01, out int count);
        Assert.That(count, Is.EqualTo(4));
        CheckEye(pose, eye);
        double[][] corners = window.Corners.Clockwise;
        for (int i = 0; i < 4; i++)
        {
            Point2f expected = Project(new Point3f((float)corners[i][0], (float)corners[i][1], 0), eye, yaw);
            Assert.That(pose.ScreenPixels[i].X, Is.EqualTo(expected.X).Within(0.05));
            Assert.That(pose.ScreenPixels[i].Y, Is.EqualTo(expected.Y).Within(0.05));
        }
    }

    [Test]
    public void HandlesPartialVisibilityLossAndReacquisition()
    {
        int[] two = { 0, 4 };
        var eye = new Point3d(0, 0, 900);
        var moved = new Point3d(32, 21, 860);
        var otherSide = new Point3d(400, 0, 750);
        CheckEye(tracker.Estimate(MakeFrame(eye, 0, two), two, 0.0, out _), eye);
        CheckEye(tracker.Estimate(MakeFrame(moved, 5, two), two, 0.033, out int count), moved);
        Assert.That(count, Is.EqualTo(2));

        int[] one = { 0 };
        Assert.That(tracker.Estimate(MakeFrame(moved, 5, one), one, 0.066, out count), Is.Null);
        Assert.That(count, Is.EqualTo(1));
        Assert.That(tracker.Estimate(MakeFrame(otherSide, 25, two), two, 0.1, out _), Is.Null);
        Assert.That(tracker.Estimate(Array.Empty<Point2f[]>(), Array.Empty<int>(), 0.5, out count), Is.Null);
        Assert.That(count, Is.Zero);
        CheckEye(tracker.Estimate(MakeFrame(otherSide, 25, two), two, 0.533, out _), otherSide);
    }

    [Test]
    public void TunnelPreviewHoldsOnlyAcrossBriefPoseLoss()
    {
        int[] ids = { 0, 2, 4, 6 };
        var eye = new Point3d(0, 0, 1000);
        WindowPose pose = tracker.Estimate(MakeFrame(eye, 0, ids), ids, 0, out _);
        Assert.That(pose, Is.Not.Null);

        var hold = new TunnelEyeHold();
        Assert.That(hold.Read(1), Is.Null);
        hold.Record(pose, 1);
        Assert.That(hold.Read(1.15), Is.SameAs(pose));
        Assert.That(hold.Read(1.19), Is.Null);
        hold.Record(pose, 2);
        Assert.That(hold.Read(2.05), Is.SameAs(pose));
        hold.Clear();
        Assert.That(hold.Read(2.06), Is.Null);
    }

    [TestCase("camera_main.json", 0.45)]
    [TestCase("camera_main.json", -0.45)]
    [TestCase("camera_retry.json", 0.45)]
    [TestCase("camera_retry.json", -0.45)]
    public void RecoversObliquePoseWithMeasuredDistortion(string file, double yaw)
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        var camera = Profiles.LoadCamera(Path.Combine(configs, file));
        var measured = Profiles.LoadWindow(Path.Combine(configs, "window_config.json"));
        double s = Math.Sin(yaw), c = Math.Cos(yaw);
        double[] d = camera.Distortion;
        Point2f Distort(Point3f p)
        {
            double z = 1000 - s * p.X - c * p.Z;
            double x = (c * p.X - s * p.Z) / z, y = -p.Y / z;
            double r2 = x * x + y * y;
            double scale = 1 + r2 * (d[0] + r2 * (d[1] + r2 * d[4]));
            double u = x * scale + 2 * d[2] * x * y + d[3] * (r2 + 2 * x * x);
            double v = y * scale + d[2] * (r2 + 2 * y * y) + 2 * d[3] * x * y;
            return new Point2f((float)(camera.K[0][0] * u + camera.K[0][2]),
                (float)(camera.K[1][1] * v + camera.K[1][2]));
        }

        var markers = measured.Tracker.Markers;
        var observations = markers.Select(m => WindowPoseTracker.BuildMarkerCorners(m)
            .Select(Distort).ToArray()).ToArray();
        using (var local = new WindowPoseTracker(camera, measured))
        {
            WindowPose pose = local.Estimate(observations, markers.Select(m => m.Id).ToArray(), 0, out _);
            CheckEye(pose, new Point3d(1000 * s, 0, 1000 * c));
        }
    }

    [Test]
    public void RecoversAfter150MsGapAt700MmPerSecond()
    {
        int[] ids = { 0, 2, 4, 6 };
        var start = new Point3d(0, 0, 900);
        var moved = new Point3d(105, 0, 900);
        CheckEye(tracker.Estimate(MakeFrame(start, 0, ids), ids, 0, out _), start);
        Assert.That(tracker.Estimate(Array.Empty<Point2f[]>(), Array.Empty<int>(), 0.09, out _), Is.Null);
        Assert.That(tracker.LastResult, Is.EqualTo("INSUFFICIENT_MARKERS"));
        CheckEye(tracker.Estimate(MakeFrame(moved, 0, ids), ids, 0.15, out _), moved);
        Assert.That(tracker.LastResult, Is.EqualTo("VALID"));
    }

    [Test]
    public void LargeMoveWithOnlyTwoMarkersNeedsConfirmation()
    {
        int[] ids = { 0, 4 };
        var start = new Point3d(0, 0, 900);
        var moved = new Point3d(105, 0, 900);
        var next = new Point3d(126, 0, 900);
        CheckEye(tracker.Estimate(MakeFrame(start, 0, ids), ids, 0, out _), start);
        Assert.That(tracker.Estimate(MakeFrame(moved, 0, ids), ids, 0.15, out _), Is.Null);
        Assert.That(tracker.LastResult, Is.EqualTo("AWAITING_CONFIRMATION"));
        CheckEye(tracker.Estimate(MakeFrame(next, 0, ids), ids, 0.18, out _), next);
    }

    [Test]
    public void RejectsDecimeterJumpOverOneFrame()
    {
        int[] ids = { 0, 2, 4, 6 };
        var eye = new Point3d(0, 0, 1000);
        var jump = new Point3d(120, 0, 1000);
        CheckEye(tracker.Estimate(MakeFrame(eye, 0, ids), ids, 0, out _), eye);
        Assert.That(tracker.Estimate(MakeFrame(jump, 0, ids), ids, 0.030, out _), Is.Null);
        Assert.That(tracker.LastResult, Is.EqualTo("CONTINUITY_REJECTED"));
        CheckEye(tracker.Estimate(MakeFrame(eye, 0, ids), ids, 0.060, out _), eye);
        CheckEye(tracker.Estimate(MakeFrame(jump, 0, ids), ids, 0.500, out _), jump);
    }

    [Test]
    public void UsesCanonicalMarkerCornerOrderAndHandlesBlankCapture()
    {
        Point3f[] corners = WindowPoseTracker.BuildMarkerCorners(window.Tracker.Markers[0]);
        Assert.That(corners, Is.EqualTo(new[]
        {
            new Point3f(-255, 185, 0),
            new Point3f(-225, 185, 0),
            new Point3f(-225, 155, 0),
            new Point3f(-255, 155, 0)
        }));

        using (var blank = new Mat(240, 320, MatType.CV_8UC1, Scalar.White))
        {
            tracker.Detect(blank, out Point2f[][] detections, out int[] ids);
            Assert.That(tracker.Estimate(detections, ids, 0, out int count), Is.Null);
            Assert.That(count, Is.Zero);
        }
    }

    [Test]
    public void ExcludesOneMarkerWithALargeCornerResidual()
    {
        int[] ids = { 0, 2, 4, 6 };
        var eye = new Point3d(0, 0, 900);
        Point2f[][] frame = MakeFrame(eye, 15, ids);
        frame[0][0].X += 35;
        WindowPose pose = tracker.Estimate(frame, ids, 0, out int count);
        CheckEye(pose, eye);
        Assert.That(count, Is.EqualTo(4));
        Assert.That(pose.ExcludedMarkerId, Is.EqualTo(0));
    }

    [Test]
    public void TwoOutliersRequireRecentTrackingAndFourRemainingMarkers()
    {
        int[] ids = { 0,1,2,3,4,5,6,7 };
        var eye = new Point3d(250,90,720);
        var noisy = MakeFrame(eye,25,ids);
        noisy[1][0].X += 45;
        noisy[6][0].Y -= 36;
        Assert.IsNull(tracker.Estimate(noisy,ids,0,out _));
        CheckEye(tracker.Estimate(MakeFrame(eye,25,ids),ids,.03,out _),eye);
        var pose = tracker.Estimate(noisy,ids,.06,out _);
        CheckEye(pose,eye);
        CollectionAssert.AreEquivalent(new int?[]{1,6},new[]{pose.ExcludedMarkerId,pose.SecondExcludedMarkerId});
        Assert.IsNull(tracker.Estimate(noisy,ids,.22,out _));
        Assert.IsNull(tracker.Estimate(Array.Empty<Point2f[]>(),Array.Empty<int>(),.25,out _));
    }

    [Test]
    public void RejectsFrameWhenSeveralMarkersHaveLargeResiduals()
    {
        int[] ids = { 0, 2, 4, 6 };
        Point2f[][] frame = MakeFrame(new Point3d(0, 0, 900), 15, ids);
        frame[0][0].X += 35;
        frame[2][0].Y -= 35;
        Assert.That(tracker.Estimate(frame, ids, 0, out _), Is.Null);
    }

    private static void CheckEye(WindowPose pose, Point3d expected)
    {
        Assert.That(pose, Is.Not.Null);
        Assert.That(pose.EyeMm.X, Is.EqualTo(expected.X).Within(0.25));
        Assert.That(pose.EyeMm.Y, Is.EqualTo(expected.Y).Within(0.25));
        Assert.That(pose.EyeMm.Z, Is.EqualTo(expected.Z).Within(0.25));
        Assert.That(pose.RmsPixels, Is.LessThan(0.05));
    }

    private Point2f[][] MakeFrame(Point3d eye, double yaw, int[] ids)
    {
        return ids.Select(id =>
        {
            BezelMarker marker = window.Tracker.Markers.FirstOrDefault(entry => entry.Id == id);
            return marker == null ? new Point2f[4] : WindowPoseTracker.BuildMarkerCorners(marker)
                .Select(point => Project(point, eye, yaw)).ToArray();
        }).ToArray();
    }

    // Independent pinhole calculation with the template's zero distortion and a yawed frontal camera.
    private static Point2f Project(Point3f point, Point3d eye, double yaw)
    {
        double angle = yaw * Math.PI / 180;
        double x = point.X - eye.X;
        double y = eye.Y - point.Y;
        double z = eye.Z - point.Z;
        double cameraX = Math.Cos(angle) * x + Math.Sin(angle) * z;
        double cameraZ = -Math.Sin(angle) * x + Math.Cos(angle) * z;
        return new Point2f((float)(960 + 1000 * cameraX / cameraZ), (float)(540 + 1000 * y / cameraZ));
    }
}
