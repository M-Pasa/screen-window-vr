using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.InputSystem;

namespace FishTank
{
    [RequireComponent(typeof(Camera), typeof(TrackingPreview))]
    public sealed class TunnelPreview : MonoBehaviour
    {
        private const int TunnelLayer = 30;
        private const int ForegroundLayer = 31;
        private const float Near = 10;
        private const float Far = 8000;
        private static readonly string[] Modes = { "Center", "Left", "Right", "High", "Close", "Natural", "Live eye" };
        // Median of 3,959 valid composite poses in tracking-20261228-122656-969.
        public static readonly Vector3 NaturalEyeMm = new Vector3(-88.58f, 173.382f, 824.603f);
        private static readonly Vector3[] SimulatedEyes =
        {
            new Vector3(0, 0, 1000),
            new Vector3(-200, 0, 1000),
            new Vector3(200, 0, 1000),
            new Vector3(0, 120, 1000),
            new Vector3(0, 0, 650),
            NaturalEyeMm
        };

        [SerializeField] private Shader unlitShader = null;
        [SerializeField] private Shader compositeShader = null;

        private Camera hostCamera;
        private int hostMask;
        private Camera tunnelCamera;
        private GameObject cameraRoot;
        private Camera foregroundCamera;
        private GameObject foregroundCameraRoot;
        private TrackingPreview tracking;
        private VirtualWorldManager worldManager;
        private RenderTexture target;
        private RenderTexture tunnelTarget;
        private RenderTexture detailedTarget;
        private RenderTexture foregroundTarget;
        private RenderTexture teaTarget;
        private float width;
        private float height;
        private bool visible;
        private bool showTexture;
        private bool hasRenderedEye;
        private Vector3 renderedEye;
        private int renderedVersion = -1;
        private int mode;
        private string status;
        private WindowCompositor compositor;
        private Matrix4x4 pendingWarp;
        private string metricsDirectory;
        private bool compositeMode;
        private bool presentation;
        private bool cameraOnly;
        private bool cornerColors;
        private bool pendingCornerColors;
        private bool pendingForeground;
        private bool foregroundRendered;
        private Vector4[] markerMaskRects;
        private bool greenMarkerKey;

        internal bool IsShowing => isActiveAndEnabled && visible && target != null;
        internal bool IsCompositing => isActiveAndEnabled && compositeMode;
        internal bool CameraOnly => IsCompositing && cameraOnly;

