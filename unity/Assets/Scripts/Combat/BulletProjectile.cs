using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using MobControl.Crowd;
using MobControl.Gates;
using MobControl.Core;

namespace MobControl.Combat
{
    public class BulletProjectile : MonoBehaviour
    {
        [Header("Bullet Settings")]
        [SerializeField] private float speed = 48.0f;
        [SerializeField] private int damage = 3;
        [SerializeField] private float maxDistance = 75.0f;
        [SerializeField] private float lifeTime = 2.0f;
        [Header("Bullet Visuals")]
        [SerializeField] private bool overrideVisualScale = false;
        [SerializeField] private Vector3 bulletVisualScale = new Vector3(0.14f, 0.38f, 0.14f);

        private const string POOL_TAG = "Bullet";
        private const float BASE_RANGE = 30.0f;
        private const float L1_RANGE = 20.0f;
        private const float BASE_LIFETIME = 0.5f;
        private Vector3 spawnPosition;
        private float spawnTime;
        private float distanceTraveled = 0f;
        private HashSet<int> passedGateIds = new HashSet<int>();
        private bool isAlive = false;

        private static Material s_cachedTracerMat;
        private static MaterialPropertyBlock s_trailMpb;
        private Light[] glowLights;
        private MeshRenderer[] bodyMeshes;
        private static Material s_glowBulletMat;

        private void Awake()
        {
            EnsureTracerMaterial();
            EnsureVisualOrientation();
        }

        private void EnsureVisualOrientation()
        {
            Transform vChild = transform.Find("Visual_9mmBullet");
            if (vChild != null)
            {
                vChild.localRotation = Quaternion.identity;
                vChild.localPosition = new Vector3(0f, 0f, 0.11f);
            }
        }

        private void EnsureTracerMaterial()
        {
            TrailRenderer tr = GetComponent<TrailRenderer>();
            if (tr == null) return;

            if (tr.sharedMaterial == null || tr.sharedMaterial.shader == null || tr.sharedMaterial.shader.name == "Hidden/InternalErrorShader")
            {
                if (s_cachedTracerMat == null)
                {
                    Shader s = Shader.Find("ZombieSquad/BulletTracerTrail")
                        ?? Shader.Find("Universal Render Pipeline/Unlit")
                        ?? Shader.Find("Mobile/Particles/Additive")
                        ?? Shader.Find("Unlit/Color");

                    s_cachedTracerMat = new Material(s);
                    s_cachedTracerMat.name = "Runtime_TracerMat";
                    s_cachedTracerMat.color = Color.white;
                    s_cachedTracerMat.SetColor("_TintColor", new Color(1.0f, 0.62f, 0.22f, 1.0f));
                    s_cachedTracerMat.SetFloat("_Intensity", 2.2f);
#if UNITY_EDITOR
                    Texture2D tex = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/tex_bullet_tracer_strip.png");
                    if (tex != null) s_cachedTracerMat.mainTexture = tex;
#endif
                }
                tr.sharedMaterial = s_cachedTracerMat;
            }
        }

        // Bullet colours: both ORANGE (reference ad). Gun boost = a hotter, deeper orange (was purple/pink).
        private static readonly Color PurpleBoostColor = new Color(1.0f, 0.42f, 0.06f, 1.0f);
        private static readonly Color DefaultGoldColor = new Color(1.0f, 0.58f, 0.12f, 1.0f);   // bright orange tracer, like the ad

