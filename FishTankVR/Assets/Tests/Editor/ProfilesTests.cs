using System;
using System.IO;
using System.Linq;
using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class ProfilesTests
{
    private string fixtures;
    private string scratch;

    [SetUp]
    public void SetUp()
    {
        fixtures = Profiles.DirectoryFor(Application.dataPath, true);
        scratch = Path.Combine(Path.GetTempPath(), "FishTankProfiles-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (string file in Directory.GetFiles(scratch))
            File.Delete(file);
        Directory.Delete(scratch);
    }

    [Test]
    public void LoadsNestedIntrinsicsAndChecksCaptureIdentity()
    {
        CameraProfile camera = Profiles.LoadCamera(Write("camera", CameraFixture()));

        Assert.That(camera.K[0], Is.EqualTo(new[] { 1000.0, 0.0, 960.0 }));
        Assert.That(camera.K[1], Is.EqualTo(new[] { 0.0, 1000.0, 540.0 }));
        Assert.That(camera.K[2], Is.EqualTo(new[] { 0.0, 0.0, 1.0 }));
        Assert.That(camera.Distortion, Has.Length.EqualTo(5));
        Assert.That(camera.Views, Is.EqualTo(25));
        Assert.That(camera.RmsPixels, Is.EqualTo(0.29));
        camera.ValidateCapture("Synthetic Camera", 1920, 1080);
        Assert.Throws<InvalidDataException>(() => camera.ValidateCapture("Other Camera", 1920, 1080));
        Assert.Throws<InvalidDataException>(() => camera.ValidateCapture("Synthetic Camera", 1080, 1920));
    }

    [Test]
    public void LoadAllowsOlderExportsButCaptureRequiresDeviceBinding()
    {
        string json = CameraFixture().Replace("\"camera_device\": \"Synthetic Camera\",", "");
        CameraProfile camera = Profiles.LoadCamera(Write("camera", json));
        Assert.Throws<InvalidDataException>(() => camera.ValidateCapture("Synthetic Camera", 1920, 1080));
    }

    [Test]
    public void RejectsUncalibratedTemplate()
    {
        Assert.Throws<InvalidDataException>(() =>
            Profiles.LoadCamera(Path.Combine(fixtures, "camera_intrinsics.template.json")));
    }

    [TestCase("\"image_width\": 1920", "\"image_width\": 0", "dimensions")]
    [TestCase("[1000.0, 0.0, 960.0]", "[1000.0, 960.0]", "K row")]
    [TestCase("[0.0, 1000.0, 540.0]", "[0.0, -1000.0, 540.0]", "focal lengths")]
    [TestCase("[0.0, 0.0, 1.0]", "[0.0, 0.0, 0.0]", "final row")]
    [TestCase("\"dist_coeffs\": [0.0, 0.0, 0.0, 0.0, 0.0]", "\"dist_coeffs\": [0.0]", "dist_coeffs")]
    public void RejectsInvalidIntrinsics(string original, string replacement, string reason)
    {
        string json = CameraFixture().Replace(original, replacement);
        var error = Assert.Throws<InvalidDataException>(() => Profiles.LoadCamera(Write("camera", json)));
        StringAssert.Contains(reason, error.Message);
    }

    [Test]
    public void LoadsWindowCornersInClockwiseOrderAndMarkerSizes()
    {
        WindowProfile window = Profiles.LoadWindow(Write("window", WindowFixture()));
        Assert.That(window.Corners.Clockwise[0], Is.EqualTo(new[] { -263.5, 148.0, 0.0 }));
        Assert.That(window.Corners.Clockwise[1], Is.EqualTo(new[] { 263.5, 148.0, 0.0 }));
        Assert.That(window.Corners.Clockwise[2], Is.EqualTo(new[] { 263.5, -148.0, 0.0 }));
        Assert.That(window.Corners.Clockwise[3], Is.EqualTo(new[] { -263.5, -148.0, 0.0 }));
        Assert.That(window.Tracker.Markers.Select(marker => marker.Id), Is.EqualTo(Enumerable.Range(0, 8)));
        Assert.That(window.Tracker.Markers[0].SizeMm, Is.EqualTo(30.0));
    }

    [TestCase("\"screen_height_mm\": 296.0", "\"screen_height_mm\": 0.0", "dimensions")]
    [TestCase("[-263.5, 148.0, 0.0]", "[263.5, 148.0, 0.0]", "top_left")]
    [TestCase("[-263.5, 148.0, 0.0]", "[-263.5, 148.0, 1.0]", "top_left")]
    [TestCase("\"id\": 1", "\"id\": 0", "Duplicate marker ID")]
    [TestCase("\"id\": 1", "\"id\": 50", "Marker IDs")]
    [TestCase("\"size_mm\": 30.0", "\"size_mm\": -1.0", "size must be")]
    public void RejectsInvalidWindowGeometry(string original, string replacement, string reason)
    {
        string json = WindowFixture().Replace(original, replacement);
        var error = Assert.Throws<InvalidDataException>(() => Profiles.LoadWindow(Write("window", json)));
        StringAssert.Contains(reason, error.Message);
    }

    [TestCase("{}")]
    [TestCase("{ broken")]
    [TestCase("null")]
    public void ReportsMalformedProfilesByPath(string json)
    {
        string path = Write("camera", json);
        var error = Assert.Throws<InvalidDataException>(() => Profiles.LoadCamera(path));
        StringAssert.Contains(path, error.Message);
    }

    [Test]
    public void PlayerLooksForConfigsNextToExecutable()
    {
        string buildDirectory = Path.Combine(scratch, "Build");
        Assert.That(Profiles.DirectoryFor(Path.Combine(buildDirectory, "FishTankVR_Data"), false),
            Is.EqualTo(Path.Combine(buildDirectory, "configs")));
    }

    private string CameraFixture()
    {
        return File.ReadAllText(Path.Combine(fixtures, "camera_intrinsics.template.json"))
            .Replace("\"num_frames_used\": 0", "\"num_frames_used\": 25")
            .Replace("\"rms_reprojection_error_px\": 0.0", "\"rms_reprojection_error_px\": 0.29")
            .Replace("\"camera_device\": \"\"", "\"camera_device\": \"Synthetic Camera\"");
    }

    private string WindowFixture() => File.ReadAllText(Path.Combine(fixtures, "window_config.template.json"));

    private string Write(string name, string json)
    {
        string path = Path.Combine(scratch, name + ".json");
        File.WriteAllText(path, json);
        return path;
    }
}
