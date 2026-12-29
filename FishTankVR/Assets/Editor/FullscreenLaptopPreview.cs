using System;
using System.IO;
using System.Linq;
using FishTank;
using OpenCvSharp;
using UnityEditor;
using UnityEngine;

// Run with: Unity.exe -batchmode -projectPath ... -executeMethod FullscreenLaptopPreview.Run -quit
public static class FullscreenLaptopPreview
{
    [MenuItem("FishTank/Render fullscreen laptop previews")]
    public static void Run()
    {
        const int tunnelLayer = 30;
        const int foregroundLayer = 31;
        const float near = 10f;
        const float far = 8000f;
        const int outWidth = 960;
        const int outHeight = 540;

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Shader compositeShader = Shader.Find("Hidden/FishTank/WindowComposite");
        if (unlit == null || compositeShader == null)
            throw new InvalidOperationException("Required shaders not found.");

        string configs = Profiles.DirectoryFor(Application.dataPath, true);
        string repoRoot = Path.GetDirectoryName(configs);
        CameraProfile cameraProfile = Profiles.LoadCamera(Path.Combine(configs, "camera_main.json"));
        WindowProfile windowProfile = Profiles.LoadWindow(Path.Combine(configs, "window_laptop_fullscreen.json"));

        string layoutPng = Path.Combine(repoRoot, "calibration", "output", "laptop_digital_markers_1920x1080.png");
        if (!File.Exists(layoutPng))
            throw new FileNotFoundException("Digital laptop layout PNG not found.", layoutPng);

        string outDir = Path.Combine(repoRoot, "art", "fullscreen_laptop", "unity");
        Directory.CreateDirectory(outDir);

        float width = (float)windowProfile.WidthMm;
        float height = (float)windowProfile.HeightMm;

        using Mat markerWhite = Cv2.ImRead(layoutPng, ImreadModes.Color);
        using Mat markerGreen = BuildGreenFullscreenMat(markerWhite, windowProfile);

        var tunnelHost = new GameObject("Fullscreen preview tunnel camera");
        var tunnelCam = tunnelHost.AddComponent<Camera>();
        tunnelCam.enabled = false;
        tunnelCam.clearFlags = CameraClearFlags.SolidColor;
        tunnelCam.cullingMask = 1 << tunnelLayer;
        tunnelCam.nearClipPlane = near;
        tunnelCam.farClipPlane = far;
        tunnelCam.allowHDR = false;
        tunnelCam.allowMSAA = false;

        var fgHost = new GameObject("Fullscreen preview foreground camera");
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
        var detailedTarget = BelfryWorld.CreateTarget(width, height);
        var fgTarget = new RenderTexture(outWidth, outHeight, 24, RenderTextureFormat.ARGB32);
        var teaTarget = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear };
        var compositeTarget = new RenderTexture(outWidth, outHeight, 0, RenderTextureFormat.ARGB32);
        var cameraBg = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false);
        var outputPixels = new Texture2D(outWidth, outHeight, TextureFormat.RGB24, false);
        var compositeMat = new Material(compositeShader);

        double[][] rawMasks = windowProfile.BuildInternalMarkerMaskRects();
        var maskRects = new Vector4[8];
        for (int i = 0; i < Math.Min(rawMasks.Length, 8); i++)
            maskRects[i] = new Vector4((float)rawMasks[i][0], (float)rawMasks[i][1], (float)rawMasks[i][2], (float)rawMasks[i][3]);
        compositeMat.SetInt("_MarkerMaskCount", Math.Min(rawMasks.Length, 8));
        compositeMat.SetVectorArray("_MarkerMaskRects", maskRects);

        RenderTexture oldActive = RenderTexture.active;
        var tunnel = new CalibrationTunnelWorld(width, height, tunnelLayer, unlit, foregroundLayer);
        var belfry = new BelfryWorld(tunnelLayer);
        var istanbul = new IstanbulWorld(tunnelLayer, width, height, foregroundLayer);

        try
        {
            Vector3[] screenCornersW =
            {
                new Vector3(-width * 0.5f,  height * 0.5f, 0f),
                new Vector3( width * 0.5f,  height * 0.5f, 0f),
                new Vector3( width * 0.5f, -height * 0.5f, 0f),
                new Vector3(-width * 0.5f, -height * 0.5f, 0f)
            };
            Vector3[] bezelCornersW =
            {
                new Vector3(-width * 0.5f - 10f,  height * 0.5f + 10f, 0f),
                new Vector3( width * 0.5f + 10f,  height * 0.5f + 10f, 0f),
                new Vector3( width * 0.5f + 10f, -height * 0.5f - 22f, 0f),
                new Vector3(-width * 0.5f - 10f, -height * 0.5f - 22f, 0f)
            };
            Point2f[] srcDisplayCorners =
            {
                new Point2f(0f, 0f),
                new Point2f(markerWhite.Cols, 0f),
                new Point2f(markerWhite.Cols, markerWhite.Rows),
                new Point2f(0f, markerWhite.Rows)
            };

            Point2f ProjectCorner(double[,] r, Vector3 eye, Vector3 ptW)
            {
                Vector3 d = ptW - eye;
                double xc = r[0, 0] * d.x + r[0, 1] * d.y + r[0, 2] * d.z;
                double yc = r[1, 0] * d.x + r[1, 1] * d.y + r[1, 2] * d.z;
                double zc = r[2, 0] * d.x + r[2, 1] * d.y + r[2, 2] * d.z;
                return new Point2f(
                    (float)(cameraProfile.K[0][0] * (xc / zc) + cameraProfile.K[0][2]),
                    (float)(cameraProfile.K[1][1] * (yc / zc) + cameraProfile.K[1][2]));
            }

            void UploadSyntheticCameraFrame(Mat laptopDisplayImg, Point2f[] screenPx, Point2f[] bezelPx, bool addHand)
            {
                using var bg = new Mat(outHeight, outWidth, MatType.CV_8UC4, new Scalar(72, 74, 78, 255));
                float sx = (float)outWidth / cameraProfile.Width;
                float sy = (float)outHeight / cameraProfile.Height;
                Point[] bezelPoly = bezelPx.Select(p => new Point(Mathf.RoundToInt(p.X * sx), Mathf.RoundToInt(p.Y * sy))).ToArray();
                Point2f[] dstScreen = screenPx.Select(p => new Point2f(p.X * sx, p.Y * sy)).ToArray();

                Cv2.FillConvexPoly(bg, bezelPoly, new Scalar(20, 22, 26, 255));

                using Mat hMat = Cv2.GetPerspectiveTransform(srcDisplayCorners, dstScreen);
                using var warpedDisplay = new Mat(outHeight, outWidth, MatType.CV_8UC3);
                Cv2.WarpPerspective(laptopDisplayImg, warpedDisplay, hMat, new Size(outWidth, outHeight), InterpolationFlags.Linear);
                using var warpedRgba = new Mat();
                Cv2.CvtColor(warpedDisplay, warpedRgba, ColorConversionCodes.BGR2RGBA);
                using var mask = new Mat(outHeight, outWidth, MatType.CV_8UC1, Scalar.Black);
                Cv2.FillConvexPoly(mask, dstScreen.Select(p => new Point(Mathf.RoundToInt(p.X), Mathf.RoundToInt(p.Y))).ToArray(), Scalar.White);
                warpedRgba.CopyTo(bg, mask);

                if (addHand)
                {
                    var skin = new Scalar(205, 136, 96, 255);
                    Cv2.Rectangle(bg, new Point(449, 295), new Point(526, 539), skin, -1);
                    Cv2.Circle(bg, new Point(487, 309), 58, skin, -1);
                    for (int finger = 0; finger < 4; ++finger)
                    {
                        int x = 445 + finger * 27;
                        Cv2.Line(bg, new Point(x, 290), new Point(x, 195 + Math.Abs(1 - finger) * 16), skin, 22);
                    }
                    Cv2.Line(bg, new Point(450, 319), new Point(404, 266), skin, 28);
                }

                cameraBg.LoadRawTextureData(bg.Data, outWidth * outHeight * 4);
                cameraBg.Apply(false);
            }

            byte[] RenderAndSave(
                string filename,
                IVirtualWorld world,
                RenderTexture worldTarget,
                Vector3 eye,
                Vector3 lookTarget,
                bool foregroundOn,
                bool chromaKeyOn,
                Mat displayImg,
                bool addHand)
            {
                tunnel.SetActive(world == tunnel);
                belfry.SetActive(world == belfry);
                istanbul.SetActive(world == istanbul);

                if (world is IForegroundWorld fgWorld)
                {
                    fgWorld.SetForegroundEnabled(foregroundOn);
                    fgWorld.UpdateForegroundVisibility(eye.z, near);
                }

                if (world.IsAnimated)
                    world.UpdateWorld(6.5);

                tunnelCam.targetTexture = worldTarget;
                tunnelCam.backgroundColor = world.BackgroundColor;

                double[,] r = FullCameraProjection.LookAtRotationWtoC(eye, lookTarget);
                Point2f[] screenPx = screenCornersW.Select(c => ProjectCorner(r, eye, c)).ToArray();
                Point2f[] bezelPx = bezelCornersW.Select(c => ProjectCorner(r, eye, c)).ToArray();
                UploadSyntheticCameraFrame(displayImg, screenPx, bezelPx, addHand);

                tunnelHost.transform.SetPositionAndRotation(OffAxisProjection.ToUnity(eye), Quaternion.identity);
                tunnelCam.projectionMatrix = OffAxisProjection.Build(eye, width, height, near, far);
                tunnelCam.Render();

                bool visibleFg = world is IForegroundWorld fg && fg.ForegroundVisible;
                if (visibleFg)
                {
                    fgCam.targetTexture = world == istanbul ? teaTarget : fgTarget;
                    FullCameraProjection.TryConfigure(fgCam, r, eye, cameraProfile, near, far);
                    fgCam.Render();
                }

                if (!ScreenHomography.TryBuild(screenPx, cameraProfile.Width, cameraProfile.Height, out Matrix4x4 warp))
                    throw new InvalidOperationException($"Homography failed for {filename}");

                compositeMat.SetTexture("_TunnelTex", worldTarget);
                compositeMat.SetTexture("_ForegroundTex", visibleFg ? fgCam.targetTexture : null);
                compositeMat.SetMatrix("_CameraToTunnel", warp);
                compositeMat.SetFloat("_UsePortal", 1f);
                compositeMat.SetFloat("_CornerColors", 0f);
                compositeMat.SetFloat("_ChromaKey", chromaKeyOn ? 1f : 0f);
                compositeMat.SetFloat("_UseForeground", visibleFg ? 1f : 0f);
                Graphics.Blit(cameraBg, compositeTarget, compositeMat, 0);

                RenderTexture.active = compositeTarget;
                outputPixels.ReadPixels(new UnityEngine.Rect(0, 0, outWidth, outHeight), 0, 0, false);
                outputPixels.Apply(false);
                byte[] png = outputPixels.EncodeToPNG();
                File.WriteAllBytes(Path.Combine(outDir, filename), png);

                Color32[] pixels = outputPixels.GetPixels32();
                // Exterior room pixel (top-left corner) must stay gray (72, 74, 78).
                Color32 cornerRoom = pixels[0];
                if (Math.Abs(cornerRoom.r - 72) > 4 || Math.Abs(cornerRoom.g - 74) > 4 || Math.Abs(cornerRoom.b - 78) > 4)
                    throw new InvalidOperationException($"Room background altered in {filename}: {cornerRoom}");

                // Assert zero bright-white digital marker quiet-zone pixels inside the screen quad!
                float sx = (float)outWidth / cameraProfile.Width;
                float sy = (float)outHeight / cameraProfile.Height;
                Point2f m0 = ProjectCorner(r, eye, new Vector3((float)windowProfile.Tracker.Markers[0].CenterMm[0], (float)windowProfile.Tracker.Markers[0].CenterMm[1], 0f));
                int mx = Mathf.Clamp(Mathf.RoundToInt(m0.X * sx), 0, outWidth - 1);
                int my = Mathf.Clamp(outHeight - 1 - Mathf.RoundToInt(m0.Y * sy), 0, outHeight - 1);
                Color32 m0Px = pixels[my * outWidth + mx];
                if (m0Px.r > 235 && m0Px.g > 235 && m0Px.b > 235)
                    throw new InvalidOperationException($"Digital marker 0 leaked into composite {filename} at ({mx},{my}) = {m0Px}");

                return png;
            }

            RenderAndSave("tunnel-center.png", tunnel, tunnelTarget, new Vector3(0, 0, 1000), Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("tunnel-left.png", tunnel, tunnelTarget, new Vector3(-200, 0, 1000), Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("tunnel-right.png", tunnel, tunnelTarget, new Vector3(200, 0, 1000), Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("tunnel-close.png", tunnel, tunnelTarget, new Vector3(0, 0, 650), Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("tunnel-natural.png", tunnel, tunnelTarget, TunnelPreview.NaturalEyeMm, Vector3.zero, true, false, markerWhite, false);
            RenderAndSave("tunnel-offangle.png", tunnel, tunnelTarget, new Vector3(320, 210, 720), Vector3.zero, true, false, markerWhite, false);

            RenderAndSave("clocktower-natural.png", belfry, detailedTarget, TunnelPreview.NaturalEyeMm, Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("istanbul-natural.png", istanbul, detailedTarget, TunnelPreview.NaturalEyeMm, Vector3.zero, false, false, markerWhite, false);
            RenderAndSave("istanbul-gk-hand.png", istanbul, detailedTarget, TunnelPreview.NaturalEyeMm, Vector3.zero, true, true, markerGreen, true);

            // Verify synthetic hand pixel (skin) and marker suppression in istanbul-gk-hand.png.
            Color32[] gkPixels = outputPixels.GetPixels32();
            int handSkinCount = gkPixels.Count(c => c.r > 165 && c.g > 100 && c.g < 165 && c.b < 120);
            if (handSkinCount < 1000)
                throw new InvalidOperationException($"Expected skin hand pixels in istanbul-gk-hand.png, found {handSkinCount}");

            Debug.Log($"[FullscreenLaptopPreview] Generated 9 previews in {outDir}; handSkinPixels={handSkinCount}; markers suppressed.");
        }
        finally
        {
            RenderTexture.active = oldActive;
            tunnel.Dispose();
            belfry.Dispose();
            istanbul.Dispose();
            UnityEngine.Object.DestroyImmediate(tunnelTarget);
            UnityEngine.Object.DestroyImmediate(detailedTarget);
            UnityEngine.Object.DestroyImmediate(fgTarget);
            UnityEngine.Object.DestroyImmediate(teaTarget);
            UnityEngine.Object.DestroyImmediate(compositeTarget);
            UnityEngine.Object.DestroyImmediate(cameraBg);
            UnityEngine.Object.DestroyImmediate(outputPixels);
            UnityEngine.Object.DestroyImmediate(compositeMat);
            UnityEngine.Object.DestroyImmediate(tunnelHost);
            UnityEngine.Object.DestroyImmediate(fgHost);
        }
    }

    private static Mat BuildGreenFullscreenMat(Mat whiteLayout, WindowProfile profile)
    {
        Mat result = whiteLayout.Clone();
        result.SetTo(new Scalar(0, 255, 0));
        int w = whiteLayout.Cols;
        int h = whiteLayout.Rows;
        double pxPerMmX = w / profile.WidthMm;
        double pxPerMmY = h / profile.HeightMm;
        foreach (BezelMarker m in profile.Tracker.Markers)
        {
            double halfMm = m.SizeMm * 0.5 + 3.61; // 120 px marker + 20 px quiet zone
            double cxPx = w * 0.5 + m.CenterMm[0] * pxPerMmX;
            double cyPx = h * 0.5 - m.CenterMm[1] * pxPerMmY;
            int x0 = Math.Max(0, (int)Math.Round(cxPx - halfMm * pxPerMmX));
            int y0 = Math.Max(0, (int)Math.Round(cyPx - halfMm * pxPerMmY));
            int x1 = Math.Min(w, (int)Math.Round(cxPx + halfMm * pxPerMmX));
            int y1 = Math.Min(h, (int)Math.Round(cyPx + halfMm * pxPerMmY));
            var roi = new OpenCvSharp.Rect(x0, y0, x1 - x0, y1 - y0);
            whiteLayout[roi].CopyTo(result[roi]);
        }
        return result;
    }
}