        private void OnEnable()
        {
            EnsureTracerMaterial();
            EnsureVisualOrientation();
            // the prefab's "TracerGlowLight" point light: dozens of bullets leaving the squad lit the soldiers'
            // helmets up bright yellow. The orange trail is enough; no dynamic light.
            if (glowLights == null) glowLights = GetComponentsInChildren<Light>(true);
            for (int li = 0; li < glowLights.Length; li++) if (glowLights[li] != null) glowLights[li].enabled = false;
            spawnPosition = transform.position;
            spawnTime = Time.time;
            distanceTraveled = 0f;
            passedGateIds.Clear();
            isAlive = true;

            // Check if active Gun Boost is running
            bool isUpgraded = (PlayerRunnerController.Instance != null && PlayerRunnerController.Instance.HasGunUpgrade);
            Color bulletColor = isUpgraded ? PurpleBoostColor : DefaultGoldColor;
            // user: the long fast streak read as a flame creeping forward — slower, SHORT tracer rounds you can follow
            speed = isUpgraded ? 44.0f : 36.0f;

            if (trail == null) trail = GetComponent<TrailRenderer>();
            TrailRenderer tr = trail;
            if (tr != null)
            {
                tr.Clear();
                // In-flight look (user: bullet animation must be much better): a hot, bright head that tapers into a
                // soft orange streak — reads as a fast tracer round instead of a flat line. Cached gradient/curve:
                // no allocations per shot.
                EnsureTracerShape();
                tr.colorGradient = isUpgraded ? s_boostGradient : s_tracerGradient;
                tr.widthCurve = s_tracerWidth;
                tr.widthMultiplier = (isUpgraded ? 0.27f : 0.21f) * MobControl.Level.Level2Arena.TrailWidthMul;   // Level 2 GUN++ look (1 elsewhere)
                tr.time = isUpgraded ? 0.05f : 0.04f;   // ~1.5 m tracer per round (was ~5 m: a continuous flame)
                tr.numCapVertices = 2;      // rounded glowing tip
                tr.minVertexDistance = 0.15f;   // fewer trail vertices per bullet (phones)
                // The tracer shader is additive with a gold tint × intensity 2: orange vertex colours clipped to
                // yellow. Softer orange tint + lower intensity keeps the streak reading ORANGE.
                if (s_trailMpb == null) s_trailMpb = new MaterialPropertyBlock();
                tr.GetPropertyBlock(s_trailMpb);
                s_trailMpb.SetColor("_TintColor", new Color(1.0f, 0.75f, 0.42f, 1.0f));
                s_trailMpb.SetFloat("_Intensity", 1.45f);
                tr.SetPropertyBlock(s_trailMpb);
            }

            // User (2nd pass): bullets still read as a flame and the game lagged. The TrailRenderer (a new mesh rebuilt
            // every frame for every bullet) is switched off; each bullet is now one small glowing TRACER quad (white-hot
            // head, orange tail) from a shared mesh + material — crisp separate rounds, and far cheaper on phones.
            if (tr != null) { tr.emitting = false; tr.enabled = false; }
            ShowTracer(isUpgraded);

            // Tint the 3D bullet mesh itself with glowing neon emission
            // The bullet body itself (not the trail): a bright, unlit golden slug — the metallic 9mm material read as a
            // grey/dark dot against the road. Purple during a gun boost.
            // User: the solid bullet body read as a separate dark blob at the head of the streak. Hide every mesh on
            // the bullet: only the orange trail is drawn (one clean colour from head to tail).
            if (bodyMeshes == null) bodyMeshes = GetComponentsInChildren<MeshRenderer>(true);   // cached: pooled bullets
            for (int mi = 0; mi < bodyMeshes.Length; mi++)
                if (bodyMeshes[mi] != null && !bodyMeshes[mi].transform.IsChildOf(tracer != null ? tracer : transform.parent ?? transform))
                    bodyMeshes[mi].enabled = false;   // the old body meshes only — never the tracer
            Renderer bulletRend = null;
            if (bulletRend != null)
            {
                if (s_glowBulletMat == null)
                {
                    Shader unlit = Shader.Find("Sprites/Default");
                    if (unlit != null) s_glowBulletMat = new Material(unlit) { name = "Runtime_GoldenBullet", color = Color.white };
                }
                if (s_glowBulletMat != null) bulletRend.sharedMaterial = s_glowBulletMat;
                bulletRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                MaterialPropertyBlock mpb = new MaterialPropertyBlock();
                bulletRend.GetPropertyBlock(mpb);
                mpb.SetColor("_Color", bulletColor);
                mpb.SetColor("_BaseColor", bulletColor);
                mpb.SetColor("_EmissionColor", bulletColor * (isUpgraded ? 2.5f : 1.2f));
                bulletRend.SetPropertyBlock(mpb);
            }

            // Base bullet damage = 1 so exact bullet counts match design:
            // Green Zombie = 5 bullets, Red Zombie = 8 bullets, Container = 30 bullets, Boss = 60 bullets
            // + SOLDIER DAMAGE upgrade (rolled per bullet)
            damage = PlayerRunnerController.RollBulletDamage();
            float l2Mul = MobControl.Level.Level2Arena.BulletDamageMul;   // Level 2 GUN++ gates (1 elsewhere)
            if (l2Mul != 1f)
            {
                float d = damage * l2Mul;
                int whole = Mathf.FloorToInt(d);
                damage = Mathf.Max(1, whole + (Random.value < d - whole ? 1 : 0));
            }

            // Standardized reach & speed: guaranteed to reach any visible gate or enemy rapidly
            float rangeBonus = CachedRangeBonus();
            // Short reach on purpose: zombies spawn ~42m+ ahead, so they must walk in close before bullets can kill them.
            // Set fresh every spawn — pooled bullets used to stack the range bonus on each reuse.
            // Level 1: shorter reach (user: bullets flew too far up the road) — the stream fades out ~20 m ahead
            float baseRange = MobControl.Level.PowerStripManager.IsActive ? L1_RANGE : BASE_RANGE;
            maxDistance = baseRange + rangeBonus * (MobControl.Level.PowerStripManager.IsActive ? 0.5f : 1f);
            lifeTime = Mathf.Max(BASE_LIFETIME, maxDistance / Mathf.Max(1f, speed) + 0.1f);

            if (overrideVisualScale)
            {
                transform.localScale = bulletVisualScale;
            }
        }