        private void OnEnable()
        {
            try
            {
                if (unlitShader == null)
                    throw new InvalidOperationException("Assign the URP Unlit shader to the Tunnel Preview.");

                string configs = Profiles.DirectoryFor(Application.dataPath, Application.isEditor);
                metricsDirectory = Application.isEditor
                    ? Path.Combine(Path.GetDirectoryName(configs), "metrics")
                    : Path.Combine(Application.persistentDataPath, "metrics");
                tracking = GetComponent<TrackingPreview>();
                string windowFile = Profiles.ResolveWindowProfileFile(
                    tracking != null ? tracking.WindowProfileFile : null,
                    Environment.GetCommandLineArgs());
                WindowProfile window = Profiles.LoadWindow(Path.Combine(configs, windowFile));
                width = (float)window.WidthMm;
                height = (float)window.HeightMm;
                double[][] rawMasks = window.BuildInternalMarkerMaskRects();
                markerMaskRects = new Vector4[rawMasks.Length];
                for (int i = 0; i < rawMasks.Length; i++)
                    markerMaskRects[i] = new Vector4((float)rawMasks[i][0], (float)rawMasks[i][1], (float)rawMasks[i][2], (float)rawMasks[i][3]);
                greenMarkerKey = window.Tracker.GreenMarkerKey;

                hostCamera = GetComponent<Camera>();
                hostMask = hostCamera.cullingMask;
                hostCamera.cullingMask &= ~((1 << TunnelLayer) | (1 << ForegroundLayer));

                cameraRoot = new GameObject("Off-axis render camera") { layer = TunnelLayer };
                tunnelCamera = cameraRoot.AddComponent<Camera>();
                tunnelCamera.enabled = false;
                tunnelCamera.cullingMask = 1 << TunnelLayer;
                tunnelCamera.clearFlags = CameraClearFlags.SolidColor;
                tunnelCamera.backgroundColor = new Color32(10, 20, 38, 255);
                tunnelCamera.nearClipPlane = Near;
                tunnelCamera.farClipPlane = Far;
                tunnelCamera.allowHDR = false;
                tunnelCamera.allowMSAA = false;
                tunnelCamera.depth = -1;

                foregroundCameraRoot = new GameObject("Foreground full-camera") { layer = ForegroundLayer };
                foregroundCamera = foregroundCameraRoot.AddComponent<Camera>();
                foregroundCamera.enabled = false;
                foregroundCamera.cullingMask = 1 << ForegroundLayer;
                foregroundCamera.clearFlags = CameraClearFlags.SolidColor;
                foregroundCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
                foregroundCamera.nearClipPlane = Near;
                foregroundCamera.farClipPlane = Far;
                foregroundCamera.allowHDR = false;
                foregroundCamera.allowMSAA = false;
                foregroundCamera.depth = -2;

                worldManager = new VirtualWorldManager(
                    tunnelCamera,
                    new CalibrationTunnelWorld(width, height, TunnelLayer, unlitShader, ForegroundLayer),
                    new BelfryWorld(TunnelLayer),
                    new IstanbulWorld(TunnelLayer, width, height, ForegroundLayer));

                target = new RenderTexture(960, Mathf.RoundToInt(960 * height / width), 24);
                target.name = "Off-axis tunnel";
                tunnelTarget = target;
                tunnelCamera.targetTexture = target;

                foregroundTarget = new RenderTexture(960, 540, 24, RenderTextureFormat.ARGB32);
                foregroundTarget.name = "Foreground beyond-bezel";
                foregroundCamera.targetTexture = foregroundTarget;
                RenderPipelineManager.endCameraRendering += OnTunnelRendered;
            }
            catch (Exception error)
            {
                Debug.LogError($"[M3] {error.Message}", this);
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (tunnelCamera == null || worldManager == null)
                return;

            HandleWorldShortcuts();
            worldManager.Advance(Time.unscaledDeltaTime);

            if (compositeMode)
            {
                if (Keyboard.current?.pKey.wasPressedThisFrame == true)
                    presentation = !presentation;
                if (Keyboard.current?.escapeKey.wasPressedThisFrame == true)
                    presentation = false;
                UpdateComposite();
                return;
            }

            showTexture = false;
            if (foregroundCamera != null)
                foregroundCamera.enabled = false;
            tunnelCamera.cullingMask = (1 << TunnelLayer) | (1 << ForegroundLayer);
            if (!visible)
            {
                tunnelCamera.enabled = false;
                return;
            }

            bool live = mode == SimulatedEyes.Length;
            WindowPose pose = live ? tracking?.LatestPose : null;
            bool holding = live && pose == null;
            if (holding)
                pose = tracking?.ReadHeldTunnelEye();

            if (live && pose == null)
            {
                tunnelCamera.enabled = false;
                status = "Live eye unavailable. Bring the bezel markers into view.";
                return;
            }

            Vector3 eye = pose == null
                ? SimulatedEyes[mode]
                : (holding ? ToVector(pose) : tracking.GetRenderEyeMm(pose));
            if (!EyeInRange(eye))
            {
                tunnelCamera.enabled = false;
                status = $"Eye outside {worldManager.ActiveWorld.DisplayName} clipping range.";
                return;
            }

            int currentVersion = worldManager.State.RenderVersion;
            bool needsRender = !hasRenderedEye || !renderedEye.Equals(eye) ||
                               renderedVersion != currentVersion || !target.IsCreated();
            tunnelCamera.enabled = needsRender;
            if (needsRender)
            {
                SetTunnelEye(eye);
            }

            showTexture = true;
            string label = holding ? "Live eye (brief hold)" : Modes[mode];
            string pauseState = worldManager.State.Paused ? " | Paused" : "";
            string foregroundState = ForegroundStatusSuffix();
            status = FormattableString.Invariant(
                $"{worldManager.ActiveWorld.DisplayName} | {label} | Eye ({eye.x:F0}, {eye.y:F0}, {eye.z:F0}) mm{pauseState}{foregroundState}");
        }

        private void HandleWorldShortcuts()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
                return;

            if (kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame)
                SelectWorld(0);
            else if (kb.digit2Key.wasPressedThisFrame || kb.numpad2Key.wasPressedThisFrame)
                SelectWorld(1);
            else if (kb.digit3Key.wasPressedThisFrame || kb.numpad3Key.wasPressedThisFrame)
                SelectWorld(2);

            if (kb.spaceKey.wasPressedThisFrame)
                worldManager.State.TogglePause();

            if (kb.kKey.wasPressedThisFrame && compositeMode && !cameraOnly && !cornerColors)
                compositor.KeyEnabled = !compositor.KeyEnabled;

            if (kb.gKey.wasPressedThisFrame && !cameraOnly && worldManager.ActiveWorld is IForegroundWorld)
                ToggleTunnelForeground();
        }

