using System;
using System.IO;
using System.Linq;
using FishTank;
using NUnit.Framework;
using OpenCvSharp;
using UnityEngine;

public sealed class FullscreenLaptopTests
{
    [Test]
    public void FullscreenProfileLoadsWithFullDisplayDimensionsAndInternalMarkers()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        WindowProfile fullscreen = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_fullscreen.json"));
        WindowProfile inset = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_digital.json"));
        WindowProfile external = Profiles.LoadWindow(Path.Combine(configs, "window_config.json"));

        Assert.That(fullscreen.Name, Is.EqualTo("laptop_boe0cfd_fullscreen"));
        Assert.That(fullscreen.WidthMm, Is.EqualTo(346.0).Within(0.01));
        Assert.That(fullscreen.HeightMm, Is.EqualTo(195.0).Within(0.01));
        Assert.That(fullscreen.Corners.TopLeft, Is.EqualTo(new[] { -173.0, 97.5, 0.0 }));
        Assert.That(fullscreen.Corners.TopRight, Is.EqualTo(new[] { 173.0, 97.5, 0.0 }));
        Assert.That(fullscreen.Corners.BottomRight, Is.EqualTo(new[] { 173.0, -97.5, 0.0 }));
        Assert.That(fullscreen.Corners.BottomLeft, Is.EqualTo(new[] { -173.0, -97.5, 0.0 }));
        Assert.That(fullscreen.Tracker.MarkerMaskPaddingMm, Is.GreaterThan(0.0));
        Assert.That(fullscreen.Tracker.Markers.Length, Is.EqualTo(8));

        for (int i = 0; i < 8; i++)
        {
            BezelMarker fsM = fullscreen.Tracker.Markers[i];
            BezelMarker inM = inset.Tracker.Markers[i];
            Assert.That(fsM.Id, Is.EqualTo(inM.Id));
            Assert.That(fsM.SizeMm, Is.EqualTo(inM.SizeMm).Within(0.0001));
            Assert.That(fsM.CenterMm[0], Is.EqualTo(inM.CenterMm[0]).Within(0.0001));
            Assert.That(fsM.CenterMm[1], Is.EqualTo(inM.CenterMm[1]).Within(0.0001));
            Assert.That(fsM.CenterMm[2], Is.EqualTo(0.0).Within(0.0001));
            Assert.That(Math.Abs(fsM.CenterMm[0]) + fsM.SizeMm * 0.5, Is.LessThan(173.0));
            Assert.That(Math.Abs(fsM.CenterMm[1]) + fsM.SizeMm * 0.5, Is.LessThan(97.5));
        }

        double[][] fsMasks = fullscreen.BuildInternalMarkerMaskRects();
        Assert.That(fsMasks.Length, Is.EqualTo(8));
        foreach (double[] rect in fsMasks)
        {
            Assert.That(rect.Length, Is.EqualTo(4));
            Assert.That(rect[0], Is.GreaterThanOrEqualTo(0.0).And.LessThan(rect[2]));
            Assert.That(rect[1], Is.GreaterThanOrEqualTo(0.0).And.LessThan(rect[3]));
            Assert.That(rect[2], Is.LessThanOrEqualTo(1.0));
            Assert.That(rect[3], Is.LessThanOrEqualTo(1.0));
        }

