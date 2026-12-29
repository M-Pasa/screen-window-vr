using System;
using System.IO;
using System.Linq;
using FishTank;
using OpenCvSharp;
using UnityEditor;
using UnityEngine;

// Run from batch mode with a GPU to capture composited beyond-bezel foreground previews.
public static class ForegroundPreview
{
    [MenuItem("FishTank/Render foreground previews")]
    public static void Run()
    {
        const int tunnelLayer = 30;
        const int foregroundLayer = 31;
        const float width = 476f;
        const float height = 269f;
        const float near = 10f;
        const float far = 8000f;
        const int outWidth = 960;
        const int outHeight = 540;

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Shader compositeShader = Shader.Find("Hidden/FishTank/WindowComposite");
        if (unlit == null || compositeShader == null)
            throw new InvalidOperationException("Required shaders not found.");

        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        CameraProfile profile = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));

        string directory = Path.GetFullPath("Library/ForegroundPreview");
        Directory.CreateDirectory(directory);

        var tunnelHost = new GameObject("Preview tunnel camera");
        var tunnelCam = tunnelHost.AddComponent<Camera>();
        tunnelCam.enabled = false;
        tunnelCam.clearFlags = CameraClearFlags.SolidColor;
        tunnelCam.cullingMask = 1 << tunnelLayer;
        tunnelCam.nearClipPlane = near;
        tunnelCam.farClipPlane = far;
        tunnelCam.allowHDR = false;
        tunnelCam.allowMSAA = false;

        var fgHost = new GameObject("Preview foreground camera");
        var fgCam = fgHost.AddComponent<Camera>();
        fgCam.enabled = false;
        fgCam.clearFlags = CameraClearFlags.SolidColor;
        fgCam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        fgCam.cullingMask = 1 << foregroundLayer;
        fgCam.nearClipPlane = near;
        fgCam.farClipPlane = far;
        fgCam.allowHDR = false;
        fgCam.allowMSAA = false;

        int tunnelTexHeight = Mathf.RoundToInt(960f * height / width);
        var tunnelTarget = new RenderTexture(960, tunnelTexHeight, 24);
        var fgTarget = new RenderTexture(outWidth, outHeight, 24, RenderTextureFormat.ARGB32);
        var compositeTarget = new RenderTexture(outWidth, outHeight, 0, RenderTextureFormat.ARGB32);
        var cameraBg = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false);
        var outputPixels = new Texture2D(outWidth, outHeight, TextureFormat.RGB24, false);
        var compositeMat = new Material(compositeShader);

        tunnelCam.targetTexture = tunnelTarget;
        fgCam.targetTexture = fgTarget;
        RenderTexture oldActive = RenderTexture.active;

        using var tunnel = new CalibrationTunnelWorld(width, height, tunnelLayer, unlit, foregroundLayer);
        try
        {
            tunnel.SetActive(true);
            tunnelCam.backgroundColor = tunnel.BackgroundColor;

            Vector3[] screenCornersW =
            {
                new Vector3(-width * 0.5f,  height * 0.5f, 0f),
                new Vector3( width * 0.5f,  height * 0.5f, 0f),
                new Vector3( width * 0.5f, -height * 0.5f, 0f),
                new Vector3(-width * 0.5f, -height * 0.5f, 0f)
            };
            Vector3[] bezelCornersW =
            {
                new Vector3(-width * 0.5f - 22f,  height * 0.5f + 22f, 0f),
                new Vector3( width * 0.5f + 22f,  height * 0.5f + 22f, 0f),
                new Vector3( width * 0.5f + 22f, -height * 0.5f - 22f, 0f),
                new Vector3(-width * 0.5f - 22f, -height * 0.5f - 22f, 0f)
            };

            Point2f ProjectCorner(double[,] r, Vector3 eye, Vector3 ptW)
            {
                Vector3 d = ptW - eye;
                double xc = r[0, 0] * d.x + r[0, 1] * d.y + r[0, 2] * d.z;
                double yc = r[1, 0] * d.x + r[1, 1] * d.y + r[1, 2] * d.z;
                double zc = r[2, 0] * d.x + r[2, 1] * d.y + r[2, 2] * d.z;
                return new Point2f(
                    (float)(profile.K[0][0] * (xc / zc) + profile.K[0][2]),
                    (float)(profile.K[1][1] * (yc / zc) + profile.K[1][2]));
            }

            bool greenScreen = false;
            void BuildSyntheticRoomBackground(Point2f[] screenPx, Point2f[] bezelPx)
            {
                using var bg = new Mat(outHeight, outWidth, MatType.CV_8UC4, new Scalar(72, 74, 78, 255));
                float sx = (float)outWidth / profile.Width;
                float sy = (float)outHeight / profile.Height;
                Point[] bezelPoly = bezelPx.Select(p => new Point(Mathf.RoundToInt(p.X * sx), Mathf.RoundToInt(p.Y * sy))).ToArray();
                Point[] screenPoly = screenPx.Select(p => new Point(Mathf.RoundToInt(p.X * sx), Mathf.RoundToInt(p.Y * sy))).ToArray();
                Cv2.FillConvexPoly(bg, bezelPoly, new Scalar(24, 26, 30, 255));
                Cv2.Polylines(bg, new[] { screenPoly }, true, new Scalar(235, 235, 235, 255), 2, LineTypes.AntiAlias);
                if (greenScreen)
                {
                    // A camera-space occluder crosses the bezel and the block.
                    Cv2.FillConvexPoly(bg, screenPoly, new Scalar(28,197,39,255));
                    var skin = new Scalar(205,136,96,255);
                    Cv2.Rectangle(bg,new Point(449,295),new Point(526,539),skin,-1);
                    Cv2.Circle(bg,new Point(487,309),63,skin,-1);
                    for (int finger=0; finger<4; ++finger)
                    {
                        int x = 443 + finger*29;
                        Cv2.Line(bg,new Point(x,290),new Point(x,184+Math.Abs(1-finger)*18),skin,24);
                    }
                    Cv2.Line(bg,new Point(450,319),new Point(400,262),skin,30);
                    Cv2.Rectangle(bg,new Point(20,20),new Point(50,50),new Scalar(28,197,39,255),-1);
                }
                cameraBg.LoadRawTextureData(bg.Data, outWidth * outHeight * 4);
                cameraBg.Apply(false);
            }

            IForegroundWorld foreground = tunnel;
            byte[] Capture(string name, Vector3 eye, Vector3 lookTarget, out Point2f[] screenPx)
            {
                double[,] r = FullCameraProjection.LookAtRotationWtoC(eye, lookTarget);
                screenPx = screenCornersW.Select(c => ProjectCorner(r, eye, c)).ToArray();
                Point2f[] bezelPx = bezelCornersW.Select(c => ProjectCorner(r, eye, c)).ToArray();
                BuildSyntheticRoomBackground(screenPx, bezelPx);

                bool visibleFg = foreground.UpdateForegroundVisibility(eye.z, near);
                tunnelHost.transform.position = OffAxisProjection.ToUnity(eye);
                tunnelCam.projectionMatrix = OffAxisProjection.Build(eye, width, height, near, far);
                tunnelCam.Render();

                if (visibleFg)
                {
                    FullCameraProjection.TryConfigure(fgCam, r, eye, profile, near, far);
                    fgCam.Render();
                }

                if (!ScreenHomography.TryBuild(screenPx, profile.Width, profile.Height, out Matrix4x4 warp))
                    throw new InvalidOperationException($"Homography failed for {name}");

                compositeMat.SetTexture("_TunnelTex", tunnelTarget);
                compositeMat.SetTexture("_ForegroundTex", visibleFg ? fgTarget : null);
                compositeMat.SetMatrix("_CameraToTunnel", warp);
                compositeMat.SetFloat("_UsePortal", 1f);
                compositeMat.SetFloat("_CornerColors", 0f);
                compositeMat.SetFloat("_UseForeground", visibleFg ? 1f : 0f);
                Graphics.Blit(cameraBg, compositeTarget, compositeMat, 0);

                RenderTexture.active = compositeTarget;
                outputPixels.ReadPixels(new UnityEngine.Rect(0, 0, outWidth, outHeight), 0, 0, false);
                outputPixels.Apply(false);
                RenderTexture.active = oldActive;
                byte[] png = outputPixels.EncodeToPNG();
                File.WriteAllBytes(Path.Combine(directory, name + ".png"), png);
                return png;
            }

            float GreenCentroidX(Texture2D tex)
            {
                Color32[] data = tex.GetPixels32();
                double sumX = 0;
                int count = 0;
                for (int y = 0; y < outHeight; y++)
                {
                    for (int x = 0; x < outWidth; x++)
                    {
                        Color32 c = data[y * outWidth + x];
                        if (c.g > c.r + 40 && c.g > c.b + 40)
                        {
                            sumX += x;
                            count++;
                        }
                    }
                }
                return count > 0 ? (float)(sumX / count) : -1f;
            }

            int CountGreenOutsideScreen(Texture2D tex, Point2f[] screenPx)
            {
                Color32[] data = tex.GetPixels32();
                float sx = (float)outWidth / profile.Width;
                float sy = (float)outHeight / profile.Height;
                Point2f[] poly = screenPx.Select(p => new Point2f(p.X * sx, p.Y * sy)).ToArray();
                int outside = 0;
                for (int yTop = 0; yTop < outHeight; yTop++)
                {
                    int yTex = outHeight - 1 - yTop;
                    for (int x = 0; x < outWidth; x++)
                    {
                        Color32 c = data[yTex * outWidth + x];
                        if (c.g > c.r + 40 && c.g > c.b + 40)
                        {
                            if (Cv2.PointPolygonTest(poly, new Point2f(x, yTop), false) < 0)
                                outside++;
                        }
                    }
                }
                return outside;
            }

            var viewpoints = new (string name, Vector3 eye, Vector3 target)[]
            {
                ("center", new Vector3(0, 0, 1000), Vector3.zero),
                ("left", new Vector3(-200, 0, 1000), Vector3.zero),
                ("right", new Vector3(200, 0, 1000), Vector3.zero),
                ("close", new Vector3(0, 0, 650), Vector3.zero),
                ("natural", TunnelPreview.NaturalEyeMm, Vector3.zero)
            };

            byte[] baselineCenter = Capture("baseline-center", viewpoints[0].eye, viewpoints[0].target, out _);

            tunnel.SetForegroundEnabled(true);
            float leftCentroid = -1f, centerCentroid = -1f, rightCentroid = -1f;
            foreach (var (name, eye, target) in viewpoints)
            {
                Capture("foreground-" + name, eye, target, out _);
                if (name == "left") leftCentroid = GreenCentroidX(outputPixels);
                else if (name == "center") centerCentroid = GreenCentroidX(outputPixels);
                else if (name == "right") rightCentroid = GreenCentroidX(outputPixels);
            }

            Capture("foreground-partial-beyond", new Vector3(40f, 420f, 520f), Vector3.zero, out Point2f[] partialScreenPx);
            int partialOutside = CountGreenOutsideScreen(outputPixels, partialScreenPx);

            Capture("foreground-frame1503", new Vector3(55.9335f, 604.8614f, 471.0011f), new Vector3(0f, -40f, 0f), out Point2f[] f1503ScreenPx);
            int f1503Outside = CountGreenOutsideScreen(outputPixels, f1503ScreenPx);

            Capture("foreground-near-clipped", new Vector3(0, 0, 120), Vector3.zero, out _);
            float nearClippedCentroid = GreenCentroidX(outputPixels);

            tunnel.SetForegroundEnabled(false);
            byte[] restoredCenter = Capture("restored-center", viewpoints[0].eye, viewpoints[0].target, out _);
            bool exactRestore = baselineCenter != null && baselineCenter.SequenceEqual(restoredCenter);

            greenScreen = true;
            compositeMat.SetFloat("_ChromaKey",1);
            void KeyCapture(string name) => Capture(name,viewpoints[0].eye,Vector3.zero,out _);
            Color32 Pixel(int x,int top) => outputPixels.GetPixel(x,outHeight-1-top);
            KeyCapture("key-hand");
            Color32 hand = Pixel(487,290), portal = Pixel(320,300), outside = Pixel(30,30);
            if (hand.r < 180 || hand.b > 120 || portal.g > 170 || outside.g < 180)
                throw new InvalidOperationException($"Green key failed: hand {hand}, tunnel {portal}, exterior {outside}");
            tunnel.SetForegroundEnabled(true);
            KeyCapture("key-block");
            Color32 block = Pixel(487,333);
            if (block.g < block.r + 40 || block.g < block.b + 40 || !Pixel(470,410).Equals(hand))
                throw new InvalidOperationException($"Foreground order failed: {block}");
            tunnel.SetForegroundEnabled(false);
            compositeMat.SetFloat("_ChromaKey",0);
            greenScreen = false;
            if (!baselineCenter.SequenceEqual(Capture("key-restored",viewpoints[0].eye,Vector3.zero,out _)))
                throw new InvalidOperationException("Disabling the green key changed the original composite.");
            Debug.Log("[ForegroundPreview] Green key, hand, exterior, foreground and restoration passed.");

            tunnel.SetActive(false);
            using var istanbul = new IstanbulWorld(tunnelLayer,width,height,foregroundLayer);
            istanbul.SetActive(true);
            foreground = istanbul;
            tunnelCam.backgroundColor = istanbul.BackgroundColor;
            fgTarget.Release();
            fgTarget.width = 1920;
            fgTarget.height = 1080;
            tunnelTarget.Release();
            tunnelTarget.width = 1920;
            tunnelTarget.height = Mathf.RoundToInt(1920*height/width);
            var natural = TunnelPreview.NaturalEyeMm;
            var beforeTea = Capture("tea-off",natural,Vector3.zero,out _);
            istanbul.SetForegroundEnabled(true);
            foreach (var (name,eye,target) in viewpoints)
                Capture("tea-"+name,eye,target,out _);
            Capture("tea-framed",natural,new Vector3(0,-48,0),out _);
            Capture("tea-low",new Vector3(145,-58,510),new Vector3(128,-90,0),out _);
            Capture("tea-angle",new Vector3(-380,230,940),new Vector3(0,-48,0),out _);
            if (!istanbul.ForegroundVisible || istanbul.UpdateForegroundVisibility(120,near))
                throw new InvalidOperationException("Tea shelf visibility or near guard failed.");
            istanbul.SetForegroundEnabled(false);
            if (!beforeTea.SequenceEqual(Capture("tea-restored",natural,Vector3.zero,out _)))
                throw new InvalidOperationException("Tea toggle did not restore the original table.");

            Debug.Log($"[ForegroundPreview] Directory: {directory} on {SystemInfo.graphicsDeviceName}");
            Debug.Log($"[ForegroundPreview] Green centroid X (px): left={leftCentroid:F1}, center={centerCentroid:F1}, right={rightCentroid:F1}, nearClipped={nearClippedCentroid:F1}");
            Debug.Log($"[ForegroundPreview] Green pixels outside screen: partial={partialOutside}, frame1503={f1503Outside}");
            Debug.Log($"[ForegroundPreview] Baseline restored bit-for-bit: {exactRestore}");

            if (!(leftCentroid > centerCentroid && centerCentroid > rightCentroid && rightCentroid > 0))
                throw new InvalidOperationException($"Expected reversed parallax left>center>right, got {leftCentroid:F1}, {centerCentroid:F1}, {rightCentroid:F1}");
            if (f1503Outside <= 0)
                throw new InvalidOperationException($"Expected Frame 1503 green block to extend outside the screen quad, got {f1503Outside} pixels.");
            if (nearClippedCentroid >= 0)
                throw new InvalidOperationException($"Expected near-clipped foreground block to be hidden, but found green centroid {nearClippedCentroid:F1}");
            if (!exactRestore)
                throw new InvalidOperationException("Restored baseline center render did not match original baseline bit-for-bit.");
        }
        finally
        {
            RenderTexture.active = oldActive;
            UnityEngine.Object.DestroyImmediate(tunnelHost);
            UnityEngine.Object.DestroyImmediate(fgHost);
            UnityEngine.Object.DestroyImmediate(tunnelTarget);
            UnityEngine.Object.DestroyImmediate(fgTarget);
            UnityEngine.Object.DestroyImmediate(compositeTarget);
            UnityEngine.Object.DestroyImmediate(cameraBg);
            UnityEngine.Object.DestroyImmediate(outputPixels);
            UnityEngine.Object.DestroyImmediate(compositeMat);
        }
    }
}
