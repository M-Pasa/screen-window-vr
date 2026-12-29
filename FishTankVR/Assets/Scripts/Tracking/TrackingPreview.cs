using System;
using System.IO;
using System.Linq;
using OpenCvSharp;
using UnityEngine;
using UnityEngine.InputSystem;
using Pixel = OpenCvSharp.Point;
using Rect = UnityEngine.Rect;

namespace FishTank
{
    public sealed class TrackingPreview : MonoBehaviour
    {
        [SerializeField] private string cameraProfileFile = "camera_main.json";
        [SerializeField] private string windowProfileFile = "window_config.json";
        [SerializeField, Range(15, 120)] private int requestedFps = 60;
        [SerializeField, Tooltip("Optional device for a camera-only benchmark. The profile supplies the requested dimensions only.")]
        private string cameraOnlyDevice = "";
        [SerializeField] private bool showDebugOverlay = true;
        [SerializeField] private bool filterEnabled = true;
        private string activeProfileFile;
        private string activeWindowProfileFile;
        public string CameraProfileFile => activeProfileFile ?? cameraProfileFile;
        public string WindowProfileFile => activeWindowProfileFile ?? windowProfileFile;
        public CameraProfile ActiveCameraProfile => profile;
        public string CameraOnlyDevice => cameraOnlyDevice?.Trim() ?? "";
        public bool FilterEnabled { get => filterEnabled; set => filterEnabled = value; }
        internal bool IsCaptureBenchmark => CameraOnlyDevice.Length > 0;

        private static readonly Scalar MarkerColor = new Scalar(68, 232, 128, 255);
        private static readonly Scalar UnknownColor = new Scalar(180, 180, 180, 255);
        private static readonly Scalar OutlineColor = new Scalar(0, 223, 255, 255);

        private CameraProfile profile;
        private TunnelPreview tunnel;
        private WebCamTexture webcam;
        private WindowPoseTracker tracker;
        private MarkerlessScreenTracker markerlessTracker;
        private string trackingMethod = "aruco_bezel";
        private MarkerlessMetrics lastMarkerlessMetrics;
        private Mat capture;
        private Mat topDown;
        private Mat oriented;
        private Mat gray;
        private Mat annotated;
        private Mat cleanFrame;
        private Mat displayPixels;
        private Texture2D preview;
        private Color32[] buffer;
        private StreamWriter log;
        private int frameIndex;
        private double startTime;
        private double lastCaptureTime;
        internal double FrameStartedAt => lastCaptureTime;
        internal string FrameMode { get; private set; }
        private double pixelsReady;
        private string status;
        private WindowPose latestPose;
        private Point3d? latestFilteredEye;
        private readonly EyeFilter eyeFilter = new EyeFilter();
        private readonly TunnelEyeHold tunnelEye = new TunnelEyeHold();

        public WindowPose LatestPose => webcam != null &&
            Time.realtimeSinceStartupAsDouble - lastCaptureTime < 0.25 ? latestPose : null;

        public Vector3 GetRenderEyeMm(WindowPose pose)
        {
            if (filterEnabled && latestFilteredEye.HasValue)
            {
                Point3d f = latestFilteredEye.Value;
                return new Vector3((float)f.X, (float)f.Y, (float)f.Z);
            }
            return new Vector3((float)pose.EyeMm.X, (float)pose.EyeMm.Y, (float)pose.EyeMm.Z);
        }

        internal WindowPose ReadHeldTunnelEye() => tunnelEye.Read(Time.realtimeSinceStartupAsDouble);

        // Borrowed top-down RGBA pixels. Read during LateUpdate before the next capture.
        // Never dispose or retain the Mat. A null pose means present the camera alone.
        public bool TryGetCurrentFrame(out Mat pixels, out WindowPose pose, out int id)
        {
            pixels = cleanFrame;
            pose = LatestPose;
            id = frameIndex;
            return pixels != null && Time.realtimeSinceStartupAsDouble - lastCaptureTime < 0.25;
        }

