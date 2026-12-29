using System;
using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class OffAxisProjectionTests
{
    private const float Width = 476;
    private const float Height = 269;
    private const float Near = 10;
    private const float Far = 8000;

    [TestCase(0f, 0f, 1000f)]
    [TestCase(-200f, 0f, 1000f)]
    [TestCase(200f, 0f, 1000f)]
    [TestCase(0f, 120f, 1000f)]
    [TestCase(0f, 0f, 650f)]
    [TestCase(-626f, 186f, 881f)]
    public void ViewportMatchesWindowAndIndependentRayIntersections(float x, float y, float z)
    {
        var eye = new Vector3(x, y, z);
        Matrix4x4 projection = OffAxisProjection.Build(eye, Width, Height, Near, Far);

        AssertViewport(projection, eye, new Vector3(-Width / 2, Height / 2, 0), 0, 1);
        AssertViewport(projection, eye, new Vector3(Width / 2, Height / 2, 0), 1, 1);
        AssertViewport(projection, eye, new Vector3(Width / 2, -Height / 2, 0), 1, 0);
        AssertViewport(projection, eye, new Vector3(-Width / 2, -Height / 2, 0), 0, 0);

        var points = new[]
        {
            new Vector3(-100, -60, -100),
            new Vector3(20, 10, -500),
            new Vector3(138, 15, -2000)
        };

        foreach (Vector3 point in points)
        {
            double fraction = -eye.z / (point.z - eye.z);
            double planeX = eye.x + fraction * (point.x - eye.x);
            double planeY = eye.y + fraction * (point.y - eye.y);
            AssertViewport(projection, eye, point, 0.5 + planeX / Width, 0.5 + planeY / Height);
        }
    }

    [Test]
    public void NearObjectsHaveGreaterAngularParallaxAndClipDepthMatchesUnity()
    {
        var eye = new Vector3(200, 0, 1000);
        Matrix4x4 projection = OffAxisProjection.Build(eye, Width, Height, Near, Far);
        Vector4 near = Project(projection, eye, new Vector3(eye.x, 0, eye.z - Near));
        Vector4 far = Project(projection, eye, new Vector3(eye.x, 0, eye.z - Far));
        Assert.That(near.z / near.w, Is.EqualTo(-1).Within(0.00001));
        Assert.That(far.z / far.w, Is.EqualTo(1).Within(0.00001));

        Vector4 first = Project(projection, eye, new Vector3(0, 0, -100));
        Vector4 last = Project(projection, eye, new Vector3(0, 0, -2000));
        double firstAngle = Math.Atan((first.x / first.w + projection.m02) / projection.m00);
        double lastAngle = Math.Atan((last.x / last.w + projection.m02) / projection.m00);
        Assert.That(Math.Abs(firstAngle), Is.GreaterThan(Math.Abs(lastAngle)));
    }

    [Test]
    public void ForegroundPointExhibitsReversedMotionParallaxAndExactRayIntersection()
    {
        var viewpoints = new[]
        {
            new Vector3(0, 0, 1000),
            new Vector3(-200, 0, 1000),
            new Vector3(200, 0, 1000),
            new Vector3(0, 0, 650),
            TunnelPreview.NaturalEyeMm
        };

        var fgPoint = new Vector3(0, 0, 100);
        foreach (Vector3 eye in viewpoints)
        {
            Matrix4x4 projection = OffAxisProjection.Build(eye, Width, Height, Near, Far);
            double planeX = (eye.z * fgPoint.x - fgPoint.z * eye.x) / (eye.z - fgPoint.z);
            double planeY = (eye.z * fgPoint.y - fgPoint.z * eye.y) / (eye.z - fgPoint.z);
            AssertViewport(projection, eye, fgPoint, 0.5 + planeX / Width, 0.5 + planeY / Height);

            Vector4 clip = Project(projection, eye, fgPoint);
            float ndcZ = clip.z / clip.w;
            Assert.That(ndcZ, Is.GreaterThan(-1f).And.LessThan(1f));
        }

        double ScreenU(Vector3 eye, Vector3 point)
        {
            Matrix4x4 projection = OffAxisProjection.Build(eye, Width, Height, Near, Far);
            Vector4 clip = Project(projection, eye, point);
            return clip.x / clip.w * 0.5 + 0.5;
        }

        var leftEye = new Vector3(-200, 0, 1000);
        var centerEye = new Vector3(0, 0, 1000);
        var rightEye = new Vector3(200, 0, 1000);

        // Moving eye right: behind-screen points shift right, screen plane stays fixed, foreground shifts left.
        foreach (float z in new[] { -100f, -500f, -2000f })
        {
            var behind = new Vector3(0, 0, z);
            Assert.That(ScreenU(leftEye, behind), Is.LessThan(ScreenU(centerEye, behind)));
            Assert.That(ScreenU(centerEye, behind), Is.LessThan(ScreenU(rightEye, behind)));
        }

        var screenPoint = new Vector3(45, -20, 0);
        Assert.That(ScreenU(leftEye, screenPoint), Is.EqualTo(ScreenU(centerEye, screenPoint)).Within(0.00001));
        Assert.That(ScreenU(centerEye, screenPoint), Is.EqualTo(ScreenU(rightEye, screenPoint)).Within(0.00001));

        Assert.That(ScreenU(leftEye, fgPoint), Is.GreaterThan(ScreenU(centerEye, fgPoint)));
        Assert.That(ScreenU(centerEye, fgPoint), Is.GreaterThan(ScreenU(rightEye, fgPoint)));
    }

    private static Vector4 Project(Matrix4x4 projection, Vector3 eye, Vector3 point)
    {
        Vector3 world = OffAxisProjection.ToUnity(point);
        Vector3 camera = OffAxisProjection.ToUnity(eye);
        return projection * new Vector4(world.x - camera.x, world.y - camera.y, camera.z - world.z, 1);
    }

    private static void AssertViewport(Matrix4x4 projection, Vector3 eye, Vector3 point, double u, double v)
    {
        Vector4 clip = Project(projection, eye, point);
        Assert.That(clip.x / clip.w * 0.5 + 0.5, Is.EqualTo(u).Within(0.00001));
        Assert.That(clip.y / clip.w * 0.5 + 0.5, Is.EqualTo(v).Within(0.00001));
    }
}
