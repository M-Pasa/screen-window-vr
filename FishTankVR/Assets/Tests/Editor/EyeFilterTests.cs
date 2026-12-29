using System;
using FishTank;
using NUnit.Framework;
using OpenCvSharp;

public sealed class EyeFilterTests
{
    [Test]
    public void FirstSamplePassesThroughUnchanged()
    {
        var filter = new EyeFilter();
        var raw = new Point3d(12.5, -4.0, 900.0);
        Point3d result = filter.Filter(raw, 1.0);
        Assert.That(result.X, Is.EqualTo(raw.X));
        Assert.That(result.Y, Is.EqualTo(raw.Y));
        Assert.That(result.Z, Is.EqualTo(raw.Z));
    }

    [Test]
    public void ReducesStationaryJitterByAtLeastHalf()
    {
        var filter = new EyeFilter();
        const int count = 300;
        double rawSumSq = 0;
        double filtSumSq = 0;
        for (int i = 0; i < count; i++)
        {
            double t = i / 30.0;
            double nx = 2.0 * Math.Sin(i * 1.7) + 0.8 * Math.Cos(i * 2.9);
            double ny = 2.0 * Math.Cos(i * 1.3) - 0.8 * Math.Sin(i * 2.3);
            double nz = 2.0 * Math.Sin(i * 2.1 + 0.5);
            var raw = new Point3d(nx, ny, 900.0 + nz);
            Point3d filt = filter.Filter(raw, t);
            if (i >= 30)
            {
                rawSumSq += nx * nx + ny * ny + nz * nz;
                double fx = filt.X;
                double fy = filt.Y;
                double fz = filt.Z - 900.0;
                filtSumSq += fx * fx + fy * fy + fz * fz;
            }
        }

        double rawRms = Math.Sqrt(rawSumSq / (count - 30));
        double filtRms = Math.Sqrt(filtSumSq / (count - 30));
        Assert.That(filtRms, Is.LessThan(rawRms * 0.5));
    }

    [Test]
    public void TracksFastMotionWithLowLag()
    {
        var filter = new EyeFilter();
        Point3d lastRaw = default;
        Point3d lastFilt = default;
        for (int i = 0; i < 60; i++)
        {
            double t = i / 30.0;
            lastRaw = new Point3d(400.0 * t, 0, 900.0);
            lastFilt = filter.Filter(lastRaw, t);
        }

        Assert.That(Math.Abs(lastRaw.X - lastFilt.X), Is.LessThan(40.0));
    }

    [Test]
    public void ResetsAfterSustainedTrackingGap()
    {
        var filter = new EyeFilter();
        filter.Filter(new Point3d(0, 0, 900), 1.0);
        var jumped = new Point3d(250, -50, 820);
        Point3d afterGap = filter.Filter(jumped, 1.5);
        Assert.That(afterGap.X, Is.EqualTo(jumped.X));
        Assert.That(afterGap.Y, Is.EqualTo(jumped.Y));
        Assert.That(afterGap.Z, Is.EqualTo(jumped.Z));
    }

    [Test]
    public void ExplicitResetClearsState()
    {
        var filter = new EyeFilter();
        filter.Filter(new Point3d(0, 0, 900), 1.0);
        filter.Reset();
        var next = new Point3d(-120, 40, 850);
        Point3d result = filter.Filter(next, 1.033);
        Assert.That(result.X, Is.EqualTo(next.X));
        Assert.That(result.Y, Is.EqualTo(next.Y));
        Assert.That(result.Z, Is.EqualTo(next.Z));
    }
}
