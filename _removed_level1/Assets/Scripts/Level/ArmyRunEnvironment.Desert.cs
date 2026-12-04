using System.Collections.Generic;
using UnityEngine;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 1 world — DESERT HIGHWAY (reference: "Level 1 – Start", sunny desert, rails, cacti, mesas, boss far ahead).
    ///
    ///   • Road = the user's Meshy 3-lane "Runway Segment" rendered top-down, framed with the sand of the Meshy
    ///     "Desert Road Terrain Tile" (Resources/ArmyRun/Level1/DesertRoad: sand | 3-lane road | sand).
    ///     Each 22.16 m tile is a flat textured strip (a few triangles); every second tile is mirrored in V,
    ///     so tile edges always meet the same texture row — the road is seamless and costs almost nothing.
    ///   • Sand beyond the tile keeps the tile's own sand by ping-ponging the texture's sand columns.
    ///   • Guard rails, cacti, rocks, rusty barrels, wrecks and a water tower are merged into one mesh per
    ///     material per tile (3 prop variants). Mesas sit on a slow parallax layer inside the haze.
    ///   • Warm sun, light-blue sky dome (unfogged), sandy haze; no real-time shadows on phones.
    /// </summary>
    public partial class ArmyRunEnvironment
    {
        /// <summary>true = Level 1 is the desert highway (default). false = the snow forest / sea bridge worlds.</summary>
        public static bool Desert = true;

        // Road = the user's Meshy 3-lane "Runway Segment", rendered top-down and framed with desert sand:
        //   texture = [sand 448 px | road 1152 px | sand 448 px] (2048²); one tile = 186.5 model units × 0.1188 m.
        //   Yellow edge lines ±5.4 m, amber-lit lane dividers ±1.9 m, side curbs ±5.7 … 6.1 m.
        //   left lane −5.4 … −1.9 (zombies) · middle −1.9 … +1.9 (weapons) · right +1.9 … +5.4 (+N signs)
        // 21.25 m: the model's length minus 3 % at each end — Meshy painted a thin orange rim along the slab ends,
        // which showed as a line at every tile joint (road_fbx_to_tile.js … 11.88 0.94 15000)
        public const float DESERT_TILE_LEN = 21.25f;
        public const float DESERT_TILE_HALF_W = 10.865f;  // texture width 21.73 m
        // The road is drawn 0.8× as wide as the model so all three lanes fit on a phone screen even when the squad
        // hugs one side (the camera follows sideways only partly). Everything lane-related scales with it.
        public const float ROAD_X_SCALE = 0.8f;
        public const float DESERT_ROAD_HALF = 5.4f * ROAD_X_SCALE;   // 4.32
        public const float DESERT_LANE_X = 1.9f * ROAD_X_SCALE;      // lane dividers at ±1.52
        public const float DESERT_RAIL_X = 5.25f;                    // just outside the road model's block curbs (±4.9)
        private const float PROP_SHIFT = 2.0f;             // roadside props move out with the wider road
        private const int DESERT_TILES = 8;                // even: mirroring parity survives the recycle
        private const string DESERT_TEX = "ArmyRun/Level1/DesertRoad";

        private static readonly Color C_SAND = new Color(0.90f, 0.58f, 0.33f);
        private static readonly Color C_DESERT_FOG = new Color(0.93f, 0.80f, 0.62f);
        private static readonly Color C_DESERT_SKY = new Color(0.47f, 0.70f, 0.93f);

        private readonly List<Transform> desertTiles = new List<Transform>();
        private static Mesh s_desertRoadA, s_desertRoadB;
        private static Material s_desertRoadMat;
        private static readonly List<Dictionary<Material, Mesh>> s_desertProps = new List<Dictionary<Material, Mesh>>();
        private static Dictionary<Material, Mesh> s_mesas;

        // ── the user's 3D road (Meshy "Runway Segment", 153k → 15k triangles, ends clipped flat; game/scripts/mixamo/road_fbx_to_tile.js)
        private const string ROAD3D = "ArmyRun/Level1/Road3Lane";
        private const float ROAD3D_HALF = 6.05f * ROAD_X_SCALE;   // model width ±6.11 m (block curbs on the edges), drawn 0.8×
        private static Mesh s_road3d;
        private static Material s_road3dMat;

        private static void LoadRoad3D()
        {
            var go = Resources.Load<GameObject>(ROAD3D);
            var mf = go != null ? go.GetComponentInChildren<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return;
            s_road3d = mf.sharedMesh;
            // shipped material asset (keeps the Standard + normal-map variant in the phone build)
            s_road3dMat = Resources.Load<Material>("ArmyRun/Level1/M_Road3Lane");
            if (s_road3dMat != null) return;
            var albedo = Resources.Load<Texture2D>(ROAD3D + "_Albedo");
            var normal = Resources.Load<Texture2D>(ROAD3D + "_Normal");
            Shader sh = Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse");
            var m = new Material(sh) { name = "Road3Lane", color = Color.white };
            if (albedo != null) { albedo.anisoLevel = Mathf.Max(albedo.anisoLevel, 8); m.mainTexture = albedo; }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.22f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            s_road3dMat = m;
            s_road3d = mf.sharedMesh;
        }

        private void BuildDesert(Camera cam)
        {
            ApplyDesertAtmosphere(cam);
            EnsureDesertMeshes();

            for (int i = 0; i < DESERT_TILES; i++)
            {
                var tile = new GameObject("DesertTile").transform;
                tile.SetParent(root, false);
                tile.localPosition = new Vector3(0f, 0f, -2f * DESERT_TILE_LEN + i * DESERT_TILE_LEN);
                // desert sand on both sides (flat strips)
                var sand = new GameObject("Sand");
                sand.transform.SetParent(tile, false);
                sand.AddComponent<MeshFilter>().sharedMesh = i % 2 == 0 ? s_desertRoadA : s_desertRoadB;
                var mr = sand.AddComponent<MeshRenderer>();
                mr.sharedMaterial = s_desertRoadMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                // the user's 3-lane road: the real 3D model (raised divider blocks with amber lights, block curbs),
                // its own 4K texture + normal map; every second tile mirrored so the ends always match
                if (s_road3d != null)
                {
                    var road = new GameObject("Road3Lane");
                    road.transform.SetParent(tile, false);
                    road.transform.localPosition = new Vector3(0f, 0f, DESERT_TILE_LEN * 0.5f);
                    road.transform.localScale = new Vector3(ROAD_X_SCALE, 1f, i % 2 == 0 ? 1f : -1f);
                    road.AddComponent<MeshFilter>().sharedMesh = s_road3d;
                    var rr = road.AddComponent<MeshRenderer>();
                    rr.sharedMaterial = s_road3dMat;
                    rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rr.receiveShadows = false;
                }
                var props = new GameObject("Props").transform;
                props.SetParent(tile, false);
                AddMeshes(props, s_desertProps[i % s_desertProps.Count]);
                desertTiles.Add(tile);
            }

            // sand to the horizon (plain colour, the haze blends it into the tile sand)
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "DesertGround";
            Object.Destroy(ground.GetComponent<Collider>());
            ground.transform.SetParent(root, false);
            ground.transform.localPosition = new Vector3(0f, -0.04f, 60f);
            ground.transform.localScale = new Vector3(40f, 1f, 40f);
            var gr = ground.GetComponent<MeshRenderer>();
            gr.sharedMaterial = Mat(C_SAND, 0.02f);
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gr.receiveShadows = false;

            // mesas on a slow parallax layer (far away, they barely move)
            var far = NewLayer(0.25f, -60f, 240f);
            for (int i = 0; i < 2; i++)
            {
                var t = new GameObject("Mesas").transform;
                t.SetParent(root, false);
                t.localPosition = new Vector3(0f, 0f, -60f + i * 120f);
                AddMeshes(t, s_mesas);
                far.items.Add(t);
            }

            BuildDesertSky();
        }

        private void ScrollDesert(float dz)
        {
            float wrap = DESERT_TILE_LEN * DESERT_TILES;
            for (int i = 0; i < desertTiles.Count; i++)
            {
                var t = desertTiles[i];
                Vector3 p = t.localPosition;
                p.z -= dz;
                if (p.z < -2f * DESERT_TILE_LEN) p.z += wrap;
                t.localPosition = p;
            }
        }

        private void ApplyDesertAtmosphere(Camera cam)
        {
            prevFog = RenderSettings.fog; prevFogColor = RenderSettings.fogColor;
            prevFogStart = RenderSettings.fogStartDistance; prevFogEnd = RenderSettings.fogEndDistance;
            prevAmbMode = RenderSettings.ambientMode; prevAmbSky = RenderSettings.ambientSkyColor;
            prevAmbEq = RenderSettings.ambientEquatorColor; prevAmbGround = RenderSettings.ambientGroundColor;
            prevShadowDist = QualitySettings.shadowDistance;
            if (cam != null) { prevBg = cam.backgroundColor; prevClear = cam.clearFlags; }
            sun = FindSun();
            if (sun != null) { prevSunColor = sun.color; prevSunIntensity = sun.intensity; prevSunRot = sun.transform.rotation; }
            saved = true;

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = C_DESERT_FOG;
            RenderSettings.fogStartDistance = 30f;       // the boss and the far horde stay readable, mesas melt into the haze
            RenderSettings.fogEndDistance = 120f;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.80f, 0.86f, 0.95f);
            RenderSettings.ambientEquatorColor = new Color(0.86f, 0.74f, 0.60f);
            RenderSettings.ambientGroundColor = new Color(0.62f, 0.45f, 0.30f);
            QualitySettings.shadowDistance = 30f;
            if (Application.isMobilePlatform)
            {
                prevShadows = QualitySettings.shadows; savedShadows = true;
                QualitySettings.shadows = ShadowQuality.Disable;   // blob shadows under every character instead
            }
            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(50f, -35f, 0f);
                sun.color = new Color(1f, 0.93f, 0.80f);
                sun.intensity = 1.15f;
            }
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = C_DESERT_FOG;
                if (prevFar < 0f) prevFar = cam.farClipPlane;
                cam.farClipPlane = 140f;
            }
        }

        // ═════════════════════════════════════ Meshes (built once, shared by every tile) ══

        private static void EnsureDesertMeshes()
        {
            if (s_desertRoadMat == null)
            {
                var tex = Resources.Load<Texture2D>(DESERT_TEX);
                Shader sh = Shader.Find("Standard") ?? Shader.Find("Mobile/Diffuse");
                s_desertRoadMat = new Material(sh) { name = "DesertRoad" };
                if (tex != null)
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.anisoLevel = Mathf.Max(tex.anisoLevel, 4);   // the road is seen at a grazing angle
                    s_desertRoadMat.mainTexture = tex;
                    s_desertRoadMat.color = Color.white;
                }
                else s_desertRoadMat.color = new Color(0.2f, 0.2f, 0.22f);
                if (s_desertRoadMat.HasProperty("_Glossiness")) s_desertRoadMat.SetFloat("_Glossiness", 0.08f);
            }
            if (s_road3d == null) LoadRoad3D();
            if (s_desertRoadA == null) s_desertRoadA = RoadTileMesh(false);
            if (s_desertRoadB == null) s_desertRoadB = RoadTileMesh(true);
            if (s_desertProps.Count == 0) for (int k = 0; k < 3; k++) s_desertProps.Add(BuildDesertProps(k));
            if (s_mesas == null) s_mesas = BuildMesas();
        }

        /// <summary>
        /// One tile: the road texture across x = ±10.865 m plus 6 sand strips per side whose U ping-pongs inside the
        /// texture's outer sand band (0…0.219 and 0.781…1), so the shoulder sand continues seamlessly outward.
        /// mirrorV = every second tile, so neighbouring edges share the same texture row.
        /// </summary>
        private static Mesh RoadTileMesh(bool mirrorV)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            const int ROWS = 4;                    // a few rows so vertex fog / lighting stay smooth
            float L = DESERT_TILE_LEN, HW = DESERT_TILE_HALF_W;
            bool real3d = s_road3d != null;       // the 3D road covers the middle: only sand is needed here
            float BAND = real3d ? 0.21f : 448f / 2048f;       // sand band on each side of the texture (clear of the curb pixels)
            float stripW = BAND * 2f * HW;
            int STRIPS = real3d ? 7 : 6;
            float sandFrom = real3d ? ROAD3D_HALF : HW;

            void Strip(float x0, float x1, float u0, float u1, float y0, float y1)
            {
                for (int r = 0; r < ROWS; r++)
                {
                    float za = L * r / ROWS, zb = L * (r + 1) / ROWS;
                    float va = za / L, vb = zb / L;
                    if (mirrorV) { va = 1f - va; vb = 1f - vb; }
                    int b = v.Count;
                    v.Add(new Vector3(x0, y0, za)); uv.Add(new Vector2(u0, va));
                    v.Add(new Vector3(x0, y0, zb)); uv.Add(new Vector2(u0, vb));
                    v.Add(new Vector3(x1, y1, zb)); uv.Add(new Vector2(u1, vb));
                    v.Add(new Vector3(x1, y1, za)); uv.Add(new Vector2(u1, va));
                    tri.Add(b); tri.Add(b + 1); tri.Add(b + 2); tri.Add(b); tri.Add(b + 2); tri.Add(b + 3);
                }
            }

            // flat textured road (only when the 3D road model is missing): 4 columns across
            if (!real3d)
                for (int c = 0; c < 4; c++)
                {
                    float x0 = -HW + 2f * HW * c / 4f, x1 = -HW + 2f * HW * (c + 1) / 4f;
                    Strip(x0, x1, c / 4f, (c + 1) / 4f, 0f, 0f);
                }
            // sand outward: right side starts at u = 1, left side at u = 0, bouncing inside the sand band
            for (int s = 0; s < STRIPS; s++)
            {
                float a = sandFrom + s * stripW, b = a + stripW;
                float yA = -0.006f * s, yB = -0.006f * (s + 1);   // sinks a hair outward so the far ground never pokes through
                bool back = s % 2 == 0;
                Strip(a, b, back ? 1f : 1f - BAND, back ? 1f - BAND : 1f, yA, yB);
                Strip(-b, -a, back ? BAND : 0f, back ? 0f : BAND, yB, yA);
            }
            var m = new Mesh { name = mirrorV ? "DesertRoadB" : "DesertRoadA" };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(tri, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Rails + roadside props for one tile, merged (variant k picks a different layout).</summary>
        private static Dictionary<Material, Mesh> BuildDesertProps(int k)
        {
            var state = Random.state;
            Random.InitState(4211 + k * 97);
            Material rail = Mat(new Color(0.70f, 0.72f, 0.74f), 0.55f), post = Mat(new Color(0.42f, 0.44f, 0.47f), 0.35f);
            Material cactus = Mat(new Color(0.30f, 0.50f, 0.22f), 0.12f), cactus2 = Mat(new Color(0.38f, 0.58f, 0.26f), 0.12f);
            Material rock = Mat(new Color(0.52f, 0.44f, 0.38f), 0.05f), rock2 = Mat(new Color(0.66f, 0.50f, 0.36f), 0.05f);
            Material rust = Mat(new Color(0.58f, 0.24f, 0.12f), 0.25f), rustDark = Mat(new Color(0.30f, 0.16f, 0.10f), 0.2f);
            Material bush = Mat(new Color(0.55f, 0.52f, 0.25f), 0.05f), wood = Mat(new Color(0.45f, 0.32f, 0.20f), 0.1f);
            Material carBody = Mat(new Color(0.48f, 0.40f, 0.34f), 0.2f), glass = Mat(new Color(0.15f, 0.17f, 0.2f), 0.6f);

            var temp = new GameObject("DesertPropsTemp").transform;
            float L = DESERT_TILE_LEN;
            Mesh lowSphere = LowSphere(), cyl = LowCylinder(10);

            // cacti (saguaro: trunk + 1–2 bent arms) and small round cacti
            int cacti = 3 + k % 2;
            for (int i = 0; i < cacti; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                float x = side * Random.Range(6.5f, 20f), z = Random.Range(0.5f, L - 0.5f);
                float h = Random.Range(2.6f, 4.6f), r = h * 0.085f;
                Material cm = Random.value < 0.5f ? cactus : cactus2;
                MeshPart(temp, cyl, new Vector3(x, 0f, z), new Vector3(r * 2f, h, r * 2f), cm);
                MeshPart(temp, lowSphere, new Vector3(x, h, z), new Vector3(r * 2f, r * 1.6f, r * 2f), cm);
                int arms = Random.value < 0.6f ? 2 : 1;
                for (int a = 0; a < arms; a++)
                {
                    float dir = a == 0 ? 1f : -1f;
                    float ay = h * Random.Range(0.38f, 0.6f), reach = r * Random.Range(2.6f, 3.4f), up = h * Random.Range(0.22f, 0.34f);
                    float ar = r * 0.72f;
                    var arm = MeshPart(temp, cyl, new Vector3(x + dir * reach * 0.5f, ay, z), new Vector3(ar * 2f, reach, ar * 2f), cm);
                    arm.transform.localRotation = Quaternion.Euler(0f, 0f, -dir * 90f);
                    arm.transform.localPosition = new Vector3(x, ay, z);
                    MeshPart(temp, cyl, new Vector3(x + dir * reach, ay, z), new Vector3(ar * 2f, up, ar * 2f), cm);
                    MeshPart(temp, lowSphere, new Vector3(x + dir * reach, ay + up, z), new Vector3(ar * 2f, ar * 1.6f, ar * 2f), cm);
                }
            }
            for (int i = 0; i < 3; i++)
            {
                int side = Random.value < 0.5f ? -1 : 1;
                float s = Random.Range(0.35f, 0.6f);
                MeshPart(temp, lowSphere, new Vector3(side * Random.Range(5.2f, 12f), s * 0.4f, Random.Range(0f, L)), new Vector3(s, s * 0.9f, s), cactus2);
            }

            // rocks + dry bushes
            for (int i = 0; i < 6; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                float s = Random.Range(0.4f, 1.6f) * (i < 2 ? 1.6f : 1f);
                var go = MeshPart(temp, lowSphere, new Vector3(side * Random.Range(5.0f, 22f), s * 0.2f, Random.Range(0f, L)),
                    new Vector3(s * Random.Range(1f, 1.6f), s * Random.Range(0.55f, 0.85f), s * Random.Range(0.9f, 1.4f)), Random.value < 0.5f ? rock : rock2);
                go.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            }
            for (int i = 0; i < 5; i++)
            {
                int side = Random.value < 0.5f ? -1 : 1;
                float s = Random.Range(0.3f, 0.6f);
                MeshPart(temp, lowSphere, new Vector3(side * Random.Range(4.8f, 16f), s * 0.25f, Random.Range(0f, L)), new Vector3(s * 1.3f, s * 0.6f, s * 1.3f), bush);
            }

            // variant extras: rusty barrels (left), a wrecked car (right), a water tower far right
            if (k == 0 || k == 2)
            {
                float bx = -Random.Range(5.0f, 6.2f), bz = Random.Range(2f, L - 2f);
                for (int i = 0; i < 3; i++)
                {
                    Vector3 p = new Vector3(bx + (i % 2) * 0.75f, 0f, bz + i * 0.55f);
                    MeshPart(temp, cyl, p, new Vector3(0.62f, 0.9f, 0.62f), i == 1 ? rustDark : rust);
                    MeshPart(temp, cyl, p + Vector3.up * 0.28f, new Vector3(0.65f, 0.06f, 0.65f), rustDark);
                    MeshPart(temp, cyl, p + Vector3.up * 0.62f, new Vector3(0.65f, 0.06f, 0.65f), rustDark);
                }
            }
            if (k == 1)
            {
                var car = new GameObject("Wreck").transform;
                car.SetParent(temp, false);
                car.localPosition = new Vector3(-6.4f, 0f, L * 0.45f);
                car.localRotation = Quaternion.Euler(0f, 18f, 4f);
                Part(car, PrimitiveType.Cube, new Vector3(0f, 0.55f, 0f), new Vector3(1.8f, 0.6f, 4.2f), carBody);
                Part(car, PrimitiveType.Cube, new Vector3(0f, 1.05f, -0.2f), new Vector3(1.6f, 0.5f, 2.1f), carBody);
                Part(car, PrimitiveType.Cube, new Vector3(0f, 1.05f, 0.88f), new Vector3(1.5f, 0.42f, 0.06f), glass);
                foreach (float wx in new[] { -0.85f, 0.85f })
                    foreach (float wz in new[] { -1.35f, 1.35f })
                    {
                        var wh = MeshPart(car, cyl, new Vector3(wx, 0.34f, wz), new Vector3(0.62f, 0.22f, 0.62f), rustDark);
                        wh.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                    }
            }
            if (k == 2)
            {
                Vector3 c = new Vector3(15f, 0f, L * 0.5f);
                const float H = 7f;
                foreach (float lx in new[] { -1.3f, 1.3f })
                    foreach (float lz in new[] { -1.3f, 1.3f })
                    {
                        var leg = Part(temp, PrimitiveType.Cube, c + new Vector3(lx * 0.85f, H * 0.5f, lz * 0.85f), new Vector3(0.18f, H, 0.18f), wood);
                        leg.transform.localRotation = Quaternion.Euler(lz * 2.5f, 0f, -lx * 2.5f);
                    }
                MeshPart(temp, cyl, c + Vector3.up * H, new Vector3(3.4f, 2.6f, 3.4f), wood);
                var roof = MeshPart(temp, ConeMesh(10), c + Vector3.up * (H + 2.6f), new Vector3(3.6f, 1.2f, 3.6f), rustDark);
                roof.name = "Roof";
            }

            // everything above was laid out for the old 7.2 m road: push it out past the wider road
            foreach (Transform c in temp)
            {
                Vector3 p = c.localPosition;
                p.x += Mathf.Sign(p.x) * PROP_SHIFT;
                c.localPosition = p;
            }

            // guard rails (W-beam on posts) along both road edges
            foreach (int side in new[] { -1, 1 })
            {
                float x = side * DESERT_RAIL_X;
                Part(temp, PrimitiveType.Cube, new Vector3(x, 0.62f, L * 0.5f), new Vector3(0.07f, 0.30f, L), rail);
                Part(temp, PrimitiveType.Cube, new Vector3(x - side * 0.04f, 0.62f, L * 0.5f), new Vector3(0.03f, 0.08f, L), post);
                for (int p = 0; p < 7; p++)
                    Part(temp, PrimitiveType.Cube, new Vector3(x + side * 0.08f, 0.38f, (p + 0.5f) * L / 7f), new Vector3(0.11f, 0.76f, 0.11f), post);
            }

            // lane dividers and edge curbs: real 3D in the road model itself (Road3Lane), nothing added here
            Random.state = state;
            return Combine(temp);
        }

        /// <summary>Red-orange flat-topped mesas and buttes far out on both sides (two 120 m blocks).</summary>
        private static Dictionary<Material, Mesh> BuildMesas()
        {
            var state = Random.state;
            Random.InitState(777);
            Material m1 = Mat(new Color(0.80f, 0.46f, 0.30f), 0.02f), m2 = Mat(new Color(0.70f, 0.38f, 0.26f), 0.02f), cap = Mat(new Color(0.86f, 0.56f, 0.38f), 0.02f);
            Mesh cyl = LowCylinder(9);
            var temp = new GameObject("MesaTemp").transform;
            for (int i = 0; i < 7; i++)
            {
                int side = i % 2 == 0 ? -1 : 1;
                float x = side * Random.Range(42f, 75f), z = Random.Range(0f, 120f);
                float w = Random.Range(14f, 30f), h = Random.Range(9f, 18f);
                Material mm = Random.value < 0.5f ? m1 : m2;
                MeshPart(temp, cyl, new Vector3(x, 0f, z), new Vector3(w * 1.25f, h * 0.35f, w), mm);                   // talus
                MeshPart(temp, cyl, new Vector3(x, h * 0.3f, z), new Vector3(w, h * 0.7f, w * 0.8f), mm);               // cliff
                MeshPart(temp, cyl, new Vector3(x, h, z), new Vector3(w * 1.02f, 0.6f, w * 0.82f), cap);                // flat top
            }
            Random.state = state;
            return Combine(temp);
        }

        private void BuildDesertSky()
        {
            const int lon = 20, lat = 10;
            var v = new List<Vector3>(); var c = new List<Color32>(); var tri = new List<int>();
            for (int y = 0; y <= lat; y++)
            {
                float phi = Mathf.PI * y / lat;
                float h = Mathf.Cos(phi);
                Color col = h > 0f ? Color.Lerp(C_DESERT_FOG, C_DESERT_SKY, Mathf.Clamp01(Mathf.Pow(h, 0.55f) * 1.15f)) : C_DESERT_FOG;
                for (int x = 0; x <= lon; x++)
                {
                    float th = 2f * Mathf.PI * x / lon;
                    v.Add(new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), h, Mathf.Sin(phi) * Mathf.Sin(th)) * 125f);
                    c.Add(col);
                }
            }
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x, b = a + lon + 1;
                    tri.Add(a); tri.Add(b); tri.Add(a + 1);
                    tri.Add(a + 1); tri.Add(b); tri.Add(b + 1);
                }
            var m = new Mesh { name = "DesertSky" };
            m.SetVertices(v); m.SetColors(c); m.SetTriangles(tri, 0); m.RecalculateBounds();
            var go = new GameObject("DesertSky");
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mat = new Material(Shader.Find("Sprites/Default")) { name = "DesertSky", renderQueue = 1000 };   // unlit + unfogged, drawn first
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            skyDome = go.transform;
        }

        // ── cheap meshes (Unity's sphere is 768 triangles; these are ~60) ──

        private static Mesh s_lowSphere, s_lowCyl10, s_lowCyl9;

        /// <summary>Faceted unit sphere (diameter 1), 6 × 5 segments: rocks, bushes, cactus tops.</summary>
        private static Mesh LowSphere()
        {
            if (s_lowSphere != null) return s_lowSphere;
            const int lon = 7, lat = 5;
            var v = new List<Vector3>(); var tri = new List<int>();
            for (int y = 0; y <= lat; y++)
                for (int x = 0; x <= lon; x++)
                {
                    float phi = Mathf.PI * y / lat, th = 2f * Mathf.PI * x / lon;
                    v.Add(new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th)) * 0.5f);
                }
            for (int y = 0; y < lat; y++)
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x, b = a + lon + 1;
                    tri.Add(a); tri.Add(a + 1); tri.Add(b);
                    tri.Add(a + 1); tri.Add(b + 1); tri.Add(b);
                }
            s_lowSphere = new Mesh { name = "LowSphere" };
            s_lowSphere.SetVertices(v); s_lowSphere.SetTriangles(tri, 0);
            s_lowSphere.RecalculateNormals(); s_lowSphere.RecalculateBounds();
            return s_lowSphere;
        }

        /// <summary>Unit cylinder: diameter 1, base at y = 0, top at y = 1, with caps.</summary>
        private static Mesh LowCylinder(int sides)
        {
            if (sides == 10 && s_lowCyl10 != null) return s_lowCyl10;
            if (sides == 9 && s_lowCyl9 != null) return s_lowCyl9;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= sides; i++)
            {
                float a = 2f * Mathf.PI * i / sides;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                v.Add(d * 0.5f); n.Add(d);
                v.Add(d * 0.5f + Vector3.up); n.Add(d);
            }
            for (int i = 0; i < sides; i++)
            {
                int b = i * 2;
                tri.Add(b); tri.Add(b + 1); tri.Add(b + 2);
                tri.Add(b + 1); tri.Add(b + 3); tri.Add(b + 2);
            }
            int top = v.Count;
            v.Add(Vector3.up); n.Add(Vector3.up);
            for (int i = 0; i <= sides; i++)
            {
                float a = 2f * Mathf.PI * i / sides;
                v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 1f, Mathf.Sin(a) * 0.5f)); n.Add(Vector3.up);
            }
            for (int i = 0; i < sides; i++) { tri.Add(top); tri.Add(top + 2 + i); tri.Add(top + 1 + i); }
            var m = new Mesh { name = "LowCylinder" + sides };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0); m.RecalculateBounds();
            if (sides == 10) s_lowCyl10 = m; else if (sides == 9) s_lowCyl9 = m;
            return m;
        }
    }
}