        private void OnDisable()
        {
            isAlive = false;
        }

        private TrailRenderer trail;

        // ── tracer quad (replaces the trail) ──
        private Transform tracer, glow;
        private static Mesh s_tracerMesh, s_glowMesh;
        private static Material s_tracerQuadMat, s_tracerQuadBoostMat, s_glowMat, s_glowBoostMat;

        private void ShowTracer(bool boosted)
        {
            if (s_tracerMesh == null) BuildTracerAssets();
            if (tracer == null)
            {
                var go = new GameObject("Tracer");
                go.AddComponent<MeshFilter>().sharedMesh = s_tracerMesh;
                var r = go.AddComponent<MeshRenderer>();
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                tracer = go.transform;
                tracer.SetParent(transform, false);
                // glowing ball at the head of the round (user: make the bullet itself look like a bullet, not a streak)
                var g = new GameObject("Glow");
                g.AddComponent<MeshFilter>().sharedMesh = s_glowMesh;
                var gr = g.AddComponent<MeshRenderer>();
                gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                gr.receiveShadows = false;
                gr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                gr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                glow = g.transform;
                glow.SetParent(tracer, false);
            }
            var tr0 = tracer.GetComponent<MeshRenderer>();
            tr0.sharedMaterial = boosted ? s_tracerQuadBoostMat : s_tracerQuadMat;
            int theme = MobControl.Level.Level9Jungle.IsActive
                ? Theme
                : (Theme > 0 && MobControl.Level.Level2Arena.GunLevel >= 2 ? 2 : Theme);
            if (theme > 0) tr0.sharedMaterial = ThemeTracer(theme);
            tr0.enabled = true;
            if (glow != null) { var gr = glow.GetComponent<MeshRenderer>(); gr.sharedMaterial = theme > 0 ? ThemeGlow(theme) : boosted ? s_glowBoostMat : s_glowMat; gr.enabled = true; }
            tracer.gameObject.SetActive(true);
            // world-aligned: flies straight up the road (+Z), lying flat so the high camera sees its full length
            tracer.rotation = Quaternion.identity;
            Vector3 ls = transform.lossyScale;
            float w = (boosted ? 0.17f : 0.13f) * MobControl.Level.Level2Arena.TrailWidthMul, len = boosted ? 1.0f : 0.8f;
            if (theme == 1) len *= 1.85f;
            else if (theme >= 2) { len *= 2.1f; w *= 1.15f; }   // Level 9 Stage 2: thick rapid pink plasma lasers
            tracer.localScale = new Vector3(w / Mathf.Max(1e-3f, ls.x), 1f / Mathf.Max(1e-3f, ls.y), len / Mathf.Max(1e-3f, ls.z));
            tracer.localPosition = Vector3.zero;
            if (glow != null)
            {
                // a round glow ~0.5 m across sitting on the head (undo the tracer's long Z scale so it stays round)
                float gs = boosted ? 0.3f : 0.24f;   // a small glint at the tip
                glow.localScale = new Vector3(gs / w, 1f, gs / len);
                glow.localPosition = new Vector3(0f, 0.02f, 0.02f);
            }
        }

