using UnityEngine;

namespace MobControl.Level
{
    /// <summary>
    /// World 2, Level 9 "OCEAN BRIDGE" art, built to match the user's reference image (3 Dec 2026):
    /// a straight grey concrete bridge over a deep blue ocean — white dashed lane lines, white edge lines, light concrete
    /// parapets with a metal guard rail on top, concrete lamp blocks with glowing orange caps, the ocean far below.
    /// Everything is code-built (the pack's PNGs are small preview renders, not tileable textures; they are kept in
    /// Models/Generated/Level9/Env as reference). Gameplay pieces: Level9Temple.cs (podium, monsters, rockets, LV pickup).
    /// </summary>
    public static class Level9Ocean
    {
        public const float DECK_HALF = 4.2f;      // widened (user: wider road, more enemies)
        public const float WATER_Y = -1.7f;
        public const float LANE_LINE_L = -1.55f;   // podium lane | red army lane
        public const float LANE_LINE_R = 2.35f;    // red army lane | blue "+1" lane

        private static Material s_deck, s_wall, s_slab, s_rail, s_lamp, s_lampGlow, s_white, s_water, s_hazard, s_curb;

        public static Material Deck
        {
            get
            {
                if (s_deck != null) return s_deck;
                s_deck = Level2Arena.Lit("M_J9O_Deck", new Color(0.66f, 0.67f, 0.71f), 0.08f);   // mid-grey asphalt like the reference (white burnt out in the sea light)
                s_deck.mainTexture = BuildAsphalt();
                return s_deck;
            }
        }
        public static Material Wall => s_wall != null ? s_wall : (s_wall = Level2Arena.Lit("M_J9O_Wall", new Color(0.66f, 0.67f, 0.72f), 0.1f));
        public static Material Slab => s_slab != null ? s_slab : (s_slab = Level2Arena.Lit("M_J9O_Slab", new Color(0.46f, 0.48f, 0.53f), 0.08f));
        public static Material Rail => s_rail != null ? s_rail : (s_rail = Level2Arena.Lit("M_J9O_Rail", new Color(0.62f, 0.65f, 0.7f), 0.55f, 0.6f));
        public static Material Lamp => s_lamp != null ? s_lamp : (s_lamp = Level2Arena.Lit("M_J9O_Lamp", new Color(0.66f, 0.67f, 0.71f), 0.15f));
        public static Material LampGlow => s_lampGlow != null ? s_lampGlow : (s_lampGlow = Level2Arena.Unlit("M_J9O_LampGlow", new Color(1f, 0.62f, 0.12f, 1f)));
        public static Material White => s_white != null ? s_white : (s_white = Level2Arena.Unlit("M_J9O_Line", new Color(0.93f, 0.93f, 0.93f, 1f)));
        public static Material Curb => s_curb != null ? s_curb : (s_curb = Level2Arena.Lit("M_J9O_Curb", new Color(0.62f, 0.63f, 0.67f), 0.1f));
        public static Material Hazard
        {
            get
            {
                if (s_hazard != null) return s_hazard;
                s_hazard = Level2Arena.Unlit("M_J9O_Hazard", Color.white);
                s_hazard.mainTexture = BuildHazard();
                return s_hazard;
            }
        }
        public static Material Water
        {
            get
            {
                if (s_water != null) return s_water;
                s_water = Level2Arena.Lit("M_J9O_Water", Color.white, 0.88f, 0.1f);
                s_water.mainTexture = BuildWater();
                return s_water;
            }
        }