        private void ToggleTunnelForeground()
        {
            if (!(worldManager?.ActiveWorld is IForegroundWorld fgWorld))
                return;
            fgWorld.ToggleForeground();
            worldManager.State.InvalidateRender();
            hasRenderedEye = false;
        }

        private string ForegroundStatusSuffix()
        {
            if (!(worldManager?.ActiveWorld is IForegroundWorld fgWorld) || !fgWorld.ForegroundEnabled)
                return "";
            return fgWorld.ForegroundVisible ? " | Foreground ON" : " | Foreground clipped";
        }

        private void SelectWorld(int index)
        {
            if (worldManager == null || !worldManager.Select(index))
                return;
            bool detailed = worldManager.ActiveWorld is BelfryWorld || worldManager.ActiveWorld is IstanbulWorld;
            if (detailed && detailedTarget == null)
                detailedTarget = BelfryWorld.CreateTarget(width, height);
            target = detailed ? detailedTarget : tunnelTarget;
            tunnelCamera.targetTexture = target;
            hasRenderedEye = false;
        }

        private static Vector3 ToVector(WindowPose pose) =>
            new Vector3((float)pose.EyeMm.X, (float)pose.EyeMm.Y, (float)pose.EyeMm.Z);

        private bool EyeInRange(Vector3 eye) =>
            VirtualWorldClock.EyeInRange(eye.z, Near, Far, worldManager.ActiveWorld.MaxDepthMm);

        private void SetTunnelEye(Vector3 eye)
        {
            if (worldManager?.ActiveWorld is IForegroundWorld fgWorld)
                fgWorld.UpdateForegroundVisibility(eye.z, Near);
            tunnelCamera.transform.SetPositionAndRotation(OffAxisProjection.ToUnity(eye), Quaternion.identity);
            tunnelCamera.projectionMatrix = OffAxisProjection.Build(eye, width, height, Near, Far);
            renderedEye = eye;
            renderedVersion = worldManager.State.RenderVersion;
            hasRenderedEye = true;
        }

        private void DisableForegroundCamera()
        {
            if (foregroundCamera != null)
                foregroundCamera.enabled = false;
            pendingForeground = false;
            foregroundRendered = false;
        }

        private void UpdateComposite()
        {
            tunnelCamera.cullingMask = 1 << TunnelLayer;
            // Missing render callbacks leave the frame eligible for a camera-only presentation.
            if (compositor.Pending)
            {
                compositor.Complete(null, default, false);
                status = $"Camera only   |   Frame {compositor.FrameId}   |   Tunnel render did not complete";
                DisableForegroundCamera();
            }
            if (!tracking.TryGetCurrentFrame(out OpenCvSharp.Mat pixels, out WindowPose pose, out int id))
            {
                tunnelCamera.enabled = false;
                DisableForegroundCamera();
                compositor.ShowLastCamera();
                status = "Waiting for a fresh camera frame.";
                return;
            }

            if (id == compositor.FrameId)
            {
                tunnelCamera.enabled = false;
                DisableForegroundCamera();
                return;
            }

            compositor.Upload(pixels, id, pose != null, tracking.FrameStartedAt, tracking.FrameMode,
                worldManager.ActiveWorld.Id, worldManager.State.Paused);
            if (tracking.FrameMode == "camera")
            {
                tunnelCamera.enabled = false;
                DisableForegroundCamera();
                compositor.Complete(null, default, false);
                status = $"Camera baseline   |   Frame {id}   |   Tracking disabled";
                return;
            }
            Vector3 eye = pose == null ? default : tracking.GetRenderEyeMm(pose);
            if (pose == null || !EyeInRange(eye) ||
                !ScreenHomography.TryBuild(pose.ScreenPixels, pixels.Cols, pixels.Rows, out pendingWarp))
            {
                tunnelCamera.enabled = false;
                DisableForegroundCamera();
                status = $"Camera only   |   Frame {id}   |   No usable screen pose";
                compositor.Complete(null, default, false);
                return;
            }

            pendingCornerColors = cornerColors;
            SetTunnelEye(eye);
            tunnelCamera.enabled = true;

            if (!cornerColors &&
                worldManager.ActiveWorld is IForegroundWorld fgWorld &&
                fgWorld.ForegroundVisible &&
                tracking?.ActiveCameraProfile != null &&
                FullCameraProjection.TryConfigure(foregroundCamera, pose.RotationMatrix, eye,
                    tracking.ActiveCameraProfile, Near, Far))
            {
                if (worldManager.ActiveWorld is IstanbulWorld && teaTarget == null)
                    teaTarget = new RenderTexture(1920,1080,24,RenderTextureFormat.ARGB32)
                        { name = "Tea glass full-camera", filterMode = FilterMode.Bilinear };
                foregroundCamera.targetTexture = worldManager.ActiveWorld is IstanbulWorld ? teaTarget : foregroundTarget;
                pendingForeground = true;
                foregroundRendered = false;
                foregroundCamera.enabled = true;
            }
            else
            {
                DisableForegroundCamera();
            }
        }