        // External bezel and inset digital profiles have all markers outside the aperture.
        Assert.That(external.BuildInternalMarkerMaskRects().Length, Is.Zero);
        Assert.That(inset.BuildInternalMarkerMaskRects().Length, Is.Zero);
    }

    [Test]
    public void GreenArucoProfileLoadsEightMarkersWithGreenMarkerKey()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        WindowProfile greenAruco = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_green_aruco.json"));
        WindowProfile fullscreen = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_fullscreen.json"));

        Assert.That(greenAruco.Name, Is.EqualTo("laptop_boe0cfd_green_aruco"));
        Assert.That(greenAruco.WidthMm, Is.EqualTo(346.0).Within(0.01));
        Assert.That(greenAruco.HeightMm, Is.EqualTo(195.0).Within(0.01));
        Assert.That(greenAruco.Tracker.IsMarkerless, Is.False);
        Assert.That(greenAruco.Tracker.GreenMarkerKey, Is.True);
        Assert.That(greenAruco.Tracker.Markers.Length, Is.EqualTo(8));
        Assert.That(greenAruco.BuildInternalMarkerMaskRects().Length, Is.EqualTo(8));
        Assert.That(fullscreen.Tracker.GreenMarkerKey, Is.False);
        Assert.That(fullscreen.BuildInternalMarkerMaskRects().Length, Is.EqualTo(8));
    }

    [Test]
    public void SyntheticPoseHomographyAndProjectionAlignWithFullscreenAperture()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        CameraProfile camera = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        WindowProfile fullscreen = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_fullscreen.json"));
        using var tracker = new WindowPoseTracker(camera, fullscreen);

        var eye = new Point3d(-88.58, 173.382, 824.603);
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

        Point2f ProjectW(Vector3 ptW)
        {
            Cv2.ProjectPoints(
                new[] { new Point3f(ptW.x, ptW.y, ptW.z) },
                rvec,
                tvec,
                kMat,
                camera.Distortion,
                out Point2f[] projected,
                out _);
            return projected[0];
        }

        // Build synthetic marker detections from exact known W corners (matching WindowPoseTracker.BuildMarkerCorners).
        int[] ids = fullscreen.Tracker.Markers.Select(m => m.Id).ToArray();
        Point2f[][] detected = fullscreen.Tracker.Markers.Select(m =>
            WindowPoseTracker.BuildMarkerCorners(m).Select(c => ProjectW(new Vector3(c.X, c.Y, c.Z))).ToArray()
        ).ToArray();

        WindowPose pose = tracker.Estimate(detected, ids, 0.033, out int used);
        Assert.That(pose, Is.Not.Null);
        Assert.That(used, Is.EqualTo(8));
        Assert.That(pose.EyeMm.X, Is.EqualTo(eye.X).Within(1.5));
        Assert.That(pose.EyeMm.Y, Is.EqualTo(eye.Y).Within(1.5));
        Assert.That(pose.EyeMm.Z, Is.EqualTo(eye.Z).Within(1.5));

        double[][] corners = fullscreen.Corners.Clockwise;
        for (int i = 0; i < 4; i++)
        {
            Point2f expected = ProjectW(new Vector3((float)corners[i][0], (float)corners[i][1], 0f));
            Assert.That(pose.ScreenPixels[i].X, Is.EqualTo(expected.X).Within(1.5f));
            Assert.That(pose.ScreenPixels[i].Y, Is.EqualTo(expected.Y).Within(1.5f));
        }

        Assert.That(ScreenHomography.TryBuild(pose.ScreenPixels, camera.Width, camera.Height, out Matrix4x4 warp), Is.True);
        double[][] masks = fullscreen.BuildInternalMarkerMaskRects();
        for (int i = 0; i < fullscreen.Tracker.Markers.Length; i++)
        {
            BezelMarker m = fullscreen.Tracker.Markers[i];
            Point2f centerPx = ProjectW(new Vector3((float)m.CenterMm[0], (float)m.CenterMm[1], 0f));
            Vector3 portal = warp.MultiplyPoint3x4(new Vector3(centerPx.X / camera.Width, centerPx.Y / camera.Height, 1f));
            float u = portal.x / portal.z;
            float v = portal.y / portal.z;
            Assert.That(u, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(v, Is.GreaterThan(0f).And.LessThan(1f));
            Assert.That(u, Is.InRange((float)masks[i][0], (float)masks[i][2]));
            Assert.That(v, Is.InRange((float)masks[i][1], (float)masks[i][3]));
        }

        // Verify OffAxisProjection maps the 346 x 195 mm corners to NDC (-1..1).
        var eyeVec = new Vector3((float)eye.X, (float)eye.Y, (float)eye.Z);
        Matrix4x4 proj = OffAxisProjection.Build(eyeVec, (float)fullscreen.WidthMm, (float)fullscreen.HeightMm, 10f, 8000f);
        Vector3 eyeUnity = OffAxisProjection.ToUnity(eyeVec);
        for (int i = 0; i < 4; i++)
        {
            Vector3 cornerUnity = OffAxisProjection.ToUnity(new Vector3((float)corners[i][0], (float)corners[i][1], 0f));
            Vector3 viewPos = cornerUnity - eyeUnity;
            // Unity's camera view space looks along -Z, so world +Z is negated before projection.
            Vector4 clip = proj * new Vector4(viewPos.x, viewPos.y, -viewPos.z, 1f);
            float ndcX = clip.x / clip.w;
            float ndcY = clip.y / clip.w;
            Assert.That(ndcX, Is.EqualTo(corners[i][0] < 0 ? -1f : 1f).Within(1e-4f));
            Assert.That(ndcY, Is.EqualTo(corners[i][1] > 0 ? 1f : -1f).Within(1e-4f));
        }

        // Verify CalibrationTunnelWorld preserves standard block depths on the 346 x 195 mm aperture.
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        using var tunnel = new CalibrationTunnelWorld((float)fullscreen.WidthMm, (float)fullscreen.HeightMm, 30, unlit, 31);
        Assert.That(tunnel.ForegroundCenterW, Is.EqualTo(new Vector3(0f, 0f, 100f)));
        Assert.That(tunnel.MaxDepthMm, Is.EqualTo(2200f));
    }
}