        /// <summary>A unit tracer: flat quad from z = -1 (tail) to z = +0.06 (head), plus a crossed vertical copy so it
        /// still reads from a low angle; texture = white-hot core fading to an orange tail.</summary>
        private static void BuildTracerAssets()
        {
            var m = new Mesh { name = "BulletTracer" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -1f), new Vector3(0.5f, 0f, -1f), new Vector3(-0.5f, 0f, 0.06f), new Vector3(0.5f, 0f, 0.06f),
                new Vector3(0f, -0.5f, -1f), new Vector3(0f, 0.5f, -1f), new Vector3(0f, -0.5f, 0.06f), new Vector3(0f, 0.5f, 0.06f),
            };
            m.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
            };
            m.triangles = new[] { 0, 2, 1, 1, 2, 3, 0, 1, 2, 1, 3, 2, 4, 6, 5, 5, 6, 7, 4, 5, 6, 5, 7, 6 };
            m.RecalculateBounds();
            s_tracerMesh = m;
            Shader sh = Shader.Find("Sprites/Default");
            s_tracerQuadMat = new Material(sh) { name = "M_BulletTracerQuad", mainTexture = TracerTexture(new Color(1f, 0.82f, 0.2f), new Color(1f, 0.45f, 0.08f)) };
            s_tracerQuadBoostMat = new Material(sh) { name = "M_BulletTracerQuadBoost", mainTexture = TracerTexture(new Color(1f, 0.6f, 0.15f), new Color(1f, 0.25f, 0.04f)) };
            // head glow: a flat round quad (unit, centred) + a crossed upright copy, soft white-gold dot
            var gm = new Mesh { name = "BulletGlow" };
            gm.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f),
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
            };
            gm.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f),
            };
            gm.triangles = new[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 5, 6, 7 };
            gm.RecalculateBounds();
            s_glowMesh = gm;
            s_glowMat = new Material(sh) { name = "M_BulletGlow", mainTexture = MobControl.Level.Level2Arena.SoftDot, color = new Color(1f, 0.95f, 0.7f, 0.7f) };
            s_glowBoostMat = new Material(sh) { name = "M_BulletGlowBoost", mainTexture = MobControl.Level.Level2Arena.SoftDot, color = new Color(1f, 0.75f, 0.4f, 0.7f) };
        }

        /// <summary>Per-level bullet colours (0 = the usual orange). 1 = cyan laser stream, which turns pink from gun
        /// level 2 (Level 9, like the ad short the user sent). Set by the level; reset to 0 elsewhere.</summary>
        public static int Theme;
        private static Material s_cyanMat, s_pinkMat, s_cyanGlow, s_pinkGlow;

        private static Material ThemeTracer(int theme)
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (theme == 2)
                return s_pinkMat != null ? s_pinkMat : (s_pinkMat = new Material(sh) { name = "M_BulletTracerPink", mainTexture = TracerTexture(new Color(1f, 0.45f, 0.85f), new Color(0.95f, 0.1f, 0.6f)) });
            return s_cyanMat != null ? s_cyanMat : (s_cyanMat = new Material(sh) { name = "M_BulletTracerCyan", mainTexture = TracerTexture(new Color(0.55f, 0.95f, 1f), new Color(0.1f, 0.65f, 1f)) });
        }

        private static Material ThemeGlow(int theme)
        {
            Shader sh = Shader.Find("Sprites/Default");
            if (theme == 2)
                return s_pinkGlow != null ? s_pinkGlow : (s_pinkGlow = new Material(sh) { name = "M_BulletGlowPink", mainTexture = MobControl.Level.Level2Arena.SoftDot, color = new Color(1f, 0.6f, 0.9f, 0.75f) });
            return s_cyanGlow != null ? s_cyanGlow : (s_cyanGlow = new Material(sh) { name = "M_BulletGlowCyan", mainTexture = MobControl.Level.Level2Arena.SoftDot, color = new Color(0.7f, 0.95f, 1f, 0.75f) });
        }

        private static Texture2D TracerTexture(Color body, Color rim)
        {
            const int W = 16, H = 64;
            var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = "BulletTracer", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[W * H];
            for (int y = 0; y < H; y++)
            {
                float v = y / (H - 1f);                    // 0 tail … 1 head
                for (int x = 0; x < W; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / W * 2f - 1f);                 // 0 centre … 1 edge
                    float core = u < 0.35f ? 1f : Mathf.Clamp01(1f - (u - 0.35f) / 0.2f); // crisp bright core
                    Color c = Color.Lerp(rim, Color.Lerp(body, Color.white, Mathf.SmoothStep(0.5f, 1f, v)), core);
                    float edge = u < 0.75f ? 1f : Mathf.Clamp01(1f - (u - 0.75f) / 0.25f);   // thin rim, no wide haze
                    float a = edge * Mathf.SmoothStep(0f, 0.45f, v);                   // tail fades, head solid
                    px[y * W + x] = new Color(c.r, c.g, c.b, a);
                }
            }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
        private static Gradient s_tracerGradient, s_boostGradient;
        private static AnimationCurve s_tracerWidth;

        private static void EnsureTracerShape()
        {
            if (s_tracerWidth != null) return;
            // thick bright tip → thin fading tail
            s_tracerWidth = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.18f, 0.7f), new Keyframe(1f, 0f));
            s_tracerGradient = MakeTracerGradient(new Color(1f, 0.86f, 0.55f), new Color(1f, 0.58f, 0.12f), new Color(1f, 0.32f, 0.04f));
            s_boostGradient  = MakeTracerGradient(new Color(1f, 0.8f, 0.45f),  new Color(1f, 0.42f, 0.06f), new Color(0.95f, 0.2f, 0.02f));
        }

        private static Gradient MakeTracerGradient(Color head, Color body, Color tail)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(head, 0f), new GradientColorKey(body, 0.22f), new GradientColorKey(tail, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.3f), new GradientAlphaKey(0f, 1f) });
            return g;
        }

        // Gun type + RANGE upgrade of the selected weapon (cached in WeaponLoadout: PlayerPrefs is slow on Android).
        private static float CachedRangeBonus()
        {
            WeaponLoadout.EnsureLoaded();
            return WeaponLoadout.RangeBonus;
        }

        private static readonly RaycastHit[] s_sweepHits = new RaycastHit[12];

        /// <summary>What a collider is, worked out once (see Classify).</summary>
        private sealed class ColInfo
        {
            public bool groundOrRoad, isPlayerSide, obstacle, creature;
            public MobUnit mob;
            public MobControl.Creatures.EmergingPlantMonster plant;
            public MobControl.Creatures.FlyingWyvernAirThreat wyvern;
            public DestructibleGate dGate;
            public MultiplierGate gate;
        }

        private static readonly Dictionary<Collider, ColInfo> s_colCache = new Dictionary<Collider, ColInfo>(512);   // Object hash = its instance ID

        private static bool NameHas(string n, string s) => n.IndexOf(s, System.StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>O(1) lookup by collider instance ID; the expensive name / component checks run once per collider.</summary>
        private static ColInfo Classify(Collider c)
        {
            Collider id = c;
            if (s_colCache.TryGetValue(id, out var info)) return info;
            if (s_colCache.Count > 4096) s_colCache.Clear();   // long sessions: pooled colliders keep their IDs, destroyed ones drop out

            string cn = c.name;
            info = new ColInfo();
            info.groundOrRoad = NameHas(cn, "Road") || NameHas(cn, "Ground") || NameHas(cn, "Floor") || NameHas(cn, "Plane") || NameHas(cn, "Terrain");
            var leader = PlayerRunnerController.Instance;
            info.isPlayerSide = c.GetComponentInParent<PlayerSquadAlly>() != null ||
                                (leader != null && c.transform.IsChildOf(leader.transform));
            info.mob = c.GetComponentInParent<MobUnit>();
            info.plant = c.GetComponentInParent<MobControl.Creatures.EmergingPlantMonster>();
            info.wyvern = c.GetComponentInParent<MobControl.Creatures.FlyingWyvernAirThreat>();
            info.dGate = c.GetComponentInParent<DestructibleGate>();
            info.gate = c.GetComponentInParent<MultiplierGate>();
            info.creature = info.mob != null || info.plant != null || info.wyvern != null;
            info.obstacle = c.GetComponentInParent<MobControl.Level.RoadObstacle>() != null ||
                            cn.Contains("Barricade") || cn.Contains("Container") || cn.Contains("Obstacle");
            // an ally collider can be hit for a frame before its PlayerSquadAlly is set up: don't remember that guess
            if (!info.isPlayerSide || leader != null) s_colCache[id] = info;
            return info;
        }

        private void Update()
        {
            if (!isAlive) return;

            float stepDistance = speed * Time.deltaTime;
            Vector3 currentPos = transform.position;
            Vector3 moveDir = Vector3.forward;

            // Level 1 instanced horde (no colliders): tested directly along this frame's path
            if (MobControl.Level.Level1Barrel.TryBulletHit(currentPos, stepDistance) ||
                MobControl.Level.HeroJar.TryBulletHit(currentPos, stepDistance, damage) ||
                MobControl.Level.Level2Arena.TryBulletHit(currentPos, stepDistance, damage) ||   // Level 2 explosive drums (no-op elsewhere)
                HordeCrowd.TryBulletHit(currentPos, stepDistance, damage))
            {
                MobControl.Audio.ZombieSoundManager.Instance?.PlayBulletHit(currentPos);
                BulletImpactFx.Emit(currentPos + new Vector3(0f, 0f, stepDistance * 0.5f));   // flash + sparks where it hits
                ReturnToPool();
                return;
            }

            // 0.22m radius sweep check (accurate bullet trajectory down active lane)
            int hitCount = Physics.SphereCastNonAlloc(currentPos, 0.22f, moveDir, s_sweepHits, stepDistance, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = s_sweepHits[i];
                if (hit.collider == null) continue;
                // PERFORMANCE: what a collider IS (road, player/ally, mob, gate, obstacle...) never changes, so it is worked
                // out once per collider and cached by instance ID (hash map) instead of reading its name (a new string
                // every call) and running up to 9 GetComponentInParent searches for every bullet, every frame.
                ColInfo ci = Classify(hit.collider);
                bool isGroundOrRoad = ci.groundOrRoad;
                if (isGroundOrRoad && !hit.collider.isTrigger) continue;
                if (ci.isPlayerSide || hit.collider.CompareTag("Player")) continue;

                // 1. Hit Enemy Mob
                MobUnit enemyMob = ci.mob;
                if (enemyMob != null && enemyMob.Team == MobTeam.Enemy && enemyMob.Health > 0)
                {
                    enemyMob.TakeDamage(damage);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBulletHit(hit.point != Vector3.zero ? hit.point : enemyMob.transform.position);
                    BulletImpactFx.Emit(hit.point != Vector3.zero ? hit.point : currentPos);
                    ReturnToPool();
                    return;
                }

                // 1b. Hit Level 2 Emerging Plant Monster
                var plantMonster = ci.plant;
                if (plantMonster != null)
                {
                    plantMonster.TakeDamage(damage * 10f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBulletHit(hit.point != Vector3.zero ? hit.point : plantMonster.transform.position);
                    ReturnToPool();
                    return;
                }

                // 1c. Hit Level 2 Flying Wyvern Dragon
                var flyingWyvern = ci.wyvern;
                if (flyingWyvern != null)
                {
                    flyingWyvern.TakeDamage(damage * 10f);
                    MobControl.Audio.ZombieSoundManager.Instance?.PlayBulletHit(hit.point != Vector3.zero ? hit.point : flyingWyvern.transform.position);
                    ReturnToPool();
                    return;
                }

                // 2. Hit Destructible Gate
                DestructibleGate dGate = ci.dGate;
                if (dGate != null && !dGate.IsBroken)
                {
                    dGate.TakeDamage(damage);
                    ReturnToPool();
                    return;
                }

                // 3. Pass through Multiplier Gate
                MultiplierGate gate = ci.gate;
                if (gate != null)
                {
                    int gateId = gate.GateInstanceId;
                    if (!passedGateIds.Contains(gateId))
                    {
                        passedGateIds.Add(gateId);
                        int count = (gate.Operation == GateOperation.Multiply) ? Mathf.Max(1, gate.Value - 1) : gate.Value;
                        SpawnClonedBullets(gateId, count);
                    }
                    continue;
                }

                // 4. Hit Solid Obstacle (Container, Barricade, or non-trigger obstacle) - Stop and Destroy!
                if (!isGroundOrRoad && (ci.obstacle || (!hit.collider.isTrigger && !ci.creature)))
                {
                    ReturnToPool();
                    return;
                }
            }

            transform.position = currentPos + moveDir * stepDistance;
            distanceTraveled += stepDistance;

            // Return to pool when beyond range or lifetime
            if (distanceTraveled >= maxDistance || Time.time >= spawnTime + lifeTime)
            {
                ReturnToPool();
            }
        }

        private void ReturnToPool()
        {
            if (!isAlive) return;
            isAlive = false;
            if (ObjectPooler.Instance != null)
                ObjectPooler.Instance.ReturnToPool(POOL_TAG, gameObject);
            else
                Destroy(gameObject);
        }

        private void OnCollisionEnter(Collision collision)
        {
            HandleTriggerOrCollision(collision.collider);
        }

        private void OnTriggerEnter(Collider other)
        {
            HandleTriggerOrCollision(other);
        }

        private void HandleTriggerOrCollision(Collider other)
        {
            if (!isAlive || other == null) return;
            ColInfo ci = Classify(other);   // cached per collider (bullets spawn inside the squad: this fires a lot)
            if (ci.isPlayerSide || other.CompareTag("Player")) return;

            // 1. Hit Enemy Zombie
            MobUnit enemyMob = ci.mob;
            if (enemyMob != null && enemyMob.Team == MobTeam.Enemy && enemyMob.Health > 0)
            {
                enemyMob.TakeDamage(damage);
                ReturnToPool();
                return;
            }

            // 1b. Hit Level 2 Emerging Plant Monster
            if (ci.plant != null)
            {
                ci.plant.TakeDamage(damage * 10f);
                ReturnToPool();
                return;
            }

            // 1c. Hit Level 2 Flying Wyvern Dragon
            if (ci.wyvern != null)
            {
                ci.wyvern.TakeDamage(damage * 10f);
                ReturnToPool();
                return;
            }

            // 2. Hit Destructible Gate
            if (ci.dGate != null && !ci.dGate.IsBroken)
            {
                ci.dGate.TakeDamage(damage);
                ReturnToPool();
                return;
            }

            // 3. Pass through Multiplier Gate
            MultiplierGate gate = ci.gate;
            if (gate != null)
            {
                int gateId = gate.GateInstanceId;
                if (!passedGateIds.Contains(gateId))
                {
                    passedGateIds.Add(gateId);
                    int count = (gate.Operation == GateOperation.Multiply) ? Mathf.Max(1, gate.Value - 1) : gate.Value;
                    SpawnClonedBullets(gateId, count);
                }
                return;
            }

            // 4. Hit Solid Obstacle (Container, Barricade, or non-trigger obstacle) - Stop and Destroy!
            if (!ci.groundOrRoad && (ci.obstacle || (!other.isTrigger && ci.mob == null)))
            {
                ReturnToPool();
                return;
            }
        }

        private void SpawnClonedBullets(int gateId, int extraCount = 1)
        {
            // Shift original bullet slightly to left for twin-shot formation
            transform.position += new Vector3(-0.14f, 0f, 0f);

            for (int i = 0; i < extraCount; i++)
            {
                float xOffset = 0.28f * (i + 1);
                Vector3 clonePos = transform.position + new Vector3(xOffset, 0f, 0f);
                GameObject clone = null;
                if (ObjectPooler.Instance != null)
                    clone = ObjectPooler.Instance.SpawnFromPool(POOL_TAG, clonePos, transform.rotation);
                else
                    clone = Instantiate(gameObject, clonePos, transform.rotation);

                if (clone != null && clone.TryGetComponent<BulletProjectile>(out BulletProjectile cloneBullet))
                {
                    cloneBullet.passedGateIds.Add(gateId);
                }
            }
        }
    }
}
