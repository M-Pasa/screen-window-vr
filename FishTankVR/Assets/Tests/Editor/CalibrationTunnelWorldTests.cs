using FishTank;
using NUnit.Framework;
using UnityEngine;

public sealed class CalibrationTunnelWorldTests
{
    private const float Width = 476f;
    private const float Height = 269f;
    private const float Near = 10f;
    private const float Far = 8000f;
    private const int Layer = 30;
    private const int ForegroundLayer = 31;

    private static CalibrationTunnelWorld CreateTunnel(int foregroundLayer = -1)
    {
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Assert.That(unlit, Is.Not.Null);
        return new CalibrationTunnelWorld(Width, Height, Layer, unlit, foregroundLayer);
    }

    private static Transform FindChild(CalibrationTunnelWorld world, string name)
    {
        foreach (Transform t in world.Root.GetComponentsInChildren<Transform>(true))
            if (t.name == name)
                return t;
        return null;
    }

    [Test]
    public void BlocksUseShadedMaterialsAndOnlyGroundedBlocksCastFloorShadows()
    {
        using var tunnel = CreateTunnel(ForegroundLayer);
        var blockShader = Resources.Load<Shader>("TunnelBlock");
        var shadowShader = Resources.Load<Shader>("TunnelShadow");
        Assert.That(blockShader, Is.Not.Null);
        Assert.That(shadowShader, Is.Not.Null);
        int blocks = 0, shadows = 0;
        foreach (var renderer in tunnel.Root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var material = renderer.sharedMaterial;
            if (material.shader == blockShader)
            {
                blocks++;
                Assert.That((Vector3)material.GetVector("_Size"), Is.EqualTo(renderer.transform.localScale));
            }
            if (material.shader == shadowShader)
            {
                shadows++;
                Assert.That(renderer.gameObject.layer, Is.EqualTo(Layer));
                Assert.That(renderer.transform.position.y, Is.EqualTo(-Height / 2f + 1f).Within(0.001f));
            }
        }
        Assert.That(blocks, Is.EqualTo(4));
        Assert.That(shadows, Is.EqualTo(3));
    }

    [Test]
    public void DefaultStateMatchesOriginalThreeBlockTunnel()
    {
        using CalibrationTunnelWorld tunnel = CreateTunnel();
        Assert.That(tunnel.ForegroundEnabled, Is.False);
        Assert.That(tunnel.ForegroundVisible, Is.False);

        Transform fg = FindChild(tunnel, CalibrationTunnelWorld.ForegroundBlockName);
        Assert.That(fg, Is.Not.Null);
        Assert.That(fg.gameObject.activeSelf, Is.False);
        Assert.That(fg.gameObject.layer, Is.EqualTo(Layer));
        Assert.That(Vector3.Distance(fg.position, OffAxisProjection.ToUnity(new Vector3(0, 0, 100))), Is.LessThan(0.001f));

        AssertOriginalBlocks(tunnel);
    }

    [Test]
    public void SeparateForegroundLayerIsolatesForegroundBlockFromTunnelLayer()
    {
        using CalibrationTunnelWorld tunnel = CreateTunnel(ForegroundLayer);
        Assert.That(tunnel, Is.InstanceOf<IForegroundWorld>());

        Transform fg = FindChild(tunnel, CalibrationTunnelWorld.ForegroundBlockName);
        Assert.That(fg, Is.Not.Null);
        Assert.That(fg.gameObject.layer, Is.EqualTo(ForegroundLayer));
        Assert.That(FindChild(tunnel, "Near · 100 mm").gameObject.layer, Is.EqualTo(Layer));
        Assert.That(FindChild(tunnel, "Middle · 500 mm").gameObject.layer, Is.EqualTo(Layer));
        Assert.That(FindChild(tunnel, "Far · 2000 mm").gameObject.layer, Is.EqualTo(Layer));
    }

    [Test]
    public void ToggleEnablesAndRestoresOriginalViewExactly()
    {
        using CalibrationTunnelWorld tunnel = CreateTunnel();
        Transform fg = FindChild(tunnel, CalibrationTunnelWorld.ForegroundBlockName);

        Assert.That(tunnel.ToggleForeground(), Is.True);
        Assert.That(tunnel.UpdateForegroundVisibility(1000f, Near), Is.True);
        Assert.That(tunnel.ForegroundVisible, Is.True);
        Assert.That(fg.gameObject.activeSelf, Is.True);

        Assert.That(tunnel.ToggleForeground(), Is.False);
        Assert.That(tunnel.ForegroundVisible, Is.False);
        Assert.That(fg.gameObject.activeSelf, Is.False);

        AssertOriginalBlocks(tunnel);
    }