        private void OnTunnelRendered(ScriptableRenderContext context, Camera camera)
        {
            if (compositeMode && camera == foregroundCamera)
            {
                foregroundRendered = true;
                return;
            }
            if (!compositeMode || camera != tunnelCamera || compositor == null || !compositor.Pending)
                return;

            RenderTexture fg = pendingForeground && foregroundRendered ? foregroundCamera.targetTexture : null;
            // The clean upload and pending warp belong to the pose used by this render.
            compositor.Complete(target, pendingWarp, pendingCornerColors, fg);
            DisableForegroundCamera();
            string rate = compositor.FramesPerSecond > 0
                ? $"{compositor.FramesPerSecond:F1} processed FPS"
                : "Measuring processed FPS";
            string filterState = tracking != null && tracking.FilterEnabled ? "Filter ON" : "Filter OFF";
            string pauseState = worldManager.State.Paused ? " | Paused" : "";
            string foregroundState = ForegroundStatusSuffix();
            if (compositor.KeyEnabled && !pendingCornerColors)
                foregroundState += " | Key ON";
            status = $"{worldManager.ActiveWorld.DisplayName}   |   Frame {compositor.FrameId}   |   {rate}   |   {filterState}{pauseState}{foregroundState}";
        }

        private void Start()
        {
            if (tracking != null && tracking.IsCaptureBenchmark)
            {
                StartComposite();
                cameraOnly = compositeMode;
            }
        }

        private void StartComposite()
        {
            if (compositeShader == null || !compositeShader.isSupported)
            {
                Debug.LogError("[M4] The window composite shader is unavailable.", this);
                return;
            }

            try
            {
                Directory.CreateDirectory(metricsDirectory);
                string path = Path.Combine(metricsDirectory, $"composite-{DateTime.Now:yyyyMMdd-HHmmss-fff}.csv");
                compositor = new WindowCompositor(compositeShader, path, markerMaskRects);
                compositor.GreenMarkerKey = greenMarkerKey;
                Debug.Log($"[M4] Composite log: {path}", this);
                visible = false;
                cornerColors = false;
                compositeMode = true;
                status = "Waiting for the first composite.";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogError($"[M4] Could not open the composite log. {error.Message}", this);
            }
        }

        private void StopComposite()
        {
            compositeMode = false;
            presentation = false;
            cameraOnly = false;
            compositor?.Dispose();
            compositor = null;
        }

        private void DrawWorldButtons(float y)
        {
            if (worldManager == null)
                return;
            for (int i = 0; i < worldManager.Count; i++)
            {
                string label = i == worldManager.State.SelectedIndex
                    ? $"[{i + 1}: {worldManager.DisplayName(i)}]"
                    : $"{i + 1}: {worldManager.DisplayName(i)}";
                if (GUI.Button(new Rect(8 + i * 112, y, 108, 32), label))
                    SelectWorld(i);
            }
            string pauseLabel = worldManager.State.Paused ? "Resume (Space)" : "Pause (Space)";
            if (GUI.Button(new Rect(8 + worldManager.Count * 112, y, 118, 32), pauseLabel))
                worldManager.State.TogglePause();
            if (worldManager.ActiveWorld is IForegroundWorld fgWorld)
            {
                string fgLabel = fgWorld.ForegroundEnabled ? "Foreground: ON (G)" : "Foreground: OFF (G)";
                if (GUI.Button(new Rect(8 + worldManager.Count * 112 + 122, y, 148, 32), fgLabel))
                    ToggleTunnelForeground();
            }
        }