        private void OnEnable()
        {
            tunnel = GetComponent<TunnelPreview>();
            status = "Opening the calibrated camera…";
            frameIndex = 0;
            eyeFilter.Reset();
            latestFilteredEye = null;
            startTime = Time.realtimeSinceStartupAsDouble;
            try
            {
                string configs = Profiles.DirectoryFor(Application.dataPath, Application.isEditor);
                activeProfileFile = cameraProfileFile;
                activeWindowProfileFile = Profiles.ResolveWindowProfileFile(windowProfileFile, Environment.GetCommandLineArgs());
                profile = Profiles.LoadCamera(Path.Combine(configs, activeProfileFile));
                string deviceName = IsCaptureBenchmark ? CameraOnlyDevice : profile.DeviceName;
                if (WebCamTexture.devices.Count(device => device.name == deviceName) != 1)
                    throw new InvalidDataException($"Connect the configured camera '{deviceName}' before pressing Play.");

                if (!IsCaptureBenchmark)
                {
                    WindowProfile window = Profiles.LoadWindow(Path.Combine(configs, activeWindowProfileFile));
                    trackingMethod = window.Tracker.Mode;
                    if (window.Tracker.IsMarkerless)
                        markerlessTracker = new MarkerlessScreenTracker(profile, window);
                    else
                        tracker = new WindowPoseTracker(profile, window);
                }
                topDown = new Mat();
                oriented = new Mat();
                gray = new Mat();
                annotated = new Mat();
                displayPixels = new Mat();
                webcam = new WebCamTexture(deviceName, profile.Width, profile.Height, requestedFps);

                string metrics = Application.isEditor
                    ? Path.Combine(Path.GetDirectoryName(configs), "metrics")
                    : Path.Combine(Application.persistentDataPath, "metrics");
                Directory.CreateDirectory(metrics);
                string path = Path.Combine(metrics, $"tracking-{DateTime.Now:yyyyMMdd-HHmmss-fff}.csv");
                log = new StreamWriter(path);
                log.WriteLine("frame_id,elapsed_s,valid,known_markers,eye_x_mm,eye_y_mm,eye_z_mm,marker_rms_px,marker_max_px,excluded_marker_id,result,profile,mode,read_orient_ms,gray_detect_ms,pose_ms,capture_width,capture_height,frame_signature,filtered_eye_x_mm,filtered_eye_y_mm,filtered_eye_z_mm,filter_enabled,second_excluded_marker_id,tracking_method,edge_inliers,min_side_inliers,line_rms_px,top_inliers,right_inliers,bottom_inliers,left_inliers");
                Debug.Log(IsCaptureBenchmark
                    ? $"[M5] Camera-only benchmark of '{deviceName}', requesting {profile.Width}x{profile.Height} at {requestedFps} FPS. Frame log: {path}"
                    : $"[M2] Tracking with '{cameraProfileFile}' and window '{activeWindowProfileFile}'. Pose log: {path}", this);
                webcam.Play();
            }
            catch (Exception error)
            {
                ReportFailure(error);
            }
        }

        private void Update()
        {
            // Choose the render state before logging the frame. OnGUI may run repeatedly.
            if (Keyboard.current?.fKey.wasPressedThisFrame == true)
                filterEnabled = !filterEnabled;

            if (webcam == null || !webcam.didUpdateThisFrame || webcam.width <= 16 || webcam.height <= 16)
                return;

            try
            {
                ProcessFrame(Time.realtimeSinceStartupAsDouble - startTime);
            }
            catch (Exception error)
            {
                ReportFailure(error);
            }
        }

