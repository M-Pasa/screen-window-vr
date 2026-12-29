using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class BelfryWorldTests
{
    [Test]
    public void NaturalViewKeepsTheHammerAndMainWheelInsideTheWindow()
    {
        using var world = new BelfryWorld(30);
        world.SetActive(true);
        var nodes = world.Root.GetComponentsInChildren<Transform>();
        var eye = TunnelPreview.NaturalEyeMm;
        foreach (string name in new[] { "HourHammer", "Cog_01_67T", "Cog_06_40T" })
        {
            var part = System.Array.Find(nodes, t => t.name == name);
            Assert.That(part, Is.Not.Null, name);
            Vector3 p = part.position;
            Assert.That(p.z, Is.Positive, name);
            var screen = Vector3.Lerp(p, OffAxisProjection.ToUnity(eye), p.z / (eye.z + p.z));
            Assert.That(Mathf.Abs(screen.x), Is.LessThan(238), name);
            Assert.That(Mathf.Abs(screen.y), Is.LessThan(134.5f), name);
        }
    }

    [Test]
    public void HammerReturnsToRestAndRepeats()
    {
        Assert.That(BelfryWorld.HammerAngle(0), Is.Zero);
        Assert.That(BelfryWorld.HammerAngle(3.8), Is.EqualTo(5).Within(.001));
        Assert.That(BelfryWorld.HammerAngle(4.4), Is.Zero);
        Assert.That(BelfryWorld.HammerAngle(18.8), Is.EqualTo(5).Within(.001));
    }

    [Test]
    public void ImportedGearsRotateAboutTheirAxlesAndDoNotResetAtClipEnd()
    {
        using var world = new BelfryWorld(30);
        world.SetActive(true);
        var first = world.Root.GetComponentsInChildren<Transform>();
        Transform Wheel(string name) => System.Array.Find(first, t => t.name == name);
        var gear = Wheel("Cog_01_67T");
        var pinion = Wheel("Cog_02_19T");
        Assert.That(Mathf.Abs(Vector3.Dot(gear.forward,(pinion.position-gear.position).normalized)),Is.LessThan(.001f));
        var start = gear.localRotation;
        var secondStart = pinion.localRotation;
        var axle = gear.forward;
        world.UpdateWorld(1);
        Assert.That(Vector3.Distance(axle,gear.forward), Is.LessThan(.0001));
        Assert.That(Quaternion.Angle(gear.localRotation,start*Quaternion.Euler(0,0,-12)), Is.LessThan(.1));
        Assert.That(Quaternion.Angle(pinion.localRotation,secondStart*Quaternion.Euler(0,0,12f*67/19)), Is.LessThan(.1));
        world.UpdateWorld(20);
        Assert.That(Quaternion.Angle(gear.localRotation,start), Is.EqualTo(120).Within(.1));
        world.SetActive(false);
        world.SetActive(true);
        Assert.That(world.Root.GetComponentsInChildren<Transform>(), Is.EquivalentTo(first));
        foreach (var r in world.Root.GetComponentsInChildren<Renderer>())
        {
            Assert.That(r.gameObject.layer, Is.EqualTo(30));
            foreach (var m in r.sharedMaterials)
                Assert.That(m.shader.name, Is.EqualTo("FishTank/Belfry"));
        }
    }
}
