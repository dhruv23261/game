using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using MobControl.Combat;

namespace MobControl.Level
{
    /// <summary>
    /// World 2, Level 9 "TEMPLE BRIDGE" (content level 10) — jungle art shared by the level (arena pieces: Level9Temple.cs).
    /// A winding dirt trail through thick jungle: vine-arch math gates, bushes that zombies burst out of, a fallen log,
    /// then a clearing in front of a mossy temple ruin where the jungle closes in from all sides.
    /// Routine: Crowd/ZombieRoadWaveSpawner.Level9Jungle.cs. Everything here is code-built (no Meshy credits);
    /// the palms reuse the Level 5 Meshy palm.
    /// </summary>
    public static class Level9Jungle
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.8f, -6.7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(35f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 4.45f;   // the wider ocean bridge
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.6f;
        // Level 9 ocean bridge: the squad roams the whole deck (podium lane, army lane, "+1" lane) from the middle
        public const float ROAM_MIN_X = -3.55f, ROAM_MAX_X = 3.55f, START_X = 0.3f;

        public static bool IsActive { get; private set; }

        private static Material s_floorMat;
        private static GameObject s_course;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (!on) ResetRun();
        }

        public static void ResetRun()
        {
            J9Bush.ClearRegistry();
            L3ZombieBrute.ModelFolder = L3ZombieBrute.DEFAULT_FOLDER;   // Level 9 swaps in its mutant boss model
            Level9Temple.ClearAll();
            MobControl.Crowd.ZombieRoadWaveSpawner.ClearLevel9Boss();
            J9Vine.ClearAll();
            if (IsActive) MobControl.UI.ZombieRunnerUIManager.IntroPlaying = false;   // an intro cut short must not hold the swipe
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        public static Material FloorMaterial
        {
            get
            {
                if (s_floorMat != null) return s_floorMat;
                s_floorMat = Level2Arena.Lit("M_J9_Trail", Color.white, 0.05f, 0f);
                s_floorMat.mainTexture = J9Art.BuildTrailTexture();
                return s_floorMat;
            }
        }

        private static int s_segCounter;

        /// <summary>Both sides of one road segment: moss ground, ferns + bushes at the edge, palms, big jungle trees,
        /// a dark wall of foliage behind, now and then a mossy ruin pillar.</summary>
        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            int seg = s_segCounter++;
            for (int s = -1; s <= 1; s += 2)
            {
                int k = seg * 2 + (s > 0 ? 1 : 0);
                // ground: dark moss, a lighter grassy verge along the trail
                J9Art.Box(root, "Ground", new Vector3(s * 16.8f, -0.06f, segLen * 0.5f), new Vector3(27f, 0.1f, segLen + 0.2f), J9Art.Moss, false);
                J9Art.Box(root, "Verge", new Vector3(s * 4.1f, -0.03f, segLen * 0.5f), new Vector3(1.6f, 0.08f, segLen + 0.2f), J9Art.Grass, false);

                // edge greenery: bushes + ferns hugging the trail
                for (int b = 0; b < 3; b++)
                {
                    float z = segLen * (0.1f + 0.31f * b + 0.05f * ((k + b) % 3));
                    float x = 3.95f + 0.35f * ((k * 3 + b) % 3);
                    if ((k + b) % 2 == 0) J9Art.Bush(root, new Vector3(s * x, 0f, z), 0.9f + 0.15f * ((k + b) % 3), (k * 37 + b * 71) % 360, (k + b) % 4 == 0);
                    else J9Art.Fern(root, new Vector3(s * (x - 0.1f), 0f, z), 1.0f + 0.15f * (b % 2), (k * 53 + b * 29) % 360);
                }

                // palms close to the trail, big trees behind them
                float pz = segLen * (0.2f + 0.14f * (k % 4));
                J9Art.Palm(root, new Vector3(s * (5.0f + (k % 3) * 0.5f), 0f, pz), 4.4f + 0.5f * (k % 3), k * 73f);
                for (int t = 0; t < 2; t++)
                {
                    float tz = segLen * (0.15f + 0.5f * t + 0.08f * ((k + t) % 3));
                    J9Art.Tree(root, new Vector3(s * (7.2f + 1.3f * ((k + t) % 3)), 0f, tz), 1f + 0.12f * ((k + t) % 3), k * 41f + t * 120f);
                }

                // the dark jungle wall far out
                for (int w = 0; w < 2; w++)
                    J9Art.Blob(root, new Vector3(s * (15f + 3f * ((k + w) % 2)), 2.2f, segLen * (0.25f + 0.5f * w)),
                               new Vector3(10f, 7f, 14f), w % 2 == 0 ? J9Art.LeafDark : J9Art.LeafMid);

                // a mossy ruin pillar every few segments (the lost city is close)
                if ((k % 5) == 2) J9Art.RuinPillar(root, new Vector3(s * 5.9f, 0f, segLen * 0.6f), 1f + 0.2f * (k % 2), k * 17f);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ART: materials, trail texture, code-built jungle props
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class J9Art
    {
        public static readonly Color LeafPuff = new Color(0.28f, 0.62f, 0.2f, 0.9f);
        public static readonly Color LeafBit = new Color(0.36f, 0.75f, 0.22f, 1f);
        public static readonly Color DirtPuff = new Color(0.52f, 0.4f, 0.26f, 0.75f);

        private static Material s_moss, s_grass, s_leafDark, s_leafMid, s_leafLight, s_bark, s_stone, s_stoneMoss, s_flower, s_vine;
        public static Material Moss => s_moss != null ? s_moss : (s_moss = Level2Arena.Lit("M_J9_Moss", new Color(0.17f, 0.33f, 0.14f), 0.04f));
        public static Material Grass => s_grass != null ? s_grass : (s_grass = Level2Arena.Lit("M_J9_Grass", new Color(0.33f, 0.56f, 0.2f), 0.06f));
        public static Material LeafDark => s_leafDark != null ? s_leafDark : (s_leafDark = Level2Arena.Lit("M_J9_LeafDark", new Color(0.1f, 0.3f, 0.12f), 0.1f));
        public static Material LeafMid => s_leafMid != null ? s_leafMid : (s_leafMid = Level2Arena.Lit("M_J9_LeafMid", new Color(0.2f, 0.48f, 0.16f), 0.12f));
        public static Material LeafLight => s_leafLight != null ? s_leafLight : (s_leafLight = Level2Arena.Lit("M_J9_LeafLight", new Color(0.4f, 0.7f, 0.22f), 0.12f));
        public static Material Bark => s_bark != null ? s_bark : (s_bark = Level2Arena.Lit("M_J9_Bark", new Color(0.36f, 0.27f, 0.19f), 0.05f));
        public static Material Stone => s_stone != null ? s_stone : (s_stone = Level2Arena.Lit("M_J9_Stone", new Color(0.5f, 0.52f, 0.46f), 0.08f));
        public static Material StoneMoss => s_stoneMoss != null ? s_stoneMoss : (s_stoneMoss = Level2Arena.Lit("M_J9_StoneMoss", new Color(0.27f, 0.45f, 0.2f), 0.06f));
        public static Material Flower => s_flower != null ? s_flower : (s_flower = Level2Arena.Lit("M_J9_Flower", new Color(1f, 0.38f, 0.2f), 0.2f));
        public static Material VineMat => s_vine != null ? s_vine : (s_vine = Level2Arena.Lit("M_J9_Vine", new Color(0.24f, 0.42f, 0.14f), 0.1f));

        public static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null, bool shadow = false)
        {
            var go = L5Art.Prim(t, parent, name, pos, scale, m, rot);
            if (!shadow) L5Art.NoShadow(go);
            return go;
        }

        public static GameObject Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material m, bool shadow) =>
            Prim(PrimitiveType.Cube, parent, name, pos, scale, m, null, shadow);

        public static GameObject Blob(Transform parent, Vector3 pos, Vector3 scale, Material m) =>
            Prim(PrimitiveType.Sphere, parent, "J9_Blob", pos, scale, m);

        /// <summary>Round leafy bush (2-3 overlapping squashed spheres), sometimes with orange flowers.</summary>
        public static Transform Bush(Transform parent, Vector3 pos, float size, float yaw, bool flowers)
        {
            var root = new GameObject("J9_Bush").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            Prim(PrimitiveType.Sphere, root, "A", new Vector3(0f, 0.42f, 0f), new Vector3(1.25f, 0.9f, 1.1f), LeafMid);
            Prim(PrimitiveType.Sphere, root, "B", new Vector3(0.45f, 0.32f, 0.25f), new Vector3(0.85f, 0.66f, 0.8f), LeafDark);
            Prim(PrimitiveType.Sphere, root, "C", new Vector3(-0.38f, 0.5f, -0.2f), new Vector3(0.78f, 0.62f, 0.72f), LeafLight);
            if (flowers)
            {
                Prim(PrimitiveType.Sphere, root, "F1", new Vector3(0.2f, 0.85f, 0.3f), Vector3.one * 0.16f, Flower);
                Prim(PrimitiveType.Sphere, root, "F2", new Vector3(-0.35f, 0.75f, 0.35f), Vector3.one * 0.13f, Flower);
            }
            return root;
        }

        /// <summary>Fern: long thin fronds arching out of the ground.</summary>
        public static Transform Fern(Transform parent, Vector3 pos, float size, float yaw)
        {
            var root = new GameObject("J9_Fern").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            for (int f = 0; f < 5; f++)
            {
                Quaternion r = Quaternion.Euler(0f, f * 72f, 0f) * Quaternion.Euler(-38f - (f % 2) * 12f, 0f, 0f);
                Prim(PrimitiveType.Cube, root, "Frond", r * new Vector3(0f, 0f, 0.42f) + Vector3.up * 0.18f, new Vector3(0.22f, 0.025f, 0.9f),
                     f % 2 == 0 ? LeafMid : LeafLight, r);
            }
            return root;
        }

        /// <summary>Big jungle tree: tall trunk with buttress roots and a layered canopy.</summary>
        public static Transform Tree(Transform parent, Vector3 pos, float size, float yaw)
        {
            var root = new GameObject("J9_Tree").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            Prim(PrimitiveType.Cylinder, root, "Trunk", new Vector3(0f, 3.4f, 0f), new Vector3(0.75f, 3.4f, 0.75f), Bark, null, true);
            Prim(PrimitiveType.Cube, root, "Root", new Vector3(0.35f, 0.35f, 0f), new Vector3(0.9f, 0.7f, 0.18f), Bark, Quaternion.Euler(0f, 0f, -35f));
            Prim(PrimitiveType.Sphere, root, "CanopyA", new Vector3(0f, 7.2f, 0f), new Vector3(5f, 2.3f, 4.6f), LeafDark, null, true);
            Prim(PrimitiveType.Sphere, root, "CanopyB", new Vector3(0.9f, 8.1f, 0.5f), new Vector3(3.6f, 1.9f, 3.4f), LeafMid);
            Prim(PrimitiveType.Sphere, root, "CanopyC", new Vector3(-0.8f, 8.4f, -0.6f), new Vector3(2.8f, 1.6f, 2.7f), LeafLight);
            return root;
        }

        public static GameObject Palm(Transform parent, Vector3 pos, float height, float yaw)
        {
            var p = L5Art.Palm(parent, pos, height, yaw);
            L5Art.NoShadow(p);
            return p;
        }

        /// <summary>Broken temple pillar overgrown with moss.</summary>
        public static Transform RuinPillar(Transform parent, Vector3 pos, float size, float yaw)
        {
            var root = new GameObject("J9_Ruin").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.localScale = Vector3.one * size;
            Prim(PrimitiveType.Cube, root, "Base", new Vector3(0f, 0.3f, 0f), new Vector3(1.3f, 0.6f, 1.3f), Stone);
            Prim(PrimitiveType.Cube, root, "Shaft1", new Vector3(0f, 1.3f, 0f), new Vector3(0.9f, 1.4f, 0.9f), Stone);
            Prim(PrimitiveType.Cube, root, "Shaft2", new Vector3(0.05f, 2.4f, 0f), new Vector3(0.86f, 0.8f, 0.86f), Stone, Quaternion.Euler(0f, 0f, 6f));
            Prim(PrimitiveType.Sphere, root, "Moss", new Vector3(0f, 2.85f, 0f), new Vector3(1.05f, 0.4f, 1.05f), StoneMoss);
            Prim(PrimitiveType.Cube, root, "Fallen", new Vector3(0.9f, 0.22f, 0.5f), new Vector3(0.5f, 0.44f, 0.5f), Stone, Quaternion.Euler(0f, 30f, 12f));
            return root;
        }

        /// <summary>Temple ruin gateway: two stone pillars + lintel, vines hanging. Stands across the far end of the clearing.</summary>
        public static Transform TempleGate(Transform parent, Vector3 pos)
        {
            var root = new GameObject("J9_TempleGate").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            for (int s = -1; s <= 1; s += 2)
            {
                Prim(PrimitiveType.Cube, root, "Pillar", new Vector3(s * 3.1f, 2.4f, 0f), new Vector3(1.4f, 4.8f, 1.4f), Stone, null, true);
                Prim(PrimitiveType.Cube, root, "Cap", new Vector3(s * 3.1f, 4.95f, 0f), new Vector3(1.7f, 0.35f, 1.7f), Stone);
                Prim(PrimitiveType.Sphere, root, "Moss", new Vector3(s * 3.1f, 5.2f, 0f), new Vector3(1.8f, 0.6f, 1.8f), StoneMoss);
                Prim(PrimitiveType.Cube, root, "Wall", new Vector3(s * 6.2f, 1.6f, 0.4f), new Vector3(4.6f, 3.2f, 1.2f), Stone, Quaternion.Euler(0f, 0f, s * 3f));
                Prim(PrimitiveType.Sphere, root, "WallMoss", new Vector3(s * 6.2f, 3.2f, 0.4f), new Vector3(4.8f, 0.9f, 1.6f), StoneMoss);
                Bush(root, new Vector3(s * 4.6f, 0f, -1.1f), 1.3f, s * 40f, true);
            }
            Prim(PrimitiveType.Cube, root, "Lintel", new Vector3(0f, 5.5f, 0f), new Vector3(8.2f, 0.9f, 1.5f), Stone, null, true);
            Prim(PrimitiveType.Sphere, root, "LintelMoss", new Vector3(-1.2f, 6f, 0f), new Vector3(4.2f, 0.8f, 1.8f), StoneMoss);
            // dark doorway behind the arch, where the horde comes from
            Prim(PrimitiveType.Cube, root, "Dark", new Vector3(0f, 2.5f, 1.2f), new Vector3(5f, 5f, 0.2f), LeafDark);
            for (int v = 0; v < 5; v++)
            {
                float x = -2.3f + v * 1.15f;
                float len = 0.9f + 0.45f * ((v * 7) % 3);
                Prim(PrimitiveType.Cylinder, root, "Vine", new Vector3(x, 5.05f - len * 0.5f, -0.6f), new Vector3(0.07f, len * 0.5f, 0.07f), VineMat);
            }
            return root;
        }

        /// <summary>Vine arch over a gate pair: mossy wooden posts at the road edges, an arch of vines and leaf
        /// clumps across the top, a few short strands hanging down (kept above the gate labels).</summary>
        public static Transform VineArch(Transform course, float localZ)
        {
            var root = new GameObject("J9_VineArch").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ + 0.15f);
            const float X = 3.25f, H = 4.1f, RISE = 0.9f;
            for (int s = -1; s <= 1; s += 2)
            {
                Prim(PrimitiveType.Cylinder, root, "Post", new Vector3(s * X, H * 0.5f, 0f), new Vector3(0.32f, H * 0.5f, 0.32f), Bark, null, true);
                Prim(PrimitiveType.Cylinder, root, "Wrap", new Vector3(s * X, H * 0.35f, 0f), new Vector3(0.38f, 0.5f, 0.38f), VineMat, Quaternion.Euler(0f, 0f, 14f));
                Prim(PrimitiveType.Sphere, root, "Foot", new Vector3(s * X, 0.25f, 0f), new Vector3(1.1f, 0.55f, 1f), LeafMid);
            }
            const int N = 8;
            Vector3 Arc(float t) => new Vector3(Mathf.Lerp(-X, X, t), H + RISE * Mathf.Sin(t * Mathf.PI), 0f);
            for (int i = 0; i < N; i++)
            {
                Vector3 a = Arc(i / (float)N), b = Arc((i + 1) / (float)N);
                Vector3 mid = (a + b) * 0.5f, d = b - a;
                Prim(PrimitiveType.Cylinder, root, "Arc", mid, new Vector3(0.22f, d.magnitude * 0.55f, 0.22f), VineMat,
                     Quaternion.FromToRotation(Vector3.up, d.normalized));
                if (i % 2 == 0) Prim(PrimitiveType.Sphere, root, "Leaves", mid + new Vector3(0f, 0.1f, -0.05f), new Vector3(0.95f, 0.6f, 0.8f), i % 4 == 0 ? LeafMid : LeafLight);
            }
            for (int v = 0; v < 4; v++)
            {
                float t = 0.18f + v * 0.21f;
                Vector3 top = Arc(t);
                float len = 0.45f + 0.25f * (v % 2);
                Prim(PrimitiveType.Cylinder, root, "Strand", top + Vector3.down * len * 0.5f, new Vector3(0.05f, len * 0.5f, 0.05f), VineMat);
            }
            Prim(PrimitiveType.Sphere, root, "Flower", Arc(0.5f) + new Vector3(0.3f, 0.25f, -0.25f), Vector3.one * 0.22f, Flower);
            return root;
        }