        private void ProcessFrame(double timestamp)
        {
            lastCaptureTime = startTime + timestamp;
            int width = webcam.width;
            int height = webcam.height;
            if (capture == null || capture.Cols != width || capture.Rows != height)
            {
                capture?.Dispose();
                buffer = new Color32[width * height];
                capture = Mat.FromPixelData(height, width, MatType.CV_8UC4, buffer);
            }

            webcam.GetPixels32(buffer);
            if (webcam.videoVerticallyMirrored)
                capture.CopyTo(topDown);
            else
                Cv2.Flip(capture, topDown, FlipMode.X);

            Mat image = topDown;
            switch (webcam.videoRotationAngle)
            {
                case 90:
                    Cv2.Rotate(topDown, oriented, RotateFlags.Rotate90Clockwise);
                    image = oriented;
                    break;
                case 180:
                    Cv2.Rotate(topDown, oriented, RotateFlags.Rotate180);
                    image = oriented;
                    break;
                case 270:
                    Cv2.Rotate(topDown, oriented, RotateFlags.Rotate90Counterclockwise);
                    image = oriented;
                    break;
            }

            frameIndex++;
            cleanFrame = image;
            pixelsReady = Time.realtimeSinceStartupAsDouble;
            FrameMode = IsCaptureBenchmark || (tunnel != null && tunnel.CameraOnly) ? "camera" :
                tunnel != null && tunnel.IsCompositing ? "composite" :
                tunnel != null && tunnel.IsShowing ? "tunnel" : "tracking";
            // Keep the same capture, upload and blit as the live composite, without PnP or rendering.
            if (FrameMode == "camera")
            {
                latestPose = null;
                latestFilteredEye = null;
                eyeFilter.Reset();
                tunnelEye.Clear();
                tracker?.Reset();
                markerlessTracker?.Reset();
                lastMarkerlessMetrics = default;
                WritePose(timestamp, null, 0, "CAMERA_BASELINE");
                return;
            }
            if (image.Cols != profile.Width || image.Rows != profile.Height)
            {
                latestPose = null;
                latestFilteredEye = null;
                eyeFilter.Reset();
                tunnelEye.Clear();
                tracker?.Reset();
                markerlessTracker?.Reset();
                lastMarkerlessMetrics = default;
                status = $"Camera frame is {image.Cols}×{image.Rows}. Set {profile.Width}×{profile.Height} in Camo.";
                WritePose(timestamp, null, 0, "RESOLUTION_MISMATCH");
                if (tunnel == null || !tunnel.IsCompositing)
                    Present(image);
                return;
            }

            bool drawTracking = tunnel == null || (!tunnel.IsShowing && !tunnel.IsCompositing);
            if (markerlessTracker != null)
            {
                WindowPose mPose = markerlessTracker.Track(image, timestamp, out lastMarkerlessMetrics);
                double mSolvedAt = Time.realtimeSinceStartupAsDouble;
                latestPose = mPose;
                latestFilteredEye = mPose != null ? eyeFilter.Filter(mPose.EyeMm, timestamp) : (Point3d?)null;
                if (mPose != null)
                    tunnelEye.Record(mPose, lastCaptureTime);

                WritePose(timestamp, mPose, lastMarkerlessMetrics.ValidSides, markerlessTracker.LastResult, pixelsReady, mSolvedAt);
                if (!drawTracking)
                    return;
                if (showDebugOverlay)
                {
                    image.CopyTo(annotated);
                    if (mPose != null)
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            Cv2.Line(annotated, Round(mPose.ScreenPixels[i]), Round(mPose.ScreenPixels[(i + 1) % 4]),
                                OutlineColor, 3, LineTypes.AntiAlias);
                            Cv2.Circle(annotated, Round(mPose.ScreenPixels[i]), 5, MarkerColor, -1, LineTypes.AntiAlias);
                        }
                    }
                }

                status = mPose == null
                    ? $"{profile.DeviceName}  {image.Cols}×{image.Rows}   |   Markerless: {markerlessTracker.LastResult} ({lastMarkerlessMetrics.ValidSides}/4 sides)"
                    : FormattableString.Invariant(
                        $"{profile.DeviceName}  {image.Cols}×{image.Rows}   |   Markerless {lastMarkerlessMetrics.InlierCount} inliers (min {lastMarkerlessMetrics.MinSideInliers})   |   Eye ({mPose.EyeMm.X:F0}, {mPose.EyeMm.Y:F0}, {mPose.EyeMm.Z:F0}) mm   |   Line RMS {lastMarkerlessMetrics.LineRmsPx:F2} px");

                Present(showDebugOverlay ? annotated : image);
                return;
            }

