using System.IO;
using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class FullCameraProjectionTests
{
    private const float Near = 10f;
    private const float Far = 8000f;

    private static CameraProfile LoadMainCamera()
    {
        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        return Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
    }

    private static Vector2 ProjectPinholePixel(CameraProfile profile, double[,] r, Vector3 eyeW, Vector3 pointW)
    {
        Vector3 d = pointW - eyeW;
        double xc = r[0, 0] * d.x + r[0, 1] * d.y + r[0, 2] * d.z;
        double yc = r[1, 0] * d.x + r[1, 1] * d.y + r[1, 2] * d.z;
        double zc = r[2, 0] * d.x + r[2, 1] * d.y + r[2, 2] * d.z;
        Assert.That(zc, Is.GreaterThan(Near));

        double u = profile.K[0][0] * (xc / zc) + profile.K[0][2];
        double v = profile.K[1][1] * (yc / zc) + profile.K[1][2];
        return new Vector2((float)u, (float)v);
    }

    private static Vector2 ProjectViaUnityCamera(CameraProfile profile, double[,] r, Vector3 eyeW, Vector3 pointW)
    {
        var go = new GameObject("TestFullCam");
        try
        {
            Camera cam = go.AddComponent<Camera>();
            Assert.That(FullCameraProjection.TryConfigure(cam, r, eyeW, profile, Near, Far), Is.True);

            Vector3 pointU = OffAxisProjection.ToUnity(pointW);
            Vector3 view = cam.worldToCameraMatrix.MultiplyPoint3x4(pointU);
            Vector4 clip = cam.projectionMatrix * new Vector4(view.x, view.y, view.z, 1f);
            float ndcX = clip.x / clip.w;
            float ndcY = clip.y / clip.w;
            float u = (ndcX + 1f) * 0.5f * profile.Width - 0.5f;
            float v = (1f - ndcY) * 0.5f * profile.Height - 0.5f;
            return new Vector2(u, v);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }

    [Test]
    public void MatchesExactPinholeProjectionAcrossViewpointsAndFrame1503()
    {
        CameraProfile profile = LoadMainCamera();
        Vector3[] eyes =
        {
            new Vector3(0f, 0f, 1000f),
            new Vector3(-200f, 0f, 1000f),
            new Vector3(200f, 0f, 1000f),
            new Vector3(0f, 0f, 650f),
            TunnelPreview.NaturalEyeMm,
            new Vector3(55.9335f, 604.8614f, 471.0011f)
        };
        Vector3[] points =
        {
            new Vector3(0f, 0f, 100f),
            new Vector3(-26.18f, -37.66f, 112f),
            new Vector3(26.18f, 37.66f, 88f),
            new Vector3(0f, -134.5f, 0f)
        };

        foreach (Vector3 eye in eyes)
        {
            double[,] r = FullCameraProjection.LookAtRotationWtoC(eye, Vector3.zero);
            foreach (Vector3 point in points)
            {
                Vector2 expected = ProjectPinholePixel(profile, r, eye, point);
                Vector2 actual = ProjectViaUnityCamera(profile, r, eye, point);
                Assert.That(Mathf.Abs(actual.x - expected.x), Is.LessThan(0.05f), $"u mismatch for eye {eye} point {point}");
                Assert.That(Mathf.Abs(actual.y - expected.y), Is.LessThan(0.05f), $"v mismatch for eye {eye} point {point}");
            }
        }
    }

    [Test]
    public void Frame1503ProjectsForegroundBelowBottomMonitorEdgeInsideCameraFrame()
    {
        CameraProfile profile = LoadMainCamera();
        Vector3 frame1503Eye = new Vector3(55.9335f, 604.8614f, 471.0011f);
        double[,] r = FullCameraProjection.LookAtRotationWtoC(frame1503Eye, new Vector3(0f, -40f, 0f));

        Vector2 fgCenter = ProjectViaUnityCamera(profile, r, frame1503Eye, new Vector3(0f, 0f, 100f));
        Vector2 bottomMidScreen = ProjectViaUnityCamera(profile, r, frame1503Eye, new Vector3(0f, -134.5f, 0f));

        Assert.That(fgCenter.y, Is.GreaterThan(bottomMidScreen.y), "Foreground center should project below the bottom bezel edge.");
        Assert.That(fgCenter.x, Is.InRange(0f, profile.Width));
        Assert.That(fgCenter.y, Is.InRange(0f, profile.Height));
    }

    [Test]
    public void ForegroundExhibitsReversedParallaxRelativeToScreenOrigin()
    {
        CameraProfile profile = LoadMainCamera();
        double[,] straightOn = new double[,]
        {
            { 1, 0, 0 },
            { 0, -1, 0 },
            { 0, 0, -1 }
        };

        Vector2 fgLeft = ProjectViaUnityCamera(profile, straightOn, new Vector3(-200f, 0f, 1000f), new Vector3(0f, 0f, 100f));
        Vector2 fgCenter = ProjectViaUnityCamera(profile, straightOn, new Vector3(0f, 0f, 1000f), new Vector3(0f, 0f, 100f));
        Vector2 fgRight = ProjectViaUnityCamera(profile, straightOn, new Vector3(200f, 0f, 1000f), new Vector3(0f, 0f, 100f));

        Vector2 scrLeft = ProjectViaUnityCamera(profile, straightOn, new Vector3(-200f, 0f, 1000f), Vector3.zero);
        Vector2 scrCenter = ProjectViaUnityCamera(profile, straightOn, new Vector3(0f, 0f, 1000f), Vector3.zero);
        Vector2 scrRight = ProjectViaUnityCamera(profile, straightOn, new Vector3(200f, 0f, 1000f), Vector3.zero);

        float relLeft = fgLeft.x - scrLeft.x;
        float relCenter = fgCenter.x - scrCenter.x;
        float relRight = fgRight.x - scrRight.x;

        Assert.That(relLeft, Is.GreaterThan(relCenter));
        Assert.That(relCenter, Is.GreaterThan(relRight));
        Assert.That(relLeft, Is.GreaterThan(0f));
        Assert.That(relRight, Is.LessThan(0f));
    }

    [Test]
    public void TryConfigureRejectsInvalidInputs()
    {
        CameraProfile profile = LoadMainCamera();
        double[,] identity = { { 1, 0, 0 }, { 0, -1, 0 }, { 0, 0, -1 } };
        var go = new GameObject("TestInvalidCam");
        try
        {
            Camera cam = go.AddComponent<Camera>();
            Assert.That(FullCameraProjection.TryConfigure(null, identity, new Vector3(0, 0, 500), profile, Near, Far), Is.False);
            Assert.That(FullCameraProjection.TryConfigure(cam, null, new Vector3(0, 0, 500), profile, Near, Far), Is.False);
            Assert.That(FullCameraProjection.TryConfigure(cam, identity, new Vector3(0, 0, 500), null, Near, Far), Is.False);
            Assert.That(FullCameraProjection.TryConfigure(cam, identity, new Vector3(0, 0, Near), profile, Near, Far), Is.False);
            Assert.That(FullCameraProjection.TryConfigure(cam, identity, new Vector3(0, 0, 5f), profile, Near, Far), Is.False);
        }
        finally
        {
            Object.DestroyImmediate(go);
        }
    }
}