        // ── trail texture: packed earth with ruts, pebbles, and grass creeping in from wavy edges ──
        public static Texture2D BuildTrailTexture()
        {
            const int W = 256, H = 512;   // u = across the road, v = 10 m along it (tiles along v)
            var tex = new Texture2D(W, H, TextureFormat.RGB24, true) { name = "T_J9_Trail", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, anisoLevel = 2 };
            var px = new Color32[W * H];
            var rng = new System.Random(9);
            Color dirtA = new Color(0.56f, 0.41f, 0.26f), dirtB = new Color(0.47f, 0.33f, 0.2f), rut = new Color(0.4f, 0.28f, 0.17f);
            Color grassA = new Color(0.3f, 0.52f, 0.18f), grassB = new Color(0.22f, 0.42f, 0.14f);
            for (int y = 0; y < H; y++)
            {
                float v = y / (float)H;
                // wavy grass edges (periodic in v so the texture tiles): the trail looks like it winds
                float edgeL = 0.07f + 0.035f * Mathf.Sin(v * Mathf.PI * 2f * 2f) + 0.02f * Mathf.Sin(v * Mathf.PI * 2f * 5f + 1f);
                float edgeR = 0.93f + 0.035f * Mathf.Sin(v * Mathf.PI * 2f * 3f + 2f) + 0.02f * Mathf.Sin(v * Mathf.PI * 2f * 4f);
                for (int x = 0; x < W; x++)
                {
                    float u = x / (float)W;
                    float n = PNoise(u * 8f, v * 16f, 8, 16) * 0.6f + PNoise(u * 32f, v * 64f, 32, 64) * 0.4f;
                    Color c = Color.Lerp(dirtB, dirtA, n);
                    // two worn ruts
                    float r1 = Mathf.Abs(u - 0.33f), r2 = Mathf.Abs(u - 0.67f);
                    float rk = Mathf.Clamp01(1f - Mathf.Min(r1, r2) / 0.06f);
                    c = Color.Lerp(c, rut, rk * 0.45f);
                    // grass at the edges, ragged
                    float g = PNoise(u * 40f, v * 80f, 40, 80);
                    float edge = Mathf.Min(u - edgeL, edgeR - u) + (g - 0.5f) * 0.05f;
                    if (edge < 0f) c = Color.Lerp(grassB, grassA, g);
                    else if (edge < 0.025f) c = Color.Lerp(Color.Lerp(grassB, grassA, g), c, edge / 0.025f);
                    px[y * W + x] = c;
                }
            }
            // pebbles
            for (int p = 0; p < 160; p++)
            {
                int cx = 30 + rng.Next(W - 60), cy = rng.Next(H), rad = 1 + rng.Next(3);
                float shade = 0.55f + 0.25f * (float)rng.NextDouble();
                for (int dy = -rad; dy <= rad; dy++)
                    for (int dx = -rad; dx <= rad; dx++)
                    {
                        if (dx * dx + dy * dy > rad * rad) continue;
                        int xx = cx + dx, yy = (cy + dy + H) % H;
                        if (xx < 0 || xx >= W) continue;
                        Color baseC = px[yy * W + xx];
                        px[yy * W + xx] = Color.Lerp(baseC, new Color(shade, shade * 0.97f, shade * 0.9f), dy < 0 ? 0.55f : 0.8f);
                    }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        private static float Hash(int x, int y)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        /// <summary>Tileable value noise (periods px, py in cells).</summary>
        private static float PNoise(float x, float y, int px, int py)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int xa = ((x0 % px) + px) % px, xb = (xa + 1) % px, ya = ((y0 % py) + py) % py, yb = (ya + 1) % py;
            float a = Mathf.Lerp(Hash(xa, ya), Hash(xb, ya), fx), b = Mathf.Lerp(Hash(xa, yb), Hash(xb, yb), fx);
            return Mathf.Lerp(a, b, fy);
        }
    }