            Cv2.CvtColor(image, gray, ColorConversionCodes.RGBA2GRAY);
            tracker.Detect(gray, out Point2f[][] corners, out int[] ids);
            double detectedAt = Time.realtimeSinceStartupAsDouble;
            WindowPose pose = tracker.Estimate(corners, ids, timestamp, out int count);
            double solvedAt = Time.realtimeSinceStartupAsDouble;
            latestPose = pose;
            latestFilteredEye = pose != null ? eyeFilter.Filter(pose.EyeMm, timestamp) : (Point3d?)null;
            if (pose != null)
                tunnelEye.Record(pose, lastCaptureTime);

            WritePose(timestamp, pose, count, tracker.LastResult, detectedAt, solvedAt);
            if (!drawTracking)
                return;
            if (showDebugOverlay)
            {
                image.CopyTo(annotated);
                if (pose != null)
                    for (int i = 0; i < 4; i++)
                        Cv2.Line(annotated, Round(pose.ScreenPixels[i]), Round(pose.ScreenPixels[(i + 1) % 4]),
                            OutlineColor, 3, LineTypes.AntiAlias);
                for (int i = 0; i < ids.Length; i++)
                    DrawMarker(annotated, corners[i], ids[i], tracker.KnowsMarker(ids[i]) && pose?.ExcludedMarkerId != ids[i] && pose?.SecondExcludedMarkerId != ids[i]);
            }

            string markerSummary = pose?.SecondExcludedMarkerId is int second
                ? $"{count - 2}/{count} markers (IDs {pose.ExcludedMarkerId}, {second} excluded)"
                : pose?.ExcludedMarkerId is int excluded
                ? $"{count - 1}/{count} markers (ID {excluded} excluded)" : $"{count} markers";
            status = pose == null
                ? $"{profile.DeviceName}  {image.Cols}×{image.Rows}   |   Waiting for a valid pose ({count} known markers)"
                : FormattableString.Invariant(
                    $"{profile.DeviceName}  {image.Cols}×{image.Rows}   |   {markerSummary}   |   Eye ({pose.EyeMm.X:F0}, {pose.EyeMm.Y:F0}, {pose.EyeMm.Z:F0}) mm   |   Marker RMS {pose.RmsPixels:F2} px");

