using System;
using System.IO;
using FishTank;
using UnityEditor;
using OpenCvSharp;
using OpenCvSharp.Aruco;
using Rect = UnityEngine.Rect;
using UnityEngine;

// Run from batch mode with a GPU. This isolates off-axis rendering from camera capture.
public static class BelfryPreview
{
    [MenuItem("FishTank/Render belfry previews")]
    public static void Run()
    {
        const int layer = 30;
        var directory = Path.GetFullPath("Library/BelfryPreview");
        Directory.CreateDirectory(directory);
        var host = new GameObject("Belfry preview camera");
        var camera = host.AddComponent<Camera>();
        camera.enabled = false;
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.cullingMask = 1 << layer;
        camera.nearClipPlane = 10;
        camera.farClipPlane = 8000;
        camera.allowHDR = camera.allowMSAA = false;
        var target = BelfryWorld.CreateTarget(476,269);
        var resolved = new RenderTexture(960,543,0);
        var pixels = new Texture2D(960, 543, TextureFormat.RGB24, false);
        camera.targetTexture = target;
        var old = RenderTexture.active;
        using var world = new BelfryWorld(layer);
        try
        {
            world.SetActive(true);
            camera.backgroundColor = world.BackgroundColor;
            void Draw(Vector3 eye, double time)
            {
                world.UpdateWorld(time);
                host.transform.position = OffAxisProjection.ToUnity(eye);
                camera.projectionMatrix = OffAxisProjection.Build(eye,476,269,10,8000);
                camera.Render();
            }
            void Read()
            {
                Graphics.Blit(target,resolved);
                RenderTexture.active = resolved;
                pixels.ReadPixels(new Rect(0,0,960,543),0,0,false);
                RenderTexture.active = old;
            }
            void Capture(string name, Vector3 eye, double t)
            {
                Draw(eye,t);
                Read();
                File.WriteAllBytes(Path.Combine(directory,name+".png"),pixels.EncodeToPNG());
            }
            Capture("natural", TunnelPreview.NaturalEyeMm,0);
            Capture("frame4363", new Vector3(-66.273f,199.751f,829.517f),0);
            Capture("center", new Vector3(0,0,1000),0);
            Capture("left", new Vector3(-200,0,1000),1);
            Capture("right", new Vector3(200,0,1000),2);
            Capture("close", new Vector3(0,0,650),3.8);
            Capture("high", new Vector3(0,120,1000),5);
            Debug.Log($"Belfry previews in {directory} on {SystemInfo.graphicsDeviceName}");
            if (!Application.isBatchMode) return;
            for (int i=0; i<25; i++) Draw(new Vector3(0,0,800), i/30.0);
            Read();
            var timer = System.Diagnostics.Stopwatch.StartNew();
            const int frames = 360;
            for (int i=0;i<frames;i++)
                Draw(new Vector3(200*Mathf.Sin(i*.04f),80*Mathf.Cos(i*.07f),850), i/30.0);
            Read();
            timer.Stop();
            Debug.Log($"Belfry draw benchmark {frames} frames in {timer.Elapsed.TotalSeconds:F3}s, {frames/timer.Elapsed.TotalSeconds:F2} FPS");
            SyntheticComposite(Draw,target,directory);
        }
        finally
        {
            RenderTexture.active = old;
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(resolved);
            UnityEngine.Object.DestroyImmediate(pixels);
        }
    }

    // Synthetic 1080p input isolates detection, pose, upload and composition from USB delivery.
    internal static void SyntheticComposite(Action<Vector3,double> draw, RenderTexture target, string directory, string label = "Belfry")
    {
        string configs = Profiles.DirectoryFor(Application.dataPath,true);
        var window = Profiles.LoadWindow(Path.Combine(configs,"window_config.json"));
        string path = Path.Combine(directory,"synthetic.json");
        File.WriteAllText(path,File.ReadAllText(Path.Combine(configs,"camera_intrinsics.template.json"))
            .Replace("1000.0","2400.0").Replace("\"num_frames_used\": 0","\"num_frames_used\": 25"));
        using var tracker = new WindowPoseTracker(Profiles.LoadCamera(path),window);
        using var dict = CvAruco.GetPredefinedDictionary(PredefinedDictionaryType.Dict4X4_50);
        using var source = new Mat(1080,1920,MatType.CV_8UC1,Scalar.All(197));
        foreach (var m in window.Tracker.Markers)
        {
            int x = 960 + (int)Math.Round(m.CenterMm[0]*2.4);
            int y = 540 - (int)Math.Round(m.CenterMm[1]*2.4);
            using var region = new Mat(source,new OpenCvSharp.Rect(x-36,y-36,72,72));
            dict.GenerateImageMarker(m.Id,72,region,1);
        }
        using var input = new Mat();
        using var rgba = new Mat();
        using var gray = new Mat();
        Cv2.CvtColor(source,input,ColorConversionCodes.GRAY2RGBA);
        var upload = new Texture2D(1920,1080,TextureFormat.RGBA32,false);
        var output = new RenderTexture(1920,1080,0);
        var material = new Material(Shader.Find("Hidden/FishTank/WindowComposite"));
        var filter = new EyeFilter();
        var original = RenderTexture.active;
        try
        {
            material.SetTexture("_TunnelTex",target);
            material.SetFloat("_UsePortal",1);
            var timer = new System.Diagnostics.Stopwatch();
            const int frames = 360;
            for (int i=-30;i<frames;i++)
            {
                if (i==0) timer.Start();
                double time = (i+30)/30.0;
                int offset = (int)(118*Math.Sin(i*.04));
                using var crop = new Mat(input,new OpenCvSharp.Rect(128+offset,0,1664,1080));
                Cv2.CopyMakeBorder(crop,rgba,0,128,0,128,BorderTypes.Replicate | BorderTypes.Isolated);
                Cv2.CvtColor(rgba,gray,ColorConversionCodes.RGBA2GRAY);
                tracker.Detect(gray,out var corners,out var ids);
                var pose = tracker.Estimate(corners,ids,time,out int count);
                if (pose==null || count<6 || !ScreenHomography.TryBuild(pose.ScreenPixels,1920,1080,out var warp))
                    throw new InvalidOperationException($"Synthetic tracking failed on frame {i} with {count} markers.");
                var eye = filter.Filter(pose.EyeMm,time);
                upload.LoadRawTextureData(rgba.Data,1920*1080*4);
                upload.Apply(false);
                draw(new Vector3((float)eye.X,(float)eye.Y,(float)eye.Z),time);
                material.SetMatrix("_CameraToTunnel",warp);
                Graphics.Blit(upload,output,material);
                RenderTexture.active = original;
            }
            UnityEngine.Rendering.AsyncGPUReadback.Request(output).WaitForCompletion();
            timer.Stop();
            Debug.Log($"{label} synthetic composite benchmark {frames} valid frames in {timer.Elapsed.TotalSeconds:F3}s, {frames/timer.Elapsed.TotalSeconds:F2} FPS");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(upload);
            UnityEngine.Object.DestroyImmediate(output);
            UnityEngine.Object.DestroyImmediate(material);
        }
    }
}
