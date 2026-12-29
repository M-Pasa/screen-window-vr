using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace FishTank
{
    public sealed class IstanbulWorld : IVirtualWorld, IForegroundWorld
    {
        public string Id => "istanbul";
        public string DisplayName => "Istanbul";
        public Color BackgroundColor => new Color32(88, 123, 167, 255);
        public Color AmbientColor => Color.black;
        public float MaxDepthMm => 4200;
        public bool IsAnimated => true;
        public GameObject Root { get; }

        private readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        private GameObject model;
        private AnimationClip clip;
        private Transform ferry, reflectedFerry;
        private Material water;
        private readonly float scale;

        private readonly int foregroundLayer;
        private readonly float panelWidth, panelHeight;
        private Transform table;
        private GameObject shelf;
        private float frontDepth;
        public bool ForegroundEnabled { get; private set; }
        public bool ForegroundVisible => shelf && shelf.activeSelf;

        public IstanbulWorld(int layer, float width, float height, int foregroundLayer = 31)
        {
            this.foregroundLayer = foregroundLayer;
            panelWidth = width;
            panelHeight = height;
            Root = new GameObject("Istanbul | Üsküdar balcony") { layer = layer };
            Root.SetActive(false);
            scale = Mathf.Min(1, width / 476, height / 269);
            Root.transform.localScale = Vector3.one * (100 * scale);
            Root.transform.rotation = Quaternion.Euler(0,180,0);
        }

        public void SetActive(bool active)
        {
            if (active && !model) Load();
            Root.SetActive(active);
        }

        private void Load()
        {
            const string path = "Istanbul/Istanbul";
            var prefab = Resources.Load<GameObject>(path);
            var surface = Resources.Load<Shader>("Istanbul/Sunset");
            var transparent = Resources.Load<Shader>("Istanbul/Water");
            clip = Resources.Load<AnimationClip>(path);
            if (!prefab || !clip || !surface || !transparent || !surface.isSupported || !transparent.isSupported)
                throw new InvalidOperationException("Missing Istanbul mesh, motion or URP shader.");
            model = Object.Instantiate(prefab, Root.transform, false);
            if (!model.TryGetComponent<Animator>(out var animator)) animator = model.AddComponent<Animator>();
            animator.enabled = false;
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = Root.layer;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                Configure(r);
                var slots = r.sharedMaterials;
                for (int i=0; i<slots.Length; ++i)
                {
                    var source = slots[i];
                    if (!materials.TryGetValue(source.name, out var m))
                    {
                        m = CreateMaterial(source, surface, transparent);
                        materials.Add(source.name,m);
                    }
                    slots[i] = m;
                }
                r.sharedMaterials = slots;
            }

            // The FBX coast is Z-up in local coordinates. Reflect only the silhouettes
            // that meet the water, sharing meshes and materials with the visible scene.
            var coast = model.transform.Find("Coast | downward sightline");
            // Stage the distant scenery as a shallower miniature for a small panel.
            // Leave the tea service and railing at the aperture scale.
            if (scale < .8f)
            {
                coast.localScale = Vector3.one * .6f;
                model.transform.localScale = new Vector3(1,1,.69f);
            }
            ferry = coast.Find("Vapur | crossing");
            var mirror = new GameObject("Below water") { layer = Root.layer }.transform;
            mirror.SetParent(coast, false);
            mirror.localPosition = Vector3.forward * (2 * coast.Find("Bosphorus | rippled surface").localPosition.z);
            mirror.localScale = new Vector3(1,1,-1);
            foreach (string name in new[] { "Salacak islet", "Vapur | crossing", "15 July Martyrs Bridge | suspension span", "Waterfront houses and trees" })
            {
                var copy = Object.Instantiate(coast.Find(name), mirror, false);
                if (name == ferry.name) reflectedFerry = copy;
            }
            table = model.transform.Find("Tea table");
            // The imported glass starts at .045 and the saucer well at .042
            // in the Z-up tea table. Seat it before cloning the foreground set.
            table.Find("İnce belli | glass and amber tea").localPosition += Vector3.back * .003f;
            if (ForegroundEnabled) BuildTeaShelf();
            ExtendSet(coast,mirror);
            UpdateWorld(0);
        }

        // The original set was built for the centered preview. Continue the coast
        // with shared meshes so even grazing rays reach land or sky.
        private void ExtendSet(Transform coast, Transform mirror)
        {
            var sky = coast.Find("Sky surround");
            sky.localScale = new Vector3(9,1,12);
            coast.Find("Bosphorus | rippled surface").localScale = new Vector3(12,1,1);

            void Repeat(Transform source, float dx, bool reflect = false)
            {
                var tile = Object.Instantiate(source,source.parent,false);
                tile.localPosition += Vector3.right * dx;
                if (reflect) Object.Instantiate(tile,mirror,false);
            }
            foreach (int side in new[]{-1,1})
            {
                var rail = model.transform.Find("Iron rail and brass collars");
                Repeat(rail,side*7);
                for (int i=1; i<=5; ++i)
                {
                    Repeat(coast.Find("Four ridgelines"),side*i*37.15f);
                    Repeat(coast.Find("Waterfront houses and trees"),side*i*25.65f,true);
                    Repeat(coast.Find("Old city rooftops"),side*i*27.9f);
                }
            }
            // A deep apron fills the opening below the sill when looking down.
            var apron = new GameObject("Balcony apron") {layer = Root.layer};
            apron.transform.SetParent(model.transform,false);
            apron.transform.localPosition = new Vector3(0,-4.75f,-1.2f);
            apron.transform.localScale = new Vector3(20,6,.5f);
            apron.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var renderer = apron.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials["Sandstone"];
            Configure(renderer);
        }

        // Place a copy outside the animated FBX hierarchy. The original table
        // stays untouched and can return immediately when tracking is too close.
        private void BuildTeaShelf()
        {
            float unit = Mathf.Min(1, panelWidth / 450f, panelHeight / 215f);
            var center = new Vector3(panelWidth*.305f, -panelHeight*.5f+17*unit, -66*unit);
            shelf = new GameObject("Tea shelf") { layer = foregroundLayer };
            var anchor = shelf.transform;
            anchor.SetParent(Root.transform, false);
            anchor.SetPositionAndRotation(center,Quaternion.identity);
            anchor.localScale = Vector3.one * (unit / (100*scale));
            shelf.SetActive(false);

            // Preserve the imported Z-up frame and uniform scale of the tea set.
            foreach (Transform part in table)
            {
                if (part.name == "Café tabletop") continue;
                var copy = Object.Instantiate(part,anchor,false);
                copy.localPosition = Vector3.up * part.localPosition.z * 110;
                copy.localRotation = table.rotation * part.localRotation;
                copy.localScale = part.localScale * 110;
                foreach (var t in copy.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = foregroundLayer;
            }

            var wood = new Material(materials["Polished walnut"]) { name = "Tea tray walnut" };
            materials.Add(wood.name,wood);
            wood.SetVector("_Tray",new Vector4(center.x, center.z, 1/unit, 1));
            void Piece(string name, string mesh, string finish, Vector3 pos, Vector3 size, float pitch=0)
            {
                var part = new GameObject(name) { layer = foregroundLayer };
                part.transform.SetParent(anchor,false);
                part.transform.localPosition = pos;
                part.transform.localRotation = Quaternion.Euler(pitch,0,0);
                var shape = Resources.GetBuiltinResource<Mesh>(mesh);
                var bounds = shape.bounds.size;
                part.transform.localScale = new Vector3(size.x/bounds.x,size.y/bounds.y,size.z/bounds.z);
                part.AddComponent<MeshFilter>().sharedMesh = shape;
                var r = part.AddComponent<MeshRenderer>();
                r.sharedMaterial = materials[finish];
                Configure(r);
            }

            // Dimensions are in mm. The saucer starts at +1.87 mm.
            Piece("Serving board","Cylinder.fbx",wood.name,new Vector3(0,-3,0),new Vector3(124,9.6f,124));
            Piece("Brass lip","Cylinder.fbx","Brass",new Vector3(0,-1,0),new Vector3(125,2,125));
            Piece("Lower edge","Cylinder.fbx","Brass",new Vector3(0,-8,0),new Vector3(121,1.1f,121));
            foreach (int side in new[]{-1,1})
            {
                float x = side * 31;
                Piece("Mount","Cube.fbx","Brass",new Vector3(x,-15,64),new Vector3(13,30,4));
                Piece("Arm","Cube.fbx","Balcony iron",new Vector3(x,-11,18),new Vector3(8,5,90));
                Piece("Brace","Cube.fbx","Brass",new Vector3(x,-19,39),new Vector3(4,4,49),17);
            }
            frontDepth = 128.5f*unit;
        }

        public bool ToggleForeground()
        {
            SetForegroundEnabled(!ForegroundEnabled);
            return ForegroundEnabled;
        }

        public void SetForegroundEnabled(bool enabled)
        {
            ForegroundEnabled = enabled;
            if (enabled && table && !shelf) BuildTeaShelf();
            if (!enabled) ShowShelf(false);
        }

        private void ShowShelf(bool visible)
        {
            if (shelf && shelf.activeSelf != visible) shelf.SetActive(visible);
            if (table && table.gameObject.activeSelf == visible) table.gameObject.SetActive(!visible);
        }

        public bool UpdateForegroundVisibility(float eyeZMm, float nearMm)
        {
            ShowShelf(ForegroundEnabled && eyeZMm > frontDepth + nearMm + 5);
            return ForegroundVisible;
        }

        private static void Configure(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private Material CreateMaterial(Material source, Shader surface, Shader transparent)
        {
            string key = source.name;
            bool sea = key == "Deep turquoise water";
            bool glass = key == "Thin cut glass";
            var m = new Material(sea || glass ? transparent : surface) { name = key };
            if (sea) water = m;
            else if (glass)
            {
                m.EnableKeyword("_GLASS");
                m.renderQueue = 3010;
            }
            else
            {
                m.SetVector("_Tint",source.color.linear);
                switch (key)
                {
                    case "Apricot and blue twilight": m.EnableKeyword("_SKY"); break;
                    case "Amber solar disc": m.SetVector("_Light",new Vector4(0,0,3,0)); break;
                    case "Lanterns": m.SetVector("_Light",new Vector4(0,0,2,0)); break;
                    case "Brass": case "Nickel": case "Aged lead": case "Balcony iron":
                        m.SetVector("_Light",new Vector4(.7f,0,0,0)); break;
                    case "Rize black tea": m.SetVector("_Light",new Vector4(.05f,0,0,-.2f)); break;
                    case "Porcelain":
                        m.SetVector("_Light",new Vector4(.27f,0,0,.14f)); break;
                    case "Polished walnut": case "Oak beams":
                        m.SetVector("_Light",new Vector4(.12f,1,0,0)); break;
                }
                if (key.StartsWith("Liquid gold")) m.SetVector("_Light",new Vector4(0,0,1,0));
            }
            return m;
        }

        public void UpdateWorld(double worldTimeSeconds)
        {
            if (!model) return;
            // Start on open water. Extend the ferry's route past both edges so its
            // position wraps offscreen even when viewing from the side.
            double time = worldTimeSeconds + 508.0 / 30;
            clip.SampleAnimation(model,(float)(time % clip.length));
            var p = ferry.localPosition;
            float crossing = (float)((worldTimeSeconds * 2 + 508.0 / 30 + 12) % 48) - 12;
            p.x = .694f - .535f * (crossing - 12);
            p.y = 13 - .03f * crossing;
            ferry.localPosition = p;
            reflectedFerry.SetLocalPositionAndRotation(p,ferry.localRotation);
            water.SetFloat("_Seconds",(float)(worldTimeSeconds % 4096));
        }

        public void Dispose()
        {
            Destroy(Root);
            foreach (var m in materials.Values) Destroy(m);
            materials.Clear();
        }

        private static void Destroy(Object obj)
        {
            if (Application.isPlaying) Object.Destroy(obj);
            else Object.DestroyImmediate(obj);
        }
    }
}