    /// <summary>The course root: slides toward the squad with the road.</summary>
    public class J9Course : MonoBehaviour
    {
        public static J9Course Build(float worldStartZ)
        {
            var go = new GameObject("J9_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level9Jungle.RegisterCourse(go);
            return go.AddComponent<J9Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    /// <summary>
    /// AMBUSH BUSH: a big bush at the trail's edge. When the squad gets close (or <see cref="Trigger"/> is called),
    /// it rustles, bursts open in a shower of leaves and zombies jump out of it onto the trail.
    /// </summary>
    public class J9Bush : MonoBehaviour
    {
        private static readonly List<J9Bush> s_all = new List<J9Bush>();
        public static void ClearRegistry() => s_all.Clear();
        public static int Pending { get { int n = 0; foreach (var b in s_all) if (b != null && !b.burst) n++; return n; } }

        private int count, hp, brutes, bruteHp;
        private float walk, triggerDist;
        private bool armed, rustling, burst;
        private float t;
        private Transform art;
        private Vector3 baseScale;

        /// <param name="triggerDist">Distance ahead of the squad at which it bursts on its own (0 = only by Trigger()).</param>
        public static J9Bush Build(Transform parent, Vector3 localPos, int zombies, int hp, float walk, float triggerDist, int brutes = 0, int bruteHp = 0)
        {
            var go = new GameObject("J9_AmbushBush");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var b = go.AddComponent<J9Bush>();
            b.count = zombies;
            b.hp = hp;
            b.walk = walk;
            b.brutes = brutes;
            b.bruteHp = bruteHp;
            b.triggerDist = triggerDist;
            b.armed = triggerDist > 0f;
            b.art = J9Art.Bush(go.transform, Vector3.zero, 1.55f, Random.Range(0f, 360f), false);
            J9Art.Fern(go.transform, new Vector3(Mathf.Sign(-localPos.x) * 0.55f, 0f, -0.5f), 0.9f, 20f);
            b.baseScale = b.art.localScale;
            s_all.Add(b);
            return b;
        }

        public bool HasBurst => burst;

        public void Trigger()
        {
            if (burst || rustling) return;
            rustling = true;
            t = 0f;
        }

        private void Update()
        {
            if (burst) return;
            if (!Level2Arena.Running) return;
            if (armed && !rustling)
            {
                var leader = PlayerRunnerController.Instance;
                if (leader != null && transform.position.z - leader.transform.position.z < triggerDist) Trigger();
            }
            if (!rustling) return;
            t += Time.deltaTime;
            // rustle: quick shakes, then it bursts
            float shake = Mathf.Sin(t * 48f) * 0.08f;
            if (art != null)
            {
                art.localScale = baseScale * (1f + 0.06f * Mathf.Abs(Mathf.Sin(t * 30f)));
                art.localRotation = Quaternion.Euler(shake * 60f, art.localEulerAngles.y, -shake * 80f);
            }
            if (t < 0.4f) return;
            Burst();
        }

        private void Burst()
        {
            burst = true;
            Vector3 p = transform.position;
            L5Fx.Puff(p + Vector3.up * 0.6f, 10, 0.8f, 2.2f, J9Art.LeafPuff, 0.75f);
            L5Fx.Grains(p + Vector3.up * 0.8f, 16, 4.5f, J9Art.LeafBit, 0.13f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.45f);
            if (art != null)
            {
                art.localScale = new Vector3(baseScale.x * 1.15f, baseScale.y * 0.55f, baseScale.z * 1.15f);   // flattened, torn open
                art.localRotation = Quaternion.Euler(0f, art.localEulerAngles.y, 0f);
            }
            var crowd = MobControl.Crowd.HordeCrowd.Ready ? MobControl.Crowd.HordeCrowd.Instance : null;
            if (crowd == null) return;
            // they leap out onto the trail (toward the road centre), in a loose bunch
            float side = Mathf.Sign(p.x);
            for (int i = 0; i < count; i++)
            {
                float x = p.x - side * (0.5f + 0.45f * (i % 3)) + Random.Range(-0.15f, 0.15f);
                float z = p.z - 0.4f + 0.55f * (i / 3) + Random.Range(-0.2f, 0.2f);
                crowd.Spawn(new Vector3(x, 0f, z), walk * Random.Range(0.9f, 1.15f), hp, false, true);
            }
            for (int i = 0; i < brutes; i++)
                crowd.SpawnBrute(new Vector3(p.x - side * (0.9f + 0.6f * i), 0f, p.z + 0.3f * i), walk * 0.85f, bruteHp);
            Level2Arena.ArmyMarching = true;
        }
    }

    /// <summary>A fallen, mossy tree trunk lying across part of the trail: steer round it or lose soldiers.</summary>
    public class J9Log : MonoBehaviour
    {
        private float halfW;
        private int lost;
        private bool hit;

        public static J9Log Spawn(Transform parent, Vector3 localPos, float width, int soldiersLost)
        {
            var go = new GameObject("J9_FallenLog");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var o = go.AddComponent<J9Log>();
            o.halfW = width * 0.5f;
            o.lost = soldiersLost;
            J9Art.Prim(PrimitiveType.Cylinder, go.transform, "Log", new Vector3(0f, 0.38f, 0f), new Vector3(0.75f, width * 0.5f, 0.75f), J9Art.Bark,
                       Quaternion.Euler(0f, 0f, 90f), true);
            J9Art.Prim(PrimitiveType.Cylinder, go.transform, "Cut", new Vector3(Mathf.Sign(-localPos.x) * width * 0.5f, 0.38f, 0f), new Vector3(0.68f, 0.02f, 0.68f),
                       Level2Arena.Lit("M_J9_LogCut", new Color(0.72f, 0.55f, 0.34f), 0.05f), Quaternion.Euler(0f, 0f, 90f));
            J9Art.Prim(PrimitiveType.Sphere, go.transform, "Moss", new Vector3(width * 0.1f, 0.72f, 0f), new Vector3(width * 0.55f, 0.22f, 0.6f), J9Art.StoneMoss);
            J9Art.Fern(go.transform, new Vector3(-width * 0.25f, 0.6f, 0.1f), 0.55f, 40f);
            J9Art.Bush(go.transform, new Vector3(Mathf.Sign(localPos.x) * (width * 0.5f + 0.2f), 0f, 0.2f), 0.8f, 10f, true);
            return o;
        }

        private void Update()
        {
            if (hit || !Level2Arena.Running) return;
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead) return;
            Vector3 lp = leader.transform.position, p = transform.position;
            float dz = p.z - lp.z;
            if (dz > 0.6f || dz < -0.8f) return;
            if (Mathf.Abs(p.x - lp.x) > halfW + 0.35f) return;
            hit = true;
            Level3Bridge.HurtTeam(lost, new Vector3(lp.x, 0f, lp.z + 0.5f), 0.2f);
            for (int i = 0; i < 8; i++) L2Debris.Spawn(p + Vector3.up * 0.6f, new Color(0.4f, 0.3f, 0.2f), 0.2f, 5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.18f);
        }
    }

    /// <summary>
    /// A jungle vine (intro): lashes out of a tree, wraps round the chopper's skid and drags it, then snaps and
    /// falls back. A chain of cylinder segments between an anchor and a moving target.
    /// </summary>
    public class J9Vine : MonoBehaviour
    {
        private static readonly List<J9Vine> s_all = new List<J9Vine>();
        public static void ClearAll()
        {
            foreach (var v in s_all) if (v != null) Destroy(v.gameObject);
            s_all.Clear();
        }

        public enum Phase { Lash, Hold, Snap }
        public Phase State { get; private set; }
        public System.Func<Vector3> Target;   // world point the vine grabs (the chopper skid)

        private const int SEGS = 14;
        private readonly Transform[] seg = new Transform[SEGS];
        private Vector3 anchorFixed, anchorOffset, snapFrom;
        private Vector3 anchorAtSnap;
        private Transform anchorTr;   // the tree it grows from (rides with the course)
        private Vector3 anchor => anchorTr != null ? anchorTr.position + anchorOffset : anchorFixed;
        private float t;
        private const float LASH = 0.45f;
        private Transform leaves;

        public static J9Vine Spawn(Transform anchorTree, Vector3 anchorWorld, System.Func<Vector3> target)
        {
            var go = new GameObject("J9_Vine");
            go.transform.SetParent(Level2Arena.Root, true);
            var v = go.AddComponent<J9Vine>();
            v.anchorFixed = anchorWorld;
            v.anchorTr = anchorTree;
            v.anchorOffset = anchorTree != null ? anchorWorld - anchorTree.position : Vector3.zero;
            v.Target = target;
            for (int i = 0; i < SEGS; i++)
            {
                var s = J9Art.Prim(PrimitiveType.Cylinder, go.transform, "Seg", Vector3.zero, Vector3.one, J9Art.VineMat, null, true);
                v.seg[i] = s.transform;
            }
            v.leaves = J9Art.Prim(PrimitiveType.Sphere, go.transform, "Leaves", anchorWorld, new Vector3(1.4f, 0.9f, 1.2f), J9Art.LeafMid).transform;
            s_all.Add(v);
            return v;
        }

        public bool Attached => State == Phase.Hold;

        public void Snap()
        {
            if (State == Phase.Snap) return;
            snapFrom = Target != null ? Target() : anchor;
            anchorAtSnap = anchor;
            State = Phase.Snap;
            t = 0f;
            L5Fx.Grains(snapFrom, 18, 4f, J9Art.LeafBit, 0.12f);
            L5Fx.Puff(snapFrom, 6, 0.5f, 1f, J9Art.LeafPuff, 0.5f);
        }

        private void Update()
        {
            t += Time.deltaTime;
            Vector3 end;
            float slack;   // sideways sag of the curve
            switch (State)
            {
                case Phase.Lash:
                {
                    float k = Mathf.Clamp01(t / LASH);
                    Vector3 tgt = Target != null ? Target() : anchor;
                    end = Vector3.Lerp(anchor, tgt, 1f - (1f - k) * (1f - k));
                    slack = 1.6f * Mathf.Sin(k * Mathf.PI);   // whips out in an S
                    if (k >= 1f)
                    {
                        State = Phase.Hold;
                        t = 0f;
                        L5Fx.Grains(tgt, 14, 3f, J9Art.LeafBit, 0.1f);
                    }
                    break;
                }
                case Phase.Hold:
                    end = Target != null ? Target() : anchor;
                    slack = 0.15f * Mathf.Sin(t * 20f);       // taut, trembling
                    break;
                default:
                {
                    // the broken end falls back down and swings to rest against the tree
                    float k = Mathf.Clamp01(t / 0.9f);
                    Vector3 rest = anchor + new Vector3(0f, -anchor.y * 0.75f, 0f);
                    end = Vector3.Lerp(snapFrom + (anchor - anchorAtSnap), rest, k * k);
                    end.y += Mathf.Sin(k * Mathf.PI) * 0.8f;
                    slack = 0.8f * (1f - k);
                    break;
                }
            }
            Vector3 d = end - anchor;
            Vector3 side = Vector3.Cross(d.sqrMagnitude > 1e-4f ? d.normalized : Vector3.forward, Vector3.up);
            if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
            side.Normalize();
            Vector3 prev = anchor;
            for (int i = 0; i < SEGS; i++)
            {
                float u = (i + 1) / (float)SEGS;
                Vector3 p = Vector3.Lerp(anchor, end, u) + side * slack * Mathf.Sin(u * Mathf.PI * 2f) * (1f - u * 0.3f) + Vector3.down * 0.5f * Mathf.Sin(u * Mathf.PI) * (State == Phase.Hold ? 0.2f : 1f);
                Vector3 m = (prev + p) * 0.5f, dd = p - prev;
                float len = dd.magnitude;
                var s = seg[i];
                s.position = m;
                s.rotation = len > 1e-4f ? Quaternion.FromToRotation(Vector3.up, dd / len) : Quaternion.identity;
                float r = Mathf.Lerp(0.2f, 0.09f, u);
                s.localScale = new Vector3(r, len * 0.55f, r);
                prev = p;
            }
            if (leaves != null) leaves.position = anchor;
        }
    }
}
