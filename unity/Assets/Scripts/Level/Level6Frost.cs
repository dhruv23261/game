using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using MobControl.Combat;
using MobControl.UI;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 6 — "FROZEN AVALANCHE PASS" (content level 7).
    //
    //  ACT 1  Snow run with an AVALANCHE chasing from behind: math gates, rolling snowballs (shoot to shrink),
    //         slippery ice (pushes the squad sideways), deep snow (slows you: the avalanche gains), frozen
    //         soldiers (shoot the ice = they join).
    //  ACT 2  The frozen gate: hold the line while the horde walks out of a great ice arch.
    //  ACT 3  FROST GIANT (Level6Giant.cs): ground slam ice spikes, falling ice, enrages at half HP, shatters.
    //
    //  Generic helpers shared with Level 5: L5Art.Prim / SpiralQuad, L5Fx particles, L5Drift.
    //  No per-frame allocations.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class Level6Frost
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.8f, -6.7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(35f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.6f;

        public static bool IsActive { get; private set; }

        private static GameObject s_course;
        private static float s_slowUntil;

        /// <summary>The squad is wading through deep snow: the run slows down.</summary>
        public static bool Slowed => Time.time < s_slowUntil;

        public static void Wade() => s_slowUntil = Time.time + 0.12f;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (on) L6Snowfall.Ensure();
            else
            {
                ResetRun();
                L6Snowfall.Kill();
            }
        }

        public static void ResetRun()
        {
            s_slowUntil = 0f;
            Level4Graveyard.RestoreSquad();   // the snowmobile intro hides/freezes the squad: never leave it that way
            L6Snowmobile.ClearAll();
            L6FrozenSoldier.ClearRegistry();
            L6Snowball.ClearAll();
            L6Avalanche.Kill();
            L6Giant.ClearAll();
            L7Yeti.ClearAll();                // the 3 yetis before the Frost Giant
            L6IceFall.ClearAll();
            L6SpikeWave.ClearAll();
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
            if (IsActive) L6Snowfall.Ensure();
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        /// <summary>Bullet routing for every Level 6 target (called from Level2Arena.TryBulletHit).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return L6Snowball.TryBulletHit(p, step, damage) || L6FrozenSoldier.TryBulletHit(p, step, damage) ||
                   L6Giant.TryBulletHit(p, step, damage) || L7Yeti.TryBulletHit(p, step, damage);
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            if (!IsActive) return;
            L6Giant.BlastNear(at, radius);
        }

        /// <summary>Quiet loss for the avalanche: soldiers at the back get buried one by one.</summary>
        public static void BurySoldiers(int n, Vector3 at)
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead || n <= 0) return;
            int left = n;
            if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(n);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * 0.1f)));
            L5Fx.Puff(at + Vector3.up * 0.3f, 6, 0.7f, 1.4f, L6Art.SnowPuff, 0.9f);
        }

        public static void Shake(float k) => Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(k);
        public static void Pop(string text) => ZombieRunnerUIManager.Instance?.ShowMultiplierPop(text);

        // ───────────────────────── road + roadside ─────────────────────────

        /// <summary>Level 6 rides on the same frozen-lake ice road as Level 7.</summary>
        public static Material FloorMaterial => Level7Lake.FloorMaterial;

        /// <summary>Both sides of one 30 m road segment: the Level 7 lakeside (lake ice, snow berm, lamps, crystals, floes, peaks).</summary>
        public static void BuildSegmentSides(Transform root, float segLen) => Level7Lake.BuildSegmentSides(root, segLen);
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  ART: materials, generated textures, Meshy props (with primitive fallbacks)
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L6Art
    {
        public static readonly Color SnowPuff = new Color(0.96f, 0.98f, 1f, 0.8f);
        public static readonly Color IceChip = new Color(0.62f, 0.88f, 1f, 1f);

        private static Material s_road, s_snow, s_snowBright, s_ice, s_iceClear, s_iceSheet, s_rock, s_warn, s_arrow,
                                s_metal, s_skin, s_cloth, s_helmet, s_spike;
        private static Texture2D s_snowTex;
        private static Mesh s_cone;

        public static Material Snow => s_snow != null ? s_snow : (s_snow = Tiled(Level2Arena.Lit("M_L6_Snow", new Color(0.93f, 0.96f, 1f), 0.12f), SnowTex, 3f));
        public static Material SnowBright => s_snowBright != null ? s_snowBright : (s_snowBright = Tiled(Level2Arena.Lit("M_L6_SnowBright", Color.white, 0.05f), SnowTex, 1f));
        public static Material Ice => s_ice != null ? s_ice : (s_ice = Level2Arena.Lit("M_L6_Ice", new Color(0.55f, 0.82f, 0.98f), 0.85f, 0.1f));
        public static Material Spike => s_spike != null ? s_spike : (s_spike = Level2Arena.Lit("M_L6_Spike", new Color(0.72f, 0.93f, 1f), 0.8f, 0.05f));
        public static Material IceClear => s_iceClear != null ? s_iceClear : (s_iceClear = Level2Arena.Unlit("M_L6_IceClear", new Color(0.55f, 0.85f, 1f, 0.36f)));
        public static Material IceSheet => s_iceSheet != null ? s_iceSheet : (s_iceSheet = Level2Arena.Lit("M_L6_IceSheet", new Color(0.34f, 0.68f, 0.92f), 0.95f, 0.25f));
        public static Material Arrow => s_arrow != null ? s_arrow : (s_arrow = Level2Arena.Unlit("M_L6_Arrow", new Color(1f, 1f, 1f, 0.75f)));
        public static Material Rock => s_rock != null ? s_rock : (s_rock = Level2Arena.Lit("M_L6_Rock", new Color(0.42f, 0.48f, 0.58f), 0.08f));
        public static Material Warn => s_warn != null ? s_warn : (s_warn = Level2Arena.Unlit("M_L6_Warn", new Color(1f, 0.14f, 0.1f, 0.4f)));
        public static Material Metal => s_metal != null ? s_metal : (s_metal = Level2Arena.Lit("M_L6_Metal", new Color(0.24f, 0.22f, 0.22f), 0.35f, 0.6f));
        public static Material Skin => s_skin != null ? s_skin : (s_skin = Level2Arena.Lit("M_L6_Skin", new Color(0.82f, 0.74f, 0.74f), 0.1f));
        public static Material Cloth => s_cloth != null ? s_cloth : (s_cloth = Level2Arena.Lit("M_L6_Cloth", new Color(0.16f, 0.4f, 0.86f), 0.15f));
        public static Material Helmet => s_helmet != null ? s_helmet : (s_helmet = Level2Arena.Lit("M_L6_Helmet", new Color(0.12f, 0.24f, 0.5f), 0.4f, 0.2f));

        /// <summary>Trodden snow road: pale blue-white mottling, two packed ruts, ice glints.</summary>
        public static Material Road
        {
            get
            {
                if (s_road != null) return s_road;
                const int S = 256;
                var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L6_Road", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color a = new Color(0.68f, 0.77f, 0.87f), b = new Color(0.85f, 0.9f, 0.96f), rut = new Color(0.52f, 0.63f, 0.77f);
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float u = x / (float)S, v = y / (float)S;
                        float n = Fbm(u, v, 71);
                        Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 1.4f - 0.2f));
                        float rutK = Mathf.Max(1f - Mathf.Abs(u - 0.3f) / 0.08f, 1f - Mathf.Abs(u - 0.7f) / 0.08f);
                        if (rutK > 0f) c = Color.Lerp(c, rut, Mathf.Clamp01(rutK) * (0.35f + 0.4f * Fbm(u, v, 88)));
                        int h = Hash(x, y, 72);
                        if (h > 985) c = Color.white;
                        else if (h < 12) c *= 0.84f;
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply(true, true);
                s_road = Level2Arena.Lit("M_L6_Road", Color.white, 0.25f);
                s_road.mainTexture = tex;
                return s_road;
            }
        }

        private static Texture2D SnowTex
        {
            get
            {
                if (s_snowTex != null) return s_snowTex;
                const int S = 128;
                s_snowTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_L6_Snow", wrapMode = TextureWrapMode.Repeat };
                var px = new Color32[S * S];
                Color a = new Color(0.82f, 0.88f, 0.96f), b = Color.white;
                for (int y = 0; y < S; y++)
                    for (int x = 0; x < S; x++)
                    {
                        float n = Fbm(x / (float)S, y / (float)S, 61);
                        Color c = Color.Lerp(a, b, Mathf.Clamp01(n * 1.5f - 0.2f));
                        if (Hash(x, y, 62) < 25) c *= 0.93f;
                        c.a = 1f;
                        px[y * S + x] = c;
                    }
                s_snowTex.SetPixels32(px);
                s_snowTex.Apply(true, true);
                return s_snowTex;
            }
        }

        private static Material Tiled(Material m, Texture2D t, float tiling)
        {
            m.mainTexture = t;
            m.mainTextureScale = new Vector2(tiling, tiling);
            return m;
        }

        private static int Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0x7fffffff) % 1000;
            }
        }

        // periodic value noise (tiles seamlessly)
        private static float PNoise(float u, float v, int cells, int seed)
        {
            float x = u * cells, y = v * cells;
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            int ax = x0 % cells, ay = y0 % cells, bx = (ax + 1) % cells, by = (ay + 1) % cells;
            float a = Hash(ax, ay, seed), b = Hash(bx, ay, seed), c = Hash(ax, by, seed), d = Hash(bx, by, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) / 999f;
        }

        private static float Fbm(float u, float v, int seed)
            => PNoise(u, v, 4, seed) * 0.5f + PNoise(u, v, 8, seed + 1) * 0.3f + PNoise(u, v, 16, seed + 2) * 0.2f;

        /// <summary>A 7-sided unit cone (base at y=0, tip at y=1): ice spikes, peaks, icicles.</summary>
        public static Mesh Cone
        {
            get
            {
                if (s_cone != null) return s_cone;
                const int N = 7;
                var v = new Vector3[N * 3];
                var t = new int[N * 3];
                for (int i = 0; i < N; i++)
                {
                    float a0 = i / (float)N * Mathf.PI * 2f, a1 = (i + 1) / (float)N * Mathf.PI * 2f;
                    v[i * 3] = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                    v[i * 3 + 1] = Vector3.up;
                    v[i * 3 + 2] = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                    t[i * 3] = i * 3; t[i * 3 + 1] = i * 3 + 1; t[i * 3 + 2] = i * 3 + 2;
                }
                s_cone = new Mesh { name = "L6_Cone", vertices = v, triangles = t };
                s_cone.RecalculateNormals();
                s_cone.RecalculateBounds();
                return s_cone;
            }
        }

        public static GameObject ConeAt(Transform parent, Vector3 pos, float width, float height, Material m, Quaternion? rot = null)
        {
            var go = new GameObject("Cone");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = new Vector3(width, height, width);
            go.AddComponent<MeshFilter>().sharedMesh = Cone;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off;
            MobControl.Core.MobilePerformance.EnableInstancing(m);
            return go;
        }

        // ── Meshy props: Resources/Level6/<Name>/<Name>.obj + <Name>_Mat0.jpg ──
        private class Model { public GameObject prefab; public Material mat; public Bounds bounds; }
        private static readonly Dictionary<string, Model> s_models = new Dictionary<string, Model>();

        private static Model Load(string name)
        {
            if (s_models.TryGetValue(name, out var m)) return m;
            m = new Model();
            // a name with a folder in it ("Level7/IceWolf/IceWolf") is already the full Resources path
            string path = name.IndexOf('/') >= 0 ? name : "Level6/" + name + "/" + name;
            m.prefab = Resources.Load<GameObject>(path);
            if (m.prefab != null)
            {
                bool any = false;
                foreach (var mf in m.prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mf.sharedMesh == null) continue;
                    if (!any) { m.bounds = mf.sharedMesh.bounds; any = true; } else m.bounds.Encapsulate(mf.sharedMesh.bounds);
                }
                if (!any) m.prefab = null;
                var tex = Resources.Load<Texture2D>(path + "_Mat0");
                m.mat = Level2Arena.Lit("M_L6_" + name, Color.white, 0.2f);
                m.mat.mainTexture = tex;
                MobControl.Core.MobilePerformance.EnableInstancing(m.mat);
            }
            s_models[name] = m;
            return m;
        }

        /// <summary>Places a model standing on <paramref name="pos"/>, scaled evenly so that its height
        /// (or width, with <paramref name="byWidth"/>) is <paramref name="size"/> metres. Null if missing.</summary>
        public static GameObject Place(string name, Transform parent, Vector3 pos, float size, float yaw, bool byWidth = false, bool shadows = false)
        {
            var m = Load(name);
            if (m.prefab == null) return null;
            var root = new GameObject("L6_" + name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = pos;
            root.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            var go = Object.Instantiate(m.prefab, root.transform);
            float native = byWidth ? Mathf.Max(m.bounds.size.x, m.bounds.size.z) : m.bounds.size.y;
            float k = size / Mathf.Max(0.001f, native);
            go.transform.localScale = Vector3.one * k;
            go.transform.localPosition = -new Vector3(m.bounds.center.x, m.bounds.min.y, m.bounds.center.z) * k;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = m.mat;
                r.receiveShadows = false;
                if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
            }
            return root;
        }

        public static void Pine(Transform parent, Vector3 pos, float height, float yaw)
        {
            if (Place("SnowPine", parent, pos, height, yaw) != null) return;
            var root = new GameObject("L6_PineFb").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, root, "Trunk", new Vector3(0f, height * 0.12f, 0f), new Vector3(0.28f, height * 0.12f, 0.28f), Metal));
            for (int i = 0; i < 3; i++)
                ConeAt(root, new Vector3(0f, height * (0.18f + 0.24f * i), 0f), height * (0.56f - 0.13f * i), height * 0.38f, SnowBright);
        }

        public static void Crystals(Transform parent, Vector3 pos, float height, float yaw)
        {
            if (Place("IceCrystals", parent, pos, height, yaw) != null) return;
            var root = new GameObject("L6_CrystalsFb").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            ConeAt(root, Vector3.zero, height * 0.5f, height, Ice);
            ConeAt(root, new Vector3(0.3f, 0f, 0.1f), height * 0.35f, height * 0.7f, Spike, Quaternion.Euler(0f, 0f, -28f));
            ConeAt(root, new Vector3(-0.28f, 0f, -0.1f), height * 0.3f, height * 0.6f, Spike, Quaternion.Euler(0f, 0f, 32f));
        }

        public static void Peak(Transform parent, Vector3 pos, float scale, float yaw)
        {
            var root = new GameObject("L6_Peak").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            root.localScale = Vector3.one * scale;
            root.localRotation = Quaternion.Euler(0f, yaw, 0f);
            ConeAt(root, Vector3.zero, 13f, 10f, Rock);
            ConeAt(root, new Vector3(0f, 6.05f, 0f), 5.4f, 4.15f, SnowBright);      // snow cap over the tip
            ConeAt(root, new Vector3(4.6f, 0f, 2f), 7f, 6f, Rock);
            ConeAt(root, new Vector3(4.6f, 3.65f, 2f), 2.9f, 2.5f, SnowBright);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SNOWFALL — camera-mounted flakes
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6Snowfall : MonoBehaviour
    {
        private static L6Snowfall s_inst;
        private Camera boundCam;
        private ParticleSystem flakes;
        private Material mat;

        public static void Ensure()
        {
            if (s_inst == null) s_inst = new GameObject("L6_Snowfall").AddComponent<L6Snowfall>();
        }

        public static void Kill()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        /// <summary>The weather clears for the ending.</summary>
        public static void Clearing()
        {
            if (s_inst == null || s_inst.flakes == null) return;
            var em = s_inst.flakes.emission;
            em.rateOverTime = 0f;
        }

        private void OnDestroy()
        {
            if (flakes != null) Destroy(flakes.gameObject);
            if (mat != null) Destroy(mat);
            if (s_inst == this) s_inst = null;
        }

        private void Update()
        {
            var cam = Camera.main;
            if (cam == null || cam == boundCam) return;
            boundCam = cam;
            if (flakes != null) Destroy(flakes.gameObject);

            var go = new GameObject("L6_Flakes");
            go.transform.SetParent(cam.transform, false);
            go.transform.localPosition = new Vector3(2f, 6f, 11f);
            flakes = go.AddComponent<ParticleSystem>();
            flakes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = flakes.main;
            main.loop = true;
            main.maxParticles = 200;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(2.6f, 3.6f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.13f);
            main.startColor = new Color(1f, 1f, 1f, 0.9f);
            main.prewarm = true;
            var shape = flakes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(16f, 1f, 16f);
            var vel = flakes.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(-1.8f, -0.6f);
            vel.y = new ParticleSystem.MinMaxCurve(-4.2f, -2.6f);
            vel.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
            var em = flakes.emission; em.rateOverTime = 55f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (mat == null) mat = new Material(Shader.Find("Sprites/Default")) { name = "M_L6_Flake", mainTexture = Level2Arena.SoftDot };
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            flakes.Play();
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  COURSE
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6Course : MonoBehaviour
    {
        public static L6Course Build(float worldStartZ)
        {
            var go = new GameObject("L6_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level6Frost.RegisterCourse(go);
            return go.AddComponent<L6Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  AVALANCHE — a rolling wall of snow behind the squad. It rests just at the bottom of the screen;
    //  deep snow and snowball hits let it catch up, and then it buries soldiers.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6Avalanche : MonoBehaviour
    {
        private static L6Avalanche s_inst;

        private const float REST = 3.1f, DANGER = 1.7f, MIN_GAP = 0.9f;
        private const int BALLS = 30;

        private float gap = 8f, buryAcc, rumbleT, warnT, t;
        private bool leaving;
        private readonly Transform[] balls = new Transform[BALLS];
        private readonly Vector3[] home = new Vector3[BALLS];
        private readonly float[] size = new float[BALLS];

        public static void Begin()
        {
            Kill();
            var go = new GameObject("L6_Avalanche");
            s_inst = go.AddComponent<L6Avalanche>();
            s_inst.Build();
        }

        public static void Kill()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        /// <summary>It lunges <paramref name="metres"/> closer.</summary>
        public static void Surge(float metres)
        {
            if (s_inst == null || s_inst.leaving) return;
            s_inst.gap = Mathf.Max(MIN_GAP, s_inst.gap - metres);
        }

        /// <summary>The squad reached the pass: it stops and falls away behind.</summary>
        public static void Retreat()
        {
            if (s_inst != null) s_inst.leaving = true;
        }

        private void Build()
        {
            for (int i = 0; i < BALLS; i++)
            {
                int row = i / 10, col = i % 10;
                size[i] = Random.Range(1.1f, 1.7f) + row * 0.35f;
                home[i] = new Vector3(-4.5f + col * 1.0f + (row % 2) * 0.5f + Random.Range(-0.2f, 0.2f),
                                      row * 0.28f, -0.7f - row * 1.0f + Random.Range(-0.25f, 0.25f));
                var b = L5Art.Prim(PrimitiveType.Sphere, transform, "Clod", home[i], Vector3.one * size[i], L6Art.SnowBright);
                L5Art.NoShadow(b);
                balls[i] = b.transform;
            }
            transform.position = new Vector3(0f, 0f, Level2Arena.LeaderZ - gap);
        }

        private void OnDestroy() { if (s_inst == this) s_inst = null; }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;

            if (leaving)
            {
                gap += 5f * dt;
                if (gap > 14f) { Destroy(gameObject); return; }
            }
            else if (Level6Frost.Slowed) gap = Mathf.Max(MIN_GAP, gap - 1.5f * dt);
            else gap = Mathf.MoveTowards(gap, REST, (gap < REST ? 0.4f : 1.1f) * dt);

            float lz = Level2Arena.LeaderZ;
            transform.position = new Vector3(0f, 0f, lz - gap);
            for (int i = 0; i < BALLS; i++)
            {
                float a = t * (5f + (i % 5)) + i * 1.7f;
                balls[i].localPosition = home[i] + new Vector3(Mathf.Sin(a * 0.6f) * 0.18f, Mathf.Abs(Mathf.Sin(a)) * 0.3f, Mathf.Cos(a) * 0.2f);
                float s = size[i] * (1f + 0.1f * Mathf.Sin(a * 1.3f));
                balls[i].localScale = new Vector3(s, s, s);
            }
            // spray thrown off the crest
            L5Fx.Puff(new Vector3(Random.Range(-4.2f, 4.2f), 0.7f, lz - gap - 0.2f), 1, 0.4f, 1.8f, L6Art.SnowPuff, 1.1f);

            if (leaving) return;
            rumbleT -= dt;
            if (rumbleT <= 0f)
            {
                rumbleT = 0.5f;
                if (gap < REST + 0.4f) Level6Frost.Shake(gap < DANGER ? 0.12f : 0.035f);
            }

            warnT -= dt;
            if (gap < DANGER)
            {
                if (warnT <= 0f) { warnT = 4f; Level6Frost.Pop("AVALANCHE!\n<size=55%>KEEP MOVING!</size>"); }
                buryAcc += dt;
                if (buryAcc >= 0.45f)
                {
                    buryAcc = 0f;
                    var leader = PlayerRunnerController.Instance;
                    float x = leader != null ? leader.transform.position.x : 0f;
                    Level6Frost.BurySoldiers(1, new Vector3(x + Random.Range(-0.8f, 0.8f), 0f, lz - 0.8f));
                }
            }
            else buryAcc = 0f;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SNOWBALL — rolls down the road. Shooting shrinks it; a hit costs soldiers by its size.
    //  In the arena it also flattens zombies on the way.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6Snowball : MonoBehaviour
    {
        private static readonly List<L6Snowball> s_all = new List<L6Snowball>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float R_MIN = 0.45f, R_MAX = 1.05f;
        private int hp, maxHp, shownHp = -1;
        private float speed, radius = R_MAX, roll, flash;
        private bool crush, active, done;
        private Transform ball;
        private TextMeshPro label;
        private Renderer[] rends;
        private MaterialPropertyBlock mpb;

        public static L6Snowball Spawn(Transform parent, Vector3 localPos, int hp, float speed, bool crushHorde)
        {
            var go = new GameObject("L6_Snowball");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var s = go.AddComponent<L6Snowball>();
            s.hp = s.maxHp = Mathf.Max(4, hp);
            s.speed = speed;
            s.crush = crushHorde;
            s.mpb = new MaterialPropertyBlock();
            s.ball = new GameObject("Ball").transform;
            s.ball.SetParent(go.transform, false);
            L5Art.Prim(PrimitiveType.Sphere, s.ball, "Core", Vector3.zero, Vector3.one * 2f, L6Art.SnowBright);
            // embedded ice chunks make the rolling readable
            for (int i = 0; i < 7; i++)
            {
                Vector3 d = Quaternion.Euler(i * 51f, i * 103f, 0f) * Vector3.forward;
                L5Art.Prim(PrimitiveType.Cube, s.ball, "Chunk", d * 0.9f, Vector3.one * 0.34f, L6Art.Ice, Quaternion.Euler(i * 40f, i * 25f, 15f));
            }
            s.rends = s.ball.GetComponentsInChildren<Renderer>(true);
            foreach (var r in s.rends) r.receiveShadows = false;
            s.label = Level2Arena.Label(go.transform, new Vector3(0f, 2.5f, 0f), new Vector2(1.5f, 0.6f), "", Color.white, new Color32(0, 45, 90, 255));
            s.label.gameObject.AddComponent<L3FaceCamera>();
            s.Shape();
            s_all.Add(s);
            return s;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var s = s_all[i];
                if (s == null || s.done) continue;
                Vector3 c = s.transform.position;
                if (Mathf.Abs(c.x - p.x) > s.radius) continue;
                float front = c.z - s.radius;
                if (c.z + s.radius < p.z || front > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.3f, s.radius * 1.6f), front));
                s.hp -= Mathf.Max(1, damage);
                s.flash = 1f;
                if (s.hp <= 0) s.Burst(false);
                else s.Shape();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Shape()
        {
            radius = Mathf.Lerp(R_MIN, R_MAX, hp / (float)maxHp);
            ball.localScale = Vector3.one * radius;
            ball.localPosition = new Vector3(0f, radius * 0.92f, 0f);
        }

        private void Burst(bool onTeam)
        {
            done = true;
            Vector3 c = transform.position + Vector3.up * radius;
            L5Fx.Puff(c, onTeam ? 18 : 12, radius, 1.8f, L6Art.SnowPuff, 1.1f);
            L5Fx.Grains(c, 16, 5f, Color.white, 0.14f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieDie(true, c, true);
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done || !Level2Arena.Running) return;
            float dt = Time.deltaTime;
            float lz = Level2Arena.LeaderZ;
            float dz = transform.position.z - lz;
            if (!active)
            {
                if (dz > 26f) return;
                active = true;
            }
            transform.position += Vector3.back * (speed * dt);
            roll -= (speed + Level2Arena.RoadSpeed) * dt / Mathf.Max(0.3f, radius) * Mathf.Rad2Deg;
            ball.localRotation = Quaternion.Euler(roll, 0f, 0f);
            if (Time.frameCount % 3 == 0) L5Fx.Puff(transform.position + Vector3.forward * radius, 1, radius * 0.5f, 0.7f, L6Art.SnowPuff, 0.7f);
            if (hp != shownHp) { shownHp = hp; label.text = hp.ToString(); }
            if (flash > 0f)
            {
                flash = Mathf.MoveTowards(flash, 0f, dt * 8f);
                mpb.SetColor("_Color", Color.Lerp(Color.white, new Color(0.65f, 0.85f, 1.15f), flash));
                for (int i = 0; i < rends.Length; i++) if (i == 0 && rends[i] != null) rends[i].SetPropertyBlock(mpb);
            }

            if (crush && MobControl.Crowd.HordeCrowd.Instance != null) MobControl.Crowd.HordeCrowd.Instance.KillInRadius(transform.position, radius);

            if (dz <= radius * 0.6f + 0.2f)
            {
                float x = transform.position.x;
                if (dz > -0.8f && Level3Bridge.SquadOverlap(x - radius, x + radius) > 0.12f)
                {
                    Level3Bridge.HurtTeam(Mathf.CeilToInt(radius * 5f), new Vector3(x, 0f, lz), 0.25f);
                    L6Avalanche.Surge(0.9f);
                    Level6Frost.Shake(0.28f);
                    Level6Frost.Pop("SNOWBALL!");
                    Burst(true);
                }
                else if (dz < -3.5f) { done = true; Destroy(gameObject); }
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FROZEN SOLDIER — a comrade locked in an ice block. Shoot the ice: soldiers join (+N).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6FrozenSoldier : MonoBehaviour
    {
        private static readonly List<L6FrozenSoldier> s_all = new List<L6FrozenSoldier>();
        public static void ClearRegistry() => s_all.Clear();

        private int hp, reward, shownHp = -1;
        private float flash, t;
        private bool done;
        private Transform body;
        private TextMeshPro hpText;

        public static L6FrozenSoldier Spawn(Transform parent, Vector3 localPos, int hp, int reward)
        {
            var go = new GameObject("L6_FrozenSoldier");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var f = go.AddComponent<L6FrozenSoldier>();
            f.hp = Mathf.Max(3, hp);
            f.reward = Mathf.Max(1, reward);
            f.body = new GameObject("Body").transform;
            f.body.SetParent(go.transform, false);

            L5Art.Prim(PrimitiveType.Capsule, f.body, "LegL", new Vector3(-0.15f, 0.34f, 0f), new Vector3(0.22f, 0.32f, 0.22f), L6Art.Helmet);
            L5Art.Prim(PrimitiveType.Capsule, f.body, "LegR", new Vector3(0.15f, 0.34f, 0f), new Vector3(0.22f, 0.32f, 0.22f), L6Art.Helmet);
            L5Art.Prim(PrimitiveType.Capsule, f.body, "Torso", new Vector3(0f, 0.9f, 0f), new Vector3(0.52f, 0.36f, 0.38f), L6Art.Cloth);
            L5Art.Prim(PrimitiveType.Capsule, f.body, "ArmL", new Vector3(-0.34f, 1.05f, -0.08f), new Vector3(0.15f, 0.3f, 0.15f), L6Art.Cloth, Quaternion.Euler(40f, 0f, -30f));
            L5Art.Prim(PrimitiveType.Capsule, f.body, "ArmR", new Vector3(0.36f, 1.28f, -0.04f), new Vector3(0.15f, 0.3f, 0.15f), L6Art.Cloth, Quaternion.Euler(0f, 0f, -35f));
            L5Art.Prim(PrimitiveType.Sphere, f.body, "Head", new Vector3(0f, 1.42f, 0f), Vector3.one * 0.36f, L6Art.Skin);
            L5Art.Prim(PrimitiveType.Sphere, f.body, "Helmet", new Vector3(0f, 1.54f, 0f), new Vector3(0.46f, 0.28f, 0.46f), L6Art.Helmet);
            var block = L5Art.Prim(PrimitiveType.Cube, f.body, "Ice", new Vector3(0f, 0.98f, 0f), new Vector3(1.05f, 1.95f, 0.85f), L6Art.IceClear);
            L5Art.NoShadow(block);
            L6Art.ConeAt(f.body, new Vector3(-0.5f, 0f, -0.35f), 0.4f, 0.75f, L6Art.Spike, Quaternion.Euler(-10f, 0f, 22f));
            L6Art.ConeAt(f.body, new Vector3(0.52f, 0f, 0.25f), 0.45f, 0.95f, L6Art.Spike, Quaternion.Euler(8f, 0f, -20f));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Base", Vector3.zero, new Vector3(1.6f, 0.28f, 1.3f), L6Art.SnowBright));

            var rewardLbl = Level2Arena.Label(go.transform, new Vector3(0f, 2.75f, 0f), new Vector2(1.6f, 0.65f), "+" + f.reward, new Color(0.45f, 1f, 0.55f), new Color32(0, 60, 20, 255));
            rewardLbl.gameObject.AddComponent<L3FaceCamera>();
            f.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.28f, 0f), new Vector2(1.1f, 0.42f), "", Color.white, new Color32(0, 45, 90, 255));
            f.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(f);
            return f;
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var f = s_all[i];
                if (f == null || f.done) continue;
                Vector3 c = f.transform.position;
                if (Mathf.Abs(c.x - p.x) > 0.6f) continue;
                if (c.z + 0.45f < p.z || c.z - 0.45f > p.z + step) continue;
                if (c.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.4f, 1.6f), c.z - 0.45f));
                f.hp -= Mathf.Max(1, damage);
                f.flash = 1f;
                if (f.hp <= 0) f.Free();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Free()
        {
            done = true;
            Vector3 c = transform.position + Vector3.up;
            L5Fx.Grains(c, 24, 5.5f, L6Art.IceChip, 0.13f);
            L5Fx.Puff(c, 8, 0.6f, 1.2f, L6Art.SnowPuff, 0.9f);
            for (int i = 0; i < 5; i++) L2Debris.Spawn(c, L6Art.IceChip, 0.2f, 5.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayGatePass();
            if (PowerStripManager.Instance != null) PowerStripManager.Instance.AddReserve(reward);
            Level6Frost.Pop("+" + reward + " RESCUED!");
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
                body.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 60f) * 4f * flash);
            }
            if (transform.position.z < Level2Arena.LeaderZ - 3f) { done = true; Destroy(gameObject); }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SLIPPERY ICE — a glossy sheet that pushes the squad sideways (arrows show where).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6IcePatch : MonoBehaviour
    {
        private float halfW, halfL, push;
        private bool warned;

        public static void Build(Transform parent, Vector3 localPos, float width, float length, float push)
        {
            var go = new GameObject("L6_IcePatch");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var p = go.AddComponent<L6IcePatch>();
            p.halfW = width * 0.5f;
            p.halfL = length * 0.5f;
            p.push = push;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, go.transform, "Sheet", new Vector3(0f, 0.02f, 0f), new Vector3(width, length, 1f), L6Art.IceSheet, Quaternion.Euler(90f, 0f, 0f)));
            float dir = Mathf.Sign(push);
            for (float z = -p.halfL + 0.9f; z < p.halfL - 0.4f; z += 1.5f)
            {
                // a chevron pointing the way the ice throws you
                for (int s = -1; s <= 1; s += 2)
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, go.transform, "Arrow", new Vector3(0f, 0.035f, z + s * 0.2f), new Vector3(0.75f, 0.16f, 1f), L6Art.Arrow,
                                              Quaternion.Euler(90f, s * dir * 35f, 0f)));
            }
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            Vector3 p = transform.position;
            float lz = Level2Arena.LeaderZ;
            if (Mathf.Abs(p.z - lz) <= halfL && Level3Bridge.SquadOverlap(p.x - halfW, p.x + halfW) > 0.2f)
            {
                leader.TargetX += push * Time.deltaTime;
                if (!warned) { warned = true; Level6Frost.Pop("SLIPPERY ICE!"); }
                if (Time.frameCount % 4 == 0) L5Fx.Grains(new Vector3(leader.transform.position.x, 0.1f, lz), 2, 2.5f, L6Art.IceChip, 0.08f);
            }
            else if (p.z < lz - halfL - 4f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  DEEP SNOW — wading slows the run, so the avalanche gains. Go around it.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L6DeepSnow : MonoBehaviour
    {
        private float radius;
        private bool warned;

        public static void Build(Transform parent, Vector3 localPos, float radius)
        {
            var go = new GameObject("L6_DeepSnow");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<L6DeepSnow>().radius = radius;
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Mound", new Vector3(0f, -0.05f, 0f), new Vector3(radius * 2.2f, 0.45f, radius * 2.6f), L6Art.SnowBright));
            for (int i = 0; i < 6; i++)
            {
                float a = i * 1.1f;
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, go.transform, "Lump",
                    new Vector3(Mathf.Cos(a) * radius * 0.65f, 0.14f, Mathf.Sin(a) * radius * 0.8f), new Vector3(0.6f, 0.34f, 0.55f), L6Art.SnowBright));
            }
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            Vector3 p = transform.position;
            float lz = Level2Arena.LeaderZ;
            if (Mathf.Abs(p.z - lz) <= radius * 1.15f && Level3Bridge.SquadOverlap(p.x - radius, p.x + radius) > 0.25f)
            {
                Level6Frost.Wade();
                if (!warned) { warned = true; Level6Frost.Pop("DEEP SNOW!\n<size=55%>IT SLOWS YOU DOWN</size>"); }
                if (Time.frameCount % 3 == 0) L5Fx.Puff(new Vector3(PlayerRunnerController.Instance.transform.position.x, 0.15f, lz), 2, 0.8f, 1.2f, L6Art.SnowPuff, 0.7f);
            }
            else if (p.z < lz - 8f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FROZEN GATE — the hold arena's set: the great ice arch the horde walks out of, crystals and pines.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L6Pass
    {
        public static void Build(Transform course, float localZ, float archAhead)
        {
            var root = new GameObject("L6_Pass").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ);

            if (L6Art.Place("IceArch", root, new Vector3(0f, -0.15f, archAhead), 12.5f, 180f, true, true) == null)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    L5Art.Prim(PrimitiveType.Cube, root, "ArchPillar", new Vector3(s * 4.5f, 3.2f, archAhead), new Vector3(2f, 6.4f, 1.8f), L6Art.Rock);
                    L6Art.ConeAt(root, new Vector3(s * 4.5f, 6.4f, archAhead), 2.6f, 2.2f, L6Art.SnowBright);
                }
                L5Art.Prim(PrimitiveType.Cube, root, "ArchTop", new Vector3(0f, 6.9f, archAhead), new Vector3(11f, 1.3f, 1.7f), L6Art.Rock);
                L5Art.Prim(PrimitiveType.Cube, root, "ArchSnow", new Vector3(0f, 7.75f, archAhead), new Vector3(11.2f, 0.45f, 1.9f), L6Art.SnowBright);
                for (int i = 0; i < 9; i++)
                    L6Art.ConeAt(root, new Vector3(-3.2f + i * 0.8f, 6.25f, archAhead - 0.7f), 0.3f, 0.7f + 0.35f * (i % 3), L6Art.Spike, Quaternion.Euler(180f, 0f, 0f));
            }
            L6Art.Crystals(root, new Vector3(-4.3f, 0.2f, 4f), 1.7f, 20f);
            L6Art.Crystals(root, new Vector3(4.4f, 0.2f, 9f), 2.1f, 200f);
            L6Art.Crystals(root, new Vector3(-4.5f, 0.2f, 17f), 2.4f, 130f);
            L6Art.Crystals(root, new Vector3(4.3f, 0.2f, 22f), 1.8f, 300f);
        }
    }
}