        /// <summary>The bridge from course z <paramref name="z0"/> to <paramref name="z1"/>, plus the ocean round it.</summary>
        public static void BuildBridge(Transform course, float z0, float z1, float openUntilZ)
        {
            var root = new GameObject("J9_OceanBridge").transform;
            root.SetParent(course, false);
            float len = z1 - z0, mid = (z0 + z1) * 0.5f;

            // deck + the thick concrete body under it (seen from above as the bridge's side face going down to the water)
            var deck = J9Art.Box(root, "Deck", new Vector3(0f, -0.06f, mid), new Vector3(DECK_HALF * 2f, 0.12f, len), Deck, false);
            deck.GetComponent<Renderer>().receiveShadows = true;
            Deck.mainTextureScale = new Vector2(1f, len / 6f);
            J9Art.Box(root, "Body", new Vector3(0f, (WATER_Y - 0.4f) * 0.5f - 0.06f, mid), new Vector3(DECK_HALF * 2f + 1.1f, -WATER_Y + 0.3f, len), Slab, false);

            // ocean: one big plane, its texture drifts slowly
            var water = J9Art.Box(root, "Ocean", new Vector3(0f, WATER_Y, mid + 40f), new Vector3(160f, 0.05f, len + 220f), Water, false);
            Water.mainTextureScale = new Vector2(160f / 9f, (len + 220f) / 9f);
            water.AddComponent<J9WaterDrift>();

            // white edge lines
            for (int s = -1; s <= 1; s += 2)
                J9Art.Box(root, "EdgeLine", new Vector3(s * (DECK_HALF - 0.22f), 0.005f, mid), new Vector3(0.12f, 0.012f, len), White, false);

            // dashed lane lines where the squad roams (the near open area), a low curb between the lanes further up
            for (float z = z0 + 1f; z < openUntilZ; z += 3.6f)
            {
                J9Art.Box(root, "Dash", new Vector3(LANE_LINE_L, 0.006f, z), new Vector3(0.13f, 0.012f, 1.6f), White, false);
                J9Art.Box(root, "Dash", new Vector3(LANE_LINE_R, 0.006f, z), new Vector3(0.13f, 0.012f, 1.6f), White, false);
            }
            float curbLen = z1 - openUntilZ;
            J9Art.Box(root, "LaneCurb", new Vector3(LANE_LINE_R, 0.06f, openUntilZ + curbLen * 0.5f), new Vector3(0.16f, 0.12f, curbLen), Curb, false);

            for (int s = -1; s <= 1; s += 2)
            {
                float wx = s * (DECK_HALF + 0.2f);
                // parapet + metal guard rail on top
                J9Art.Box(root, "Parapet", new Vector3(wx, 0.28f, mid), new Vector3(0.4f, 0.56f, len), Wall, true);
                J9Art.Box(root, "ParapetLip", new Vector3(wx, 0.58f, mid), new Vector3(0.48f, 0.06f, len), Lamp, false);
                J9Art.Box(root, "RailLow", new Vector3(wx, 0.84f, mid), new Vector3(0.09f, 0.09f, len), Rail, false);
                J9Art.Box(root, "RailTop", new Vector3(wx, 1.08f, mid), new Vector3(0.11f, 0.11f, len), Rail, false);
                for (float z = z0 + 1.5f; z < z1; z += 3f)
                    J9Art.Box(root, "RailPost", new Vector3(wx, 0.85f, z), new Vector3(0.09f, 0.5f, 0.09f), Rail, false);

                // concrete lamp blocks with the glowing orange caps (staggered left/right)
                for (float z = z0 + (s < 0 ? 4f : 8.5f); z < z1; z += 9f)
                {
                    J9Art.Box(root, "LampBlock", new Vector3(wx, 0.62f, z), new Vector3(0.62f, 1.24f, 0.62f), Lamp, true);
                    J9Art.Box(root, "LampCap", new Vector3(wx, 1.31f, z), new Vector3(0.5f, 0.16f, 0.5f), LampGlow, false);
                    J9Art.Box(root, "LampFace", new Vector3(wx - s * 0.315f, 1.02f, z), new Vector3(0.02f, 0.26f, 0.36f), LampGlow, false);
                }
            }
        }

        // ───────────────────────── procedural textures ─────────────────────────

        /// <summary>Smooth light-grey road concrete with soft blotches and fine grain.</summary>
        private static Texture2D BuildAsphalt()
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "J9O_Asphalt" };
            var px = new Color32[N * N];
            var rnd = new System.Random(909);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float n = TileNoise(x, y, N, 8) * 0.6f + TileNoise(x, y, N, 32) * 0.4f;
                    float g = 0.55f + 0.06f * (n - 0.5f) + ((float)rnd.NextDouble() - 0.5f) * 0.025f;
                    px[y * N + x] = new Color(g * 0.97f, g * 0.98f, g * 1.03f);
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Deep navy ocean with lighter wave crests (tileable).</summary>
        private static Texture2D BuildWater()
        {
            const int N = 128;
            var tex = new Texture2D(N, N, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "J9O_Ocean" };
            var px = new Color32[N * N];
            Color deep = new Color(0.03f, 0.13f, 0.30f), mid = new Color(0.07f, 0.26f, 0.50f), crest = new Color(0.45f, 0.65f, 0.85f);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float n = TileNoise(x, y, N, 4) * 0.55f + TileNoise(x, y, N, 16) * 0.45f;
                    // wave ridges: stretched sideways
                    float w = Mathf.Sin((y / (float)N) * Mathf.PI * 2f * 6f + TileNoise(x, y, N, 8) * 5f) * 0.5f + 0.5f;
                    Color c = Color.Lerp(deep, mid, n);
                    if (w > 0.9f) c = Color.Lerp(c, crest, (w - 0.9f) * 4f * n);
                    px[y * N + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Yellow/black diagonal hazard stripes.</summary>
        private static Texture2D BuildHazard()
        {
            const int W = 128, H = 32;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear, name = "J9O_Hazard" };
            var px = new Color32[W * H];
            Color32 yel = new Color32(250, 190, 30, 255), blk = new Color32(30, 30, 32, 255);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    px[y * W + x] = ((x + y) / 16) % 2 == 0 ? yel : blk;
            tex.SetPixels32(px);
            tex.Apply(true);
            return tex;
        }

        /// <summary>Tileable value noise with <paramref name="cells"/> cells across.</summary>
        private static float TileNoise(int x, int y, int n, int cells)
        {
            float fx = x * cells / (float)n, fy = y * cells / (float)n;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
            float a = Hash(x0 % cells, y0 % cells), b = Hash((x0 + 1) % cells, y0 % cells);
            float c = Hash(x0 % cells, (y0 + 1) % cells), d = Hash((x0 + 1) % cells, (y0 + 1) % cells);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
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
    }

    /// <summary>Slowly drifts the shared ocean texture (one material, no per-frame allocations).</summary>
    public class J9WaterDrift : MonoBehaviour
    {
        private Material mat;
        private void Start() { var r = GetComponent<Renderer>(); if (r != null) mat = r.sharedMaterial; }
        private void Update()
        {
            if (mat == null) return;
            float t = Time.time;
            mat.mainTextureOffset = new Vector2(Mathf.Sin(t * 0.05f) * 0.3f, t * 0.025f);
        }
    }
}
