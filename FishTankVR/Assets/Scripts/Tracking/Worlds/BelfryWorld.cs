using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FishTank
{
    /// <summary>The belfry is a scale model behind the calibrated window. All distances here are mm.</summary>
    public sealed class BelfryWorld : IVirtualWorld
    {
        [Serializable] private sealed class Drive
        {
            public string node;
            public double degreesPerSecond;
            [NonSerialized] public Transform pivot;
            [NonSerialized] public Quaternion start;
        }

        [Serializable] private sealed class Motion
        {
            public Drive[] drives;
            public string hammer;
        }

        public string Id => "clockmaker";
        public string DisplayName => "Clock Tower";
        public Color BackgroundColor => new Color32(14, 18, 27, 255);
        public Color AmbientColor => Color.black;
        public float MaxDepthMm => 960;
        public bool IsAnimated => true;
        public GameObject Root { get; }

        private readonly int layer;
        private readonly Dictionary<string, Material> surfaces = new Dictionary<string, Material>();
        private Motion motion;
        private Transform hammer;
        private Quaternion hammerRest;
        private GameObject model;
        private const float Scale = 62;
        private static readonly Vector3 DialCentre = new Vector3(1.43f, 2.94f, -3.45f);
        private static readonly Vector3 ViewCentre = new Vector3(48, -119, 483);

        // Blender frames relative to frame 1. The FBX rest pose is already cocked by five degrees.
        private static readonly int[] StrikeFrames = { 0,69,86,98,102,107,111,114,117,121,128,150 };
        private static readonly float[] StrikeAngles = { 0,0,-3,-9,-9,-6,0,5,1.2f,-1,0,0 };

        public static RenderTexture CreateTarget(float width, float height) =>
            new RenderTexture(1920, Mathf.RoundToInt(1920 * height / width), 24)
            {
                name = "Belfry supersampled view",
                useMipMap = true,
                autoGenerateMips = true,
                filterMode = FilterMode.Trilinear,
                wrapMode = TextureWrapMode.Clamp
            };

        public BelfryWorld(int layer)
        {
            this.layer = layer;
            Root = new GameObject("Westminster | belfry") { layer = layer };
            Root.SetActive(false);
        }

        public void SetActive(bool active)
        {
            if (active && !model) Load();
            Root.SetActive(active);
        }

        private void Load()
        {
            var prefab = Resources.Load<GameObject>("Belfry/Belfry");
            var shader = Resources.Load<Shader>("Belfry/Surface");
            var json = Resources.Load<TextAsset>("Belfry/Motion");
            if (!prefab || !shader || !json || !shader.isSupported)
                throw new InvalidOperationException("Belfry mesh, shader or motion asset unavailable.");

            motion = JsonUtility.FromJson<Motion>(json.text);
            model = Object.Instantiate(prefab, Root.transform, false);
            var animator = model.GetComponent<Animator>();
            if (animator) animator.enabled = false;
            // Open the two camera-facing walls, retaining the full four-dial source asset.
            var transforms = new Dictionary<string, Transform>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                t.gameObject.layer = layer;
                transforms[t.name] = t;
                if (t.name.Contains("South dial") || t.name.Contains("West dial"))
                    t.gameObject.SetActive(false);
            }
            foreach (Drive d in motion.drives)
            {
                d.pivot = transforms[d.node];
            }
            hammer = transforms[motion.hammer];

            Root.transform.localScale = Vector3.one * Scale;
            Root.transform.rotation = Quaternion.Euler(0,135,0);
            Root.transform.position = ViewCentre - Root.transform.TransformVector(DialCentre);
            Matrix4x4 gallery = Matrix4x4.Translate(-DialCentre) * Root.transform.worldToLocalMatrix;
            // Stage the movement towards the opening, where its teeth and parallax read clearly.
            var movement = new GameObject("Clockwork assembly").transform;
            movement.gameObject.layer = layer;
            movement.SetParent(model.transform, false);
            movement.position = motion.drives[0].pivot.position;
            transforms["04_Great train"].SetParent(movement,true);
            foreach (var drive in motion.drives)
            {
                drive.pivot.SetParent(movement,true);
                drive.start = drive.pivot.localRotation;
            }
            movement.localScale *= 1.43f;
            movement.position = new Vector3(156, -98, 111);
            movement.Rotate(Vector3.up, 8, Space.World);

            // Keep the mouth of the bell and its hammer together below the upper bezel.
            // Anchor at the lip, independent of the height of the room.
            var headstock = new GameObject("Bell suspension").transform;
            headstock.gameObject.layer = layer;
            headstock.SetParent(model.transform, false);
            headstock.position = ViewCentre + Vector3.up * (2.16f * Scale);
            transforms["09_Great Bell"].SetParent(headstock,true);
            hammer.SetParent(headstock,true);
            hammerRest = hammer.localRotation;
            headstock.localScale *= .54f;
            headstock.position = new Vector3(24, 16, 239);

            // Hang the counterweights close to the left jamb. These use the original linked mesh.
            Transform weights = transforms["05_Weight drive"];
            var bounds = weights.GetComponent<MeshFilter>().sharedMesh.bounds;
            var anchor = bounds.center - Vector3.forward * bounds.extents.z;
            weights.position += new Vector3(-209, -113, 51) - weights.TransformPoint(anchor);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                Material[] slots = r.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    bool roof = r.name == "07_Steeple";
                    string key = roof ? "Roof/" + source.name : source.name;
                    if (!surfaces.TryGetValue(key, out var surface))
                    {
                        surface = MakeSurface(source, shader);
                        surface.SetMatrix("_ToGallery",gallery);
                        surface.SetFloat("_CutDepth", roof ? ViewCentre.z : 0);
                        surfaces.Add(key,surface);
                    }
                    slots[i] = surface;
                }
                r.sharedMaterials = slots;
            }
            // Fill the foreground beyond the diamond-shaped gallery floor.
            float floor = ViewCentre.y - (2.94f - .36f) * Scale;
            Panel(new Vector3(ViewCentre.x, floor - 7, 310), new Vector3(1040, 12, 620), "Quarter sawn oak");

            // Return panels hide the exposed masonry ends when looking in from the side.
            foreach (int side in new[] {-1, 1})
            {
                Panel(new Vector3(ViewCentre.x + side*396,0,463),new Vector3(56,720,55),"Chestnut");
                Panel(new Vector3(ViewCentre.x + side*374,0,434),new Vector3(5,720,4),"Oxidised bronze");
                Panel(new Vector3(ViewCentre.x + side*418,0,434),new Vector3(5,720,4),"Oxidised bronze");
                Panel(new Vector3(ViewCentre.x + side*424,0,229),new Vector3(18,720,458),"Prussian blue enamel");
            }
        }

        private void Panel(Vector3 position, Vector3 size, string material)
        {
            var panel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            panel.name = "Gallery return";
            panel.layer = layer;
            var collider = panel.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            panel.transform.position = position;
            panel.transform.localScale = size;
            panel.transform.SetParent(Root.transform,true);
            var renderer = panel.GetComponent<Renderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterial = surfaces[material];
        }

        private static Material MakeSurface(Material source, Shader shader)
        {
            var m = new Material(shader) { name = source.name };
            Vector4 tint = source.color.linear;
            Vector4 surface = Vector4.zero;
            switch (source.name)
            {
                case "Hammered brass": case "Turned edges": case "Oxidised bronze":
                case "Patinated bell metal": case "Steel":
                    surface = new Vector4(.86f,.66f,0,0); break;
                case "Cast gunmetal": case "Brunswick enamel": case "Wrought iron":
                case "Verdigris": case "Prussian blue enamel":
                    surface = new Vector4(.55f,.25f,0,0); break;
                case "Quarter sawn oak": case "Chestnut": surface.z = 1; break;
                case "Opal dial": surface.w = 1.35f; break;
                case "Gaslight": surface.w = 2; break;
            }
            m.SetVector("_Tint", tint);
            m.SetVector("_Surface", surface);
            return m;
        }

        public static float HammerAngle(double seconds)
        {
            double frame = (seconds % 5) * 30;
            for (int i = 1; i < StrikeFrames.Length; i++)
                if (frame <= StrikeFrames[i])
                    return Mathf.Lerp(StrikeAngles[i-1], StrikeAngles[i],
                        (float)((frame - StrikeFrames[i-1]) / (StrikeFrames[i]-StrikeFrames[i-1])));
            return 0;
        }

        public void UpdateWorld(double worldTimeSeconds)
        {
            if (!model) return;
            // Absolute time preserves the gear phase across pauses and the 20 s FBX clip boundary.
            foreach (Drive d in motion.drives)
                d.pivot.localRotation = d.start * Quaternion.AngleAxis(
                    (float)(-worldTimeSeconds * d.degreesPerSecond % 360), Vector3.forward);
            hammer.localRotation = hammerRest * Quaternion.AngleAxis(-HammerAngle(worldTimeSeconds), Vector3.forward);
        }

        public void Dispose()
        {
            Destroy(Root);
            foreach (var m in surfaces.Values) Destroy(m);
            surfaces.Clear();
        }

        private static void Destroy(Object item)
        {
            if (Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }
    }
}
