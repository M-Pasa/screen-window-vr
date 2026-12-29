using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class IstanbulWorldTests
{
    [TestCase(476f,269f)]
    [TestCase(284.73f,133.61f)]
    public void NaturalViewFramesTeaTowerAndSun(float width, float height)
    {
        using var world = new IstanbulWorld(30,width,height);
        Assert.That(world.Root.activeSelf, Is.False);
        world.SetActive(true);
        Vector3 eye = OffAxisProjection.ToUnity(TunnelPreview.NaturalEyeMm);
        foreach (var r in world.Root.GetComponentsInChildren<Renderer>())
        {
            Assert.That(r.gameObject.layer,Is.EqualTo(30));
            foreach (var m in r.sharedMaterials) Assert.IsTrue(m.shader.isSupported);
        }
        foreach (string name in new[]{"İnce belli | glass and amber tea","Crescent and star","Setting sun"})
        {
            var r = System.Array.Find(world.Root.GetComponentsInChildren<Renderer>(), x=>x.name==name);
            Assert.IsNotNull(r,name);
            foreach (var p in new[]{r.bounds.min,r.bounds.max})
            {
                Assert.Greater(p.z,0,name);
                var screen = Vector3.Lerp(p,eye,p.z/(p.z-eye.z));
                Assert.Less(Mathf.Abs(screen.x),width/2,name);
                Assert.Less(Mathf.Abs(screen.y),height/2,name);
            }
        }
    }

    [TestCase(476f,269f)]
    [TestCase(346f,195f)]
    [TestCase(284.73f,133.61f)]
    public void TeaSwitchesLayersAndReturnsToTheTableWhenTooClose(float width,float height)
    {
        using var world = new IstanbulWorld(30,width,height,31);
        world.SetActive(true);
        var table = world.Root.transform.GetChild(0).Find("Tea table");
        Assert.IsFalse(world.ForegroundEnabled);
        Assert.IsTrue(world.ToggleForeground());
        Assert.IsTrue(world.UpdateForegroundVisibility(825,10));
        Assert.IsFalse(table.gameObject.activeSelf);
        var shelf = world.Root.transform.Find("Tea shelf");
        var glass = System.Array.Find(shelf.GetComponentsInChildren<Renderer>(),
            r => r.name.Contains("glass and amber tea"));
        Assert.IsNotNull(glass);
        var board = shelf.Find("Serving board").GetComponent<Renderer>().bounds;
        // The FBX saucer well is at local Z=.042. Check the glass bottom,
        // not the raised decorative rim, after scaling the shelf to the panel.
        float wellY = shelf.TransformPoint(Vector3.up * (.042f * 110)).y;
        Assert.That(glass.bounds.min.y, Is.EqualTo(wellY).Within(.05f));
        Assert.Less(board.max.z,0);
        Assert.Less(board.size.x,126);
        Assert.Greater(board.size.x,glass.bounds.size.x*2);
        Assert.Greater(board.min.z,-129);
        Assert.AreEqual(31,glass.gameObject.layer);
        Assert.Less(glass.bounds.max.z,0);
        Assert.Greater(glass.bounds.size.y,40);
        Assert.Less(glass.bounds.size.y,95);
        Vector3 start = glass.bounds.center;
        world.UpdateWorld(5);
        Assert.AreEqual(start,glass.bounds.center);
        Assert.IsFalse(world.UpdateForegroundVisibility(60,10));
        Assert.IsTrue(table.gameObject.activeSelf);
        Assert.IsTrue(world.UpdateForegroundVisibility(825,10));
        Assert.IsFalse(world.ToggleForeground());
        Assert.IsFalse(world.ForegroundVisible);
        Assert.IsTrue(table.gameObject.activeSelf);
    }

    [Test]
    public void PausedFerryStaysAlignedWithReflectionAndResumes()
    {
        var world = new IstanbulWorld(30,476,269);
        using var manager = new VirtualWorldManager(null,world);
        var coast = world.Root.transform.GetChild(0).Find("Coast | downward sightline");
        var boat = coast.Find("Vapur | crossing");
        var reflection = coast.Find("Below water/Vapur | crossing(Clone)");
        var start = boat.position;
        manager.State.SetPaused(true);
        manager.Advance(3);
        Assert.AreEqual(start,boat.position);
        manager.State.SetPaused(false);
        manager.Advance(1);
        Assert.Greater(boat.position.x,start.x+95);
        Assert.AreEqual(boat.localPosition,reflection.localPosition);
        Assert.AreEqual(boat.localRotation,reflection.localRotation);
        manager.Advance(23);
        Assert.Less(Vector3.Distance(boat.position,start),.01f);
    }
}
