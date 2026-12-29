using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FishTank
{
    public sealed class CalibrationTunnelWorld : IVirtualWorld, IForegroundWorld
    {
        public const string ForegroundBlockName = "Foreground · +100 mm";
        public const float ForegroundCenterZMm = 100f;
        public const float ForegroundDepthMm = 24f;
        public const float ForegroundNearMarginMm = 5f;
        public static readonly Color32 ForegroundColor = new Color32(76, 224, 118, 255);

        private readonly List<Material> materials = new List<Material>();
        private readonly Shader shadowShader;
        private readonly GameObject foregroundBlock;

        public string Id => "tunnel";
        public string DisplayName => "Tunnel";
        public Color BackgroundColor => new Color32(10, 20, 38, 255);
        public Color AmbientColor => new Color(0.25f, 0.30f, 0.38f);
        public float MaxDepthMm => 2200f;
        public bool IsAnimated => false;
        public GameObject Root { get; }
        public Vector3 ForegroundCenterW => new Vector3(0f, 0f, ForegroundCenterZMm);
        public Vector3 ForegroundSizeMm { get; }
        public bool ForegroundEnabled { get; private set; }
        public bool ForegroundVisible => foregroundBlock != null && foregroundBlock.activeSelf;

        public CalibrationTunnelWorld(float widthMm, float heightMm, int layer, Shader unlitShader, int foregroundLayer = -1)
        {
            Root = new GameObject("Projection test geometry") { layer = layer };
            Material wire = MakeMaterial(unlitShader, new Color32(98, 226, 219, 255));
            Material floor = MakeMaterial(unlitShader, new Color32(60, 106, 147, 255));
            var blockShader = Resources.Load<Shader>("TunnelBlock");
            shadowShader = Resources.Load<Shader>("TunnelShadow");
            if (!blockShader || !shadowShader)
                throw new System.InvalidOperationException("Missing tunnel shading resources.");
            Material nearObject = MakeMaterial(blockShader, new Color32(255, 172, 88, 255));
            Material middleObject = MakeMaterial(blockShader, new Color32(248, 103, 141, 255));
            Material distantObject = MakeMaterial(blockShader, new Color32(161, 160, 255, 255));
            Material foregroundObject = MakeMaterial(blockShader, ForegroundColor);

            float x = widthMm / 2f;
            float y = heightMm / 2f;
            Vector3[] front =
            {
                new Vector3(-x, y, 0), new Vector3(x, y, 0),
                new Vector3(x, -y, 0), new Vector3(-x, -y, 0)
            };
            var back = new Vector3[4];
            for (int i = 0; i < 4; i++)
            {
                back[i] = front[i] + new Vector3(0, 0, -1000);
                DrawLine(layer, wire, 2, false, front[i], back[i]);
            }

            DrawLine(layer, wire, 3, true, front);
            DrawLine(layer, wire, 3, true, back);

            for (int i = -6; i <= 6; i++)
            {
                float gridX = i * widthMm / 8f;
                DrawLine(layer, floor, 1.5f, false, new Vector3(gridX, -y, 0), new Vector3(gridX, -y, -2400));
            }
            for (int z = 0; z >= -2400; z -= 200)
                DrawLine(layer, floor, 1.5f, false, new Vector3(-widthMm * 0.75f, -y, z), new Vector3(widthMm * 0.75f, -y, z));

            BuildBox(layer, "Near · 100 mm", new Vector3(-widthMm * 0.21f, -heightMm * 0.24f, -100),
                new Vector3(widthMm * 0.16f, heightMm * 0.52f, 32), nearObject);
            BuildBox(layer, "Middle · 500 mm", new Vector3(widthMm * 0.04f, -heightMm * 0.09f, -500),
                new Vector3(widthMm * 0.20f, heightMm * 0.82f, 78), middleObject);
            BuildBox(layer, "Far · 2000 mm", new Vector3(widthMm * 0.29f, heightMm * 0.05f, -2000),
                new Vector3(widthMm * 0.34f, heightMm * 1.1f, 150), distantObject);

            int fgLayer = foregroundLayer >= 0 ? foregroundLayer : layer;
            ForegroundSizeMm = new Vector3(widthMm * 0.11f, heightMm * 0.28f, ForegroundDepthMm);
            foregroundBlock = BuildBox(fgLayer, ForegroundBlockName, ForegroundCenterW, ForegroundSizeMm, foregroundObject, grounded: false);
            foregroundBlock.SetActive(false);
        }

        public static bool IsForegroundSafe(
            float eyeZMm,
            float nearMm,
            float centerZMm = ForegroundCenterZMm,
            float depthMm = ForegroundDepthMm,
            float marginMm = ForegroundNearMarginMm) =>
            eyeZMm > centerZMm + depthMm * 0.5f + nearMm + marginMm;

        public void SetForegroundEnabled(bool enabled)
        {
            ForegroundEnabled = enabled;
            if (!enabled && foregroundBlock != null)
                foregroundBlock.SetActive(false);
        }

        public bool ToggleForeground()
        {
            SetForegroundEnabled(!ForegroundEnabled);
            return ForegroundEnabled;
        }

        public bool UpdateForegroundVisibility(float eyeZMm, float nearMm)
        {
            bool show = ForegroundEnabled && IsForegroundSafe(eyeZMm, nearMm);
            if (foregroundBlock != null && foregroundBlock.activeSelf != show)
                foregroundBlock.SetActive(show);
            return show;
        }

        public void SetActive(bool active) => Root.SetActive(active);

        public void UpdateWorld(double worldTimeSeconds) { }

        private Material MakeMaterial(Shader shader, Color color)
        {
            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            materials.Add(material);
            return material;
        }

        private void DrawLine(int layer, Material material, float thickness, bool loop, params Vector3[] points)
        {
            var child = new GameObject("Tunnel line") { layer = layer };
            child.transform.SetParent(Root.transform, false);
            LineRenderer line = child.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.widthMultiplier = thickness;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = points.Length;
            for (int i = 0; i < points.Length; i++)
                line.SetPosition(i, OffAxisProjection.ToUnity(points[i]));
        }

        private GameObject BuildBox(int layer, string name, Vector3 center, Vector3 size, Material material, bool grounded = true)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.layer = layer;
            box.transform.SetParent(Root.transform, false);
            box.transform.position = OffAxisProjection.ToUnity(center);
            box.transform.localScale = size;
            material.SetVector("_Size", size);
            var renderer = box.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (grounded)
                AddFloorShadow(box, size);
            DestroySafe(box.GetComponent<Collider>());
            return box;
        }

        // The grid is made of lines, so it has no surface to receive shadow maps.
        // Place a small translucent patch at each base instead of lighting the whole scene.
        private void AddFloorShadow(GameObject box, Vector3 size)
        {
            var center = box.transform.position;
            var cast = new Vector3(0.36f, 0f, 0.75f) * (size.y / 0.86f);
            var patch = GameObject.CreatePrimitive(PrimitiveType.Quad);
            patch.name = box.name + " shadow";
            patch.layer = box.layer;
            patch.transform.SetParent(Root.transform, false);
            patch.transform.position = center + cast * 0.5f + Vector3.down * (size.y * 0.5f - 1f);
            patch.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            patch.transform.localScale = new Vector3(size.x + cast.x + 30f, size.z + cast.z + 30f, 1f);
            DestroySafe(patch.GetComponent<Collider>());
            var material = new Material(shadowShader);
            materials.Add(material);
            material.SetVector("_Footprint", new Vector4(center.x, center.z, size.x / 2f, size.z / 2f));
            material.SetVector("_Cast", new Vector4(cast.x, cast.z, 0f, 0f));
            var renderer = patch.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        public void Dispose()
        {
            if (Root != null)
                DestroySafe(Root);
            foreach (Material material in materials)
                if (material != null)
                    DestroySafe(material);
            materials.Clear();
        }

        private static void DestroySafe(Object item)
        {
            if (item == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(item);
            else
                Object.DestroyImmediate(item);
        }
    }
}
