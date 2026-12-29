using System.IO;
using FishTank;
using UnityEditor;
using UnityEngine;

public static class IstanbulPreview
{
    [MenuItem("FishTank/Render Istanbul previews")]
    public static void Run()
    {
        Render(476,269,"");
        Render(284.73f,133.61f,"laptop-");
    }

    private static void Render(float width, float height, string prefix)
    {
        const int layer = 30;
        var directory = Path.GetFullPath("Library/IstanbulPreview");
        Directory.CreateDirectory(directory);
        var host = new GameObject("Istanbul preview camera");
        var camera = host.AddComponent<Camera>();
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.cullingMask = 1 << layer;
        camera.nearClipPlane = 10;
        camera.farClipPlane = 8000;
        camera.allowHDR = camera.allowMSAA = false;
        var target = BelfryWorld.CreateTarget(width,height);
        var resolved = new RenderTexture(960,Mathf.RoundToInt(960*height/width),0);
        var pixels = new Texture2D(960,resolved.height,TextureFormat.RGB24,false);
        camera.targetTexture = target;
        var old = RenderTexture.active;
        using var world = new IstanbulWorld(layer,width,height);
        try
        {
            world.SetActive(true);
            camera.backgroundColor = world.BackgroundColor;
            void Draw(Vector3 eye, double time)
            {
                world.UpdateWorld(time);
                host.transform.position = OffAxisProjection.ToUnity(eye);
                camera.projectionMatrix = OffAxisProjection.Build(eye,width,height,10,8000);
                camera.Render();
            }
            void Read()
            {
                Graphics.Blit(target,resolved);
                RenderTexture.active = resolved;
                pixels.ReadPixels(new Rect(0,0,960,resolved.height),0,0,false);
                RenderTexture.active = old;
            }
            void Capture(string name, Vector3 eye, double t=0)
            {
                Draw(eye,t);
                Read();
                File.WriteAllBytes(Path.Combine(directory,prefix+name+".png"),pixels.EncodeToPNG());
            }
            Capture("natural", TunnelPreview.NaturalEyeMm);
            Capture("center", new Vector3(0,0,1000));
            Capture("left", new Vector3(-200,0,1000),21.5);
            Capture("right", new Vector3(200,0,1000),21.5);
            Capture("close", new Vector3(0,0,650));
            Capture("passing",TunnelPreview.NaturalEyeMm,21.5);
            Capture("frame3556",new Vector3(530.36f,199.39f,810.80f));
            Capture("opposite",new Vector3(-530.36f,199.39f,810.80f));
            Capture("high",new Vector3(-24.64f,757.04f,341.30f));
            Capture("low",new Vector3(0,-364,620));
            Debug.Log($"Istanbul previews in {directory} on {SystemInfo.graphicsDeviceName}");
            if (!Application.isBatchMode || prefix.Length>0) return;
            for (int i=0; i<25; i++) Draw(new Vector3(0,0,800), i/30.0);
            Read();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            const int frames = 360;
            for (int i=0;i<frames;i++)
                Draw(new Vector3(200*Mathf.Sin(i*.04f),80*Mathf.Cos(i*.07f),850), i/30.0);
            Read();
            timer.Stop();
            Debug.Log($"Istanbul draw benchmark {frames} frames in {timer.Elapsed.TotalSeconds:F3}s, {frames/timer.Elapsed.TotalSeconds:F2} FPS");
            BelfryPreview.SyntheticComposite(Draw,target,directory,"Istanbul");
        }
        finally
        {
            RenderTexture.active = old;
            Object.DestroyImmediate(host);
            Object.DestroyImmediate(target);
            Object.DestroyImmediate(resolved);
            Object.DestroyImmediate(pixels);
        }
    }
}
