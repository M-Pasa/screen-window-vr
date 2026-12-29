using FishTank;
using NUnit.Framework;

public sealed class VirtualWorldClockTests
{
    [Test]
    public void StartsAtTunnelAndInvalidatesCacheOnSwitch()
    {
        var clock = new VirtualWorldClock(3);
        Assert.That(clock.SelectedIndex, Is.EqualTo(0));
        int v0 = clock.RenderVersion;

        Assert.That(clock.Select(0), Is.False);
        Assert.That(clock.RenderVersion, Is.EqualTo(v0));

        Assert.That(clock.Select(1), Is.True);
        Assert.That(clock.SelectedIndex, Is.EqualTo(1));
        Assert.That(clock.RenderVersion, Is.GreaterThan(v0));

        int v1 = clock.RenderVersion;
        Assert.That(clock.Select(2), Is.True);
        Assert.That(clock.SelectedIndex, Is.EqualTo(2));
        Assert.That(clock.RenderVersion, Is.GreaterThan(v1));
    }

    [Test]
    public void PauseFreezesTimeAndCacheWhileResumeContinuesWithoutJump()
    {
        var clock = new VirtualWorldClock(3);
        clock.Select(1);
        Assert.That(clock.Advance(0.5, activeWorldAnimated: true), Is.True);
        Assert.That(clock.ElapsedSeconds, Is.EqualTo(0.5).Within(1e-9));
        int vBeforePause = clock.RenderVersion;

        clock.TogglePause();
        Assert.That(clock.Paused, Is.True);
        Assert.That(clock.Advance(1.25, activeWorldAnimated: true), Is.False);
        Assert.That(clock.ElapsedSeconds, Is.EqualTo(0.5).Within(1e-9));
        Assert.That(clock.RenderVersion, Is.EqualTo(vBeforePause));

        clock.TogglePause();
        Assert.That(clock.Paused, Is.False);
        Assert.That(clock.Advance(0.033, activeWorldAnimated: true), Is.True);
        Assert.That(clock.ElapsedSeconds, Is.EqualTo(0.533).Within(1e-9));
        Assert.That(clock.RenderVersion, Is.GreaterThan(vBeforePause));
    }

    [Test]
    public void StaticWorldDoesNotInvalidateCacheWhenTimeAdvances()
    {
        var clock = new VirtualWorldClock(3);
        int v0 = clock.RenderVersion;
        Assert.That(clock.Advance(0.1, activeWorldAnimated: false), Is.False);
        Assert.That(clock.ElapsedSeconds, Is.EqualTo(0.1).Within(1e-9));
        Assert.That(clock.RenderVersion, Is.EqualTo(v0));
    }

    [Test]
    public void EyeInRangeRespectsPerWorldDepth()
    {
        Assert.That(VirtualWorldClock.EyeInRange(1000f, 10f, 8000f, 2200f), Is.True);
        Assert.That(VirtualWorldClock.EyeInRange(1000f, 10f, 8000f, 4200f), Is.True);
        Assert.That(VirtualWorldClock.EyeInRange(4000f, 10f, 8000f, 4200f), Is.False);
        Assert.That(VirtualWorldClock.EyeInRange(10f, 10f, 8000f, 2200f), Is.False);
    }

    [Test]
    public void InvalidateRenderBumpsVersionEvenWhenPausedOrStatic()
    {
        var clock = new VirtualWorldClock(3);
        int v0 = clock.RenderVersion;
        clock.SetPaused(true);
        Assert.That(clock.Advance(0.5, activeWorldAnimated: false), Is.False);
        Assert.That(clock.RenderVersion, Is.EqualTo(v0));

        clock.InvalidateRender();
        Assert.That(clock.RenderVersion, Is.GreaterThan(v0));
    }
}
