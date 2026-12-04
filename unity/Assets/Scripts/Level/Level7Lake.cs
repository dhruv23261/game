using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 7 — "FROZEN LAKE" (content level 8). A moonlit frozen lake; no fire anywhere.
    //
    //  ACT 1  Run across the ice: gates, THIN ICE (cracks, then opens into freezing water), SNOW WOLVES that
    //         charge in packs, FREEZE CRYSTALS (shoot = ice blast that wipes out everything near it),
    //         frozen soldiers.
    //  ACT 2  Shipwreck hold: horde + wolf packs, then two YETIS (Level7Monsters.cs).
    //  ACT 3  ICE BEHEMOTH (Level7Boss.cs): a savage walking beast with two small dragons.
    //
    //  Reuses the Level 6 winter art (L6Art), snowfall and frozen soldiers. No per-frame allocations.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class Level7Lake
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 8.8f, -6.7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(35f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.65f;

        public static bool IsActive { get; private set; }

        private static GameObject s_course;

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (on) { ResetRun(); L6Snowfall.Ensure(); L7Aurora.Ensure(); }
            else { ResetRun(); L7Aurora.Kill(); MobControl.Crowd.HordeCrowd.BruteFrost = false; }   // green brutes again elsewhere
        }

        public static void ResetRun()
        {
            if (IsActive)
            {
                // the intro hides/freezes the squad and flies the camera: never leave it that way
                Level4Graveyard.RestoreSquad();
                L6Snowmobile.ClearAll();
            }
            L7Intro.ClearAll();
            L7Wolf.ClearAll();
            L7Yeti.ClearAll();
            L7Behemoth.ClearAll();
            L7FrostBreath.ClearAll();
            L6SpikeWave.ClearAll();
            L7FreezeCrystal.ClearRegistry();
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
            if (!IsActive) return;
            L6FrozenSoldier.ClearRegistry();
            L6IceFall.ClearAll();
            L6Snowball.ClearAll();
            L6Snowfall.Ensure();
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        /// <summary>Bullet routing for every Level 7 target (called from Level2Arena.TryBulletHit).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return L7Wolf.TryBulletHit(p, step, damage) || L7FreezeCrystal.TryBulletHit(p, step, damage) ||
                   L6FrozenSoldier.TryBulletHit(p, step, damage) || L6Snowball.TryBulletHit(p, step, damage) ||
                   L7Yeti.TryBulletHit(p, step, damage) || L7Whelp.TryBulletHit(p, step, damage) || L7Behemoth.TryBulletHit(p, step, damage);
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            if (!IsActive) return;
            L7Wolf.KillNear(at, radius);
            L7Yeti.BlastNear(at, radius);
            L7Behemoth.BlastNear(at, radius);
            L7Whelp.BlastNear(at, radius);
        }

        // ───────────────────────── road + lakeside ─────────────────────────

        private static Material s_floor, s_lake, s_water, s_crack, s_lamp, s_berm;

        public static Material FloorMaterial => s_floor != null ? s_floor : (s_floor = IceMaterial("M_L7_Floor", new Color(0.30f, 0.55f, 0.70f), new Color(0.52f, 0.76f, 0.86f), 91));
        private static Material Lake => s_lake != null ? s_lake : (s_lake = IceMaterial("M_L7_Lake", new Color(0.10f, 0.24f, 0.38f), new Color(0.20f, 0.42f, 0.56f), 137));
        public static Material Water => s_water != null ? s_water : (s_water = Level2Arena.Lit("M_L7_Water", new Color(0.015f, 0.07f, 0.13f), 0.92f, 0.1f));
        public static Material Crack => s_crack != null ? s_crack : (s_crack = Level2Arena.Unlit("M_L7_Crack", new Color(0.92f, 0.98f, 1f, 0.95f)));
        public static Material Lamp => s_lamp != null ? s_lamp : (s_lamp = Level2Arena.Unlit("M_L7_Lamp", new Color(0.35f, 1f, 0.85f, 0.85f), true));
        public static Material Berm => s_berm != null ? s_berm : (s_berm = Level2Arena.Lit("M_L7_Berm", new Color(0.78f, 0.9f, 1f), 0.2f));

        /// <summary>Clear lake ice: deep colour blotches crossed by thin white fracture lines.</summary>
        private static Material IceMaterial(string name, Color deep, Color pale, int seed)
        {
            const int S = 256, CELLS = 6;
            var rng = new System.Random(seed);
            var pts = new Vector2[CELLS * CELLS];
            var shade = new float[CELLS * CELLS];
            for (int i = 0; i < pts.Length; i++)
            {
                pts[i] = new Vector2((i % CELLS) + (float)rng.NextDouble(), (i / CELLS) + (float)rng.NextDouble());
                shade[i] = (float)rng.NextDouble();
            }
            var px = new Color32[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float u = x / (float)S * CELLS, v = y / (float)S * CELLS;
                    // wobble the lookup so the fractures are not ruler straight
                    float wu = u + 0.12f * Mathf.Sin(v * Mathf.PI * 2f), wv = v + 0.12f * Mathf.Sin(u * Mathf.PI * 4f);
                    int cx = Mathf.FloorToInt(wu), cy = Mathf.FloorToInt(wv);
                    float d1 = 99f, d2 = 99f;
                    int best = 0;
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int gx = cx + ox, gy = cy + oy;
                            int ax = ((gx % CELLS) + CELLS) % CELLS, ay = ((gy % CELLS) + CELLS) % CELLS;
                            int k = ay * CELLS + ax;
                            Vector2 p = pts[k] + new Vector2(gx - ax, gy - ay);
                            float d = (new Vector2(wu, wv) - p).magnitude;
                            if (d < d1) { d2 = d1; d1 = d; best = k; }
                            else if (d < d2) d2 = d;
                        }
                    Color c = Color.Lerp(deep, pale, Mathf.Clamp01(shade[best] * 0.55f + d1 * 0.45f));
                    float edge = d2 - d1;
                    if (edge < 0.028f) c = Color.Lerp(c, Color.white, 0.6f);
                    else if (edge < 0.11f) c = Color.Lerp(c, Color.white, 0.16f * (1f - (edge - 0.028f) / 0.082f));
                    c.a = 1f;
                    px[y * S + x] = c;
                }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_" + name, wrapMode = TextureWrapMode.Repeat };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            var m = Level2Arena.Lit(name, Color.white, 0.55f, 0.05f);
            m.mainTexture = tex;
            return m;
        }

        private static int s_segCounter;

        /// <summary>Both sides of one 30 m segment: dark lake ice, low snow berm, glow lamps, crystals, ice floes, peaks.</summary>
        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            int seg = s_segCounter++;
            for (int s = -1; s <= 1; s += 2)
            {
                var sheet = L5Art.Prim(PrimitiveType.Quad, root, "L7_Lake", new Vector3(s * 23.3f, -0.03f, segLen * 0.5f), new Vector3(40f, segLen, 1f), Lake, Quaternion.Euler(90f, 0f, 0f));
                var r = sheet.GetComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                var mpb = new MaterialPropertyBlock();
                mpb.SetVector("_MainTex_ST", new Vector4(5f, 4f, 0f, 0f));
                r.SetPropertyBlock(mpb);

                int k = seg * 2 + (s > 0 ? 1 : 0);
                // a low ragged snow ridge marks the edge of the safe ice
                for (int i = 0; i < 10; i++)
                {
                    float z = segLen * (i + 0.5f) / 10f;
                    float w = 0.55f + 0.14f * ((k + i * 3) % 4);
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Sphere, root, "L7_Berm", new Vector3(s * (3.65f + 0.08f * (i % 3)), 0f, z), new Vector3(w, w * 0.55f, segLen / 8.5f), Berm));
                }
                for (int i = 0; i < 2; i++)
                {
                    float z = segLen * (0.25f + 0.5f * i);
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, root, "L7_LampPost", new Vector3(s * 4.15f, 0.55f, z), new Vector3(0.12f, 0.55f, 0.12f), L6Art.Metal));
                    var glow = L5Art.Prim(PrimitiveType.Quad, root, "L7_Lamp", new Vector3(s * 4.15f, 1.25f, z), new Vector3(0.9f, 0.9f, 1f), Lamp, Quaternion.Euler(35f, 0f, 0f));
                    L5Art.NoShadow(glow);
                }
                L6Art.Crystals(root, new Vector3(s * (5.4f + (k % 3) * 1.4f), 0f, segLen * (0.4f + 0.12f * (k % 4))), 1.4f + 0.5f * (k % 3), k * 67f);
                for (int i = 0; i < 3; i++)
                {
                    // broken floes pushed up out of the sheet
                    float x = 6f + ((k * 5 + i * 7) % 6) * 1.3f, z = segLen * (0.15f + 0.3f * i);
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, root, "L7_Floe", new Vector3(s * x, 0.05f, z), new Vector3(1.4f + 0.3f * (i % 2), 0.3f, 1.1f), Berm,
                                              Quaternion.Euler(((k + i) % 3 - 1) * 11f, k * 41f + i * 77f, ((k + i) % 2) * 14f - 7f)));
                }
                if (((seg + (s > 0 ? 1 : 0)) % 2) == 0)
                    L6Art.Peak(root, new Vector3(s * (26f + (k % 3) * 4f), 0f, segLen * 0.5f), 1.1f + 0.3f * (k % 2), k * 29f);
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  COURSE
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Course : MonoBehaviour
    {
        public static L7Course Build(float worldStartZ)
        {
            var go = new GameObject("L7_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level7Lake.RegisterCourse(go);
            return go.AddComponent<L7Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  THIN ICE — cracks show first; close to the squad it gives way into black water. Go around.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7ThinIce : MonoBehaviour
    {
        private const float OPEN_AT = 9f;
        private float radius, openT;
        private bool open, fell;
        private Transform hole;
        private static bool s_hinted;

        public static void Build(Transform parent, Vector3 localPos, float radius)
        {
            var go = new GameObject("L7_ThinIce");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var t = go.AddComponent<L7ThinIce>();
            t.radius = radius;
            // fracture star
            for (int i = 0; i < 11; i++)
            {
                float a = i * 33f + (i % 3) * 9f;
                float len = radius * (0.7f + 0.35f * ((i * 7) % 4) / 3f);
                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, go.transform, "Crack", dir * (len * 0.5f) + Vector3.up * 0.025f, new Vector3(0.07f, len, 1f), Level7Lake.Crack, Quaternion.Euler(90f, a, 0f)));
            }
            var h = L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Hole", new Vector3(0f, 0.02f, 0f), new Vector3(radius * 2f, 0.012f, radius * 2f), Level7Lake.Water);
            L5Art.NoShadow(h);
            t.hole = h.transform;
            t.hole.gameObject.SetActive(false);
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            Vector3 p = transform.position;
            float lz = Level2Arena.LeaderZ, dz = p.z - lz;
            if (!open && dz <= OPEN_AT)
            {
                open = true;
                hole.gameObject.SetActive(true);
                L5Fx.Grains(p + Vector3.up * 0.2f, 22, 4.5f, L6Art.IceChip, 0.14f);
                L5Fx.Puff(p, 8, radius, 1.4f, L6Art.SnowPuff, 0.9f);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 off = Quaternion.Euler(0f, i * 60f + 20f, 0f) * Vector3.forward * radius;
                    L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, transform, "Shard", off + Vector3.up * 0.1f, new Vector3(0.75f, 0.14f, 0.4f), Level7Lake.Berm, Quaternion.Euler(0f, i * 60f + 110f, 18f)));
                }
                Level6Frost.Shake(0.15f);
                if (!s_hinted) { s_hinted = true; Level6Frost.Pop("THIN ICE!\n<size=55%>GO AROUND</size>"); }
            }
            if (!open) return;
            if (openT < 1f)
            {
                openT = Mathf.MoveTowards(openT, 1f, dt * 4f);
                float s = radius * 2f * Mathf.SmoothStep(0.1f, 1f, openT);
                hole.localScale = new Vector3(s, 0.012f, s);
            }
            if (!fell && dz <= radius * 0.7f && dz >= -radius * 0.7f && Level3Bridge.SquadOverlap(p.x - radius, p.x + radius) > 0.18f)
            {
                fell = true;
                float ov = Level3Bridge.SquadOverlap(p.x - radius, p.x + radius);
                Level3Bridge.HurtTeam(Mathf.Max(3, Mathf.RoundToInt(12f * ov)), new Vector3(p.x, 0f, lz), 0.3f);
                L5Fx.Grains(new Vector3(p.x, 0.3f, lz), 24, 5f, new Color(0.6f, 0.82f, 1f, 1f), 0.14f);
                Level6Frost.Pop("INTO THE WATER!");
            }
            if (dz < -8f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  FREEZE CRYSTAL — shoot it: an ice blast wipes out every enemy around it and hurts the big ones.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7FreezeCrystal : MonoBehaviour
    {
        private const float BLAST = 7.5f;
        private static readonly List<L7FreezeCrystal> s_all = new List<L7FreezeCrystal>();
        public static void ClearRegistry() => s_all.Clear();

        private int hp, shownHp = -1;
        private float t, flash;
        private bool done;
        private Transform gem, ring;
        private TextMeshPro hpText;

        public static void Spawn(Transform parent, Vector3 localPos, int hp)
        {
            var go = new GameObject("L7_FreezeCrystal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var c = go.AddComponent<L7FreezeCrystal>();
            c.hp = Mathf.Max(3, hp);
            c.gem = new GameObject("Gem").transform;
            c.gem.SetParent(go.transform, false);
            c.gem.localPosition = new Vector3(0f, 0.95f, 0f);
            L6Art.ConeAt(c.gem, Vector3.zero, 0.85f, 0.75f, L6Art.Spike);
            L6Art.ConeAt(c.gem, Vector3.zero, 0.85f, 0.75f, L6Art.Spike, Quaternion.Euler(180f, 0f, 0f));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Plinth", new Vector3(0f, 0.12f, 0f), new Vector3(0.8f, 0.12f, 0.8f), L6Art.Rock));
            var r = L5Art.Prim(PrimitiveType.Quad, go.transform, "Halo", new Vector3(0f, 0.05f, 0f), new Vector3(2.4f, 2.4f, 1f), Level7Lake.Lamp, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(r);
            c.ring = r.transform;
            var title = Level2Arena.Label(go.transform, new Vector3(0f, 2.55f, 0f), new Vector2(2f, 0.55f), "FREEZE!", new Color(0.5f, 1f, 0.95f), new Color32(0, 50, 70, 255));
            title.gameObject.AddComponent<L3FaceCamera>();
            c.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.08f, 0f), new Vector2(1.1f, 0.42f), "", Color.white, new Color32(0, 45, 90, 255));
            c.hpText.gameObject.AddComponent<L3FaceCamera>();
            s_all.Add(c);
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var c = s_all[i];
                if (c == null || c.done) continue;
                Vector3 q = c.transform.position;
                if (Mathf.Abs(q.x - p.x) > 0.55f) continue;
                if (q.z + 0.45f < p.z || q.z - 0.45f > p.z + step) continue;
                if (q.z - Level2Arena.LeaderZ > 28f) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.5f, 1.4f), q.z - 0.4f));
                c.hp -= Mathf.Max(1, damage);
                c.flash = 1f;
                if (c.hp <= 0) c.Detonate();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Detonate()
        {
            done = true;
            Vector3 at = transform.position;
            L7IceNova.Spawn(at, BLAST);
            var crowd = HordeCrowd.Instance;
            int k = crowd != null ? crowd.KillInRadius(at, BLAST) : 0;
            L7Wolf.KillNear(at, BLAST);
            L7Yeti.BlastNear(at, BLAST);
            L7Behemoth.BlastNear(at, BLAST);
            L7Whelp.BlastNear(at, BLAST);
            Level6Frost.Shake(0.35f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Level6Frost.Pop(k > 0 ? "FROZEN x" + k + "!" : "FREEZE BLAST!");
            Destroy(gameObject);
        }

        private void Update()
        {
            if (done) return;
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp && hpText != null) { shownHp = hp; hpText.text = hp.ToString(); }
            flash = Mathf.MoveTowards(flash, 0f, dt * 6f);
            gem.localRotation = Quaternion.Euler(0f, t * 80f, 0f);
            gem.localPosition = new Vector3(0f, 0.95f + 0.12f * Mathf.Sin(t * 3f), 0f);
            gem.localScale = Vector3.one * (1f + 0.18f * flash);
            float s = 2.4f + 0.35f * Mathf.Sin(t * 5f);
            ring.localScale = new Vector3(s, s, 1f);
            if (transform.position.z < Level2Arena.LeaderZ - 3f) { done = true; Destroy(gameObject); }
        }
    }

    /// <summary>The expanding ring of ice spikes left by a freeze blast.</summary>
    public class L7IceNova : MonoBehaviour
    {
        private const int N = 26;
        private readonly Transform[] spikes = new Transform[N];
        private float radius, t;

        public static void Spawn(Vector3 at, float radius)
        {
            // user: no ring of spike "pins" any more — just the burst of ice and snow
            L5Fx.Grains(at + Vector3.up * 0.8f, 40, 9f, L6Art.IceChip, 0.18f);
            L5Fx.Puff(at, 24, 1.6f, 1.8f, L6Art.SnowPuff, 1.4f);
        }

        private void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / 0.35f);
            float r = radius * (1f - (1f - k) * (1f - k));
            float h = t < 0.6f ? 1f : Mathf.Clamp01(1f - (t - 0.6f) / 0.4f);
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                spikes[i].localPosition = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                spikes[i].localScale = new Vector3(0.5f, (1f + 0.4f * (i % 3)) * h, 0.5f);
            }
            if (t > 1.05f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SHIPWRECK — the hold arena's set: a ship frozen into the lake, more wreckage and crystals.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L7Harbor
    {
        public static void Build(Transform course, float localZ, float shipAhead)
        {
            var root = new GameObject("L7_Harbor").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ);

            // both wrecks lie off the road: the horde needs a clear view down to the far end
            if (L6Art.Place("Level7/Shipwreck/Shipwreck", root, new Vector3(-8.6f, -0.2f, 13f), 8f, 130f, true) == null) Wreck(root, new Vector3(-9f, 0f, 13f), 25f);
            if (L6Art.Place("Level7/Shipwreck/Shipwreck", root, new Vector3(10.5f, -0.3f, shipAhead), 10f, 215f, true) == null) Wreck(root, new Vector3(10.5f, 0f, shipAhead), -35f);
            L6Art.Crystals(root, new Vector3(-4.6f, 0f, 4f), 1.8f, 40f);
            L6Art.Crystals(root, new Vector3(4.6f, 0f, 8f), 2.4f, 220f);
            L6Art.Crystals(root, new Vector3(4.8f, 0f, 18f), 1.9f, 110f);
            L6Art.Crystals(root, new Vector3(-4.8f, 0f, shipAhead - 5f), 2.8f, 300f);
        }

        private static void Wreck(Transform parent, Vector3 pos, float yaw)
        {
            var w = new GameObject("L7_WreckFb").transform;
            w.SetParent(parent, false);
            w.localPosition = pos;
            w.localRotation = Quaternion.Euler(0f, yaw, 12f);
            L5Art.Prim(PrimitiveType.Capsule, w, "Hull", new Vector3(0f, 0.6f, 0f), new Vector3(2.6f, 3.8f, 1.8f), L6Art.Metal, Quaternion.Euler(90f, 0f, 0f));
            L5Art.Prim(PrimitiveType.Cylinder, w, "Mast", new Vector3(0f, 3.4f, 0.8f), new Vector3(0.24f, 2.4f, 0.24f), L6Art.Metal);
            L5Art.Prim(PrimitiveType.Cube, w, "Yard", new Vector3(0f, 4.7f, 0.8f), new Vector3(3.2f, 0.14f, 0.14f), L6Art.Metal);
            L5Art.Prim(PrimitiveType.Cube, w, "Sail", new Vector3(0.2f, 3.7f, 0.85f), new Vector3(2.4f, 1.7f, 0.05f), L6Art.SnowBright, Quaternion.Euler(0f, 0f, -6f));
        }
    }
}