        internal void DrawGameView()
        {
            if (target == null)
                return;

            float toolbarY = Screen.height - 42;
            float worldRowY = Screen.height - 80;
            if (compositeMode)
            {
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.blackTexture);
                if (compositor.Output != null)
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), compositor.Output, ScaleMode.ScaleToFit);
                if (presentation)
                    return;
                GUI.Box(new Rect(8, 8, Mathf.Min(Screen.width - 16, 680), 28), status ?? "");
                if (tracking.IsCaptureBenchmark)
                    return;
                if (!cameraOnly)
                    DrawWorldButtons(worldRowY);
                if (GUI.Button(new Rect(8, toolbarY, 92, 32), "Tracking"))
                {
                    StopComposite();
                    return;
                }
                if (!cameraOnly && GUI.Button(new Rect(104, toolbarY, 130, 32), cornerColors ? "Show world" : "Corner colors"))
                    cornerColors = !cornerColors;
                if (GUI.Button(new Rect(238, toolbarY, 150, 32), cameraOnly ? "Resume composite" : "Camera baseline"))
                {
                    cameraOnly = !cameraOnly;
                    cornerColors = false;
                }
                if (GUI.Button(new Rect(392, toolbarY, 130, 32), "Hide controls (P)"))
                    presentation = true;
                if (!cameraOnly && tracking != null &&
                    GUI.Button(new Rect(526, toolbarY, 124, 32), tracking.FilterEnabled ? "Filter: ON (F)" : "Filter: OFF (F)"))
                    tracking.FilterEnabled = !tracking.FilterEnabled;
                if (!cameraOnly && !cornerColors && GUI.Button(new Rect(654, toolbarY, 126, 32),
                    compositor.KeyEnabled ? "Green key ON (K)" : "Green key OFF (K)"))
                    compositor.KeyEnabled = !compositor.KeyEnabled;
                return;
            }

            if (visible)
            {
                GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.blackTexture);
                if (showTexture)
                    GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), target, ScaleMode.ScaleToFit);
                GUI.Box(new Rect(8, 8, Mathf.Min(Screen.width - 16, 680), 28), status ?? "");
                DrawWorldButtons(worldRowY);

                float buttonWidth = Mathf.Clamp((Screen.width - 230) / Modes.Length, 50, 95);
                for (int i = 0; i < Modes.Length; i++)
                    if (GUI.Button(new Rect(104 + i * buttonWidth, toolbarY, buttonWidth - 4, 32), Modes[i]))
                        mode = i;
            }

            if (GUI.Button(new Rect(8, toolbarY, 92, 32), visible ? "Tracking" : "Tunnel"))
                visible = !visible;
            if (GUI.Button(new Rect(Screen.width - 108, toolbarY, 100, 32), "Composite"))
                StartComposite();
        }

        private void OnDisable()
        {
            RenderPipelineManager.endCameraRendering -= OnTunnelRendered;
            StopComposite();
            visible = false;
            hasRenderedEye = false;
            renderedVersion = -1;
            showTexture = false;
            mode = 0;
            if (hostCamera != null)
                hostCamera.cullingMask = hostMask;
            if (tunnelCamera != null)
            {
                tunnelCamera.enabled = false;
                tunnelCamera.targetTexture = null;
            }
            if (foregroundCamera != null)
            {
                foregroundCamera.enabled = false;
                foregroundCamera.targetTexture = null;
            }

            target = null;
            ReleaseTarget(ref tunnelTarget);
            ReleaseTarget(ref detailedTarget);
            ReleaseTarget(ref foregroundTarget);
            ReleaseTarget(ref teaTarget);

            worldManager?.Dispose();
            worldManager = null;
            Destroy(cameraRoot);
            Destroy(foregroundCameraRoot);
        }

        private static void ReleaseTarget(ref RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            Destroy(texture);
            texture = null;
        }
    }
}
