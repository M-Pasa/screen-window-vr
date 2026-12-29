using System;
using System.IO;
using OpenCvSharp;
using UnityEngine;

namespace FishTank
{
    internal sealed class WindowCompositor : IDisposable
    {
        private static readonly int TunnelTexture = Shader.PropertyToID("_TunnelTex");
        private static readonly int ForegroundTexture = Shader.PropertyToID("_ForegroundTex");
        private static readonly int WarpMatrix = Shader.PropertyToID("_CameraToTunnel");
        private static readonly int UsePortal = Shader.PropertyToID("_UsePortal");
        private static readonly int CornerColors = Shader.PropertyToID("_CornerColors");
        private static readonly int UseForeground = Shader.PropertyToID("_UseForeground");

        private static readonly int ChromaKey = Shader.PropertyToID("_ChromaKey");
        private static readonly int GreenMarkerKeyId = Shader.PropertyToID("_GreenMarkerKey");
        private static readonly int MarkerMaskCount = Shader.PropertyToID("_MarkerMaskCount");
        private static readonly int MarkerMaskRects = Shader.PropertyToID("_MarkerMaskRects");
        internal bool KeyEnabled { get; set; }
        internal bool GreenMarkerKey { get; set; }

        private readonly Material material;
        private readonly StreamWriter log;
        private readonly double sessionStart = Time.realtimeSinceStartupAsDouble;
        private Texture2D camera;
        private RenderTexture output;
        private bool hasOutput;
        private bool lastWasComposite;
        private double frameStart;
        private double processingStart;
        private string frameMode;
        private string worldId;
        private bool paused;
        private double uploadedAt;
        private double rateStart;
        private double previousCompletion;
        private int rateFrames;
        private int frameCount;
        private bool poseValid;

        internal WindowCompositor(Shader shader, string path, Vector4[] markerMaskRects = null)
        {
            log = new StreamWriter(path);
            log.WriteLine("frame_id,elapsed_s,pose_valid,composited,corner_test,upload_ms,render_wait_ms,blit_submit_ms,mode,update_to_submit_ms,world,paused,foreground_rendered,chroma_key_applied");
            log.Flush();
            material = new Material(shader);
            SetMarkerMaskRects(markerMaskRects);
        }

        internal void SetMarkerMaskRects(Vector4[] rects)
        {
            var padded = new Vector4[8];
            int count = rects == null ? 0 : Math.Min(rects.Length, 8);
            for (int i = 0; i < count; i++)
                padded[i] = rects[i];
            material.SetInt(MarkerMaskCount, count);
            material.SetVectorArray(MarkerMaskRects, padded);
        }

        internal int FrameId { get; private set; }
        internal bool Pending { get; private set; }
        internal float FramesPerSecond { get; private set; }
        internal Texture Output => hasOutput ? output : null;

        internal void Upload(Mat pixels, int frameId, bool validPose, double startedAt, string mode, string world, bool isPaused)
        {
            worldId = world;
            paused = isPaused;
            processingStart = startedAt;
            if (mode != frameMode)
                ResetRate();
            frameMode = mode;
            frameStart = Time.realtimeSinceStartupAsDouble;
            int width = pixels.Cols;
            int height = pixels.Rows;
            if (camera == null || camera.width != width || camera.height != height)
            {
                ReleaseTextures();
                camera = new Texture2D(width, height, TextureFormat.RGBA32, false)
                {
                    name = "Clean Camo frame",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                output = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                {
                    name = "Fish-tank composite",
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            camera.LoadRawTextureData(pixels.Data, width * height * 4);
            camera.Apply(false);
            uploadedAt = Time.realtimeSinceStartupAsDouble;
            FrameId = frameId;
            poseValid = validPose;
            Pending = true;
        }

        internal void Complete(RenderTexture tunnel, Matrix4x4 warp, bool cornerColors, RenderTexture foreground = null)
        {
            if (!Pending)
                return;

            double beforeBlit = Time.realtimeSinceStartupAsDouble;
            bool composite = tunnel != null && tunnel.IsCreated();
            Blit(tunnel, warp, composite, cornerColors, foreground);
            double finished = Time.realtimeSinceStartupAsDouble;

            Pending = false;
            frameCount++;
            log.WriteLine(FormattableString.Invariant(
                $"{FrameId},{finished - sessionStart:F6},{(poseValid ? 1 : 0)},{(composite ? 1 : 0)},{(cornerColors && composite ? 1 : 0)},{(uploadedAt - frameStart) * 1000:F3},{(beforeBlit - uploadedAt) * 1000:F3},{(finished - beforeBlit) * 1000:F3},{frameMode},{(finished - processingStart) * 1000:F3},{worldId},{(paused ? 1 : 0)},{(foreground != null && foreground.IsCreated() ? 1 : 0)},{(KeyEnabled && composite && !cornerColors ? 1 : 0)}"));
            if (frameCount % 60 == 0)
                log.Flush();

            if (finished - previousCompletion > 0.25)
                ResetRate();
            previousCompletion = finished;
            if (rateFrames == 0)
                rateStart = finished;
            rateFrames++;
            if (finished - rateStart >= 1)
            {
                FramesPerSecond = (float)((rateFrames - 1) / (finished - rateStart));
                rateFrames = 0;
            }
        }

        internal void ShowLastCamera()
        {
            if (lastWasComposite)
                Blit(null, default, false, false, null);
            ResetRate();
        }

        private void ResetRate()
        {
            FramesPerSecond = 0;
            rateFrames = 0;
        }

        private void Blit(RenderTexture tunnel, Matrix4x4 warp, bool composite, bool cornerColors, RenderTexture foreground)
        {
            material.SetTexture(TunnelTexture, tunnel);
            material.SetTexture(ForegroundTexture, foreground);
            material.SetMatrix(WarpMatrix, warp);
            material.SetFloat(ChromaKey, KeyEnabled && composite && !cornerColors ? 1 : 0);
            material.SetFloat(GreenMarkerKeyId, GreenMarkerKey ? 1 : 0);
            material.SetFloat(UsePortal, composite ? 1 : 0);
            material.SetFloat(CornerColors, cornerColors ? 1 : 0);
            material.SetFloat(UseForeground, foreground != null && foreground.IsCreated() ? 1 : 0);
            RenderTexture active = RenderTexture.active;
            bool wasSrgb = GL.sRGBWrite;
            try
            {
                GL.sRGBWrite = output.sRGB;
                Graphics.Blit(camera, output, material, 0);
            }
            finally
            {
                GL.sRGBWrite = wasSrgb;
                RenderTexture.active = active;
            }
            lastWasComposite = composite;
            hasOutput = true;
        }

        private void ReleaseTextures()
        {
            if (output != null)
            {
                output.Release();
                UnityEngine.Object.Destroy(output);
                output = null;
            }
            if (camera != null)
            {
                UnityEngine.Object.Destroy(camera);
                camera = null;
            }
            hasOutput = false;
            lastWasComposite = false;
        }

        public void Dispose()
        {
            ReleaseTextures();
            log.Dispose();
            UnityEngine.Object.Destroy(material);
        }
    }
}