            Present(showDebugOverlay ? annotated : image);
        }

        private static void DrawMarker(Mat image, Point2f[] corners, int id, bool known)
        {
            Scalar color = known ? MarkerColor : UnknownColor;
            for (int i = 0; i < 4; i++)
                Cv2.Line(image, Round(corners[i]), Round(corners[(i + 1) % 4]), color, 2, LineTypes.AntiAlias);

            Pixel first = Round(corners[0]);
            Cv2.Circle(image, first, 4, color, -1, LineTypes.AntiAlias);
            Cv2.PutText(image, id.ToString(), new Pixel(first.X, first.Y - 7), HersheyFonts.HersheySimplex,
                0.65, color, 2, LineTypes.AntiAlias);
        }

        private static Pixel Round(Point2f point) => new Pixel(
            (int)Math.Round(Math.Max(-100000, Math.Min(100000, point.X))),
            (int)Math.Round(Math.Max(-100000, Math.Min(100000, point.Y))));

        private void WritePose(double timestamp, WindowPose pose, int count, string result,
            double detectedAt = 0, double solvedAt = 0)
        {
            string row = pose == null
                ? FormattableString.Invariant($"{frameIndex},{timestamp:F6},0,{count},,,,,,")
                : FormattableString.Invariant(
                    $"{frameIndex},{timestamp:F6},1,{count},{pose.EyeMm.X:F4},{pose.EyeMm.Y:F4},{pose.EyeMm.Z:F4},{pose.RmsPixels:F4},{pose.MaxErrorPixels:F4},{pose.ExcludedMarkerId}");

            string fit = detectedAt == 0 ? "," : FormattableString.Invariant(
                $"{(detectedAt - pixelsReady) * 1000:F3},{(solvedAt - detectedAt) * 1000:F3}");
            string selectedProfile = IsCaptureBenchmark ? "" : activeProfileFile;
            string captureSample = webcam != null && buffer != null
                ? FormattableString.Invariant($"{webcam.width},{webcam.height},{SampleFrameSignature():X16}")
                : ",,";
            string filteredCols = pose != null && latestFilteredEye.HasValue
                ? FormattableString.Invariant($"{latestFilteredEye.Value.X:F4},{latestFilteredEye.Value.Y:F4},{latestFilteredEye.Value.Z:F4}")
                : ",,";
            string markerlessCols = markerlessTracker != null
                ? FormattableString.Invariant($",{trackingMethod},{lastMarkerlessMetrics.InlierCount},{lastMarkerlessMetrics.MinSideInliers},{lastMarkerlessMetrics.LineRmsPx:F4},{lastMarkerlessMetrics.Top},{lastMarkerlessMetrics.Right},{lastMarkerlessMetrics.Bottom},{lastMarkerlessMetrics.Left}")
                : $",{trackingMethod},,,,,,,";
            log.WriteLine(FormattableString.Invariant(
                $"{row},{result},\"{selectedProfile.Replace("\"", "\"\"")}\",{FrameMode},{(pixelsReady - lastCaptureTime) * 1000:F3},{fit},{captureSample},{filteredCols},{(filterEnabled ? 1 : 0)},{pose?.SecondExcludedMarkerId}{markerlessCols}"));
            if (frameIndex % 60 == 0)
                log.Flush();
        }

        // Sample the interior of the raw RGB image to flag consecutive repeated content.
        private ulong SampleFrameSignature()
        {
            const int samples = 32;
            int width = webcam.width;
            int height = webcam.height;
            ulong signature = 14695981039346656037UL;
            for (int y = 1; y <= samples; y++)
            {
                int rowStart = y * height / (samples + 1) * width;
                for (int x = 1; x <= samples; x++)
                {
                    Color32 pixel = buffer[rowStart + x * width / (samples + 1)];
                    uint rgb = (uint)(pixel.r | pixel.g << 8 | pixel.b << 16);
                    signature = unchecked((signature ^ rgb) * 1099511628211UL);
                }
            }
            return signature;
        }

        private void Present(Mat image)
        {
            if (preview == null || preview.width != image.Cols || preview.height != image.Rows)
            {
                if (preview != null)
                    Destroy(preview);
                preview = new Texture2D(image.Cols, image.Rows, TextureFormat.RGBA32, false);
            }

            Cv2.Flip(image, displayPixels, FlipMode.X);
            preview.LoadRawTextureData(displayPixels.Data, image.Cols * image.Rows * 4);
            preview.Apply(false);
        }

        private void OnGUI()
        {
            if (tunnel == null || (!tunnel.IsShowing && !tunnel.IsCompositing))
            {
                if (preview != null)
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), preview, ScaleMode.ScaleToFit);
                if (showDebugOverlay || latestPose == null)
                    GUI.Box(new Rect(8, 8, Math.Min(Screen.width - 16, 1080), 28), $"{CameraProfileFile} | {WindowProfileFile} | {status}");
                if (GUI.Button(new Rect(108, Screen.height - 42, 120, 32), showDebugOverlay ? "Hide overlay" : "Show overlay"))
                    showDebugOverlay = !showDebugOverlay;
            }

            if (tunnel != null && tunnel.isActiveAndEnabled)
                tunnel.DrawGameView();
        }

        private void ReportFailure(Exception error)
        {
            status = error.Message;
            Debug.LogError($"[M2] {error}", this);
            Release();
        }

        private void OnDisable() => Release();

        private void Release()
        {
            latestPose = null;
            latestFilteredEye = null;
            eyeFilter.Reset();
            tunnelEye.Clear();
            activeProfileFile = null;
            activeWindowProfileFile = null;
            if (webcam != null)
            {
                webcam.Stop();
                Destroy(webcam);
                webcam = null;
            }

            if (preview != null)
            {
                Destroy(preview);
                preview = null;
            }

            capture?.Dispose();
            capture = null;
            buffer = null;
            topDown?.Dispose();
            topDown = null;
            oriented?.Dispose();
            oriented = null;
            gray?.Dispose();
            gray = null;
            cleanFrame = null;
            annotated?.Dispose();
            annotated = null;
            displayPixels?.Dispose();
            displayPixels = null;
            tracker?.Dispose();
            tracker = null;
            markerlessTracker?.Dispose();
            markerlessTracker = null;
            lastMarkerlessMetrics = default;
            log?.Dispose();
            log = null;
        }
    }
}