    [Test]
    public void NearPlaneSafetyHidesOnlyForegroundBlock()
    {
        using CalibrationTunnelWorld tunnel = CreateTunnel();
        tunnel.SetForegroundEnabled(true);

        // Eye z <= 100 + 12 (half depth) + 10 (near) + 5 (margin) = 127 mm should clip only the foreground block.
        foreach (float unsafeZ in new[] { 127f, 122f, 100f })
        {
            Assert.That(CalibrationTunnelWorld.IsForegroundSafe(unsafeZ, Near), Is.False);
            Assert.That(tunnel.UpdateForegroundVisibility(unsafeZ, Near), Is.False);
            Assert.That(tunnel.ForegroundVisible, Is.False);
            AssertOriginalBlocks(tunnel);
        }

        Assert.That(CalibrationTunnelWorld.IsForegroundSafe(650f, Near), Is.True);
        Assert.That(tunnel.UpdateForegroundVisibility(650f, Near), Is.True);
        Assert.That(tunnel.ForegroundVisible, Is.True);
    }

    [Test]
    public void ForegroundRemainsInsideApertureAcrossStandardViewpoints()
    {
        using CalibrationTunnelWorld tunnel = CreateTunnel();
        Vector3 center = tunnel.ForegroundCenterW;
        Vector3 half = tunnel.ForegroundSizeMm * 0.5f;

        var viewpoints = new[]
        {
            new Vector3(0, 0, 1000),
            new Vector3(-200, 0, 1000),
            new Vector3(200, 0, 1000),
            new Vector3(0, 0, 650),
            TunnelPreview.NaturalEyeMm
        };

        foreach (Vector3 eye in viewpoints)
        {
            Matrix4x4 projection = OffAxisProjection.Build(eye, Width, Height, Near, Far);
            Vector3 cameraUnity = OffAxisProjection.ToUnity(eye);

            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 cornerW = center + new Vector3(sx * half.x, sy * half.y, sz * half.z);
                Vector3 cornerU = OffAxisProjection.ToUnity(cornerW);
                Vector4 clip = projection * new Vector4(
                    cornerU.x - cameraUnity.x,
                    cornerU.y - cameraUnity.y,
                    cameraUnity.z - cornerU.z,
                    1f);

                float ndcX = clip.x / clip.w;
                float ndcY = clip.y / clip.w;
                float ndcZ = clip.z / clip.w;
                Assert.That(Mathf.Abs(ndcX), Is.LessThan(1f), $"ndcX out of aperture for eye {eye}");
                Assert.That(Mathf.Abs(ndcY), Is.LessThan(1f), $"ndcY out of aperture for eye {eye}");
                Assert.That(ndcZ, Is.GreaterThan(-1f).And.LessThan(1f), $"ndcZ out of clip for eye {eye}");
            }
        }
    }

    private static void AssertOriginalBlocks(CalibrationTunnelWorld tunnel)
    {
        CheckBlock(tunnel, "Near · 100 mm", new Vector3(-Width * 0.21f, -Height * 0.24f, -100f),
            new Vector3(Width * 0.16f, Height * 0.52f, 32f), new Color32(255, 172, 88, 255));
        CheckBlock(tunnel, "Middle · 500 mm", new Vector3(Width * 0.04f, -Height * 0.09f, -500f),
            new Vector3(Width * 0.20f, Height * 0.82f, 78f), new Color32(248, 103, 141, 255));
        CheckBlock(tunnel, "Far · 2000 mm", new Vector3(Width * 0.29f, Height * 0.05f, -2000f),
            new Vector3(Width * 0.34f, Height * 1.1f, 150f), new Color32(161, 160, 255, 255));
    }

    private static void CheckBlock(CalibrationTunnelWorld tunnel, string name, Vector3 centerW, Vector3 size, Color32 color)
    {
        Transform block = FindChild(tunnel, name);
        Assert.That(block, Is.Not.Null, name);
        Assert.That(block.gameObject.activeSelf, Is.True, name);
        Assert.That(Vector3.Distance(block.position, OffAxisProjection.ToUnity(centerW)), Is.LessThan(0.001f), name);
        Assert.That(Vector3.Distance(block.localScale, size), Is.LessThan(0.001f), name);
        Color32 actual = block.GetComponent<MeshRenderer>().sharedMaterial.GetColor("_BaseColor");
        Assert.That(actual, Is.EqualTo(color), name);
    }
}
