using FishTank;
using NUnit.Framework;
using OpenCvSharp;
using UnityEngine;

public sealed class ScreenHomographyTests
{
    [Test]
    public void MapsObliqueCornersAndClipsByUnitSquare()
    {
        Point2f[] screen =
        {
            new Point2f(91, 125), new Point2f(488, 76),
            new Point2f(492, 361), new Point2f(114, 307)
        };
        Assert.That(ScreenHomography.TryBuild(screen, 640, 480, out Matrix4x4 map), Is.True);

        Vector2[] expected =
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1)
        };
        for (int i = 0; i < screen.Length; i++)
        {
            Vector2 actual = Transform(map, screen[i]);
            Assert.That(actual.x, Is.EqualTo(expected[i].x).Within(0.00001));
            Assert.That(actual.y, Is.EqualTo(expected[i].y).Within(0.00001));
        }

        Assert.That(Inside(Transform(map, new Point2f(300, 220))), Is.True);
        Assert.That(Inside(Transform(map, new Point2f(300, 90))), Is.False);
        Assert.That(Inside(Transform(map, new Point2f(550, 220))), Is.False);
        Assert.That(Inside(Transform(map, new Point2f(300, 410))), Is.False);
        Assert.That(Inside(Transform(map, new Point2f(50, 220))), Is.False);
    }

    [Test]
    public void KeepsAnOffscreenScreenCornerRatherThanClampingIt()
    {
        Point2f[] screen =
        {
            new Point2f(-140, 100), new Point2f(340, 100),
            new Point2f(340, 340), new Point2f(-140, 340)
        };
        Assert.That(ScreenHomography.TryBuild(screen, 640, 480, out Matrix4x4 map), Is.True);
        Vector2 onFrameEdge = Transform(map, new Point2f(0, 220));
        Assert.That(onFrameEdge.x, Is.EqualTo(140.0 / 480).Within(0.00001));
        Assert.That(onFrameEdge.y, Is.EqualTo(0.5).Within(0.00001));
    }

    [Test]
    public void RejectsInvalidCornerOrderAndCollapsedScreen()
    {
        var a = new Point2f(100, 100);
        var b = new Point2f(200, 100);
        var c = new Point2f(200, 200);
        var d = new Point2f(100, 200);
        Assert.That(ScreenHomography.TryBuild(new[] { a, c, b, d }, 640, 480, out _), Is.False);
        Assert.That(ScreenHomography.TryBuild(new[] { a, b, c, c }, 640, 480, out _), Is.False);
        Assert.That(ScreenHomography.TryBuild(new[] { a, b, c, d }, 0, 480, out _), Is.False);
    }

    private static Vector2 Transform(Matrix4x4 m, Point2f pixel)
    {
        float x = (pixel.X + 0.5f) / 640;
        float y = (pixel.Y + 0.5f) / 480;
        float w = m.m20 * x + m.m21 * y + m.m22;
        return new Vector2((m.m00 * x + m.m01 * y + m.m02) / w, (m.m10 * x + m.m11 * y + m.m12) / w);
    }

    private static bool Inside(Vector2 uv) => uv.x >= 0 && uv.x <= 1 && uv.y >= 0 && uv.y <= 1;
}
