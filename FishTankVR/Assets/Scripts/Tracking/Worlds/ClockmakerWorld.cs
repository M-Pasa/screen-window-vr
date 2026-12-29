using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FishTank
{
    /// <summary>
    /// Antique brass, copper, and walnut clockwork interior with a hidden miniature workshop.
    /// </summary>
    public sealed class ClockmakerWorld : IVirtualWorld
    {
        private const float GearModuleMm = 6.5f;
        private const int Gear1Teeth = 24;
        private const int Gear2Teeth = 12;
        private const int Gear3Teeth = 18;
        private const double Gear1OmegaDegPerSec = 24.0;

        private readonly int layer;
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Mesh> meshes = new List<Mesh>();
        private readonly List<Texture2D> textures = new List<Texture2D>();

        private readonly Transform gear1;
        private readonly Transform gear2;
        private readonly Transform gear3;
        private readonly Transform pendulumPivot;
        private readonly Transform weightLeft;
        private readonly Transform weightRight;
        private readonly Transform hourHand;
        private readonly Transform minuteHand;

        private readonly double gear1BaseDeg;
        private readonly double gear2BaseDeg;
        private readonly double gear3BaseDeg;
        private readonly double line12Rad;
        private readonly double line23Rad;

        public string Id => "clockmaker";
        public string DisplayName => "Clockmaker";
        public Color BackgroundColor => new Color32(18, 22, 34, 255);
        public Color AmbientColor => new Color(0.24f, 0.27f, 0.36f);
        public float MaxDepthMm => 3400f;
        public bool IsAnimated => true;
        public GameObject Root { get; }

        public ClockmakerWorld(float widthMm, float heightMm, int layer, Shader fallbackUnlit)
        {
            this.layer = layer;
            Root = new GameObject("World · Clockmaker") { layer = layer };

            Shader lit = Shader.Find("Universal Render Pipeline/Lit")
                      ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                      ?? fallbackUnlit;

            Material brass = MakeLit(lit, new Color32(212, 166, 74, 255), 0.85f, 0.72f);
            Material copper = MakeLit(lit, new Color32(194, 108, 66, 255), 0.82f, 0.68f);
            Material walnut = MakeLit(lit, new Color32(72, 42, 26, 255), 0.08f, 0.35f);
            Material darkWood = MakeLit(lit, new Color32(44, 26, 18, 255), 0.05f, 0.28f);
            Material steel = MakeLit(lit, new Color32(95, 110, 132, 255), 0.90f, 0.78f);
            Material warmLamp = MakeEmissive(lit, new Color32(255, 214, 130, 255), new Color(1.6f, 1.15f, 0.5f));
            Material blueprintMat = MakeTextured(lit, CreateBlueprintTexture(), 0.05f, 0.25f);
            Material plaqueMat = MakeTextured(lit, CreatePlaqueTexture(), 0.75f, 0.65f);
            Material clockFaceMat = MakeTextured(lit, CreateClockFaceTexture(), 0.1f, 0.45f,
                new Color(0.35f, 0.28f, 0.16f));

            BuildLighting();
            BuildForegroundFrame(widthMm, heightMm, walnut, brass, steel);

            // Hidden workshop (-560 to -860 mm) partially concealed by mid-ground pillar & gears
            BuildHiddenWorkshop(walnut, darkWood, brass, steel, warmLamp, blueprintMat, plaqueMat);

            // Mid-distance gear train (-200 to -450 mm) and occluding structural pillar
            BuildBox("Occluding Pillar", new Vector3(-92, 8, -235), new Vector3(38, 265, 34), walnut);
            BuildBox("Pillar Cap", new Vector3(-92, 132, -235), new Vector3(48, 16, 44), brass);

            Vector2 g1Pos = new Vector2(-18, 12);
            float d12 = ComputeMeshedCenterDistance(GearModuleMm, Gear1Teeth, Gear2Teeth);
            line12Rad = -0.35; // down-right
            Vector2 g2Pos = g1Pos + new Vector2(Mathf.Cos((float)line12Rad), Mathf.Sin((float)line12Rad)) * d12;

            float d23 = ComputeMeshedCenterDistance(GearModuleMm, Gear2Teeth, Gear3Teeth);
            line23Rad = 0.55; // up-right
            Vector2 g3Pos = g2Pos + new Vector2(Mathf.Cos((float)line23Rad), Mathf.Sin((float)line23Rad)) * d23;

            gear1BaseDeg = 0.0;
            gear2BaseDeg = ComputeMeshedAngle(gear1BaseDeg * Math.PI / 180.0, line12Rad, Gear1Teeth, Gear2Teeth) * 180.0 / Math.PI;
            gear3BaseDeg = ComputeMeshedAngle(gear2BaseDeg * Math.PI / 180.0, line23Rad, Gear2Teeth, Gear3Teeth) * 180.0 / Math.PI;

            gear1 = BuildGear("Gear 1 (24T Brass)", new Vector3(g1Pos.x, g1Pos.y, -320), GearModuleMm, Gear1Teeth, 16f, brass, steel);
            gear2 = BuildGear("Gear 2 (12T Copper)", new Vector3(g2Pos.x, g2Pos.y, -320), GearModuleMm, Gear2Teeth, 16f, copper, steel);
            gear3 = BuildGear("Gear 3 (18T Brass)", new Vector3(g3Pos.x, g3Pos.y, -320), GearModuleMm, Gear3Teeth, 16f, brass, steel);

            // Second opening (-1000 to -1500 mm): pendulum & counterweights on the right
            pendulumPivot = BuildPendulum(new Vector3(95, 200, -1180), brass, copper);
            (weightLeft, weightRight) = BuildCounterweights(new Vector3(175, 0, -1340), brass, steel);

            // Distant illuminated Roman-numeral clock face & vault (-2000 to -3000 mm)
            (hourHand, minuteHand) = BuildDistantClockVault(walnut, brass, steel, clockFaceMat);
        }

        public static float ComputeMeshedCenterDistance(float moduleMm, int teeth1, int teeth2) =>
            moduleMm * (teeth1 + teeth2) * 0.5f;

        public static double ComputeMeshedAngularVelocity(double omega1, int teeth1, int teeth2) =>
            -omega1 * teeth1 / teeth2;

        public static double ComputeMeshedAngle(double theta1Rad, double lineAngleRad, int teeth1, int teeth2) =>
            lineAngleRad + Math.PI + Math.PI / teeth2 - (double)teeth1 / teeth2 * (theta1Rad - lineAngleRad);

        public static float ComputeCounterweightOffsetMm(double timeSeconds, float amplitudeMm = 48f) =>
            (float)(Math.Sin(timeSeconds * 0.45) * amplitudeMm);

        public void SetActive(bool active) => Root.SetActive(active);

        public void UpdateWorld(double worldTimeSeconds)
        {
            double theta1Deg = gear1BaseDeg + Gear1OmegaDegPerSec * worldTimeSeconds;
            double omega2 = ComputeMeshedAngularVelocity(Gear1OmegaDegPerSec, Gear1Teeth, Gear2Teeth);
            double omega3 = ComputeMeshedAngularVelocity(omega2, Gear2Teeth, Gear3Teeth);

            if (gear1 != null)
                gear1.localRotation = Quaternion.Euler(0, 0, (float)theta1Deg);
            if (gear2 != null)
                gear2.localRotation = Quaternion.Euler(0, 0, (float)(gear2BaseDeg + omega2 * worldTimeSeconds));
            if (gear3 != null)
                gear3.localRotation = Quaternion.Euler(0, 0, (float)(gear3BaseDeg + omega3 * worldTimeSeconds));

            if (pendulumPivot != null)
            {
                float swing = (float)(Math.Sin(worldTimeSeconds * Math.PI) * 10.0);
                pendulumPivot.localRotation = Quaternion.Euler(0, 0, swing);
            }

            float wOff = ComputeCounterweightOffsetMm(worldTimeSeconds);
            if (weightLeft != null)
                weightLeft.localPosition = OffAxisProjection.ToUnity(new Vector3(155, -20 + wOff, -1340));
            if (weightRight != null)
                weightRight.localPosition = OffAxisProjection.ToUnity(new Vector3(205, 10 - wOff, -1340));

            if (minuteHand != null)
                minuteHand.localRotation = Quaternion.Euler(0, 0, (float)(-worldTimeSeconds * 12.0));
            if (hourHand != null)
                hourHand.localRotation = Quaternion.Euler(0, 0, (float)(-worldTimeSeconds * 1.0));
        }

        private void BuildLighting()
        {
            var dirGo = new GameObject("Clockmaker Rim Light") { layer = layer };
            dirGo.transform.SetParent(Root.transform, false);
            dirGo.transform.rotation = Quaternion.Euler(28f, -32f, 0f);
            Light dir = dirGo.AddComponent<Light>();
            dir.type = LightType.Directional;
            dir.color = new Color(0.75f, 0.84f, 1.0f);
            dir.intensity = 1.25f;
            dir.cullingMask = 1 << layer;

            var lampLight = new GameObject("Workshop Warm Lamp") { layer = layer };
            lampLight.transform.SetParent(Root.transform, false);
            lampLight.transform.position = OffAxisProjection.ToUnity(new Vector3(-135, -30, -680));
            Light pt = lampLight.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = new Color(1.0f, 0.78f, 0.42f);
            pt.range = 1600f;
            pt.intensity = 3.2f;
            pt.cullingMask = 1 << layer;

            var faceLight = new GameObject("Clock Face Glow") { layer = layer };
            faceLight.transform.SetParent(Root.transform, false);
            faceLight.transform.position = OffAxisProjection.ToUnity(new Vector3(0, 40, -2100));
            Light pt2 = faceLight.AddComponent<Light>();
            pt2.type = LightType.Point;
            pt2.color = new Color(1.0f, 0.86f, 0.62f);
            pt2.range = 2400f;
            pt2.intensity = 2.6f;
            pt2.cullingMask = 1 << layer;
        }

        private void BuildForegroundFrame(float w, float h, Material walnut, Material brass, Material steel)
        {
            float hx = w * 0.5f;
            float hy = h * 0.5f;
            // Inner frame (-75 mm) keeping the center wide open
            BuildBox("Frame Top", new Vector3(0, hy - 8, -75), new Vector3(w, 18, 28), walnut);
            BuildBox("Frame Bottom", new Vector3(0, -hy + 8, -75), new Vector3(w, 18, 28), walnut);
            BuildBox("Frame Left", new Vector3(-hx + 8, 0, -75), new Vector3(18, h, 28), walnut);
            BuildBox("Frame Right", new Vector3(hx - 8, 0, -75), new Vector3(18, h, 28), walnut);

            // Corner brass brackets + bolts + slender tie-rods (-110 mm)
            float[] sx = { -hx + 16, hx - 16 };
            float[] sy = { hy - 16, -hy + 16 };
            foreach (float x in sx)
            {
                foreach (float y in sy)
                {
                    BuildBox("Corner Bracket", new Vector3(x, y, -65), new Vector3(26, 26, 12), brass);
                    BuildCylinder("Bolt", new Vector3(x, y, -58), 5f, 8f, steel, Quaternion.Euler(90, 0, 0));
                }
            }
            BuildCylinder("Tie Rod L", new Vector3(-hx + 34, 0, -115), 3.2f, h - 24, brass, Quaternion.identity);
            BuildCylinder("Tie Rod R", new Vector3(hx - 34, 0, -115), 3.2f, h - 24, brass, Quaternion.identity);
        }

        private void BuildHiddenWorkshop(Material walnut, Material darkWood, Material brass, Material steel,
            Material warmLamp, Material blueprintMat, Material plaqueMat)
        {
            // Workbench & catwalk on the left (-560 to -860 mm), partially hidden behind the pillar at x=-92
            BuildBox("Workbench Top", new Vector3(-140, -82, -710), new Vector3(190, 14, 240), walnut);
            BuildBox("Workbench Apron", new Vector3(-140, -115, -710), new Vector3(170, 56, 210), darkWood);
            BuildBox("Catwalk Plank", new Vector3(-40, -122, -620), new Vector3(140, 10, 420), darkWood);

            // Banker's lamp on the desk
            BuildCylinder("Lamp Base", new Vector3(-175, -71, -670), 18f, 8f, brass, Quaternion.identity);
            BuildCylinder("Lamp Stem", new Vector3(-175, -44, -670), 3.5f, 52f, brass, Quaternion.identity);
            BuildBox("Lamp Shade", new Vector3(-164, -20, -670), new Vector3(32, 16, 24), warmLamp);

            // Blueprint drafting sheet angled slightly on the desk surface
            BuildBox("Blueprint Sheet", new Vector3(-125, -73, -685), new Vector3(84, 2, 60), blueprintMat,
                Quaternion.Euler(0, 14f, 0));

            // Engraved CSE-462 brass plaque mounted on the back wall of the bench alcove
            BuildBox("CSE-462 Plaque", new Vector3(-145, -24, -815), new Vector3(92, 34, 6), plaqueMat,
                Quaternion.Euler(0, 12f, 0));

            // Tiny brass tools & spare gear on desk
            BuildBox("Caliper Beam", new Vector3(-92, -73, -640), new Vector3(44, 2.5f, 5), steel,
                Quaternion.Euler(0, -25f, 0));
            BuildCylinder("Spare Gear", new Vector3(-185, -73, -745), 16f, 4f, brass, Quaternion.identity);
        }

        private Transform BuildGear(string name, Vector3 center, float moduleMm, int teeth, float thicknessMm,
            Material gearMat, Material axleMat)
        {
            var pivot = new GameObject(name) { layer = layer };
            pivot.transform.SetParent(Root.transform, false);
            pivot.transform.position = OffAxisProjection.ToUnity(center);

            Mesh mesh = CreateSpokedGearMesh(moduleMm, teeth, thicknessMm);
            meshes.Add(mesh);
            var mf = pivot.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = pivot.AddComponent<MeshRenderer>();
            mr.sharedMaterial = gearMat;

            BuildCylinder($"{name} Axle", new Vector3(center.x, center.y, center.z - 25), 6.5f, 110f,
                axleMat, Quaternion.Euler(90, 0, 0));
            return pivot.transform;
        }

        private Transform BuildPendulum(Vector3 pivotPos, Material brass, Material copper)
        {
            var pivot = new GameObject("Pendulum Pivot") { layer = layer };
            pivot.transform.SetParent(Root.transform, false);
            pivot.transform.position = OffAxisProjection.ToUnity(pivotPos);

            BuildCylinder("Pendulum Rod", new Vector3(0, -140, 0), 3.2f, 280f, brass, Quaternion.identity, pivot.transform);
            BuildCylinder("Pendulum Bob", new Vector3(0, -275, 0), 34f, 14f, copper, Quaternion.Euler(90, 0, 0), pivot.transform);
            return pivot.transform;
        }

        private (Transform left, Transform right) BuildCounterweights(Vector3 center, Material brass, Material steel)
        {
            BuildCylinder("Chain Left", new Vector3(155, 65, center.z), 1.8f, 280f, steel, Quaternion.identity);
            BuildCylinder("Chain Right", new Vector3(205, 65, center.z), 1.8f, 280f, steel, Quaternion.identity);

            Transform wl = BuildCylinder("Weight Left", new Vector3(155, -20, center.z), 14f, 52f, brass, Quaternion.identity);
            Transform wr = BuildCylinder("Weight Right", new Vector3(205, 10, center.z), 14f, 52f, brass, Quaternion.identity);
            return (wl, wr);
        }

        private (Transform hour, Transform minute) BuildDistantClockVault(Material walnut, Material brass, Material steel, Material faceMat)
        {
            // Deep walnut vault ribs (-1800 to -2800 mm)
            for (int z = -1800; z >= -2600; z -= 400)
            {
                BuildBox("Vault Arch Top", new Vector3(0, 210, z), new Vector3(720, 24, 28), walnut);
                BuildBox("Vault Arch Left", new Vector3(-340, 0, z), new Vector3(28, 440, 28), walnut);
                BuildBox("Vault Arch Right", new Vector3(340, 0, z), new Vector3(28, 440, 28), walnut);
            }

            // Illuminated Roman-numeral clock face at z = -2550 mm
            BuildCylinder("Clock Bezel", new Vector3(0, 15, -2565), 215f, 24f, brass, Quaternion.Euler(90, 0, 0));
            BuildCylinder("Clock Dial", new Vector3(0, 15, -2548), 198f, 8f, faceMat, Quaternion.Euler(90, 0, 0));

            var hourPivot = new GameObject("Hour Hand Pivot") { layer = layer };
            hourPivot.transform.SetParent(Root.transform, false);
            hourPivot.transform.position = OffAxisProjection.ToUnity(new Vector3(0, 15, -2535));
            BuildBox("Hour Hand", new Vector3(0, 48, 0), new Vector3(12, 105, 6), steel, Quaternion.identity, hourPivot.transform);

            var minPivot = new GameObject("Minute Hand Pivot") { layer = layer };
            minPivot.transform.SetParent(Root.transform, false);
            minPivot.transform.position = OffAxisProjection.ToUnity(new Vector3(0, 15, -2527));
            BuildBox("Minute Hand", new Vector3(0, 72, 0), new Vector3(8, 150, 6), brass, Quaternion.identity, minPivot.transform);

            return (hourPivot.transform, minPivot.transform);
        }

        private Mesh CreateSpokedGearMesh(float moduleMm, int teeth, float thicknessMm)
        {
            float rp = moduleMm * teeth * 0.5f;
            float ra = rp + 0.85f * moduleMm;
            float rf = rp - 1.05f * moduleMm;
            float rimInner = rf * 0.72f;
            float hubRadius = rf * 0.28f;
            float halfT = thicknessMm * 0.5f;

            var verts = new List<Vector3>();
            var tris = new List<int>();

            void AddPrism(Vector2[] poly)
            {
                int n = poly.Length;
                int baseFront = verts.Count;
                for (int i = 0; i < n; i++)
                    verts.Add(new Vector3(poly[i].x, poly[i].y, halfT));
                int baseBack = verts.Count;
                for (int i = 0; i < n; i++)
                    verts.Add(new Vector3(poly[i].x, poly[i].y, -halfT));

                for (int i = 1; i < n - 1; i++)
                {
                    tris.Add(baseFront); tris.Add(baseFront + i); tris.Add(baseFront + i + 1);
                    tris.Add(baseBack); tris.Add(baseBack + i + 1); tris.Add(baseBack + i);
                }
                for (int i = 0; i < n; i++)
                {
                    int next = (i + 1) % n;
                    int f0 = baseFront + i, f1 = baseFront + next;
                    int b0 = baseBack + i, b1 = baseBack + next;
                    tris.Add(f0); tris.Add(b0); tris.Add(f1);
                    tris.Add(f1); tris.Add(b0); tris.Add(b1);
                }
            }

            double step = 2.0 * Math.PI / teeth;
            for (int i = 0; i < teeth; i++)
            {
                double a = i * step;
                // Rim sector + trapezoidal tooth
                double a0 = a - step * 0.5;
                double a3 = a + step * 0.5;
                double aRootL = a - step * 0.26;
                double aTipL = a - step * 0.14;
                double aTipR = a + step * 0.14;
                double aRootR = a + step * 0.26;

                Vector2 P(double ang, float rad) => new Vector2((float)(Math.Cos(ang) * rad), (float)(Math.Sin(ang) * rad));
                AddPrism(new[]
                {
                    P(a0, rimInner), P(a0, rf), P(aRootL, rf),
                    P(aTipL, ra), P(aTipR, ra),
                    P(aRootR, rf), P(a3, rf), P(a3, rimInner)
                });
            }

            // Hub ring (12-sided)
            var hubPoly = new Vector2[12];
            for (int i = 0; i < 12; i++)
            {
                double ang = i * 2.0 * Math.PI / 12.0;
                hubPoly[i] = new Vector2((float)(Math.Cos(ang) * hubRadius), (float)(Math.Sin(ang) * hubRadius));
            }
            AddPrism(hubPoly);

            // 4 spokes connecting hub to rim
            for (int s = 0; s < 4; s++)
            {
                double ang = s * Math.PI * 0.5;
                float c = (float)Math.Cos(ang), sn = (float)Math.Sin(ang);
                float hw = Mathf.Max(4f, moduleMm * 0.75f);
                Vector2 dir = new Vector2(c, sn);
                Vector2 nrm = new Vector2(-sn, c) * hw;
                AddPrism(new[]
                {
                    dir * (hubRadius * 0.7f) - nrm,
                    dir * (rimInner * 1.05f) - nrm,
                    dir * (rimInner * 1.05f) + nrm,
                    dir * (hubRadius * 0.7f) + nrm
                });
            }

            var mesh = new Mesh { name = $"Gear_{teeth}T" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        private Texture2D CreateBlueprintTexture()
        {
            const int w = 256, h = 192;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            textures.Add(tex);
            var px = new Color32[w * h];
            var bg = new Color32(22, 66, 128, 255);
            var grid = new Color32(42, 96, 165, 255);
            var ink = new Color32(225, 240, 255, 255);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool onGrid = (x % 24 == 0) || (y % 24 == 0);
                    bool border = x < 6 || x >= w - 6 || y < 6 || y >= h - 6;
                    float d1 = Mathf.Sqrt((x - 95) * (x - 95) + (y - 96) * (y - 96));
                    float d2 = Mathf.Sqrt((x - 165) * (x - 165) + (y - 96) * (y - 96));
                    bool circle = Mathf.Abs(d1 - 42f) < 1.8f || Mathf.Abs(d1 - 18f) < 1.5f || Mathf.Abs(d2 - 26f) < 1.8f;
                    px[y * w + x] = (border || circle) ? ink : (onGrid ? grid : bg);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private Texture2D CreatePlaqueTexture()
        {
            const int w = 256, h = 96;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            textures.Add(tex);
            var px = new Color32[w * h];
            var brassBg = new Color32(168, 126, 48, 255);
            var darkInk = new Color32(34, 22, 12, 255);
            for (int i = 0; i < px.Length; i++) px[i] = brassBg;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (x < 6 || x >= w - 6 || y < 6 || y >= h - 6)
                        px[y * w + x] = darkInk;

            // 5x7 pixel bitmap for "CSE-462"
            string[] glyphs = {
                "01110100011000010000100001000101110", // C
                "01111100001000001110000010000111110", // S
                "11111100001000011110100001000011111", // E
                "00000000000000011111000000000000000", // -
                "00010001100101010010111110001000010", // 4
                "01110100001000011110100011000101110", // 6
                "01110100010000100110010001000011111"  // 2
            };
            int startX = 28, startY = 30, scale = 4;
            for (int g = 0; g < glyphs.Length; g++)
            {
                string pat = glyphs[g];
                for (int gy = 0; gy < 7; gy++)
                {
                    for (int gx = 0; gx < 5; gx++)
                    {
                        if (pat[gy * 5 + gx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int pxX = startX + g * 28 + gx * scale + sx;
                                int pxY = h - 1 - (startY + gy * scale + sy);
                                if (pxX >= 0 && pxX < w && pxY >= 0 && pxY < h)
                                    px[pxY * w + pxX] = darkInk;
                            }
                    }
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private Texture2D CreateClockFaceTexture()
        {
            const int s = 512;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            textures.Add(tex);
            var px = new Color32[s * s];
            var ivory = new Color32(244, 232, 204, 255);
            var ink = new Color32(34, 26, 20, 255);
            var gold = new Color32(182, 138, 56, 255);
            float c = s * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    Color32 col = ivory;
                    if (Mathf.Abs(r - 238f) < 5f || Mathf.Abs(r - 175f) < 2.5f) col = ink;
                    else if (Mathf.Abs(r - 228f) < 2.5f) col = gold;
                    px[y * s + x] = col;
                }
            }
            // 12 hour markers + 60 minute ticks
            for (int i = 0; i < 60; i++)
            {
                float ang = i * Mathf.PI * 2f / 60f;
                bool major = (i % 5 == 0);
                float r0 = major ? 186f : 214f;
                float r1 = 224f;
                int halfW = major ? 4 : 1;
                for (float r = r0; r <= r1; r += 1f)
                {
                    int cx = Mathf.RoundToInt(c + Mathf.Sin(ang) * r);
                    int cy = Mathf.RoundToInt(c + Mathf.Cos(ang) * r);
                    for (int oy = -halfW; oy <= halfW; oy++)
                        for (int ox = -halfW; ox <= halfW; ox++)
                            if (cx + ox >= 0 && cx + ox < s && cy + oy >= 0 && cy + oy < s)
                                px[(cy + oy) * s + (cx + ox)] = ink;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false);
            return tex;
        }

        private Material MakeLit(Shader shader, Color color, float metallic, float smoothness)
        {
            var m = new Material(shader);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            materials.Add(m);
            return m;
        }

        private Material MakeEmissive(Shader shader, Color baseColor, Color emission)
        {
            var m = MakeLit(shader, baseColor, 0.1f, 0.6f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            return m;
        }

        private Material MakeTextured(Shader shader, Texture2D tex, float metallic, float smoothness, Color? emission = null)
        {
            var m = MakeLit(shader, Color.white, metallic, smoothness);
            m.SetTexture("_BaseMap", tex);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            return m;
        }

        private Transform BuildBox(string name, Vector3 posW, Vector3 size, Material mat,
            Quaternion? rot = null, Transform parent = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent ?? Root.transform, false);
            go.transform.localPosition = parent == null ? OffAxisProjection.ToUnity(posW) : posW;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = size;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        private Transform BuildCylinder(string name, Vector3 posW, float radiusMm, float heightMm, Material mat,
            Quaternion? rot = null, Transform parent = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.layer = layer;
            go.transform.SetParent(parent ?? Root.transform, false);
            go.transform.localPosition = parent == null ? OffAxisProjection.ToUnity(posW) : posW;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = new Vector3(radiusMm * 2f, heightMm * 0.5f, radiusMm * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            UnityEngine.Object.Destroy(go.GetComponent<Collider>());
            return go.transform;
        }

        public void Dispose()
        {
            if (Root != null)
                UnityEngine.Object.Destroy(Root);
            foreach (Material m in materials)
                if (m != null) UnityEngine.Object.Destroy(m);
            foreach (Mesh mesh in meshes)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
            foreach (Texture2D tex in textures)
                if (tex != null) UnityEngine.Object.Destroy(tex);
            materials.Clear();
            meshes.Clear();
            textures.Clear();
        }
    }
}
