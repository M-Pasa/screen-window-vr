using System;
using FishTank;
using NUnit.Framework;

public sealed class ClockmakerGearTests
{
    [Test]
    public void MeshedCenterDistanceAndVelocityFollowGearRatio()
    {
        float d12 = ClockmakerWorld.ComputeMeshedCenterDistance(6.5f, 24, 12);
        Assert.That(d12, Is.EqualTo(117.0f).Within(1e-4f));

        double omega2 = ClockmakerWorld.ComputeMeshedAngularVelocity(24.0, 24, 12);
        Assert.That(omega2, Is.EqualTo(-48.0).Within(1e-9));

        double omega3 = ClockmakerWorld.ComputeMeshedAngularVelocity(omega2, 12, 18);
        Assert.That(omega3, Is.EqualTo(32.0).Within(1e-9));
    }

    [Test]
    public void MeshedPhaseAlignmentHoldsAcrossFullCycle()
    {
        double lineRad = -0.35;
        double base2 = ClockmakerWorld.ComputeMeshedAngle(0.0, lineRad, 24, 12);
        double omega1 = 24.0 * Math.PI / 180.0;
        double omega2 = ClockmakerWorld.ComputeMeshedAngularVelocity(omega1, 24, 12);

        for (int step = 0; step <= 60; step++)
        {
            double t = step * 0.25;
            double theta1 = omega1 * t;
            double theta2Actual = base2 + omega2 * t;
            double theta2Expected = ClockmakerWorld.ComputeMeshedAngle(theta1, lineRad, 24, 12);
            Assert.That(theta2Actual, Is.EqualTo(theta2Expected).Within(1e-9));
        }
    }

    [Test]
    public void CounterweightTravelRemainsBounded()
    {
        for (int i = 0; i < 200; i++)
        {
            float offset = ClockmakerWorld.ComputeCounterweightOffsetMm(i * 0.2, 48f);
            Assert.That(Math.Abs(offset), Is.LessThanOrEqualTo(48.0001f));
        }
    }
}
