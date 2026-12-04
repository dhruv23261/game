using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.Playables;
using UnityEngine.Animations;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 5 — "SANDSTORM / DUNE TITAN" (content level 6), rebuilt 25 Nov 2026 (2nd pass: no water, no boulders).
    //
    //  ACT 1  Desert run: math gates, quicksand pits (soldiers sink), sand hands bursting out of the ground,
    //         a SAND WORM that leaps across a lane, DUST DEVILS drifting over the road, ANCIENT URNS
    //         (shoot open = soldiers), a sandstorm gust.
    //  ACT 2  Oasis ruins hold: the horde marches out of a ruined arch, "+1" lane on the left, urn/bonus lane
    //         on the right, dust devils that whip through the horde (they swallow zombies — keep away).
    //  ACT 3  DUNE TITAN: rises out of the sand, teleports in a sand whirl, slams sand waves down a lane,
    //         heals on quicksand, splits off sand clones at half HP, calls a sand worm. Dies → crumbles to a
    //         sand pile, the storm clears and the sun comes out.
    //
    //  Everything is built from code + the project's own models (Level 3 brute rig, cliff rock). No per-frame
    //  allocations; shared particle systems with Emit().
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class Level5Desert
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.8f, -6.7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(35f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.6f;

        // 28 Nov 2026 (user's reference): a BRIGHT, warm, sunny desert — only a light dust gust now and then
        public const float STORM_RUN = 0.04f, STORM_GUST = 0.42f, STORM_BOSS = 0.2f;

        public static bool IsActive { get; private set; }

        private static Material s_floorMat;
        private static GameObject s_course;

        public static void SetActive(bool on)
        {
            IsActive = on;
            // the rock lines are real barricades: the squad can't walk through them (user)
            if (on) PlayerRunnerController.LateralBarrier = L5Props.Barrier;
            else if (PlayerRunnerController.LateralBarrier == (System.Func<float, float, float, float>)L5Props.Barrier) PlayerRunnerController.LateralBarrier = null;
            if (on) L5Weather.Ensure().Set(STORM_RUN, 99f);
            else
            {
                ResetRun();
                L5Weather.Kill();
            }
        }

        public static void ResetRun()
        {
            L5Quicksand.ClearRegistry();
            L5SandHand.ClearRegistry();
            L5SandHand.ResetTease();
            L5Urn.ClearRegistry();
            L5DustDevil.ClearAll();
            L5SandWorm.ClearAll();
            L5SandWave.ClearAll();
            L5Titan.ClearAll();
            L5Base.ClearAll();
            L5Props.ClearWalls();
            L5Thrower.ClearAll();
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
            if (IsActive) L5Weather.Ensure().Set(STORM_RUN, 99f);
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        public static void SetStorm(float target, float ratePerSec = 0.35f)
        {
            if (IsActive) L5Weather.Ensure().Set(target, ratePerSec);
        }

        /// <summary>Bullet routing for every Level 5 target (called from Level2Arena.TryBulletHit).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return L5SandBall.TryBulletHit(p, step) || L5Thrower.TryBulletHit(p, step, damage) ||
                   L5Urn.TryBulletHit(p, step, damage) || L5SandHand.TryBulletHit(p, step, damage) || L5Base.TryBulletHit(p, step, damage) ||
                   L5Titan.TryBulletHit(p, step, damage);
        }

        /// <summary>Explosions (Level2Arena.Explode).</summary>
        public static void BlastNear(Vector3 at, float radius)
        {
            if (!IsActive) return;
            L5Titan.BlastNear(at, radius);
        }

        /// <summary>Quiet loss for slow hazards (quicksand): soldiers first, no red screen flash.</summary>
        public static void SinkSoldiers(int n, Vector3 at)
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead || n <= 0) return;
            int left = n;
            if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(n);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.12f)));
            L5Fx.Puff(at + Vector3.up * 0.2f, 5, 0.6f, 1.2f, L5Art.SandPuffColor, 0.7f);
        }

        // ───────────────────────── road + roadside ─────────────────────────

        public static Material FloorMaterial
        {
            get
            {
                if (s_floorMat != null) return s_floorMat;
                s_floorMat = Level2Arena.Lit("M_L5_DesertRoad", Color.white, 0.06f, 0f);
                s_floorMat.mainTexture = L5Art.BuildRoadTexture();
                return s_floorMat;
            }
        }

        private static int s_segCounter;

        /// <summary>Both sides of one 30 m road segment: smooth dunes, cacti, rocks, far mesas.</summary>
        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            int seg = s_segCounter++;
            for (int s = -1; s <= 1; s += 2)
            {
                var dune = new GameObject(s < 0 ? "L5_DunesL" : "L5_DunesR");
                dune.transform.SetParent(root, false);
                dune.AddComponent<MeshFilter>().sharedMesh = L5Art.DuneMesh(s, segLen);
                var mr = dune.AddComponent<MeshRenderer>();
                mr.sharedMaterial = L5Art.Dune;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = true;

                // two cacti, one rock per side, placed on the dune surface (varies per segment)
                int k = seg * 2 + (s > 0 ? 1 : 0);
                float cz1 = segLen * (0.18f + 0.11f * ((k * 7) % 4));
                float cz2 = segLen * (0.62f + 0.09f * ((k * 5) % 4));
                float cx1 = 4.6f + ((k * 3) % 5) * 0.55f;
                float cx2 = 6.4f + ((k * 11) % 4) * 0.9f;
                L5Art.Cactus(root, new Vector3(s * cx1, L5Art.DuneHeight(cx1 - L5Art.ROAD_EDGE, cz1, segLen, s), cz1), 0.85f + 0.1f * (k % 3), k * 47f);
                if ((k % 3) != 1)
                    L5Art.Cactus(root, new Vector3(s * cx2, L5Art.DuneHeight(cx2 - L5Art.ROAD_EDGE, cz2, segLen, s), cz2), 1.05f, k * 91f);
                // palm trees (user's reference image 1): one per side, every segment
                float pz = segLen * (0.08f + 0.13f * ((k * 3) % 5));
                float px = 4.9f + ((k * 13) % 4) * 0.8f;
                L5Art.Palm(root, new Vector3(s * px, L5Art.DuneHeight(px - L5Art.ROAD_EDGE, pz, segLen, s), pz), 4.2f + 0.6f * (k % 3), k * 73f);
                float rz = segLen * (0.42f + 0.1f * (k % 3));
                float rx = 4.3f + (k % 2) * 1.6f;
                var rock = L5Art.PlaceRock(root, new Vector3(s * rx, L5Art.DuneHeight(rx - L5Art.ROAD_EDGE, rz, segLen, s) - 0.15f, rz), 1.1f + 0.5f * (k % 3), k * 61f);
                L5Art.NoShadow(rock);

                // flat-topped mesa far out in the haze (every other segment, alternating sides)
                if (((seg + (s > 0 ? 1 : 0)) % 2) == 0)
                    L5Art.PlaceMesa(root, new Vector3(s * (24f + (k % 3) * 4f), 0f, segLen * 0.5f), 1f + 0.25f * (k % 2));
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ART: materials, generated textures, dune mesh, props
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L5Art
    {
        public const float ROAD_EDGE = 3.3f;
        public static readonly Color SandPuffColor = new Color(0.93f, 0.78f, 0.55f, 0.75f);
        public static readonly Color SandDarkColor = new Color(0.72f, 0.55f, 0.34f, 0.85f);

        private static Texture2D s_grain, s_titanTex, s_spiral, s_circle;
        private static Material s_dune, s_titan, s_rock, s_cactus, s_cactusDark, s_mesa, s_stone, s_stoneDark,
                                s_metal, s_pool, s_warn, s_spiralMat, s_glow, s_eye, s_gold, s_clay;
        private static readonly Dictionary<int, Mesh> s_dunes = new Dictionary<int, Mesh>();
        private static GameObject s_rockModel;
        private static float s_rockNativeH = 1f;
        private static bool s_rockLoaded;

        // ── materials ──
        public static Material Dune => s_dune != null ? s_dune : (s_dune = Tex(Level2Arena.Lit("M_L5_Dune", new Color(0.92f, 0.8f, 0.7f), 0.04f), Grain, 3f));
        public static Material Titan => s_titan != null ? s_titan : (s_titan = Tex(Level2Arena.Lit("M_L5_Titan", Color.white, 0.1f), TitanTex, 1f));
        public static Material Rock
        {
            get
            {
                if (s_rock != null) return s_rock;
                s_rock = Level2Arena.Lit("M_L5_Rock", new Color(0.84f, 0.6f, 0.46f), 0.08f);   // dusty red sandstone cliffs
                var t = Resources.Load<Texture2D>("Nature/CliffRock_V2_textures/base_color");
                if (t != null) s_rock.mainTexture = t;
                return s_rock;
            }
        }
        public static Material CactusGreen => s_cactus != null ? s_cactus : (s_cactus = Level2Arena.Lit("M_L5_Cactus", new Color(0.33f, 0.58f, 0.3f), 0.18f));
        public static Material CactusDark => s_cactusDark != null ? s_cactusDark : (s_cactusDark = Level2Arena.Lit("M_L5_CactusDark", new Color(0.22f, 0.42f, 0.22f), 0.12f));
        public static Material Mesa => s_mesa != null ? s_mesa : (s_mesa = Tex(Level2Arena.Lit("M_L5_Mesa", new Color(0.95f, 0.66f, 0.48f), 0.03f), Grain, 1f));
        public static Material Sandstone => s_stone != null ? s_stone : (s_stone = Tex(Level2Arena.Lit("M_L5_Sandstone", new Color(1f, 0.86f, 0.66f), 0.06f), Grain, 1f));
        public static Material SandstoneDark => s_stoneDark != null ? s_stoneDark : (s_stoneDark = Tex(Level2Arena.Lit("M_L5_SandstoneDark", new Color(0.78f, 0.6f, 0.42f), 0.05f), Grain, 1f));
        public static Material Metal => s_metal != null ? s_metal : (s_metal = Level2Arena.Lit("M_L5_Metal", new Color(0.82f, 0.86f, 0.9f), 0.7f, 0.65f));
        public static Material Pool => s_pool != null ? s_pool : (s_pool = Level2Arena.Lit("M_L5_Pool", new Color(0.12f, 0.62f, 0.78f), 0.95f, 0.1f));
        public static Material Warn => s_warn != null ? s_warn : (s_warn = Level2Arena.Unlit("M_L5_Warn", new Color(1f, 0.16f, 0.08f, 0.38f)));
        private static Material s_slamWarn;
        public static Material SlamWarn => s_slamWarn != null ? s_slamWarn : (s_slamWarn = Level2Arena.Unlit("M_L5_SlamWarn", new Color(1f, 0.16f, 0.08f, 0.38f)));
        public static Material Spiral => s_spiralMat != null ? s_spiralMat : (s_spiralMat = SpiralMat("M_L5_Spiral", Color.white));
        public static Material Glow => s_glow != null ? s_glow : (s_glow = Level2Arena.Unlit("M_L5_Glow", new Color(1f, 0.55f, 0.1f, 0.85f), true));
        public static Material EyeCore => s_eye != null ? s_eye : (s_eye = Level2Arena.Unlit("M_L5_Eye", new Color(1f, 0.92f, 0.45f, 1f)));
        public static Material Gold => s_gold != null ? s_gold : (s_gold = Level2Arena.Lit("M_L5_Gold", new Color(1f, 0.78f, 0.22f), 0.75f, 0.85f));
        public static Material Clay => s_clay != null ? s_clay : (s_clay = Tex(Level2Arena.Lit("M_L5_Clay", new Color(0.86f, 0.5f, 0.32f), 0.15f), Grain, 1f));

        public static Material SpiralMat(string name, Color tint)
        {
            var m = Level2Arena.Unlit(name, tint);
            m.mainTexture = SpiralTex;
            return m;
        }

        private static Material Tex(Material m, Texture2D t, float tiling)
        {
            m.mainTexture = t;
            m.mainTextureScale = new Vector2(tiling, tiling);
            return m;
        }

        // ── periodic value noise (tiles seamlessly) ──
        private static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static float PNoise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int ax = ((x0 % cells) + cells) % cells, ay = ((y0 % cells) + cells) % cells;
            int bx = (ax + 1) % cells, by = (ay + 1) % cells;
            float a = Hash(ax, ay, seed), b = Hash(bx, ay, seed), c = Hash(ax, by, seed), d = Hash(bx, by, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        private static float Fbm(float u, float v, int seed)
            => PNoise(u, v, 4, seed) * 0.5f + PNoise(u, v, 8, seed + 1) * 0.3f + PNoise(u, v, 16, seed + 2) * 0.2f;

        public static Texture2D Grain
        {
            get
            {
                if (s_grain != null) return s_grain;
                const int S = 128;
                s_grain = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L5_Grain", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color a = new Color(0.78f, 0.52f, 0.34f), b = new Color(0.88f, 0.67f, 0.47f);   // dusty reddish-brown sand (user: less bright)
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S, v = y / (float)S;
                        float n = Fbm(u, v, 3);
                        float ripple = Mathf.Sin((v * 6f + PNoise(u, v, 4, 9) * 0.9f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                        float speck = Hash(x, y, 5) > 0.93f ? -0.08f : (Hash(x, y, 6) > 0.95f ? 0.06f : 0f);
                        Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 0.8f + ripple * 0.35f - 0.1f)) + new Color(speck, speck, speck);
                        px[y * S + x] = c;
                    }
                s_grain.SetPixels32(px);
                s_grain.Apply(true, true);
                return s_grain;
            }
        }

        /// <summary>The titan's skin: packed sand with dark cracks and a few hot orange glints in them.</summary>
        public static Texture2D TitanTex
        {
            get
            {
                if (s_titanTex != null) return s_titanTex;
                const int S = 256;
                s_titanTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L5_Titan", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color a = new Color(0.74f, 0.55f, 0.32f), b = new Color(0.95f, 0.78f, 0.52f);
                Color crack = new Color(0.33f, 0.2f, 0.1f), hot = new Color(1f, 0.55f, 0.12f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S, v = y / (float)S;
                        float n = Fbm(u, v, 21);
                        Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 1.3f - 0.15f));
                        // cracks along the zero-lines of a second noise field
                        float f = PNoise(u, v, 8, 33) * 0.65f + PNoise(u, v, 16, 34) * 0.35f;
                        float line = Mathf.Abs(f - 0.5f);
                        if (line < 0.022f) c = Color.Lerp(crack, hot, PNoise(u, v, 4, 35) > 0.62f ? 0.85f : 0f);
                        else if (line < 0.04f) c = Color.Lerp(c, crack, 0.45f);
                        if (Hash(x, y, 36) > 0.96f) c *= 0.85f;
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                s_titanTex.SetPixels32(px);
                s_titanTex.Apply(true, true);
                return s_titanTex;
            }
        }

        /// <summary>Swirl for quicksand / teleport whirl: light rim, bands spiralling into a dark middle, soft edge.</summary>
        public static Texture2D SpiralTex
        {
            get
            {
                if (s_spiral != null) return s_spiral;
                const int S = 128;
                s_spiral = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L5_Spiral", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[S * S];
                Color light = new Color(0.93f, 0.77f, 0.52f), dark = new Color(0.42f, 0.28f, 0.15f), core = new Color(0.2f, 0.12f, 0.06f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float dx = (x + 0.5f) / S * 2f - 1f, dy = (y + 0.5f) / S * 2f - 1f;
                        float r = Mathf.Sqrt(dx * dx + dy * dy);
                        float ang = Mathf.Atan2(dy, dx);
                        float band = Mathf.Sin(ang * 3f + Mathf.Log(r + 0.05f) * 7f) * 0.5f + 0.5f;
                        Color c = Color.Lerp(dark, light, band * Mathf.Clamp01(r * 1.6f));
                        c = Color.Lerp(core, c, Mathf.SmoothStep(0.05f, 0.35f, r));
                        c.a = 1f - Mathf.SmoothStep(0.82f, 1f, r);
                        px[y * S + x] = c;
                    }
                s_spiral.SetPixels32(px);
                s_spiral.Apply(true, true);
                return s_spiral;
            }
        }

        public static Sprite CircleSprite
        {
            get
            {
                const int S = 64;
                if (s_circle == null)
                {
                    s_circle = new Texture2D(S, S, TextureFormat.RGBA32, false) { name = "T_L5_Circle", wrapMode = TextureWrapMode.Clamp };
                    var px = new Color32[S * S];
                    for (int y = 0; y < S; y++)
                        for (int x = 0; x < S; x++)
                        {
                            float dx = x + 0.5f - S * 0.5f, dy = y + 0.5f - S * 0.5f;
                            float a = Mathf.Clamp01(S * 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                            px[y * S + x] = new Color(1f, 1f, 1f, a);
                        }
                    s_circle.SetPixels32(px);
                    s_circle.Apply();
                }
                return Sprite.Create(s_circle, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        /// <summary>Packed desert track (user's reference): bright warm sand, soft mottling, wind ripples, faint tyre
        /// tracks, a slightly darker shoulder and WHITE DASHED lines along both edges.</summary>
        public static Texture2D BuildRoadTexture()
        {
            const int S = 512;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L5_DesertRoad", wrapMode = TextureWrapMode.Repeat, anisoLevel = 4 };
            var px = new Color32[S * S];
            Color a = new Color(0.8f, 0.6f, 0.43f), b = new Color(0.88f, 0.7f, 0.52f), rut = new Color(0.72f, 0.52f, 0.37f);
            Color shoulder = new Color(0.74f, 0.53f, 0.37f), dash = new Color(0.96f, 0.93f, 0.88f);
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S, v = y / (float)S;
                    float n = Fbm(u, v, 51);
                    float ripple = Mathf.Sin((v * 10f + PNoise(u, v, 4, 52) * 1.2f + u * 0.6f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                    Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 0.9f + ripple * 0.22f));
                    float rutK = Mathf.Max(1f - Mathf.Abs(u - 0.3f) / 0.07f, 1f - Mathf.Abs(u - 0.7f) / 0.07f);
                    if (rutK > 0f) c = Color.Lerp(c, rut, Mathf.Clamp01(rutK) * 0.5f * (0.75f + 0.25f * PNoise(u, v, 16, 53)));
                    float edge = Mathf.Min(u, 1f - u);
                    if (edge < 0.045f) c = Color.Lerp(c, shoulder, 0.55f * (1f - edge / 0.045f));
                    if (Hash(x, y, 54) > 0.988f) c *= 0.8f;
                    // white dashed edge lines: two dashes per tile, soft edges so they don't shimmer far away
                    float lineD = Mathf.Abs(edge - 0.07f);
                    float dashOn = Mathf.Repeat(v * 2f, 1f);
                    if (lineD < 0.011f && dashOn > 0.08f && dashOn < 0.58f)
                        c = Color.Lerp(c, dash, Mathf.Clamp01((0.011f - lineD) / 0.004f) * 0.95f);
                    c.a = 1f;
                    px[y * S + x] = c;
                }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        // ── dunes: a smooth heightfield strip per side, shared by every segment (tiles along Z) ──
        public static float DuneHeight(float d, float z, float segLen, int side)
        {
            if (d <= 0f) return 0.02f;
            float w = 2f * Mathf.PI / segLen;
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - 0.4f) / 3.2f));
            float slope = 0.35f + d * 0.075f;
            float dunes = 0.55f * Mathf.Sin(z * w + d * 0.33f + side * 1.3f) + 0.32f * Mathf.Sin(z * w * 2f - d * 0.8f + side) + 0.6f;
            return 0.02f + rise * (slope + Mathf.Max(0f, dunes) * Mathf.Min(1f, d / 6f) * 1.4f);
        }

        public static Mesh DuneMesh(int side, float segLen)
        {
            int key = side * 1000 + Mathf.RoundToInt(segLen * 10f);
            if (s_dunes.TryGetValue(key, out var cached) && cached != null) return cached;
            float[] ds = { 0f, 0.4f, 1.0f, 1.8f, 2.8f, 4f, 5.5f, 7.5f, 10f, 13f, 17f, 23f, 32f, 44f };
            const int NZ = 13;
            int nx = ds.Length;
            var verts = new Vector3[nx * NZ];
            var norms = new Vector3[nx * NZ];
            var uvs = new Vector2[nx * NZ];
            for (int j = 0; j < NZ; j++)
            {
                float z = segLen * j / (NZ - 1);
                for (int i = 0; i < nx; i++)
                {
                    float d = ds[i];
                    float x = side * (ROAD_EDGE + d);
                    float h = DuneHeight(d, z, segLen, side);
                    verts[j * nx + i] = new Vector3(x, h, z);
                    const float e = 0.15f;
                    float dhdd = (DuneHeight(d + e, z, segLen, side) - DuneHeight(Mathf.Max(0f, d - e), z, segLen, side)) / (d - e < 0f ? d + e : 2f * e);
                    float dhdz = (DuneHeight(d, z + e, segLen, side) - DuneHeight(d, z - e, segLen, side)) / (2f * e);
                    norms[j * nx + i] = new Vector3(-dhdd * side, 1f, -dhdz).normalized;
                    uvs[j * nx + i] = new Vector2(x / 6f, z / 6f);
                }
            }
            var tris = new List<int>((nx - 1) * (NZ - 1) * 6);
            bool flip = side < 0;
            for (int j = 0; j < NZ - 1; j++)
                for (int i = 0; i < nx - 1; i++)
                {
                    int p00 = j * nx + i, p10 = p00 + 1, p01 = p00 + nx, p11 = p01 + 1;
                    if (!flip) { tris.Add(p00); tris.Add(p01); tris.Add(p10); tris.Add(p10); tris.Add(p01); tris.Add(p11); }
                    else { tris.Add(p00); tris.Add(p10); tris.Add(p01); tris.Add(p10); tris.Add(p11); tris.Add(p01); }
                }
            var m = new Mesh { name = side < 0 ? "L5_DuneL" : "L5_DuneR" };
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            s_dunes[key] = m;
            return m;
        }

        // ── props ──
        public static GameObject Prim(PrimitiveType t, Transform parent, string name, Vector3 pos, Vector3 scale, Material m, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(t);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            if (t == PrimitiveType.Sphere || t == PrimitiveType.Capsule || t == PrimitiveType.Cylinder)
            {
                var mf = go.GetComponent<MeshFilter>();
                mf.sharedMesh = MobControl.Crowd.LowPolyPrimitives.Replace(mf.sharedMesh);
            }
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = m;
            MobControl.Core.MobilePerformance.EnableInstancing(m);
            return go;
        }

        public static void NoShadow(GameObject go)
        {
            if (go == null) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        /// <summary>Cartoon saguaro: ribbed trunk + two bent arms.</summary>
        public static GameObject Cactus(Transform parent, Vector3 pos, float size, float yaw)
        {
            var root = new GameObject("L5_Cactus");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            root.transform.localScale = Vector3.one * size;
            Prim(PrimitiveType.Capsule, root.transform, "Trunk", new Vector3(0f, 1.05f, 0f), new Vector3(0.48f, 1.15f, 0.48f), CactusGreen);
            Prim(PrimitiveType.Cube, root.transform, "Rib", new Vector3(0f, 1.05f, -0.235f), new Vector3(0.07f, 1.7f, 0.04f), CactusDark);
            Prim(PrimitiveType.Capsule, root.transform, "ArmLH", new Vector3(-0.38f, 0.95f, 0f), new Vector3(0.28f, 0.26f, 0.28f), CactusGreen, Quaternion.Euler(0f, 0f, 90f));
            Prim(PrimitiveType.Capsule, root.transform, "ArmLV", new Vector3(-0.52f, 1.33f, 0f), new Vector3(0.28f, 0.42f, 0.28f), CactusGreen);
            Prim(PrimitiveType.Capsule, root.transform, "ArmRH", new Vector3(0.36f, 1.35f, 0f), new Vector3(0.26f, 0.24f, 0.26f), CactusGreen, Quaternion.Euler(0f, 0f, 90f));
            Prim(PrimitiveType.Capsule, root.transform, "ArmRV", new Vector3(0.49f, 1.66f, 0f), new Vector3(0.26f, 0.34f, 0.26f), CactusGreen);
            NoShadow(root);
            return root;
        }

        public static GameObject PlaceRock(Transform parent, Vector3 pos, float size, float yaw)
        {
            if (!s_rockLoaded)
            {
                s_rockLoaded = true;
                s_rockModel = Resources.Load<GameObject>("Nature/CliffRock_V2");
                if (s_rockModel != null)
                {
                    Bounds b = default; bool any = false;
                    foreach (var mf in s_rockModel.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (mf.sharedMesh == null) continue;
                        if (!any) { b = mf.sharedMesh.bounds; any = true; } else b.Encapsulate(mf.sharedMesh.bounds);
                    }
                    if (any) s_rockNativeH = Mathf.Max(0.01f, Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)));
                }
            }
            GameObject go;
            if (s_rockModel != null)
            {
                go = Object.Instantiate(s_rockModel, parent);
                foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
                foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterial = Rock;
                go.transform.localScale = Vector3.one * (size / s_rockNativeH);
            }
            else
            {
                go = Prim(PrimitiveType.Sphere, parent, "RockFb", Vector3.zero, new Vector3(size, size * 0.7f, size * 0.9f), Rock);
            }
            go.name = "L5_Rock";
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        /// <summary>Palm tree: the Meshy palm (Resources/Level5/Palm) or a code-built one.</summary>
        public static GameObject Palm(Transform parent, Vector3 pos, float height, float yaw)
        {
            var m = L6Art.Place("Level5/Palm/Palm", parent, pos, height, yaw, false, false);
            if (m != null) return m;
            var root = new GameObject("L5_PalmFb");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            float h = height;
            for (int i = 0; i < 5; i++)   // a gently curved ringed trunk
                Prim(PrimitiveType.Cylinder, root.transform, "Trunk", new Vector3(0.06f * i * i, h * (0.1f + 0.18f * i), 0f),
                     new Vector3(0.32f - 0.03f * i, h * 0.1f, 0.32f - 0.03f * i), TrunkBrown, Quaternion.Euler(0f, 0f, -4f * i));
            Vector3 top = new Vector3(0.06f * 16f, h * 0.92f, 0f);
            for (int f = 0; f < 7; f++)
            {
                Quaternion r = Quaternion.Euler(0f, f * 51f, 0f) * Quaternion.Euler(28f + (f % 2) * 10f, 0f, 0f);
                Prim(PrimitiveType.Cube, root.transform, "Frond", top + r * new Vector3(0f, 0f, h * 0.2f), new Vector3(h * 0.12f, 0.03f, h * 0.42f),
                     f % 2 == 0 ? CactusGreen : FrondGreen, r);
            }
            NoShadow(root);
            return root;
        }
        private static Material s_trunk, s_frond;
        public static Material TrunkBrown => s_trunk != null ? s_trunk : (s_trunk = Level2Arena.Lit("M_L5_PalmTrunk", new Color(0.62f, 0.45f, 0.28f), 0.05f));
        public static Material FrondGreen => s_frond != null ? s_frond : (s_frond = Level2Arena.Lit("M_L5_Frond", new Color(0.36f, 0.72f, 0.28f), 0.12f));

        public static void PlaceMesa(Transform parent, Vector3 pos, float scale)
        {
            var root = new GameObject("L5_Mesa");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localScale = Vector3.one * scale;
            Prim(PrimitiveType.Cylinder, root.transform, "Base", new Vector3(0f, 2.2f, 0f), new Vector3(11f, 2.2f, 8f), Mesa);
            Prim(PrimitiveType.Cylinder, root.transform, "Top", new Vector3(0.8f, 5.3f, 0.4f), new Vector3(7.5f, 1.1f, 5.6f), Mesa);
            Prim(PrimitiveType.Cylinder, root.transform, "Band", new Vector3(0.8f, 4.3f, 0.4f), new Vector3(8.6f, 0.12f, 6.4f), SandstoneDark);
            NoShadow(root);
        }

        /// <summary>A flat swirl quad lying on the ground (quicksand, teleport whirl).</summary>
        public static Transform SpiralQuad(Transform parent, Vector3 pos, float diameter, Material m)
        {
            var q = Prim(PrimitiveType.Quad, parent, "Swirl", pos, new Vector3(diameter, diameter, 1f), m, Quaternion.Euler(90f, 0f, 0f));
            NoShadow(q);
            return q.transform;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FX: shared particle systems (alloc-free Emit) — sand puffs and falling grains / water drops
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L5Fx
    {
        private static ParticleSystem s_puff, s_grain;
        private static ParticleSystem.EmitParams s_ep;

        public static void Puff(Vector3 at, int n, float spread, float up, Color c, float size)
        {
            if (s_puff == null && !Build()) return;
            for (int i = 0; i < n; i++)
            {
                s_ep = default;
                Vector2 r = Random.insideUnitCircle;
                s_ep.position = at + new Vector3(r.x * spread, Random.Range(0f, 0.3f), r.y * spread);
                s_ep.velocity = new Vector3(r.x * spread * 1.6f, Random.Range(0.3f, 1f) * up, r.y * spread * 1.6f);
                s_ep.startSize = size * Random.Range(0.7f, 1.3f);
                s_ep.startLifetime = Random.Range(0.7f, 1.3f);
                s_ep.startColor = c;
                s_puff.Emit(s_ep, 1);
            }
        }

        public static void Grains(Vector3 at, int n, float speed, Color c, float size = 0.09f)
        {
            if (s_grain == null && !Build()) return;
            for (int i = 0; i < n; i++)
            {
                s_ep = default;
                Vector3 d = Random.onUnitSphere; d.y = Mathf.Abs(d.y) * 0.8f + 0.25f;
                s_ep.position = at;
                s_ep.velocity = d * speed * Random.Range(0.4f, 1f);
                s_ep.startSize = size * Random.Range(0.6f, 1.4f);
                s_ep.startLifetime = Random.Range(0.5f, 1f);
                s_ep.startColor = c;
                s_grain.Emit(s_ep, 1);
            }
        }

        /// <summary>One puff with an exact velocity (twisters, swirls).</summary>
        public static void Emit(Vector3 at, Vector3 vel, float size, float life, Color c)
        {
            if (s_puff == null && !Build()) return;
            s_ep = default;
            s_ep.position = at;
            s_ep.velocity = vel;
            s_ep.startSize = size;
            s_ep.startLifetime = life;
            s_ep.startColor = c;
            s_puff.Emit(s_ep, 1);
        }

        /// <summary>Sand trickling off a body (falls straight down).</summary>
        public static void Trickle(Vector3 at, Color c)
        {
            if (s_grain == null && !Build()) return;
            s_ep = default;
            s_ep.position = at;
            s_ep.velocity = new Vector3(Random.Range(-0.2f, 0.2f), -0.3f, Random.Range(-0.2f, 0.2f));
            s_ep.startSize = Random.Range(0.06f, 0.12f);
            s_ep.startLifetime = 0.8f;
            s_ep.startColor = c;
            s_grain.Emit(s_ep, 1);
        }

        private static bool Build()
        {
            var sh = Shader.Find("Sprites/Default");
            if (sh == null) return false;
            var mat = new Material(sh) { name = "M_L5_Fx", mainTexture = Level2Arena.SoftDot };
            s_puff = Make("L5_FxPuff", 700, -0.05f, mat, true);
            s_grain = Make("L5_FxGrain", 320, 1.6f, mat, false);
            return s_puff != null;
        }

        private static ParticleSystem Make(string name, int max, float gravity, Material mat, bool grow)
        {
            var go = new GameObject(name);
            Object.DontDestroyOnLoad(go);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            var em = ps.emission; em.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            if (grow)
            {
                var size = ps.sizeOverLifetime; size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.6f));
                var lim = ps.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 0.4f; lim.dampen = 0.08f;
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  WEATHER: eases the sandstorm between targets, drives fog/light and wind-blown sand streaks
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Weather : MonoBehaviour
    {
        private static L5Weather s_inst;
        private float cur = -1f, target = 0.3f, rate = 1f, applied = -1f;
        private ParticleSystem streaks, haze;
        private Camera boundCam;

        public static float Current => s_inst != null ? Mathf.Max(0f, s_inst.cur) : 0f;

        public static L5Weather Ensure()
        {
            if (s_inst != null) return s_inst;
            var go = new GameObject("L5_Weather");
            s_inst = go.AddComponent<L5Weather>();
            return s_inst;
        }

        public static void Kill()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        public void Set(float t, float ratePerSec)
        {
            target = Mathf.Clamp01(t);
            rate = Mathf.Max(0.01f, ratePerSec);
            if (cur < 0f || ratePerSec >= 50f) { cur = target; applied = -1f; }
        }

        private void OnDestroy()
        {
            if (streaks != null) Destroy(streaks.gameObject);
            if (haze != null) Destroy(haze.gameObject);
            if (s_inst == this) s_inst = null;
        }

        private void Update()
        {
            if (cur < 0f) cur = target;
            cur = Mathf.MoveTowards(cur, target, rate * Time.deltaTime);
            if (Mathf.Abs(cur - applied) > 0.004f)
            {
                applied = cur;
                NewRoadBuilder.SetDesertStormIntensity(cur);
            }

            var cam = Camera.main;
            if (cam != null && cam != boundCam)
            {
                boundCam = cam;
                if (streaks != null) Destroy(streaks.gameObject);
                if (haze != null) Destroy(haze.gameObject);
                streaks = MakeWind(cam.transform, true);
                haze = MakeWind(cam.transform, false);
            }
            if (streaks != null) { var em = streaks.emission; em.rateOverTime = Mathf.Lerp(6f, 120f, cur); }
            if (haze != null) { var em = haze.emission; em.rateOverTime = Mathf.Lerp(0.5f, 9f, cur); }
        }

        private static ParticleSystem MakeWind(Transform cam, bool streak)
        {
            var go = new GameObject(streak ? "L5_WindStreaks" : "L5_WindHaze");
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(-9f, -1.5f, 11f);
            go.transform.localRotation = Quaternion.identity;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.maxParticles = streak ? 180 : 36;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = streak ? new ParticleSystem.MinMaxCurve(0.7f, 1.1f) : new ParticleSystem.MinMaxCurve(3.5f, 5f);
            main.startSpeed = 0f;
            main.startSize = streak ? new ParticleSystem.MinMaxCurve(0.04f, 0.08f) : new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startColor = streak ? new Color(1f, 0.88f, 0.66f, 0.6f) : new Color(0.95f, 0.78f, 0.52f, 0.13f);
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = streak ? new Vector3(2f, 9f, 16f) : new Vector3(2f, 8f, 18f);
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = streak ? new ParticleSystem.MinMaxCurve(17f, 24f) : new ParticleSystem.MinMaxCurve(3.5f, 5f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.6f, 0.2f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var em = ps.emission; em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "M_L5_Wind", mainTexture = Level2Arena.SoftDot };
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            if (streak)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.07f;
                r.lengthScale = 2f;
            }
            ps.Play();
            return ps;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  COURSE + DRIFT
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Course : MonoBehaviour
    {
        public static L5Course Build(float worldStartZ)
        {
            var go = new GameObject("L5_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level5Desert.RegisterCourse(go);
            return go.AddComponent<L5Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    /// <summary>While the road is stopped (hold phase), slides its object toward the team.</summary>
    public class L5Drift : MonoBehaviour
    {
        public bool armed;
        public float speed = 1.4f;

        public static L5Drift Attach(Transform t, float speed, bool armed)
        {
            var d = t.gameObject.AddComponent<L5Drift>();
            d.speed = speed;
            d.armed = armed;
            return d;
        }

        private void Update()
        {
            if (!armed || !Level2Arena.Running || Level2Arena.RoadSpeed > 0.05f) return;
            transform.position += Vector3.back * (speed * Time.deltaTime);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  QUICKSAND — swirling pit; soldiers standing in it sink one by one. The titan heals on it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Quicksand : MonoBehaviour
    {
        private static readonly List<L5Quicksand> s_all = new List<L5Quicksand>();
        public static void ClearRegistry() => s_all.Clear();

        public float Radius { get; private set; }
        private Transform swirl;
        private Material mat;
        private float sinkAcc, bubbleT, grow = 1f, glow;
        private bool warned;

        public static L5Quicksand Build(Transform parent, Vector3 localPos, float radius, bool growIn = false)
        {
            var go = new GameObject("L5_Quicksand");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var q = go.AddComponent<L5Quicksand>();
            q.Radius = radius;
            var lip = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Lip", new Vector3(0f, -0.02f, 0f), new Vector3(radius * 2.5f, 0.16f, radius * 2.5f), L5Art.Dune);
            L5Art.NoShadow(lip);
            q.mat = L5Art.SpiralMat("M_L5_QuickSwirl", Color.white);
            q.swirl = L5Art.SpiralQuad(go.transform, new Vector3(0f, 0.065f, 0f), radius * 2.1f, q.mat);
            if (growIn) { q.grow = 0f; go.transform.localScale = Vector3.one * 0.01f; }
            s_all.Add(q);
            return q;
        }

        /// <summary>The pit the titan can heal on (nearest in Z range), if any.</summary>
        public static L5Quicksand Pick(float minWorldZ, float maxWorldZ, float avoidX)
        {
            L5Quicksand best = null;
            float bestD = -1f;
            for (int i = 0; i < s_all.Count; i++)
            {
                var q = s_all[i];
                if (q == null) continue;
                Vector3 p = q.transform.position;
                if (p.z < minWorldZ || p.z > maxWorldZ) continue;
                float d = Mathf.Abs(p.x - avoidX);
                if (d > bestD) { bestD = d; best = q; }
            }
            return best;
        }

        public void SetGlow(float g) => glow = g;

        private void OnDestroy() { s_all.Remove(this); if (mat != null) Destroy(mat); }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (grow < 1f)
            {
                grow = Mathf.MoveTowards(grow, 1f, dt / 0.8f);
                transform.localScale = Vector3.one * Mathf.Max(0.01f, Mathf.SmoothStep(0f, 1f, grow));
            }
            if (swirl != null) swirl.Rotate(0f, 0f, 70f * dt, Space.Self);
            glow = Mathf.MoveTowards(glow, 0f, dt * 0.8f);
            if (mat != null) mat.color = Color.Lerp(Color.white, new Color(1f, 0.75f, 0.45f), glow);

            if (!Level2Arena.Running || !Level5Desert.IsActive) return;
            Vector3 wp = transform.position;
            float lz = Level2Arena.LeaderZ;

            bubbleT -= dt;
            if (bubbleT <= 0f && wp.z - lz < 40f)
            {
                bubbleT = 0.35f;
                L5Fx.Puff(wp + new Vector3(Random.Range(-Radius, Radius) * 0.5f, 0.05f, Random.Range(-Radius, Radius) * 0.5f), 1, 0.15f, 0.5f, L5Art.SandDarkColor, 0.45f);
            }

            if (Mathf.Abs(wp.z - lz) <= Radius * 0.85f && Level3Bridge.SquadOverlap(wp.x - Radius * 0.85f, wp.x + Radius * 0.85f) > 0.15f)
            {
                sinkAcc += dt;
                if (sinkAcc >= 0.14f)
                {
                    sinkAcc = 0f;
                    Level5Desert.SinkSoldiers(1, new Vector3(wp.x, 0.05f, lz));
                    if (!warned) { warned = true; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("QUICKSAND!"); }
                }
            }
            else sinkAcc = Mathf.Max(0f, sinkAcc - dt);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SAND HAND — bursts out of the ground in a lane and grabs soldiers. Shoot it to crumble it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5SandHand : MonoBehaviour
    {
        private static readonly List<L5SandHand> s_all = new List<L5SandHand>();
        public static void ClearRegistry() => s_all.Clear();

        private const float HALF_W = 0.95f;
        private Transform arm;
        private readonly Transform[] knuckles = new Transform[5];
        private TextMeshPro label;
        private int hp, shownHp = -1;
        private float rise, grabT, wiggle, flash;
        private bool risen, grabbed, dead;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private static bool s_teased;

        public static L5SandHand Build(Transform parent, Vector3 localPos, int hp)
        {
            var go = new GameObject("L5_SandHand");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var h = go.AddComponent<L5SandHand>();
            h.hp = Mathf.Max(6, hp);

            var mound = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Mound", new Vector3(0f, -0.05f, 0f), new Vector3(1.9f, 0.3f, 1.7f), L5Art.Dune);
            L5Art.NoShadow(mound);

            h.arm = new GameObject("Arm").transform;
            h.arm.SetParent(go.transform, false);
            h.arm.localPosition = new Vector3(0f, -2.6f, 0f);
            Material m = L5Art.Titan;
            L5Art.Prim(PrimitiveType.Capsule, h.arm, "Forearm", new Vector3(0f, 0.55f, 0f), new Vector3(0.62f, 0.75f, 0.58f), m);
            L5Art.Prim(PrimitiveType.Sphere, h.arm, "Palm", new Vector3(0f, 1.45f, 0f), new Vector3(1.05f, 0.85f, 0.5f), m);
            float[] fx = { -0.36f, -0.12f, 0.12f, 0.36f };
            float[] fl = { 0.42f, 0.5f, 0.48f, 0.4f };
            for (int i = 0; i < 4; i++)
            {
                var k = new GameObject("Knuckle" + i).transform;
                k.SetParent(h.arm, false);
                k.localPosition = new Vector3(fx[i], 1.78f, 0f);
                k.localRotation = Quaternion.Euler(-12f, 0f, (i - 1.5f) * -7f);
                L5Art.Prim(PrimitiveType.Capsule, k, "F1", new Vector3(0f, fl[i] * 0.5f, 0f), new Vector3(0.2f, fl[i] * 0.5f, 0.2f), m);
                L5Art.Prim(PrimitiveType.Capsule, k, "F2", new Vector3(0f, fl[i] * 1.05f, 0.04f), new Vector3(0.17f, fl[i] * 0.32f, 0.17f), m, Quaternion.Euler(12f, 0f, 0f));
                h.knuckles[i] = k;
            }
            var thumb = new GameObject("Thumb").transform;
            thumb.SetParent(h.arm, false);
            thumb.localPosition = new Vector3(-0.5f, 1.35f, 0f);
            thumb.localRotation = Quaternion.Euler(0f, 0f, 45f);
            L5Art.Prim(PrimitiveType.Capsule, thumb, "T1", new Vector3(0f, 0.25f, 0f), new Vector3(0.22f, 0.3f, 0.22f), m);
            h.knuckles[4] = thumb;
            foreach (var r in h.arm.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.On; r.receiveShadows = false; }
            h.rends = h.arm.GetComponentsInChildren<Renderer>(true);
            h.mpb = new MaterialPropertyBlock();
            h.arm.gameObject.SetActive(false);

            h.label = Level2Arena.Label(go.transform, new Vector3(0f, 2.9f, 0f), new Vector2(1.6f, 0.6f), "", Color.white, new Color32(90, 50, 20, 255));
            h.label.gameObject.AddComponent<L3FaceCamera>();
            h.label.gameObject.SetActive(false);
            s_all.Add(h);
            return h;
        }

        public static void ResetTease() => s_teased = false;

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var h = s_all[i];
                if (h == null || h.dead || !h.risen || h.grabbed) continue;
                Vector3 c = h.transform.position;
                if (Mathf.Abs(c.x - p.x) > HALF_W * 0.8f) continue;
                if (c.z + 0.4f < p.z || c.z - 0.4f > p.z + step) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, 1.8f), c.z - 0.35f));
                h.hp -= Mathf.Max(1, damage);
                h.flash = 1f;
                if (h.hp <= 0) h.Crumble();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Crumble()
        {
            dead = true;
            Vector3 c = transform.position + Vector3.up * 1.2f;
            L5Fx.Puff(c, 12, 0.7f, 1.8f, L5Art.SandPuffColor, 1f);
            L5Fx.Grains(c, 24, 4.5f, new Color(0.88f, 0.7f, 0.45f, 1f));
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, c, true);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (dead || !Level2Arena.Running) return;
            float dt = Time.deltaTime;
            float lz = Level2Arena.LeaderZ;
            Vector3 wp = transform.position;

            if (!risen)
            {
                if (wp.z - lz > 15f) return;
                risen = true;
                arm.gameObject.SetActive(true);
                label.gameObject.SetActive(true);
                L5Fx.Puff(wp, 14, 0.9f, 2.4f, L5Art.SandPuffColor, 1.1f);
                L5Fx.Grains(wp + Vector3.up * 0.3f, 16, 5f, new Color(0.9f, 0.72f, 0.46f, 1f));
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.14f);
                if (!s_teased) { s_teased = true; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SAND HANDS!\n<size=55%>SHOOT OR DODGE</size>"); }
            }
            if (hp != shownHp) { shownHp = hp; label.text = hp.ToString(); }
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
                mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(1.7f, 1.5f, 1.2f), flash));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }

            if (!grabbed)
            {
                rise = Mathf.MoveTowards(rise, 1f, dt * 2.6f);
                float y = Mathf.Lerp(-2.6f, 0f, 1f - (1f - rise) * (1f - rise));
                wiggle += dt;
                arm.localPosition = new Vector3(0f, y, 0f);
                arm.localRotation = Quaternion.Euler(-8f + 4f * Mathf.Sin(wiggle * 3f), 0f, 6f * Mathf.Sin(wiggle * 2.1f));
                for (int i = 0; i < 4; i++)
                    knuckles[i].localRotation = Quaternion.Euler(-12f + 10f * Mathf.Sin(wiggle * 5f + i), 0f, (i - 1.5f) * -7f);
                if (Time.frameCount % 4 == 0) L5Fx.Trickle(arm.position + new Vector3(Random.Range(-0.4f, 0.4f), 1.6f, 0f), L5Art.SandPuffColor);

                float dz = wp.z - lz;
                if (dz <= 1.1f && dz >= -0.8f && Level3Bridge.SquadOverlap(wp.x - HALF_W, wp.x + HALF_W) > 0.1f)
                {
                    grabbed = true;
                    grabT = 0f;
                    Level3Bridge.HurtTeam(3, new Vector3(wp.x, 0f, lz), 0.25f);
                    ZombieRunnerUIManager.Instance?.ShowMultiplierPop("GRABBED!");
                    label.gameObject.SetActive(false);
                }
                else if (dz < -2f) { dead = true; Destroy(gameObject, 0.1f); }
                return;
            }

            // grab: fingers curl shut, the fist sinks back into the sand
            grabT += dt;
            float close = Mathf.Clamp01(grabT / 0.25f);
            for (int i = 0; i < 4; i++) knuckles[i].localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 95f, close), 0f, (i - 1.5f) * -7f);
            knuckles[4].localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(45f, -20f, close));
            if (grabT > 0.35f) arm.localPosition += Vector3.down * (3.2f * dt);
            if (grabT > 0.35f && Time.frameCount % 2 == 0) L5Fx.Puff(wp, 1, 0.5f, 1f, L5Art.SandPuffColor, 0.8f);
            if (grabT > 1.2f) { dead = true; Destroy(gameObject); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SAND WAVE — the titan's slam sends a rolling wall of sand down its lane (red strip = get out)
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5SandWave : MonoBehaviour
    {
        private static readonly List<L5SandWave> s_all = new List<L5SandWave>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private float halfW, speed, life;
        private bool hit;
        private int lost;
        private Transform crest;

        public static void Spawn(Vector3 at, float width, float speed, int soldiersLost)
        {
            var go = new GameObject("L5_SandWave");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var w = go.AddComponent<L5SandWave>();
            w.halfW = width * 0.5f;
            w.speed = speed;
            w.lost = soldiersLost;
            w.crest = new GameObject("Crest").transform;
            w.crest.SetParent(go.transform, false);
            L5Art.Prim(PrimitiveType.Sphere, w.crest, "Body", new Vector3(0f, 0.25f, 0f), new Vector3(width, 1.1f, 1.5f), L5Art.Dune);
            L5Art.Prim(PrimitiveType.Sphere, w.crest, "Lip", new Vector3(0f, 0.7f, -0.35f), new Vector3(width * 0.92f, 0.45f, 0.7f), L5Art.Titan);
            L5Art.NoShadow(w.crest.gameObject);
            w.crest.localScale = new Vector3(1f, 0.2f, 1f);
            s_all.Add(w);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            life += dt;
            transform.position += Vector3.back * (speed * dt);
            float grow = Mathf.Clamp01(life / 0.3f);
            crest.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, grow) * (1f + 0.08f * Mathf.Sin(life * 18f)), 1f);
            if (Time.frameCount % 2 == 0)
                L5Fx.Puff(transform.position + new Vector3(Random.Range(-halfW, halfW), 0.5f, 0.3f), 1, 0.3f, 1.2f, L5Art.SandPuffColor, 0.8f);

            float lz = Level2Arena.LeaderZ;
            float dz = transform.position.z - lz;
            if (!hit && dz <= 0.6f && dz >= -0.6f)
            {
                hit = true;
                float ov = Level3Bridge.SquadOverlap(transform.position.x - halfW, transform.position.x + halfW);
                if (ov > 0.12f)
                {
                    Level3Bridge.HurtTeam(Mathf.Max(2, Mathf.RoundToInt(lost * Mathf.Clamp01(ov * 1.4f))), new Vector3(transform.position.x, 0f, lz), 0.3f);
                    ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SAND WAVE!");
                    Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
                }
            }
            if (dz < -3f)
            {
                crest.localScale = new Vector3(1f, crest.localScale.y * (1f - dt * 6f), 1f);
                if (dz < -6f) Destroy(gameObject);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  WHIRL — marks where the titan will burst back out of the sand
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Whirl : MonoBehaviour
    {
        private Transform swirl;
        private Material mat;
        private float t;

        public static L5Whirl Spawn(Vector3 at)
        {
            var go = new GameObject("L5_Whirl");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var w = go.AddComponent<L5Whirl>();
            w.mat = L5Art.SpiralMat("M_L5_Whirl", new Color(1f, 0.85f, 0.6f, 1f));
            w.swirl = L5Art.SpiralQuad(go.transform, new Vector3(0f, 0.07f, 0f), 2.6f, w.mat);
            var warn = L5Art.Prim(PrimitiveType.Quad, go.transform, "Ring", new Vector3(0f, 0.05f, 0f), new Vector3(3.1f, 3.1f, 1f), L5Art.Glow, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(warn);
            return w;
        }

        private void OnDestroy() { if (mat != null) Destroy(mat); }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            if (swirl != null)
            {
                swirl.Rotate(0f, 0f, 420f * dt, Space.Self);
                float s = Mathf.Min(1f, t / 0.35f) * 2.6f;
                swirl.localScale = new Vector3(s, s, 1f);
            }
            if (Time.frameCount % 2 == 0)
            {
                float a = t * 9f;
                Vector3 p = transform.position + new Vector3(Mathf.Cos(a) * 1.1f, 0.2f, Mathf.Sin(a) * 1.1f);
                L5Fx.Puff(p, 1, 0.1f, 2.2f, L5Art.SandPuffColor, 0.7f);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  DUNE TITAN — the Level 3 brute rig re-made as a sand colossus (sand skin with hot cracks, glowing eyes,
    //  sand trickling off it). Clones = smaller, eyeless copies.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Titan : MonoBehaviour
    {
        private enum St { Rising, Walk, Slam, Sink, Hidden, Emerge, Heal, Dead }

        private static readonly List<L5Titan> s_all = new List<L5Titan>();
        private static L5Titan s_boss;

        public static bool BossAlive => s_boss != null && !s_boss.dead;
        /// <summary>The living boss (rewarded-ad helicopter strike aims its missiles here), or null.</summary>
        public static Transform AliveBossTransform => BossAlive ? s_boss.transform : null;
        public static L5Titan Boss => s_boss;
        public static int CloneCount { get { int n = 0; for (int i = 0; i < s_all.Count; i++) if (s_all[i] != null && s_all[i].isClone && !s_all[i].dead) n++; return n; } }

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
            s_boss = null;
        }

        private const float WALK_STRIDE_PER_HIPS = 171f / 77f;
        private const float PUNCH_PERIOD = 1.7f, PUNCH_HIT_FRAC = 0.45f;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");
        private static readonly int ID_GLOSS = Shader.PropertyToID("_Glossiness");
        private static GameObject s_model;
        private static AnimationClip s_walk, s_punch, s_death;
        private static Material s_barBack, s_barFill;
        private static bool s_loaded;

        private St st = St.Rising;
        private bool isClone, dead, clonesOut, rigged;
        private int hp, maxHp, shownHp = -1, punchLost, punchesAtTeam;
        private float speed, height, halfW, stT, flash, tpCd, slamCd, healTick, walkT, punchW, moveSpeed, strideM, nextPunch, popT, trickleT;
        private Vector3 tpTarget;
        private L5Quicksand healPit;
        private L5Whirl whirl;
        private Transform visual, hud, barFill, slamWarn;
        private Renderer barFillR;
        private TextMeshPro hpText, tagText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;
        private PlayableGraph graph;
        private AnimationMixerPlayable mixer;
        private AnimationClipPlayable walkPlay, punchPlay, deathPlay;
        private Transform head;

        public bool IsDead => dead;
        public bool IsHealing => st == St.Heal;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 0f;
        public Vector3 ChestPoint => transform.position + Vector3.up * height * 0.62f;

        public static L5Titan Spawn(Transform parent, Vector3 worldPos, int hp, float walkSpeed, float heightM, bool clone)
        {
            Load();
            var go = new GameObject(clone ? "L5_SandClone" : "L5_DuneTitan");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var t = go.AddComponent<L5Titan>();
            t.isClone = clone;
            t.Init(hp, walkSpeed, heightM);
            s_all.Add(t);
            if (!clone) s_boss = t;
            return t;
        }

        private static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_model = Resources.Load<GameObject>("Level3/Brute/Walk");
            s_walk = Clip("Level3/Brute/Walk");
            s_punch = Clip("Level3/Brute/Punch");
            s_death = Clip("Level3/Brute/Death");
            s_barBack = Level2Arena.Unlit("M_L5_BarBack", new Color(0.12f, 0.07f, 0.03f, 0.85f));
            s_barFill = Level2Arena.Unlit("M_L5_BarFill", new Color(1f, 0.62f, 0.12f, 1f));
        }

        private static AnimationClip Clip(string path)
        {
            foreach (var c in Resources.LoadAll<AnimationClip>(path))
                if (c != null && !c.name.StartsWith("__preview__")) return c;
            return null;
        }

        private void Init(int hitPoints, float walkSpeed, float heightM)
        {
            maxHp = hp = Mathf.Max(1, hitPoints);
            speed = walkSpeed;
            height = heightM;
            halfW = Mathf.Max(0.55f, heightM * 0.34f);
            punchLost = isClone ? 3 : 6;
            tpCd = 6.5f;
            slamCd = 3.5f;
            mpb = new MaterialPropertyBlock();

            visual = new GameObject("Body").transform;
            visual.SetParent(transform, false);
            rigged = s_model != null && s_walk != null;
            GameObject m;
            if (rigged) m = Instantiate(s_model);
            else
            {
                m = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(m.GetComponent<Collider>());
            }
            foreach (var c in m.GetComponentsInChildren<Collider>(true)) Destroy(c);
            foreach (var r in m.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = L5Art.Titan;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = false;
            }
            m.transform.SetParent(visual, false);
            m.transform.localPosition = Vector3.zero;
            m.transform.localRotation = Quaternion.identity;
            if (rigged)
            {
                Bounds wb = MeasureWalk(m, out float standH);
                if (standH > 1e-4f)
                {
                    m.transform.localScale *= height / standH;
                    wb = MeasureWalk(m, out standH);
                    Vector3 off = visual.InverseTransformPoint(new Vector3(wb.center.x, wb.min.y, wb.center.z));
                    m.transform.localPosition -= off;
                }
                s_walk.SampleAnimation(m, 0f);
                Transform hips = null;
                foreach (var tr in m.GetComponentsInChildren<Transform>(true))
                {
                    if (hips == null && tr.name.EndsWith("Hips")) hips = tr;
                    if (head == null && tr.name.EndsWith("Head")) head = tr;
                }
                float hipsY = hips != null ? hips.position.y - transform.position.y : height * 0.45f;
                strideM = WALK_STRIDE_PER_HIPS * Mathf.Max(0.1f, hipsY);
                foreach (var smr in m.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    Bounds eb = smr.localBounds;
                    eb.Expand(eb.size.magnitude * 0.6f);
                    smr.localBounds = eb;
                    smr.quality = SkinQuality.Bone2;
                }
                BuildRig(m);
            }
            else
            {
                m.transform.localScale = new Vector3(height * 0.45f, height * 0.5f, height * 0.45f);
                m.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            }
            rends = m.GetComponentsInChildren<Renderer>(true);
            if (!isClone) AddEyes();

            hud = new GameObject("Hud").transform;
            hud.SetParent(transform, false);
            hud.localPosition = new Vector3(0f, height + 0.55f, 0f);
            float barW = isClone ? 1.3f : 2.4f;
            hpText = Level2Arena.Label(hud, new Vector3(0f, 0.45f, 0f), new Vector2(isClone ? 1.8f : 2.8f, isClone ? 0.6f : 0.85f), maxHp.ToString(), Color.white, new Color32(120, 55, 0, 255));
            L5Art.NoShadow(Level2Arena.Box(hud, "BarBack", new Vector3(0f, 0f, 0.01f), new Vector3(barW + 0.08f, 0.2f, 0.02f), s_barBack));
            var fill = Level2Arena.Box(hud, "BarFill", Vector3.zero, new Vector3(barW, 0.14f, 0.02f), s_barFill);
            L5Art.NoShadow(fill);
            barFill = fill.transform;
            barFillR = fill.GetComponent<Renderer>();
            if (!isClone)
            {
                tagText = Level2Arena.Label(hud, new Vector3(0f, 1.0f, 0f), new Vector2(2.8f, 0.45f), "DUNE TITAN", new Color(1f, 0.8f, 0.35f), new Color32(60, 25, 0, 255));
            }
            hud.gameObject.SetActive(false);

            // rises out of the sand
            visual.localPosition = new Vector3(0f, -height * 1.05f, 0f);
            st = St.Rising;
            stT = 0f;
        }

        private void AddEyes()
        {
            if (head == null) return;
            // eyes sit in front of the head bone (the model faces +Z in the visual's space)
            Vector3 fwd = visual.forward;
            float s = height / 3.4f;
            for (int i = -1; i <= 1; i += 2)
            {
                Vector3 wp = head.position + fwd * (0.2f * s) + visual.right * (i * 0.11f * s) + Vector3.up * (0.05f * s);
                var eye = L5Art.Prim(PrimitiveType.Sphere, null, "Eye", Vector3.zero, Vector3.one, L5Art.EyeCore);
                eye.transform.SetParent(head, true);
                eye.transform.position = wp;
                eye.transform.localScale = Vector3.one;
                Vector3 ls = head.lossyScale;
                eye.transform.localScale = new Vector3(0.1f * s / Mathf.Max(1e-4f, ls.x), 0.07f * s / Mathf.Max(1e-4f, ls.y), 0.08f * s / Mathf.Max(1e-4f, ls.z));
                L5Art.NoShadow(eye);
                var glow = L5Art.Prim(PrimitiveType.Quad, null, "EyeGlow", Vector3.zero, Vector3.one, L5Art.Glow);
                glow.transform.SetParent(head, true);
                glow.transform.position = wp + fwd * 0.02f;
                glow.transform.localScale = new Vector3(0.45f * s / Mathf.Max(1e-4f, ls.x), 0.45f * s / Mathf.Max(1e-4f, ls.y), 1f / Mathf.Max(1e-4f, ls.z));
                glow.AddComponent<L3FaceCamera>();
                L5Art.NoShadow(glow);
            }
        }

        private void BuildRig(GameObject m)
        {
            var anim = m.GetComponentInChildren<Animator>(true);
            if (anim == null) anim = m.AddComponent<Animator>();
            anim.applyRootMotion = false;
            anim.runtimeAnimatorController = null;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            graph = PlayableGraph.Create("L5Titan");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            walkPlay = AnimationClipPlayable.Create(graph, s_walk);
            punchPlay = AnimationClipPlayable.Create(graph, s_punch != null ? s_punch : s_walk);
            deathPlay = AnimationClipPlayable.Create(graph, s_death != null ? s_death : s_walk);
            walkPlay.SetApplyFootIK(false); punchPlay.SetApplyFootIK(false); deathPlay.SetApplyFootIK(false);
            graph.Connect(walkPlay, 0, mixer, 0);
            graph.Connect(punchPlay, 0, mixer, 1);
            graph.Connect(deathPlay, 0, mixer, 2);
            mixer.SetInputWeight(0, 1f); mixer.SetInputWeight(1, 0f); mixer.SetInputWeight(2, 0f);
            AnimationPlayableOutput.Create(graph, "Anim", anim).SetSourcePlayable(mixer);
            graph.Play();
        }

        private static Bounds MeasureWalk(GameObject m, out float standH)
        {
            standH = 0f;
            var smrs = m.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var baked = new Mesh();
            bool any = false;
            Bounds all = default;
            float len = Mathf.Max(0.05f, s_walk.length);
            for (int k = 0; k < 6; k++)
            {
                s_walk.SampleAnimation(m, len * k / 6f);
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var smr in smrs)
                {
                    smr.BakeMesh(baked, true);
                    Matrix4x4 w = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                    var vs = baked.vertices;
                    for (int i = 0; i < vs.Length; i += 3)
                    {
                        Vector3 p = w.MultiplyPoint3x4(vs[i]);
                        if (!any) { all = new Bounds(p, Vector3.zero); any = true; } else all.Encapsulate(p);
                        if (p.y < lo) lo = p.y;
                        if (p.y > hi) hi = p.y;
                    }
                }
                if (k == 0 && hi > lo) standH = hi - lo;
            }
            Destroy(baked);
            return all;
        }

        private void OnDestroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (whirl != null) Destroy(whirl.gameObject);
            if (slamWarn != null) Destroy(slamWarn.gameObject);
            s_all.Remove(this);
            if (s_boss == this) s_boss = null;
        }

        // ───────────── damage ─────────────

        private bool Hittable => !dead && (st == St.Walk || st == St.Slam || st == St.Heal || (st == St.Rising && stT > 0.8f) || (st == St.Emerge && stT > 0.3f));

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || !b.Hittable) continue;
                Vector3 c = b.transform.position;
                if (Mathf.Abs(c.x - p.x) > b.halfW) continue;
                if (c.z + 0.7f < p.z || c.z - 0.7f > p.z + step) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.6f, b.height * 0.8f), c.z - 0.6f));
                b.TakeDamage(Mathf.Max(1, damage));
                return true;
            }
            return false;
        }

        public static void BlastNear(Vector3 at, float r)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || !b.Hittable) continue;
                Vector3 d = b.transform.position - at; d.y = 0f;
                if (d.magnitude <= r + 1f) b.TakeDamage(Mathf.Max(5, Mathf.CeilToInt(b.maxHp * 0.1f)));
            }
        }

        private void TakeDamage(int d)
        {
            if (dead || d <= 0) return;
            hp -= d;
            flash = 1f;
            if (Time.frameCount % 3 == 0) L5Fx.Grains(ChestPoint + new Vector3(Random.Range(-0.4f, 0.4f), 0f, -0.5f), 2, 2.5f, L5Art.SandPuffColor);
            if (!isClone && !clonesOut && hp <= maxHp / 2 && hp > 0) { clonesOut = true; SpawnClones(); }
            if (hp <= 0) Die();
        }

        private void SpawnClones()
        {
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SAND CLONES!\n<size=55%>THE REAL ONE HAS GLOWING EYES</size>");
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
            int chp = Mathf.Clamp(maxHp / 12, 30, 900);
            float z = Mathf.Max(Level2Arena.LeaderZ + 9f, transform.position.z + 1.5f);
            for (int s = -1; s <= 1; s += 2)
            {
                float x = Mathf.Clamp(transform.position.x + s * 1.9f, -2.3f, 2.3f);
                if (Mathf.Abs(x - transform.position.x) < 1f) x = -s * 1.9f;
                Spawn(transform.parent, new Vector3(x, 0f, z), chp, speed * 1.35f, height * 0.62f, true);
            }
        }

        private void Die()
        {
            hp = 0;
            dead = true;
            st = St.Dead;
            stT = 0f;
            HideSlamWarn();
            if (whirl != null) { Destroy(whirl.gameObject); whirl = null; }
            if (healPit != null) healPit.SetGlow(0f);
            hud.gameObject.SetActive(false);
            if (visual.localPosition.y < -0.05f) visual.localPosition = Vector3.zero;
            Vector3 c = ChestPoint;
            L5Fx.Puff(c, isClone ? 10 : 24, isClone ? 0.8f : 1.4f, 2f, L5Art.SandPuffColor, isClone ? 1f : 1.6f);
            L5Fx.Grains(c, isClone ? 16 : 40, 6f, new Color(0.9f, 0.72f, 0.46f, 1f), 0.14f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, false);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(isClone ? 0.2f : 0.55f);
            HordeCrowd.Instance?.KillInRadius(transform.position, isClone ? 1.5f : 3f);
            if (!isClone)
            {
                // the clones are made of the same sand: they collapse with it
                for (int i = s_all.Count - 1; i >= 0; i--)
                    if (s_all[i] != null && s_all[i] != this && !s_all[i].dead) s_all[i].Die();
            }
        }

        // ───────────── update ─────────────

        private void Update()
        {
            float dt = Time.deltaTime;
            if (!Level2Arena.Running && st != St.Dead) { Animate(0f, false, false); return; }
            stT += dt;

            if (flash > 0f || popT > 0f) Tint(dt);

            if (st == St.Dead) { UpdateDeath(dt); return; }

            if (hp != shownHp && hpText != null)
            {
                shownHp = hp;
                hpText.text = hp.ToString();
                float k = Mathf.Clamp01(hp / (float)maxHp);
                float barW = isClone ? 1.3f : 2.4f;
                barFill.localScale = new Vector3(barW * k, 0.14f, 0.02f);
                barFill.localPosition = new Vector3(-barW * (1f - k) * 0.5f, 0f, -0.01f);
                popT = 1f;
            }
            if (tagText != null) tagText.text = st == St.Heal ? "HEALING!" : "DUNE TITAN";
            Level2Arena.FaceCamera(hud);
            popT = Mathf.MoveTowards(popT, 0f, dt * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.15f * popT);

            // sand trickles off the body all the time
            trickleT -= dt;
            if (trickleT <= 0f && visual.localPosition.y > -0.2f)
            {
                trickleT = isClone ? 0.12f : 0.06f;
                L5Fx.Trickle(transform.position + new Vector3(Random.Range(-halfW, halfW), height * Random.Range(0.45f, 0.9f), Random.Range(-0.3f, 0.3f)),
                             L5Art.SandPuffColor);
            }

            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 lp = leader.transform.position;

            switch (st)
            {
                case St.Rising: UpdateRising(dt); break;
                case St.Walk: UpdateWalk(dt, lp); break;
                case St.Slam: UpdateSlam(dt, lp); break;
                case St.Sink: UpdateSink(dt); break;
                case St.Hidden: UpdateHidden(dt); break;
                case St.Emerge: UpdateEmerge(dt); break;
                case St.Heal: UpdateHeal(dt, lp); break;
            }
        }

        private void UpdateRising(float dt)
        {
            float dur = isClone ? 0.9f : 1.8f;
            float k = Mathf.Clamp01(stT / dur);
            visual.localPosition = new Vector3(0f, Mathf.Lerp(-height * 1.05f, 0f, 1f - (1f - k) * (1f - k)), 0f);
            if (Time.frameCount % 2 == 0)
                L5Fx.Puff(transform.position + new Vector3(Random.Range(-1.2f, 1.2f), 0f, Random.Range(-1f, 1f)) * (isClone ? 0.6f : 1f), 2, 0.6f, 2.4f, L5Art.SandPuffColor, isClone ? 0.8f : 1.3f);
            if (!isClone && Time.frameCount % 10 == 0) Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.1f);
            Animate(0f, false, false);
            if (k >= 1f) { st = St.Walk; stT = 0f; hud.gameObject.SetActive(true); }
        }

        private void UpdateWalk(float dt, Vector3 lp)
        {
            Vector3 pos = transform.position;
            float reach = isClone ? 1.6f : 2.2f;
            Vector3 spot = new Vector3(Mathf.Clamp(lp.x, -2.3f, 2.3f), 0f, lp.z + reach);
            if (!isClone && pos.z - lp.z > 6f) spot.x = Mathf.Lerp(pos.x, spot.x, 0.35f);   // far away it walks mostly straight
            Vector3 to = spot - new Vector3(pos.x, 0f, pos.z);
            bool atTeam = to.magnitude <= 0.4f;
            float sp = speed;
            if (pos.z - lp.z > 14f) sp *= 1.4f;
            if (!atTeam) transform.position += Vector3.ClampMagnitude(to, sp * dt);
            Vector3 look = lp - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 160f * dt);
            Vector3 dp = transform.position - pos;
            moveSpeed = Mathf.Lerp(moveSpeed, dt > 0f ? dp.magnitude / dt : 0f, Mathf.Clamp01(dt * 10f));

            if (atTeam)
            {
                if (nextPunch == 0f) nextPunch = Time.time + 0.6f;
                else if (Time.time >= nextPunch)
                {
                    nextPunch = Time.time + PUNCH_PERIOD;
                    Level3Bridge.HurtTeam(punchLost, new Vector3(lp.x, 0f, lp.z + 0.6f), 0.3f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(lp);
                    Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.25f);
                    L5Fx.Puff(new Vector3(lp.x, 0.1f, lp.z + 0.8f), 6, 0.6f, 1.2f, L5Art.SandPuffColor, 0.9f);
                    punchesAtTeam++;
                    if (!isClone && punchesAtTeam >= 2) { punchesAtTeam = 0; StartTeleport(lp, false); return; }
                }
            }
            else nextPunch = 0f;
            Animate(dt, atTeam, false);

            if (isClone) return;
            float dz = transform.position.z - lp.z;
            tpCd -= dt;
            slamCd -= dt;
            if (tpCd <= 0f && dz > 6f)
            {
                bool heal = HpRatio < 0.85f && Random.value < 0.45f;
                StartTeleport(lp, heal);
                return;
            }
            if (slamCd <= 0f && dz > 4.5f && dz < 19f) StartSlam(lp);
        }

        // ── sand wave slam ──
        private void StartSlam(Vector3 lp)
        {
            st = St.Slam;
            stT = 0f;
            var go = L5Art.Prim(PrimitiveType.Quad, null, "L5_SlamWarn", Vector3.zero, Vector3.one, L5Art.SlamWarn, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(go);
            slamWarn = go.transform;
            float len = Mathf.Max(1f, transform.position.z - lp.z + 2f);
            slamWarn.position = new Vector3(transform.position.x, 0.05f, transform.position.z - len * 0.5f);
            slamWarn.localScale = new Vector3(2.4f, len, 1f);
        }

        private void HideSlamWarn()
        {
            if (slamWarn != null) { Destroy(slamWarn.gameObject); slamWarn = null; }
        }

        private void UpdateSlam(float dt, Vector3 lp)
        {
            const float WINDUP = 0.85f;
            float len = s_punch != null ? s_punch.length : 1f;
            float hitAt = len * PUNCH_HIT_FRAC;
            // drive the punch clip so its impact frame lands at the end of the wind-up
            float pt = Mathf.Max(0f, hitAt - WINDUP + stT);
            punchW = Mathf.MoveTowards(punchW, 1f, dt / 0.15f);
            AnimateManual(pt);
            if (slamWarn != null)
            {
                float a = 0.25f + 0.25f * Mathf.Abs(Mathf.Sin(stT * 14f));
                slamWarn.localScale = new Vector3(2.4f, slamWarn.localScale.y, 1f);
                L5Art.SlamWarn.color = new Color(1f, 0.16f, 0.08f, a + 0.1f);
            }
            if (stT >= WINDUP && slamWarn != null)
            {
                HideSlamWarn();
                Vector3 at = transform.position + transform.forward * 1.2f;
                L5SandWave.Spawn(at, 2.4f, 8f, 5);
                L5Fx.Puff(at, 14, 1.2f, 1.6f, L5Art.SandPuffColor, 1.2f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.3f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            }
            if (stT >= WINDUP + 0.45f)
            {
                st = St.Walk;
                stT = 0f;
                slamCd = Random.Range(4.2f, 5.4f);
            }
        }

        // ── sand teleport ──
        private void StartTeleport(Vector3 lp, bool toPit)
        {
            tpCd = Random.Range(7f, 9f);
            healPit = null;
            float x;
            float z = lp.z + Random.Range(11f, 16f);
            if (toPit)
            {
                healPit = L5Quicksand.Pick(lp.z + 6f, lp.z + 30f, transform.position.x);
                if (healPit != null) { x = healPit.transform.position.x; z = healPit.transform.position.z; }
                else x = 0f;
            }
            else
            {
                float[] lanes = { -1.9f, 0f, 1.9f };
                x = lanes[Random.Range(0, 3)];
                if (Mathf.Abs(x - transform.position.x) < 0.8f) x = transform.position.x > 0f ? -1.9f : 1.9f;
            }
            tpTarget = new Vector3(x, 0f, z);
            st = St.Sink;
            stT = 0f;
            hud.gameObject.SetActive(false);
            whirl = L5Whirl.Spawn(tpTarget);
            L5Fx.Puff(transform.position, 12, 1.1f, 2f, L5Art.SandPuffColor, 1.3f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayBossSpawn();
        }

        private void UpdateSink(float dt)
        {
            float k = Mathf.Clamp01(stT / 0.55f);
            visual.localPosition = new Vector3(0f, -height * 1.05f * k * k, 0f);
            if (Time.frameCount % 2 == 0) L5Fx.Puff(transform.position + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-0.8f, 0.8f)), 2, 0.5f, 2f, L5Art.SandPuffColor, 1.1f);
            Animate(0f, false, false);
            if (k >= 1f) { st = St.Hidden; stT = 0f; }
        }

        private void UpdateHidden(float dt)
        {
            if (stT < 0.75f) return;
            transform.position = tpTarget;
            var lp = PlayerRunnerController.Instance != null ? PlayerRunnerController.Instance.transform.position : transform.position + Vector3.back;
            Vector3 look = lp - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(look);
            st = St.Emerge;
            stT = 0f;
            L5Fx.Puff(transform.position, 16, 1.2f, 2.6f, L5Art.SandPuffColor, 1.3f);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.2f);
        }

        private void UpdateEmerge(float dt)
        {
            float k = Mathf.Clamp01(stT / 0.6f);
            visual.localPosition = new Vector3(0f, Mathf.Lerp(-height * 1.05f, 0f, 1f - (1f - k) * (1f - k)), 0f);
            Animate(0f, false, false);
            if (k < 1f) return;
            if (whirl != null) { Destroy(whirl.gameObject); whirl = null; }
            hud.gameObject.SetActive(true);
            stT = 0f;
            slamCd = Mathf.Max(slamCd, 1.2f);
            if (healPit != null) { st = St.Heal; healTick = 0f; ZombieRunnerUIManager.Instance?.ShowMultiplierPop("TITAN IS HEALING!\n<size=55%>SHOOT IT!</size>"); }
            else st = St.Walk;
        }

        private void UpdateHeal(float dt, Vector3 lp)
        {
            Animate(0f, false, false);
            if (healPit != null) healPit.SetGlow(1f);
            healTick -= dt;
            if (healTick <= 0f)
            {
                healTick = 0.4f;
                int add = Mathf.Max(5, Mathf.RoundToInt(maxHp * 0.018f));
                hp = Mathf.Min(maxHp, hp + add);
                L5Fx.Puff(transform.position + new Vector3(Random.Range(-0.8f, 0.8f), 0.1f, Random.Range(-0.6f, 0.6f)), 3, 0.3f, 3f, new Color(1f, 0.8f, 0.4f, 0.8f), 0.6f);
            }
            if (stT >= 2.6f)
            {
                if (healPit != null) healPit.SetGlow(0f);
                healPit = null;
                st = St.Walk;
                stT = 0f;
            }
        }

        // ── death: the death fall, then it crumbles into a sand pile ──
        private Transform pile;
        private void UpdateDeath(float dt)
        {
            if (rigged && graph.IsValid() && s_death != null)
            {
                float k = Mathf.Clamp01(stT / 0.25f);
                mixer.SetInputWeight(0, (1f - k) * (1f - punchW));
                mixer.SetInputWeight(1, (1f - k) * punchW);
                mixer.SetInputWeight(2, k);
                deathPlay.SetTime(Mathf.Min(stT, s_death.length * 0.6f));
                graph.Evaluate(0f);
            }
            float crumble = Mathf.Clamp01((stT - 0.6f) / 1.4f);
            if (crumble > 0f)
            {
                visual.localPosition = new Vector3(0f, -height * 0.9f * crumble * crumble, 0f);
                float spread = 1f + 0.35f * crumble;
                visual.localScale = new Vector3(spread, 1f, spread);
                if (Time.frameCount % 2 == 0)
                    L5Fx.Puff(transform.position + new Vector3(Random.Range(-halfW, halfW), height * (1f - crumble) * Random.Range(0.2f, 0.8f), Random.Range(-0.5f, 0.5f)), 2, 0.4f, 0.8f, L5Art.SandPuffColor, isClone ? 0.8f : 1.2f);
                if (pile == null)
                {
                    pile = L5Art.Prim(PrimitiveType.Sphere, transform.parent, "L5_SandPile", Vector3.zero, Vector3.one * 0.01f, L5Art.Dune).transform;
                    pile.position = new Vector3(transform.position.x, 0f, transform.position.z);
                    L5Art.NoShadow(pile.gameObject);
                }
                float ps = (isClone ? 1.6f : 3.4f) * Mathf.SmoothStep(0f, 1f, crumble);
                pile.localScale = new Vector3(ps, ps * 0.32f, ps * 0.9f);
            }
            if (stT > 2.3f) Destroy(gameObject);
        }

        // ── animation / tint ──
        private void Animate(float dt, bool atTeam, bool slam)
        {
            if (!rigged || !graph.IsValid()) return;
            float walkLen = Mathf.Max(0.05f, s_walk.length);
            if (!atTeam && strideM > 0.01f) walkT += dt * Mathf.Min(2f, moveSpeed * walkLen / strideM);
            walkPlay.SetTime(walkT % walkLen);
            float target = 0f, pt = (float)punchPlay.GetTime();
            if (atTeam && s_punch != null && nextPunch > 0f)
            {
                float len = Mathf.Max(0.05f, s_punch.length);
                float hit = len * PUNCH_HIT_FRAC;
                float since = PUNCH_PERIOD - (nextPunch - Time.time);
                float windupAt = PUNCH_PERIOD - hit;
                if (since >= windupAt) { pt = since - windupAt; target = 1f; }
                else if (since < len - hit && punchW > 0.01f) { pt = hit + since; target = 1f; }
            }
            punchPlay.SetTime(pt);
            punchW = Mathf.MoveTowards(punchW, target, (dt > 0f ? dt : Time.deltaTime) / 0.2f);
            mixer.SetInputWeight(0, 1f - punchW);
            mixer.SetInputWeight(1, punchW);
            mixer.SetInputWeight(2, 0f);
            graph.Evaluate(0f);
        }

        private void AnimateManual(float punchTime)
        {
            if (!rigged || !graph.IsValid()) return;
            punchPlay.SetTime(punchTime);
            mixer.SetInputWeight(0, 1f - punchW);
            mixer.SetInputWeight(1, punchW);
            mixer.SetInputWeight(2, 0f);
            graph.Evaluate(0f);
        }

        private void Tint(float dt)
        {
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            Color baseC = isClone ? new Color(1.05f, 0.98f, 0.9f) : Color.white;
            Color c = Color.Lerp(baseC, new Color(1.8f, 1.6f, 1.3f), flash * 0.7f);
            mpb.SetColor(ID_COLOR, c);
            mpb.SetFloat(ID_GLOSS, 0.1f);
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  OASIS RUINS — the hold arena's set dressing: broken pillars, a great ruined arch the horde walks out
    //  of, and an oasis pool on the left dune.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L5Ruins
    {
        public static Transform Build(Transform course, float localZ, float archAhead)
        {
            var root = new GameObject("L5_Ruins").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ);

            Pillar(root, new Vector3(-4.2f, 0f, 3f), 3.6f, true, 0);
            Pillar(root, new Vector3(4.3f, 0f, 6.5f), 4.6f, false, 1);
            Pillar(root, new Vector3(-4.4f, 0f, 15f), 5.2f, false, 2);
            Pillar(root, new Vector3(4.2f, 0f, 19f), 2.4f, true, 3);

            // the great arch: two tall pillars + a broken lintel, horde walks out from under it
            Pillar(root, new Vector3(-3.7f, 0f, archAhead), 7.2f, false, 4);
            Pillar(root, new Vector3(3.7f, 0f, archAhead), 7.2f, false, 5);
            var l1 = L5Art.Prim(PrimitiveType.Cube, root, "LintelL", new Vector3(-1.9f, 7.6f, archAhead), new Vector3(4.6f, 1.1f, 1.4f), L5Art.Sandstone, Quaternion.Euler(0f, 0f, -3f));
            var l2 = L5Art.Prim(PrimitiveType.Cube, root, "LintelR", new Vector3(2.5f, 7.75f, archAhead), new Vector3(3.2f, 1.1f, 1.4f), L5Art.Sandstone, Quaternion.Euler(0f, 0f, 4f));
            L5Art.Prim(PrimitiveType.Cube, root, "Cap", new Vector3(0f, 8.45f, archAhead), new Vector3(8.8f, 0.35f, 1.6f), L5Art.SandstoneDark);
            L5Art.Prim(PrimitiveType.Cube, root, "Rubble1", new Vector3(-0.6f, 0.3f, archAhead + 1.8f), new Vector3(1.2f, 0.6f, 0.9f), L5Art.Sandstone, Quaternion.Euler(8f, 30f, 12f));
            L5Art.Prim(PrimitiveType.Cube, root, "Rubble2", new Vector3(3.0f, 0.25f, archAhead - 1.5f), new Vector3(0.9f, 0.5f, 0.8f), L5Art.SandstoneDark, Quaternion.Euler(-6f, 50f, 9f));
            foreach (var r in l1.GetComponentsInChildren<Renderer>()) r.receiveShadows = false;
            foreach (var r in l2.GetComponentsInChildren<Renderer>()) r.receiveShadows = false;

            // oasis pool on the left dune + palms of cactus
            var pool = L5Art.Prim(PrimitiveType.Cylinder, root, "OasisRim", new Vector3(-8.2f, 0.25f, 9f), new Vector3(6.4f, 0.12f, 4.6f), L5Art.SandstoneDark);
            var water = L5Art.Prim(PrimitiveType.Cylinder, root, "OasisWater", new Vector3(-8.2f, 0.3f, 9f), new Vector3(5.6f, 0.1f, 3.9f), L5Art.Pool);
            L5Art.NoShadow(pool); L5Art.NoShadow(water);
            L5Art.Cactus(root, new Vector3(-6.0f, 0.4f, 12.5f), 1.15f, 20f);
            L5Art.Cactus(root, new Vector3(-10.6f, 0.9f, 7.0f), 0.95f, 160f);
            return root;
        }

        private static void Pillar(Transform root, Vector3 pos, float height, bool broken, int seed)
        {
            var p = new GameObject("Pillar").transform;
            p.SetParent(root, false);
            p.localPosition = pos;
            L5Art.Prim(PrimitiveType.Cube, p, "Plinth", new Vector3(0f, 0.25f, 0f), new Vector3(1.5f, 0.5f, 1.5f), L5Art.SandstoneDark);
            int drums = Mathf.Max(1, Mathf.RoundToInt(height / 1.2f));
            float dh = height / drums;
            for (int i = 0; i < drums; i++)
            {
                float tilt = broken && i == drums - 1 ? 14f : (i % 2 == 0 ? 2f : -2f);
                L5Art.Prim(PrimitiveType.Cylinder, p, "Drum" + i, new Vector3(i == drums - 1 && broken ? 0.12f : 0f, 0.5f + dh * (i + 0.5f), 0f),
                           new Vector3(1.05f - 0.03f * i, dh * 0.5f - 0.02f, 1.05f - 0.03f * i), (i + seed) % 3 == 0 ? L5Art.SandstoneDark : L5Art.Sandstone,
                           Quaternion.Euler(tilt, (seed * 37 + i * 23) % 360, 0f));
            }
            if (!broken)
                L5Art.Prim(PrimitiveType.Cube, p, "Capital", new Vector3(0f, 0.5f + height + 0.2f, 0f), new Vector3(1.45f, 0.4f, 1.45f), L5Art.Sandstone);
            else
                L5Art.Prim(PrimitiveType.Cube, p, "Fallen", new Vector3(1.2f, 0.35f, -0.6f), new Vector3(0.9f, 0.7f, 1.6f), L5Art.Sandstone, Quaternion.Euler(0f, 35f, 80f));
            foreach (var r in p.GetComponentsInChildren<Renderer>()) r.receiveShadows = false;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ANCIENT URN — a clay urn with a gold band. Shoot it open: soldiers join the squad (+N).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Urn : MonoBehaviour
    {
        private static readonly List<L5Urn> s_all = new List<L5Urn>();
        public static void ClearRegistry() => s_all.Clear();

        private int hp, reward, shownHp = -1;
        private float flash, t, yaw;
        private bool done;
        private Transform body;
        private TextMeshPro hpText;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;

        public static L5Urn Spawn(Transform parent, Vector3 localPos, int hp, int reward)
        {
            var go = new GameObject("L5_Urn");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var u = go.AddComponent<L5Urn>();
            u.hp = Mathf.Max(3, hp);
            u.reward = Mathf.Max(1, reward);
            u.mpb = new MaterialPropertyBlock();
            u.yaw = Random.Range(0f, 360f);
            u.body = new GameObject("Body").transform;
            u.body.SetParent(go.transform, false);
            u.body.localRotation = Quaternion.Euler(0f, u.yaw, 0f);
            L5Art.Prim(PrimitiveType.Cylinder, u.body, "Foot", new Vector3(0f, 0.07f, 0f), new Vector3(0.5f, 0.07f, 0.5f), L5Art.Clay);
            L5Art.Prim(PrimitiveType.Sphere, u.body, "Belly", new Vector3(0f, 0.62f, 0f), new Vector3(0.95f, 1.05f, 0.95f), L5Art.Clay);
            L5Art.Prim(PrimitiveType.Cylinder, u.body, "Band", new Vector3(0f, 0.74f, 0f), new Vector3(0.97f, 0.06f, 0.97f), L5Art.Gold);
            L5Art.Prim(PrimitiveType.Cylinder, u.body, "Neck", new Vector3(0f, 1.2f, 0f), new Vector3(0.42f, 0.16f, 0.42f), L5Art.Clay);
            L5Art.Prim(PrimitiveType.Cylinder, u.body, "Lip", new Vector3(0f, 1.36f, 0f), new Vector3(0.58f, 0.05f, 0.58f), L5Art.Gold);
            L5Art.Prim(PrimitiveType.Capsule, u.body, "HandleL", new Vector3(-0.36f, 1.05f, 0f), new Vector3(0.1f, 0.2f, 0.1f), L5Art.Clay, Quaternion.Euler(0f, 0f, 30f));
            L5Art.Prim(PrimitiveType.Capsule, u.body, "HandleR", new Vector3(0.36f, 1.05f, 0f), new Vector3(0.1f, 0.2f, 0.1f), L5Art.Clay, Quaternion.Euler(0f, 0f, -30f));
            foreach (var r in u.body.GetComponentsInChildren<Renderer>(true)) r.receiveShadows = false;
            u.rends = u.body.GetComponentsInChildren<Renderer>(true);

            var rewardLbl = Level2Arena.Label(go.transform, new Vector3(0f, 2.15f, 0f), new Vector2(1.6f, 0.65f), "+" + u.reward, new Color(1f, 0.85f, 0.3f), new Color32(80, 40, 0, 255));
            rewardLbl.gameObject.AddComponent<L3FaceCamera>();
            u.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 1.68f, 0f), new Vector2(1.1f, 0.42f), "", Color.white, new Color32(60, 25, 10, 255));
            u.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(u);
            return u;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var u = s_all[i];
                if (u == null || u.done) continue;
                Vector3 c = u.transform.position;
                if (Mathf.Abs(c.x - p.x) > 0.6f) continue;
                if (c.z + 0.5f < p.z || c.z - 0.5f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.4f, 1.2f), c.z - 0.5f));
                u.hp -= Mathf.Max(1, damage);
                u.flash = 1f;
                if (u.hp <= 0) u.Break();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Break()
        {
            done = true;
            Vector3 c = transform.position + Vector3.up * 0.7f;
            L5Fx.Grains(c, 26, 6f, new Color(1f, 0.82f, 0.3f, 1f), 0.12f);
            L5Fx.Puff(c, 8, 0.6f, 1.4f, L5Art.SandPuffColor, 0.9f);
            for (int i = 0; i < 4; i++) L2Debris.Spawn(c, new Color(0.8f, 0.45f, 0.28f), 0.18f, 5.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            if (PowerStripManager.Instance != null) PowerStripManager.Instance.AddReserve(reward);
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("+" + reward + " SOLDIERS!");
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done) return;
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp && hpText != null) { shownHp = hp; hpText.text = hp.ToString(); }
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 8f);
                mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(1.8f, 1.5f, 1.1f), flash));
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].SetPropertyBlock(mpb);
                body.localRotation = Quaternion.Euler(Mathf.Sin(t * 60f) * 6f * flash, yaw, 0f);
            }
            if (transform.position.z < Level2Arena.LeaderZ - 3f) { done = true; Destroy(gameObject); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  DUST DEVIL — a whirling sand twister that sways across the road. Soldiers it touches get flung away.
    //  In the arena it swallows every zombie in its path on the way down.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5DustDevil : MonoBehaviour
    {
        private static readonly List<L5DustDevil> s_all = new List<L5DustDevil>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float RADIUS = 0.9f, HEIGHT = 4.4f;
        private const int SIDES = 18, RINGS = 12;
        private static Texture2D s_tex;

        private float xMin, xMax, period, drift, trigger, t, phase, life = 1f, grow;
        private bool active, hit, eatHorde;
        private int eaten;
        private Transform swirl;
        private Material swirlMat;
        private Funnel outer, inner;

        /// <summary>One see-through funnel layer: a lathe mesh whose rings sway and breathe, with a scrolling
        /// streak texture so it reads as sand spinning upward.</summary>
        private class Funnel
        {
            public Mesh mesh;
            public Material mat;
            public Vector3[] verts;
            public float rBottom, rTop, height, spin, rise, bend;
        }

        /// <param name="drift">own speed toward the team (m/s) on top of the road's motion</param>
        public static L5DustDevil Spawn(Transform parent, Vector3 localPos, float xMin, float xMax, float period, float drift, bool eatHorde, float trigger = 30f)
        {
            var go = new GameObject("L5_DustDevil");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var d = go.AddComponent<L5DustDevil>();
            d.xMin = xMin; d.xMax = xMax; d.period = Mathf.Max(1f, period); d.drift = drift;
            d.eatHorde = eatHorde; d.trigger = trigger;
            d.phase = Mathf.Asin(Mathf.Clamp(Mathf.InverseLerp(xMin, xMax, localPos.x) * 2f - 1f, -1f, 1f));

            d.swirlMat = L5Art.SpiralMat("M_L5_DevilSwirl", new Color(1f, 0.88f, 0.7f, 0.85f));
            d.swirl = L5Art.SpiralQuad(go.transform, new Vector3(0f, 0.06f, 0f), RADIUS * 2.6f, d.swirlMat);
            d.outer = d.MakeFunnel("Outer", 0.42f, 1.9f, HEIGHT, 1.6f, 0.55f, 0.45f, new Color(0.98f, 0.84f, 0.6f, 0.8f));
            d.inner = d.MakeFunnel("Inner", 0.22f, 1.05f, HEIGHT * 0.9f, 2.6f, 0.8f, 0.3f, new Color(0.72f, 0.52f, 0.32f, 0.9f));
            s_all.Add(d);
            return d;
        }

        private Funnel MakeFunnel(string name, float rb, float rt, float h, float spin, float rise, float bend, Color c)
        {
            var f = new Funnel { rBottom = rb, rTop = rt, height = h, spin = spin, rise = rise, bend = bend };
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            int n = (SIDES + 1) * RINGS;
            f.verts = new Vector3[n];
            var uv = new Vector2[n];
            var tris = new int[SIDES * (RINGS - 1) * 6];
            for (int j = 0; j < RINGS; j++)
                for (int i = 0; i <= SIDES; i++)
                    uv[j * (SIDES + 1) + i] = new Vector2(i / (float)SIDES * 2f, j / (float)(RINGS - 1));
            int k = 0;
            for (int j = 0; j < RINGS - 1; j++)
                for (int i = 0; i < SIDES; i++)
                {
                    int a = j * (SIDES + 1) + i, b = a + 1, c0 = a + SIDES + 1, d0 = c0 + 1;
                    tris[k++] = a; tris[k++] = c0; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c0; tris[k++] = d0;
                }
            f.mesh = new Mesh { name = "L5_Funnel" };
            f.mesh.MarkDynamic();
            Shape(f, 0f, 0.01f);
            f.mesh.vertices = f.verts;
            f.mesh.uv = uv;
            f.mesh.triangles = tris;
            f.mesh.bounds = new Bounds(new Vector3(0f, h * 0.5f, 0f), new Vector3(rt * 3f, h * 1.2f, rt * 3f));
            go.AddComponent<MeshFilter>().sharedMesh = f.mesh;
            var mr = go.AddComponent<MeshRenderer>();
            f.mat = new Material(Shader.Find("Sprites/Default")) { name = "M_L5_Twister", mainTexture = Tex, color = c };   // Sprites/Default: both sides, alpha
            mr.sharedMaterial = f.mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return f;
        }

        /// <summary>Rings sway (a bending, snaking column) and breathe; the top flares out.</summary>
        private void Shape(Funnel f, float time, float size)
        {
            for (int j = 0; j < RINGS; j++)
            {
                float v = j / (float)(RINGS - 1);
                float r = Mathf.Lerp(f.rBottom, f.rTop, Mathf.Pow(v, 1.35f)) * (1f + 0.09f * Mathf.Sin(time * 7f + v * 11f)) * size;
                float cx = (Mathf.Sin(time * 2.2f + v * 2.6f) * f.bend * v + Mathf.Sin(time * 5.1f + v * 7f) * 0.06f) * size;
                float cz = Mathf.Cos(time * 1.7f + v * 2.1f) * f.bend * 0.6f * v * size;
                float y = v * f.height * size;
                for (int i = 0; i <= SIDES; i++)
                {
                    float a = i / (float)SIDES * Mathf.PI * 2f;
                    f.verts[j * (SIDES + 1) + i] = new Vector3(cx + Mathf.Cos(a) * r, y, cz + Mathf.Sin(a) * r);
                }
            }
        }

        /// <summary>Streaky sand: diagonal bands of grit, see-through gaps, faded at the bottom and the top.</summary>
        private static Texture2D Tex
        {
            get
            {
                if (s_tex != null) return s_tex;
                const int S = 128;
                s_tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L5_Twister", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S, v = y / (float)S;
                        float band = Mathf.Sin((u * 6f + v * 2f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                        float band2 = Mathf.Sin((u * 13f - v * 3f) * Mathf.PI * 2f + 1.3f) * 0.5f + 0.5f;
                        float grit = ((x * 73 + y * 151) % 17) / 17f;
                        float a = Mathf.Clamp01(band * 0.65f + band2 * 0.35f - 0.25f + grit * 0.15f);
                        a *= Mathf.SmoothStep(0f, 0.12f, v) * (1f - Mathf.SmoothStep(0.8f, 1f, v));
                        float shade = 0.82f + 0.18f * band2;
                        px[y * S + x] = new Color(shade, shade * 0.96f, shade * 0.9f, a);
                    }
                s_tex.SetPixels32(px);
                s_tex.Apply(true, true);
                return s_tex;
            }
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            if (swirlMat != null) Destroy(swirlMat);
            foreach (var f in new[] { outer, inner })
            {
                if (f == null) continue;
                if (f.mat != null) Destroy(f.mat);
                if (f.mesh != null) Destroy(f.mesh);
            }
        }

        private void Animate(Funnel f, float size)
        {
            Shape(f, t, size);
            f.mesh.vertices = f.verts;
            f.mat.mainTextureOffset = new Vector2(t * f.spin, -t * f.rise);
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            float lz = Level2Arena.LeaderZ;
            float dz = transform.position.z - lz;
            if (!active)
            {
                if (dz > trigger) return;
                active = true;
                ZombieRunnerUIManager.Instance?.ShowMultiplierPop(eatHorde ? "TWISTER!\n<size=55%>IT EATS THEM - STAY AWAY!</size>" : "TWISTER!\n<size=55%>DODGE IT!</size>");
            }
            t += dt;

            // spins up out of the ground, later collapses
            grow = Mathf.MoveTowards(grow, 1f, dt / 0.6f);
            float size = Mathf.SmoothStep(0f, 1f, grow) * life;

            // sway across the road + drift toward the team
            Vector3 p = transform.position;
            p.x = Mathf.Lerp(xMin, xMax, Mathf.Sin(t * Mathf.PI * 2f / period + phase) * 0.5f + 0.5f);
            p.z -= drift * dt;
            transform.position = p;

            Animate(outer, size);
            Animate(inner, size);
            if (swirl != null)
            {
                swirl.Rotate(0f, 0f, 600f * dt, Space.Self);
                float ss = RADIUS * 2.6f * Mathf.Max(0.01f, size);
                swirl.localScale = new Vector3(ss, ss, 1f);
            }

            // dust skirt at the base + grit flung off the top
            if (size > 0.1f)
            {
                float a = t * 11f + Random.Range(0f, 6.283f);
                Vector3 off = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.7f * size);
                L5Fx.Emit(p + off + Vector3.up * 0.15f, new Vector3(-Mathf.Sin(a), 0.25f, Mathf.Cos(a)) * 3f, 0.7f * size, 0.5f, new Color(0.92f, 0.78f, 0.55f, 0.6f));
                if (Time.frameCount % 3 == 0)
                {
                    float b = t * 7f + Random.Range(0f, 6.283f);
                    float h = HEIGHT * size * Random.Range(0.55f, 0.95f);
                    float r = 1.4f * size;
                    L5Fx.Grains(p + new Vector3(Mathf.Cos(b) * r, h, Mathf.Sin(b) * r), 1, 3f, L5Art.SandDarkColor, 0.09f);
                }
            }

            if (eatHorde && HordeCrowd.Instance != null && life > 0.5f)
            {
                int k = HordeCrowd.Instance.KillInRadius(p, RADIUS + 0.2f);
                if (k > 0) { eaten += k; L5Fx.Grains(p + Vector3.up * 1.5f, 2, 4f, new Color(0.75f, 0.2f, 0.15f, 1f)); }
            }

            if (!hit && dz <= 0.6f && dz >= -0.6f && life > 0.5f)
            {
                hit = true;
                if (Level3Bridge.SquadOverlap(p.x - RADIUS, p.x + RADIUS) > 0.12f)
                {
                    Level3Bridge.HurtTeam(3, new Vector3(p.x, 0f, lz), 0.25f);
                    L5Fx.Grains(new Vector3(p.x, 1f, lz), 14, 6f, L5Art.SandPuffColor);
                    ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SWEPT AWAY!");
                }
                else if (eaten >= 8) ZombieRunnerUIManager.Instance?.ShowMultiplierPop("TWISTER ATE x" + eaten + "!");
            }
            if (dz < -1.5f)
            {
                life = Mathf.MoveTowards(life, 0f, dt * 1.6f);
                if (life <= 0f) Destroy(gameObject);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SAND WORM — a mound ploughs through the sand toward the squad, a red ring marks the spot, then a giant
    //  worm erupts there and swallows whoever is still standing on it. Keep moving!
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5SandWorm : MonoBehaviour
    {
        private static readonly List<L5SandWorm> s_all = new List<L5SandWorm>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private enum Ph { Burrow, Mark, Burst, Dive }
        private const float HALF_W = 1.05f, H = 4.2f;
        private const int SEGS = 7;
        private Ph ph;
        private float t, homing;
        private int lost;
        private bool hit;
        private Transform mound, ring, body;
        private readonly Transform[] segs = new Transform[SEGS];
        private static Material s_tooth, s_maw, s_skin;

        public static L5SandWorm Spawn(float x, float aheadZ, int soldiersLost, float homing = 1.4f)
        {
            var go = new GameObject("L5_SandWorm");
            go.transform.position = new Vector3(Mathf.Clamp(x, -2.4f, 2.4f), 0f, Level2Arena.LeaderZ + aheadZ);
            var w = go.AddComponent<L5SandWorm>();
            w.lost = soldiersLost;
            w.homing = homing;
            if (s_tooth == null) s_tooth = Level2Arena.Lit("M_L5_Tooth", new Color(0.96f, 0.92f, 0.8f), 0.5f);
            if (s_maw == null) s_maw = Level2Arena.Unlit("M_L5_Maw", new Color(0.18f, 0.03f, 0.04f, 1f));
            if (s_skin == null) s_skin = Level2Arena.Lit("M_L5_WormSkin", new Color(0.78f, 0.52f, 0.38f), 0.35f);

            w.mound = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Mound", new Vector3(0f, -0.05f, 0f), new Vector3(1.3f, 0.45f, 1.7f), L5Art.Dune).transform;
            L5Art.NoShadow(w.mound.gameObject);
            w.ring = L5Art.Prim(PrimitiveType.Quad, go.transform, "Ring", new Vector3(0f, 0.05f, 0f), new Vector3(HALF_W * 2.3f, HALF_W * 2.3f, 1f), L5Art.Glow, Quaternion.Euler(90f, 0f, 0f)).transform;
            L5Art.NoShadow(w.ring.gameObject);
            w.ring.gameObject.SetActive(false);

            w.body = new GameObject("Body").transform;
            w.body.SetParent(go.transform, false);
            for (int i = 0; i < SEGS; i++)
            {
                float k = i / (float)(SEGS - 1);
                float sz = Mathf.Lerp(1.35f, 1.0f, k);
                var seg = L5Art.Prim(PrimitiveType.Sphere, w.body, "Seg" + i, new Vector3(0f, k * H, 0f), new Vector3(sz, 0.85f, sz), i % 2 == 0 ? s_skin : L5Art.Titan);
                w.segs[i] = seg.transform;
            }
            // the maw on top: dark throat ringed with teeth
            var mouth = new GameObject("Maw").transform;
            mouth.SetParent(w.body, false);
            mouth.localPosition = new Vector3(0f, H + 0.35f, 0f);
            L5Art.Prim(PrimitiveType.Cylinder, mouth, "Lip", Vector3.zero, new Vector3(1.25f, 0.08f, 1.25f), s_skin);
            L5Art.Prim(PrimitiveType.Quad, mouth, "Throat", new Vector3(0f, 0.09f, 0f), new Vector3(0.95f, 0.95f, 1f), s_maw, Quaternion.Euler(90f, 0f, 0f));
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36f * Mathf.Deg2Rad;
                L5Art.Prim(PrimitiveType.Cube, mouth, "Tooth" + i, new Vector3(Mathf.Cos(a) * 0.5f, 0.2f, Mathf.Sin(a) * 0.5f), new Vector3(0.09f, 0.32f, 0.09f), s_tooth,
                           Quaternion.Euler(0f, -i * 36f, 0f) * Quaternion.Euler(0f, 0f, 22f));
            }
            foreach (var r in w.body.GetComponentsInChildren<Renderer>(true)) r.receiveShadows = false;
            w.body.localPosition = new Vector3(0f, -H - 1f, 0f);
            w.body.gameObject.SetActive(false);
            s_all.Add(w);
            return w;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            var leader = PlayerRunnerController.Instance;
            float lx = leader != null ? leader.transform.position.x : 0f;
            float lz = Level2Arena.LeaderZ;
            Vector3 p = transform.position;

            switch (ph)
            {
                case Ph.Burrow:
                {
                    // the mound ploughs toward the squad's row, curving after the leader
                    p.z = Mathf.MoveTowards(p.z, lz, 7f * dt);
                    p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(lx, -2.4f, 2.4f), homing * dt);
                    transform.position = p;
                    mound.localScale = new Vector3(1.3f, 0.45f + 0.08f * Mathf.Sin(t * 20f), 1.7f);
                    if (Time.frameCount % 2 == 0) L5Fx.Puff(p + new Vector3(Random.Range(-0.6f, 0.6f), 0.1f, 0.6f), 1, 0.3f, 1.2f, L5Art.SandPuffColor, 0.7f);
                    if (Time.frameCount % 12 == 0) Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.05f);
                    if (p.z - lz <= 0.05f)
                    {
                        ph = Ph.Mark; t = 0f;
                        ring.gameObject.SetActive(true);
                        ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SAND WORM!\n<size=55%>MOVE!</size>");
                    }
                    break;
                }
                case Ph.Mark:
                {
                    float pulse = 1f + 0.12f * Mathf.Sin(t * 22f);
                    ring.localScale = new Vector3(HALF_W * 2.3f * pulse, HALF_W * 2.3f * pulse, 1f);
                    mound.localScale = new Vector3(1.3f + t, 0.5f + t * 0.4f, 1.7f + t);
                    if (Time.frameCount % 2 == 0) L5Fx.Puff(p, 2, 0.8f, 1.5f, L5Art.SandPuffColor, 0.8f);
                    if (t >= 0.75f)
                    {
                        ph = Ph.Burst; t = 0f;
                        body.gameObject.SetActive(true);
                        mound.gameObject.SetActive(false);
                        L5Fx.Puff(p, 18, 1.3f, 3f, L5Art.SandPuffColor, 1.3f);
                        L5Fx.Grains(p + Vector3.up * 0.4f, 26, 7f, new Color(0.9f, 0.72f, 0.46f, 1f), 0.12f);
                        Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.35f);
                        MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
                    }
                    break;
                }
                case Ph.Burst:
                {
                    float k = Mathf.Clamp01(t / 0.22f);
                    body.localPosition = new Vector3(0f, Mathf.Lerp(-H - 1f, 0f, 1f - (1f - k) * (1f - k)), 0f);
                    for (int i = 0; i < SEGS; i++)
                        segs[i].localPosition = new Vector3(Mathf.Sin(t * 8f + i * 0.7f) * 0.12f * i / SEGS, i / (float)(SEGS - 1) * H, 0f);
                    if (!hit && k >= 0.6f)
                    {
                        hit = true;
                        ring.gameObject.SetActive(false);
                        if (Level3Bridge.SquadOverlap(p.x - HALF_W, p.x + HALF_W) > 0.1f)
                        {
                            Level3Bridge.HurtTeam(lost, new Vector3(p.x, 0f, lz), 0.3f);
                            ZombieRunnerUIManager.Instance?.ShowMultiplierPop("SWALLOWED!");
                        }
                        HordeCrowd.Instance?.KillInRadius(p, HALF_W + 0.3f);
                    }
                    if (t >= 0.75f) { ph = Ph.Dive; t = 0f; }
                    break;
                }
                case Ph.Dive:
                {
                    // arcs over away from the squad and dives back into the sand
                    float k = Mathf.Clamp01(t / 0.7f);
                    body.localRotation = Quaternion.Euler(Mathf.Lerp(0f, 85f, k), 0f, 0f);
                    body.localPosition = new Vector3(0f, Mathf.Lerp(0f, -H * 0.9f, k * k), Mathf.Lerp(0f, 1.5f, k));
                    if (Time.frameCount % 2 == 0) L5Fx.Puff(p + new Vector3(0f, 0f, 1.5f * k), 2, 0.7f, 1.5f, L5Art.SandPuffColor, 1f);
                    if (k >= 1f) Destroy(gameObject);
                    break;
                }
            }
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 5 REFRESH (28 Nov 2026, user's two reference images): bright golden desert, Meshy props
    //  (Resources/Level5/<Name>/<Name>.obj + _Mat0.jpg), Mob-Control placement — x gates in rock-walled lanes,
    //  crash obstacles on the track, an enemy CAMP at the end with a big HP number that the horde pours out of.
    //  Every prop falls back to a code-built one if its model is missing.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L5Props
    {
        public static GameObject Place(string name, Transform parent, Vector3 pos, float size, float yaw, bool byWidth)
            => L6Art.Place("Level5/" + name + "/" + name, parent, pos, size, yaw, byWidth, false);

        public const float WALL_THICK = 0.42f;   // user: the rocks were far too big for the road — thin, low walls
        private const float WALL_KEEP_OUT = 0.62f; // squad centre stays this far from a wall's middle
        private static bool s_wallTinted;

        private struct Wall { public Transform parent; public float x, z0, z1; }
        private static readonly List<Wall> s_walls = new List<Wall>();
        public static void ClearWalls() => s_walls.Clear();

        /// <summary>PlayerRunnerController.LateralBarrier: the squad can't cross a rock line beside it.</summary>
        public static float Barrier(float curX, float desiredX, float z)
        {
            for (int i = s_walls.Count - 1; i >= 0; i--)
            {
                var w = s_walls[i];
                if (w.parent == null) { s_walls.RemoveAt(i); continue; }
                Vector3 o = w.parent.position;
                float wz0 = o.z + w.z0 - 0.3f, wz1 = o.z + w.z1 + 0.3f;
                if (z < wz0 || z > wz1) continue;
                float wx = o.x + w.x;
                // stay on the side it is on now
                if (curX <= wx) desiredX = Mathf.Min(desiredX, wx - WALL_KEEP_OUT);
                else desiredX = Mathf.Max(desiredX, wx + WALL_KEEP_OUT);
            }
            return desiredX;
        }

        /// <summary>A rock wall along Z from <paramref name="z0"/> to <paramref name="z1"/> at <paramref name="x"/>
        /// (Meshy rock wall pieces end to end, else sandstone blocks). Always WALL_THICK wide and <paramref name="height"/> high.</summary>
        public static void RockWall(Transform parent, float x, float z0, float z1, float height = 0.85f)
        {
            height = Mathf.Min(height, 0.9f);
            s_walls.Add(new Wall { parent = parent, x = x, z0 = z0, z1 = z1 });
            float len = z1 - z0;
            int pieces = Mathf.Max(1, Mathf.RoundToInt(len / 4.5f));
            float pl = len / pieces;
            for (int i = 0; i < pieces; i++)
            {
                float zc = z0 + pl * (i + 0.5f);
                var w = Place("RockWall", parent, new Vector3(x, 0f, zc), pl * 1.08f, 90f + (i % 2) * 180f, true);
                if (w != null)
                {
                    // a thin, low wall: the piece is turned 90° (its local Z is the world X), so scale its local
                    // Y to the height and its local Z to the thickness
                    var rs = w.GetComponentsInChildren<Renderer>(true);
                    if (rs.Length > 0)
                    {
                        Bounds b = rs[0].bounds;
                        for (int k = 1; k < rs.Length; k++) b.Encapsulate(rs[k].bounds);
                        w.transform.localScale = new Vector3(1f, b.size.y > 0.01f ? height / b.size.y : 1f, b.size.x > 0.01f ? WALL_THICK / b.size.x : 1f);
                        if (!s_wallTinted && rs[0].sharedMaterial != null)
                        {
                            // the Meshy stone is near-white: warm it to a dusty reddish-brown (shared by every piece)
                            s_wallTinted = true;
                            rs[0].sharedMaterial.color = new Color(0.74f, 0.56f, 0.44f);
                        }
                    }
                    continue;
                }
                var blk = L5Art.Prim(PrimitiveType.Cube, parent, "RockWallFb", new Vector3(x, height * 0.5f, zc), new Vector3(WALL_THICK, height, pl * 0.96f), L5Art.Sandstone);
                L5Art.NoShadow(blk);
            }
        }
    }

    /// <summary>Burning torch: iron pole + bowl + a small looping flame (own particle system, ~16 particles).</summary>
    public static class L5Torch
    {
        private static Material s_flame;

        public static Transform Spawn(Transform parent, Vector3 pos, float height)
        {
            var root = new GameObject("L5_Torch").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, root, "Pole", new Vector3(0f, height * 0.5f, 0f), new Vector3(0.09f, height * 0.5f, 0.09f), L5Art.Metal));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, root, "Bowl", new Vector3(0f, height, 0f), new Vector3(0.36f, 0.08f, 0.36f), L5Art.Metal));
            Flame(root, new Vector3(0f, height + 0.08f, 0f), 1f);
            return root;
        }

        public static void Flame(Transform parent, Vector3 localPos, float scale)
        {
            var go = new GameObject("Flame");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.maxParticles = 16;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f * scale, 0.38f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.3f, 0.95f), new Color(1f, 0.45f, 0.1f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.08f * scale;
            var em = ps.emission; em.rateOverTime = 24f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.95f, 0.6f), 0f), new GradientColorKey(new Color(1f, 0.35f, 0.08f), 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (s_flame == null) s_flame = new Material(Shader.Find("Sprites/Default")) { name = "M_L5_Flame", mainTexture = Level2Arena.SoftDot };
            r.sharedMaterial = s_flame;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }
    }

    /// <summary>The gateway the squad starts in (reference image 1): sandstone pillars with royal-blue crown banners
    /// and burning torches, one each side of the road.</summary>
    public static class L5EntranceGate
    {
        private static Material s_banner;

        public static void Build(Transform parent, float z)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s * 3.85f;
                var p = L5Props.Place("GatePillar", parent, new Vector3(x, 0f, z), 4.6f, s < 0 ? 180f + 20f : 180f - 20f, false);
                if (p == null)
                {
                    var root = new GameObject("L5_GatePillarFb").transform;
                    root.SetParent(parent, false);
                    root.localPosition = new Vector3(x, 0f, z);
                    L5Art.Prim(PrimitiveType.Cube, root, "Stone", new Vector3(0f, 2f, 0f), new Vector3(1.3f, 4f, 1.3f), L5Art.Sandstone);
                    L5Art.Prim(PrimitiveType.Cube, root, "Cap", new Vector3(0f, 4.1f, 0f), new Vector3(1.55f, 0.3f, 1.55f), L5Art.SandstoneDark);
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, root, "Banner", new Vector3(-s * 0.66f, 2.4f, 0f), new Vector3(1.0f, 2.4f, 1f), Banner, Quaternion.Euler(0f, s * 90f, 0f)));
                    L5Art.NoShadow(root.gameObject);
                }
                L5Torch.Spawn(parent, new Vector3(s * 2.95f, 0f, z + 0.9f), 1.25f);
            }
        }

        /// <summary>Royal blue banner with a white crown and a gold fringe (generated).</summary>
        public static Material Banner
        {
            get
            {
                if (s_banner != null) return s_banner;
                const int W = 64, H = 160;
                var t = new Texture2D(W, H, TextureFormat.RGBA32, true) { name = "T_L5_Banner", wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[W * H];
                Color blue = new Color(0.13f, 0.3f, 0.78f), dark = new Color(0.08f, 0.18f, 0.5f), white = Color.white, gold = new Color(1f, 0.8f, 0.3f);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        float u = (x + 0.5f) / W, v = (y + 0.5f) / H;
                        Color c = Color.Lerp(dark, blue, 0.6f + 0.4f * Mathf.Sin(u * 9f));
                        if (u < 0.06f || u > 0.94f) c = gold;
                        if (v < 0.12f && Mathf.Abs(Mathf.Repeat(u * 4f, 1f) - 0.5f) * 2f > v / 0.12f) c = new Color(0, 0, 0, 0);   // swallow-tail cut
                        // crown: band + three points
                        float cx = (u - 0.5f) * 2f, cy = (v - 0.6f) * 6f;
                        bool band = cy > -0.6f && cy < 0f && Mathf.Abs(cx) < 0.55f;
                        bool pts = cy >= 0f && cy < 1.1f && (Mathf.Abs(cx) < 0.12f * (1.1f - cy) * 2f ||
                                   Mathf.Abs(cx - 0.42f) < 0.1f * (1.1f - cy) * 2f || Mathf.Abs(cx + 0.42f) < 0.1f * (1.1f - cy) * 2f);
                        if (band || pts) c = white;
                        px[y * W + x] = c;
                    }
                t.SetPixels32(px);
                t.Apply(true, true);
                s_banner = Level2Arena.Unlit("M_L5_Banner", Color.white);
                s_banner.mainTexture = t;
                return s_banner;
            }
        }
    }

    /// <summary>
    /// A solid thing on the track (supply cart, sandbag wall): steer round it. Walking the squad into it costs
    /// soldiers (crash + splinters). It rides with the course.
    /// </summary>
    public class L5Obstacle : MonoBehaviour
    {
        private float halfW;
        private int lost;
        private bool hit;

        public static L5Obstacle Spawn(Transform parent, string model, Vector3 localPos, float width, float yaw, int soldiersLost)
        {
            var go = new GameObject("L5_" + model);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var o = go.AddComponent<L5Obstacle>();
            o.halfW = width * 0.5f;
            o.lost = soldiersLost;
            if (L5Props.Place(model, go.transform, Vector3.zero, width, yaw, true) == null)
            {
                bool cart = model == "SupplyCart";
                L5Art.Prim(PrimitiveType.Cube, go.transform, "Body", new Vector3(0f, cart ? 0.7f : 0.35f, 0f),
                           new Vector3(width, cart ? 0.8f : 0.7f, cart ? 1.4f : 0.8f), cart ? L5Art.TrunkBrown : L5Art.Sandstone);
                if (cart) L5Art.Prim(PrimitiveType.Cube, go.transform, "Canopy", new Vector3(0f, 1.5f, 0f), new Vector3(width * 1.05f, 0.08f, 1.5f), L5Art.Clay);
                L5Art.NoShadow(go);
            }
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
            for (int i = 0; i < 8; i++) L2Debris.Spawn(p + Vector3.up * 0.6f, new Color(0.55f, 0.38f, 0.2f), 0.2f, 5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.18f);
        }
    }

    /// <summary>
    /// The ENEMY CAMP at the end of the road (reference image 2's enemy tower): a big command tent with a
    /// watchtower beside it and a large HP number. The horde pours out of it in waves; bullets that get through the
    /// gaps hit the camp. At 0 it blows apart (debris, fire, smoke) and the flood stops.
    /// </summary>
    public class L5Base : MonoBehaviour
    {
        private static readonly List<L5Base> s_all = new List<L5Base>();
        public static void ClearAll() => s_all.Clear();

        private const float HIT_HALF_W = 2.3f, HIT_DEPTH = 1.6f;
        private int hp, maxHp, shownHp = -1;
        private bool armed, destroyed;
        private float pop, sinkT;
        private Transform art;
        private TextMeshPro hpText;
        private Transform bar;

        public bool IsDestroyed => destroyed;
        public float HpRatio => maxHp > 0 ? hp / (float)maxHp : 1f;
        public float FrontZ => transform.position.z - 1.2f;

        public static L5Base Build(Transform parent, Vector3 localPos)
        {
            var go = new GameObject("L5_EnemyCamp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var b = go.AddComponent<L5Base>();
            b.art = new GameObject("Art").transform;
            b.art.SetParent(go.transform, false);
            if (L5Props.Place("EnemyCamp", b.art, Vector3.zero, 6.2f, 180f, true) == null)
            {
                L5Art.Prim(PrimitiveType.Cube, b.art, "Tent", new Vector3(0f, 1.3f, 0f), new Vector3(5f, 2.6f, 3.6f), L5Art.Clay);
                L5Art.Prim(PrimitiveType.Cube, b.art, "Roof", new Vector3(0f, 2.9f, 0f), new Vector3(5.4f, 0.4f, 4f), L5Art.SandstoneDark);
            }
            if (L5Props.Place("Watchtower", b.art, new Vector3(4.6f, 0f, 1.2f), 6.5f, 180f, false) == null)
            {
                for (int i = 0; i < 4; i++)
                    L5Art.Prim(PrimitiveType.Cylinder, b.art, "Leg", new Vector3(4.6f + ((i & 1) == 0 ? -0.6f : 0.6f), 2.4f, 1.2f + (i < 2 ? -0.6f : 0.6f)),
                               new Vector3(0.18f, 2.4f, 0.18f), L5Art.TrunkBrown);
                L5Art.Prim(PrimitiveType.Cube, b.art, "Hut", new Vector3(4.6f, 5.2f, 1.2f), new Vector3(1.8f, 1.1f, 1.8f), L5Art.Clay);
            }
            // red pennants either side of the camp
            for (int s = -1; s <= 1; s += 2)
            {
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, b.art, "FlagPole", new Vector3(s * 3.4f, 1.6f, -1.4f), new Vector3(0.07f, 1.6f, 0.07f), L5Art.Metal));
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, b.art, "Flag", new Vector3(s * 3.4f + 0.38f, 2.9f, -1.4f), new Vector3(0.7f, 0.42f, 0.03f), FlagRed));
                L5Torch.Spawn(b.art, new Vector3(s * 2.6f, 0f, -2f), 1.2f);
            }
            b.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 4.4f, -1.4f), new Vector2(3.2f, 1.3f), "", Color.white, new Color32(120, 10, 10, 255));
            b.hpText.gameObject.AddComponent<L3FaceCamera>();
            b.hpText.gameObject.SetActive(false);
            s_all.Add(b);
            return b;
        }

        private static Material s_flag;
        public static Material FlagRed => s_flag != null ? s_flag : (s_flag = Level2Arena.Lit("M_L5_FlagRed", new Color(0.85f, 0.12f, 0.1f), 0.1f));

        /// <summary>Damage from outside bullets (every zombie of its horde killed counts against the camp).</summary>
        public void Damage(int amount)
        {
            if (!armed || destroyed || amount <= 0) return;
            hp -= amount;
            pop = Mathf.Min(1f, pop + 0.15f);
            if (hp <= 0) Blow();
        }

        public void Arm(int hitPoints)
        {
            maxHp = hp = Mathf.Max(1, hitPoints);
            armed = true;
            if (hpText != null) { hpText.gameObject.SetActive(true); hpText.text = hp.ToString(); }
        }

        private void OnDestroy() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || !b.armed || b.destroyed) continue;
                Vector3 c = b.transform.position;
                if (Mathf.Abs(p.x - c.x) > HIT_HALF_W) continue;
                if (c.z - HIT_DEPTH > p.z + step || c.z + HIT_DEPTH < p.z) continue;
                b.hp -= Mathf.Max(1, damage);
                b.pop = Mathf.Min(1f, b.pop + 0.25f);
                if (b.hp <= 0) b.Blow();
                return true;
            }
            return false;
        }

        private void Blow()
        {
            hp = 0;
            destroyed = true;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = transform.position + Vector3.up * 1.5f;
            L2Explosion.Spawn(c, 3.6f, false);
            L2Explosion.Spawn(c + new Vector3(2f, 0.5f, 0.6f), 2.6f, false);
            L2Explosion.Spawn(c + new Vector3(-2f, 0.3f, 0.2f), 2.6f, false);
            for (int i = 0; i < 26; i++)
                L2Debris.Spawn(c + new Vector3(Random.Range(-2.5f, 2.5f), Random.Range(0f, 1.5f), 0f),
                               i % 3 == 0 ? new Color(0.8f, 0.15f, 0.1f) : new Color(0.55f, 0.38f, 0.2f), Random.Range(0.2f, 0.4f), 7f);
            L5Fx.Puff(transform.position + Vector3.up * 0.3f, 22, 2.4f, 2f, L5Art.SandPuffColor, 1.6f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.5f);
        }

        private void Update()
        {
            if (hpText != null && armed && hp != shownHp)
            {
                shownHp = hp;
                hpText.text = Mathf.Max(0, hp).ToString();
            }
            pop = Mathf.MoveTowards(pop, 0f, Time.deltaTime * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.2f * pop);
            if (destroyed && art != null)
            {
                // the wreck slumps and sinks into the sand
                sinkT += Time.deltaTime;
                art.localPosition = new Vector3(0f, -Mathf.Min(4f, sinkT * sinkT * 1.2f), 0f);
                art.localRotation = Quaternion.Euler(Mathf.Min(14f, sinkT * 9f), 0f, Mathf.Min(8f, sinkT * 5f));
                if (sinkT > 2.4f) art.gameObject.SetActive(false);
            }
        }
    }
}

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SAND GOLEM THROWER (user, 28 Nov 2026: "the 3 monsters should throw stones / sand balls at us").
    //  Model: Resources/Level5/Thrower (Meshy, rigged: Walk / Attack = Over Shoulder Throw / Roar / Death, played
    //  by L8Rig; falls back to the Level 3 brute tinted sand-coloured until it exists). It bursts out of the sand,
    //  stomps, walks to a stand-off distance and keeps HURLING SAND BALLS that arc onto the squad's spot — a red ring
    //  shows where each lands: step aside or shoot the ball out of the air.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L5Thrower : MonoBehaviour
    {
        private static readonly List<L5Thrower> s_all = new List<L5Thrower>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
            L5SandBall.ClearAll();
        }
        public static int AliveCount { get { int n = 0; foreach (var t in s_all) if (t != null && t.st != St.Dead) n++; return n; } }

        public const string FOLDER = "Level5/Thrower";
        private enum St { Wait, Rise, Walk, Throw, Dead }
        private const float HIT_HALF_W = 0.8f, STANDOFF = 13f, THROW_PERIOD = 2.6f;

        private St st = St.Wait;
        private L8Rig rig;
        private Transform visual;
        private TextMeshPro hpText;
        private int hp, maxHp, shownHp = -1;
        private float height, stT, walkT, delay, flash, nextThrow, standoff;
        private bool released;

        public static L5Thrower Spawn(Transform parent, Vector3 worldPos, int hp, float height, float delay)
        {
            var go = new GameObject("L5_Thrower");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var t = go.AddComponent<L5Thrower>();
            t.hp = t.maxHp = Mathf.Max(1, hp);
            t.height = height;
            t.delay = delay;
            t.standoff = STANDOFF + Random.Range(-1.5f, 1.5f);
            t.visual = new GameObject("Body").transform;
            t.visual.SetParent(go.transform, false);
            t.rig = new L8Rig(t.visual, FOLDER, height, new Color(0.95f, 0.75f, 0.5f));
            t.visual.localPosition = Vector3.down * (height * 1.1f);
            t.visual.gameObject.SetActive(false);
            t.hpText = Level2Arena.Label(go.transform, new Vector3(0f, height + 0.5f, 0f), new Vector2(1.8f, 0.7f), hp.ToString(),
                                         Color.white, new Color32(110, 50, 10, 255));
            t.hpText.gameObject.AddComponent<L3FaceCamera>();
            t.hpText.gameObject.SetActive(false);
            s_all.Add(t);
            return t;
        }

        private void OnDestroy() { s_all.Remove(this); rig?.Dispose(); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var t = s_all[i];
                if (t == null || t.st == St.Dead || t.st == St.Wait) continue;
                Vector3 c = t.transform.position;
                if (Mathf.Abs(c.x - p.x) > HIT_HALF_W) continue;
                if (c.z + 0.6f < p.z || c.z - 0.6f > p.z + step) continue;
                t.hp -= Mathf.Max(1, damage);
                t.flash = 1f;
                if (t.hp <= 0) t.Die();
                return true;
            }
            return false;
        }

        private void Die()
        {
            hp = 0;
            st = St.Dead;
            stT = 0f;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = transform.position + Vector3.up * height * 0.5f;
            L5Fx.Puff(transform.position + Vector3.up * 0.2f, 18, 1.2f, 1.6f, L5Art.SandPuffColor, 1.2f);
            for (int i = 0; i < 10; i++) L2Debris.Spawn(c, new Color(0.78f, 0.58f, 0.38f), 0.22f, 5.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, transform.position, true);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.2f);
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            float dt = Time.deltaTime;
            if (!Level2Arena.Running || leader == null)
            {
                if (st != St.Wait && st != St.Dead) rig.Pose(st == St.Walk ? L8Rig.WALK : L8Rig.ROAR, st == St.Walk ? walkT : stT, 0f);
                return;
            }
            stT += dt;
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            rig.Tint(Color.Lerp(Color.white, new Color(1.7f, 1.6f, 1.5f), flash));
            if (hpText != null && hp != shownHp) { shownHp = hp; hpText.text = Mathf.Max(0, hp).ToString(); }
            Vector3 lp = leader.transform.position, p = transform.position;

            switch (st)
            {
                case St.Wait:
                    if (stT < delay) return;
                    st = St.Rise; stT = 0f;
                    visual.gameObject.SetActive(true);
                    hpText.gameObject.SetActive(true);
                    L5Fx.Puff(p + Vector3.up * 0.1f, 20, 1.1f, 2f, L5Art.SandPuffColor, 1.3f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(p, 0.75f);
                    break;

                case St.Rise:
                {
                    // bursts up out of the sand, then stomps
                    float k = Mathf.Clamp01(stT / 0.8f);
                    visual.localPosition = Vector3.down * (height * 1.1f) * (1f - k) * (1f - k);
                    if (k < 1f && Time.frameCount % 2 == 0) L5Fx.Puff(p, 3, 0.8f, 1.6f, L5Art.SandPuffColor, 1f);
                    rig.Pose(L8Rig.ROAR, stT, dt);
                    if (stT >= 0.8f + Mathf.Min(1.4f, rig.Length(L8Rig.ROAR) * 0.7f)) { st = St.Walk; stT = 0f; visual.localPosition = Vector3.zero; }
                    break;
                }

                case St.Walk:
                {
                    float dz = p.z - lp.z;
                    if (dz <= standoff) { st = St.Throw; stT = 0f; nextThrow = 0.4f + Random.Range(0f, 0.8f); released = false; break; }
                    p.z -= 1.6f * (dz > standoff + 10f ? 1.8f : 1f) * dt;
                    p.x = Mathf.MoveTowards(p.x, Mathf.Clamp(p.x, -1.5f, 1.5f), dt);
                    transform.position = p;
                    Face(lp, dt);
                    walkT += dt * Mathf.Clamp(1.6f * rig.Length(L8Rig.WALK) / Mathf.Max(0.3f, rig.StrideM), 0.7f, 1.8f);
                    rig.Pose(L8Rig.WALK, walkT, dt);
                    break;
                }

                case St.Throw:
                {
                    Face(lp, dt);
                    nextThrow -= dt;
                    float clip = rig.Length(L8Rig.ATTACK);
                    float releaseAt = clip * Mathf.Clamp(rig.ImpactFrac, 0.35f, 0.7f);
                    if (nextThrow > 0f) { rig.Pose(L8Rig.ATTACK, 0f, dt); break; }   // stands ready
                    float since = -nextThrow;
                    rig.Pose(L8Rig.ATTACK, Mathf.Min(since, clip), dt);
                    if (!released && since >= releaseAt)
                    {
                        released = true;
                        // aims where the squad will be (a little lead on its sideways movement)
                        Vector3 target = new Vector3(Mathf.Clamp(lp.x, -2.6f, 2.6f), 0f, lp.z + 0.4f);
                        Vector3 hand = transform.position + Vector3.up * height * 0.95f + transform.right * 0.4f;
                        L5SandBall.Launch(hand, target, 1.05f, 2);
                    }
                    if (since >= clip) { nextThrow = THROW_PERIOD + Random.Range(-0.4f, 0.6f); released = false; }
                    break;
                }

                case St.Dead:
                    rig.Pose(L8Rig.DEATH, stT, dt);
                    if (stT > 2f) visual.localPosition += Vector3.down * dt * 1.4f;
                    if (stT > 3.4f) Destroy(gameObject);
                    break;
            }
        }

        private void Face(Vector3 lp, float dt)
        {
            Vector3 look = lp - transform.position; look.y = 0f;
            if (look.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(look), 200f * dt);
        }
    }

    /// <summary>A packed sand ball in flight: arcs to its target, a red ring marks the landing spot. Hits the squad =
    /// soldiers lost + sand burst. Can be shot while it is low enough.</summary>
    public class L5SandBall : MonoBehaviour
    {
        private static readonly List<L5SandBall> s_all = new List<L5SandBall>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private Vector3 from, to;
        private float t, dur, apex;
        private int lost;
        private Transform ball, ring;
        private static Material s_ballMat;

        public static void Launch(Vector3 from, Vector3 to, float duration, int soldiersLost)
        {
            var go = new GameObject("L5_SandBall");
            var b = go.AddComponent<L5SandBall>();
            b.from = from; b.to = to; b.dur = duration; b.lost = soldiersLost;
            b.apex = 2.6f + Vector3.Distance(from, to) * 0.08f;
            if (s_ballMat == null) { s_ballMat = Level2Arena.Lit("M_L5_SandBall", new Color(0.86f, 0.66f, 0.44f), 0.05f); s_ballMat.mainTexture = L5Art.TitanTex; }
            var bl = L5Art.Prim(PrimitiveType.Sphere, go.transform, "Ball", Vector3.zero, Vector3.one * 0.62f, s_ballMat);
            L5Art.NoShadow(bl);
            b.ball = bl.transform;
            var rg = L5Art.SpiralQuad(null, new Vector3(to.x, 0.04f, to.z), 1.9f, L5Art.Warn);
            b.ring = rg;
            go.transform.position = from;
            s_all.Add(b);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayRoar(from, 0.25f);
        }

        private void OnDestroy()
        {
            s_all.Remove(this);
            if (ring != null) Destroy(ring.gameObject);
        }

        public static bool TryBulletHit(Vector3 p, float step)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null) continue;
                Vector3 c = b.transform.position;
                if (c.y > 2.4f) continue;   // too high to hit
                if (Mathf.Abs(c.x - p.x) > 0.45f) continue;
                if (c.z + 0.45f < p.z || c.z - 0.45f > p.z + step) continue;
                b.Burst(false);
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            t += Time.deltaTime / dur;
            float k = Mathf.Clamp01(t);
            Vector3 q = Vector3.Lerp(from, to, k);
            q.y = Mathf.Lerp(from.y, 0.3f, k) + Mathf.Sin(k * Mathf.PI) * apex;
            transform.position = q;
            if (ball != null) ball.Rotate(Vector3.right, 540f * Time.deltaTime, Space.Self);
            if (Time.frameCount % 3 == 0) L5Fx.Puff(q, 1, 0.1f, 0.2f, L5Art.SandPuffColor, 0.35f);   // sand trail
            if (ring != null)
            {
                float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 18f);
                ring.localScale = new Vector3(1.9f * pulse * (0.6f + 0.4f * k), 1.9f * pulse * (0.6f + 0.4f * k), 1f);
            }
            if (k >= 1f) Burst(true);
        }

        private void Burst(bool landed)
        {
            Vector3 at = transform.position;
            L5Fx.Puff(new Vector3(at.x, 0.2f, at.z), landed ? 16 : 10, landed ? 1.0f : 0.6f, 1.6f, L5Art.SandPuffColor, landed ? 1.1f : 0.7f);
            if (landed)
            {
                var leader = PlayerRunnerController.Instance;
                if (leader != null && !leader.IsDead)
                {
                    Vector3 lp = leader.transform.position;
                    if (Mathf.Abs(lp.x - to.x) < 1.15f && Mathf.Abs(lp.z - to.z) < 1.3f)
                        Level3Bridge.HurtTeam(lost, new Vector3(to.x, 0f, to.z), 0.2f);
                }
                MobControl.Audio.ZombieSoundManager.Instance?.PlayLand(0.6f);
                Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(0.1f);
            }
            Destroy(gameObject);
        }
    }
}
