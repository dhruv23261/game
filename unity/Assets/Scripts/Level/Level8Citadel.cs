using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 8 — FINAL BOSS, "THE OVERLORD" (content level 9; the skull on the level map).
    //
    //  ACT 1  Run to the citadel: huge gates, explosive drums among the dead, hellhound packs.
    //  ACT 2  His champions come back one after another: the Level 3 brute, then the Level 6 Frost Giant.
    //  ACT 3  THE OVERLORD (Level8Overlord.cs): soul-totem shield, slam rifts, void meteors, thrown drums,
    //         hounds; killed once, he rises as the DEMON and judges two lanes at a time.
    //
    //  Reuses: L2ExplosiveDrum, L3ZombieBrute, L6Giant, L7Wolf (hellhound skin), L5Drift, L5Fx.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class Level8Citadel
    {
        public static readonly Vector3 CAMERA_OFFSET = new Vector3(0f, 9.2f, -7f);
        public static readonly Vector3 CAMERA_ROTATION = new Vector3(34f, 0f, 0f);
        public const float CAMERA_FIT_HALF_WIDTH = 3.65f;
        public const float RUN_LATERAL_SPEED = 1.0f;
        public const float HOLD_LATERAL_SPEED = 0.75f;

        public static readonly Color Void = new Color(0.78f, 0.3f, 1f, 0.9f);
        public static readonly Color Smoke = new Color(0.22f, 0.12f, 0.28f, 0.8f);

        public static bool IsActive { get; private set; }

        private static GameObject s_course;

        public static void SetActive(bool on)
        {
            IsActive = on;
            MobControl.Crowd.HordeCrowd.DrawScale = on ? 1.35f : 1f;   // user: bigger zombies in the final level
            ResetRun();
        }

        public static void ResetRun()
        {
            if (IsActive)
            {
                // the intro freezes the camera / swipe: never leave it that way
                Level4Graveyard.RestoreSquad();
                L6Snowmobile.ClearAll();
            }
            L8Intro.ClearAll();
            L8Overlord.ClearAll();
            L8Totem.ClearAll();
            L8Meteor.ClearAll();
            L8Rift.ClearAll();
            L8Judgement.ClearAll();
            if (s_course != null) { Object.Destroy(s_course); s_course = null; }
            if (!IsActive) return;
            L7Wolf.ClearAll();
            L6Giant.ClearAll();
            L6IceFall.ClearAll();
            L6SpikeWave.ClearAll();
        }

        public static void RegisterCourse(GameObject course)
        {
            if (s_course != null && s_course != course) Object.Destroy(s_course);
            s_course = course;
        }

        /// <summary>Bullet routing (the brute and the drums are already routed by Level2Arena).</summary>
        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return L8Totem.TryBulletHit(p, step, damage) || L7Wolf.TryBulletHit(p, step, damage) ||
                   L6Giant.TryBulletHit(p, step, damage) || L8Overlord.TryBulletHit(p, step, damage);
        }

        public static void BlastNear(Vector3 at, float radius)
        {
            if (!IsActive) return;
            L7Wolf.KillNear(at, radius);
            L6Giant.BlastNear(at, radius);
            L8Overlord.BlastNear(at, radius);
        }

        // ───────────────────────── art ─────────────────────────

        private static Material s_floor, s_ground, s_obsidian, s_stone, s_glow, s_core, s_warn, s_safe, s_shield, s_barBack, s_barFill;

        public static Material FloorMaterial => s_floor != null ? s_floor : (s_floor = Cracked("M_L8_Floor", new Color(0.13f, 0.11f, 0.16f), new Color(0.27f, 0.23f, 0.31f), new Color(0.86f, 0.28f, 1f), 211, 0.18f));
        private static Material Ground => s_ground != null ? s_ground : (s_ground = Cracked("M_L8_Ground", new Color(0.06f, 0.04f, 0.09f), new Color(0.13f, 0.09f, 0.17f), new Color(0.52f, 0.12f, 0.75f), 307, 0.05f));
        public static Material Obsidian => s_obsidian != null ? s_obsidian : (s_obsidian = Level2Arena.Lit("M_L8_Obsidian", new Color(0.13f, 0.09f, 0.18f), 0.75f, 0.35f));
        public static Material Stone => s_stone != null ? s_stone : (s_stone = Level2Arena.Lit("M_L8_Stone", new Color(0.24f, 0.2f, 0.27f), 0.12f));
        public static Material Glow => s_glow != null ? s_glow : (s_glow = Level2Arena.Unlit("M_L8_Glow", new Color(0.72f, 0.22f, 1f, 0.8f), true));
        public static Material Core => s_core != null ? s_core : (s_core = Level2Arena.Unlit("M_L8_Core", new Color(0.95f, 0.65f, 1f, 1f)));
        public static Material Warn => s_warn != null ? s_warn : (s_warn = Level2Arena.Unlit("M_L8_Warn", new Color(1f, 0.1f, 0.12f, 0.45f)));
        public static Material Safe => s_safe != null ? s_safe : (s_safe = Level2Arena.Unlit("M_L8_Safe", new Color(0.2f, 1f, 0.4f, 0.34f)));
        public static Material Shield => s_shield != null ? s_shield : (s_shield = Level2Arena.Unlit("M_L8_Shield", new Color(0.7f, 0.35f, 1f, 0.24f)));
        public static Material BarBack => s_barBack != null ? s_barBack : (s_barBack = Level2Arena.Unlit("M_L8_BarBack", new Color(0f, 0f, 0f, 0.8f)));
        public static Material BarFill => s_barFill != null ? s_barFill : (s_barFill = Level2Arena.Unlit("M_L8_BarFill", new Color(0.9f, 0.18f, 0.55f, 1f)));

        /// <summary>Dark flagstones split by glowing fractures (tiles seamlessly).</summary>
        private static Material Cracked(string name, Color dark, Color light, Color glow, int seed, float glowAmount)
        {
            const int S = 256, CELLS = 5;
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
                    float wu = u + 0.1f * Mathf.Sin(v * Mathf.PI * 1.6f * 2f), wv = v + 0.1f * Mathf.Sin(u * Mathf.PI * 1.2f * 2f);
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
                    Color c = Color.Lerp(dark, light, Mathf.Clamp01(shade[best] * 0.7f + ((x * 31 + y * 17) % 23) / 90f));
                    float edge = d2 - d1;
                    bool lit = shade[best] > 0.62f;
                    if (edge < 0.035f) c = lit ? glow : dark * 0.45f;
                    else if (lit && edge < 0.16f) c = Color.Lerp(c, glow, glowAmount * (1f - (edge - 0.035f) / 0.125f) * 2f);
                    c.a = 1f;
                    px[y * S + x] = c;
                }
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { name = "T_" + name, wrapMode = TextureWrapMode.Repeat };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            var m = Level2Arena.Lit(name, Color.white, 0.25f, 0.1f);
            m.mainTexture = tex;
            return m;
        }

        private static int s_segCounter;

        /// <summary>Both sides of a 30 m segment: cracked wasteland, obsidian spikes, skull pillars, far crags.</summary>
        public static void BuildSegmentSides(Transform root, float segLen)
        {
            if (root == null) return;
            int seg = s_segCounter++;
            for (int s = -1; s <= 1; s += 2)
            {
                var sheet = L5Art.Prim(PrimitiveType.Quad, root, "L8_Ground", new Vector3(s * 23.3f, -0.03f, segLen * 0.5f), new Vector3(40f, segLen, 1f), Ground, Quaternion.Euler(90f, 0f, 0f));
                var r = sheet.GetComponent<MeshRenderer>();
                r.shadowCastingMode = ShadowCastingMode.Off;
                var mpb = new MaterialPropertyBlock();
                mpb.SetVector("_MainTex_ST", new Vector4(5f, 4f, 0f, 0f));
                r.SetPropertyBlock(mpb);

                int k = seg * 2 + (s > 0 ? 1 : 0);
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, root, "L8_Curb", new Vector3(s * 3.5f, 0.12f, segLen * 0.5f), new Vector3(0.35f, 0.3f, segLen), Stone));
                for (int i = 0; i < 2; i++)
                {
                    float z = segLen * (0.25f + 0.5f * i);
                    Pillar(root, new Vector3(s * 4.6f, 0f, z), 3.4f + 0.4f * ((k + i) % 3), s > 0 ? -90f : 90f);
                }
                for (int i = 0; i < 5; i++)
                {
                    float x = 5.8f + ((k * 3 + i * 5) % 6) * 1.2f, z = segLen * (0.1f + 0.2f * i);
                    float h = 1.4f + ((k + i * 2) % 4) * 0.9f;
                    L6Art.ConeAt(root, new Vector3(s * x, 0f, z), h * 0.5f, h, Obsidian, Quaternion.Euler(((i % 3) - 1) * 12f, k * 43f, ((k + i) % 3 - 1) * 14f));
                }
                if (((seg + (s > 0 ? 1 : 0)) % 2) == 0)
                {
                    var crag = new GameObject("L8_Crag").transform;
                    crag.SetParent(root, false);
                    crag.localPosition = new Vector3(s * (24f + (k % 3) * 4f), 0f, segLen * 0.5f);
                    L6Art.ConeAt(crag, Vector3.zero, 11f, 14f, Obsidian);
                    L6Art.ConeAt(crag, new Vector3(3.5f, 0f, 3f), 7f, 9f, Stone);
                }
            }
        }

        private static void Pillar(Transform root, Vector3 pos, float height, float yaw)
        {
            if (L6Art.Place("Level8/SkullPillar/SkullPillar", root, pos, height, yaw) == null)
            {
                L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, root, "L8_PillarFb", pos + Vector3.up * height * 0.4f, new Vector3(0.7f, height * 0.8f, 0.7f), Obsidian));
                L6Art.ConeAt(root, pos + Vector3.up * height * 0.8f, 0.5f, height * 0.3f, Core);
            }
            var glow = L5Art.Prim(PrimitiveType.Quad, root, "L8_PillarGlow", pos + new Vector3(0f, height, -0.3f), new Vector3(1.4f, 1.4f, 1f), Glow, Quaternion.Euler(34f, 0f, 0f));
            L5Art.NoShadow(glow);
        }

        /// <summary>The citadel gate the champions walk out of.</summary>
        public static void BuildCitadel(Transform course, float localZ, float gateAhead)
        {
            var root = new GameObject("L8_Citadel").transform;
            root.SetParent(course, false);
            root.localPosition = new Vector3(0f, 0f, localZ);
            var gate = L6Art.Place("Level8/CitadelGate/CitadelGate", root, new Vector3(0f, -0.35f, gateAhead), 14f, 180f, true, false);
            if (gate != null)
            {
                // the model is pale stone: wash it down to a gloomy violet
                var mpb = new MaterialPropertyBlock();
                mpb.SetColor("_Color", new Color(0.5f, 0.4f, 0.62f));
                foreach (var r in gate.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(mpb);
            }
            else
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    L5Art.Prim(PrimitiveType.Cube, root, "Tower", new Vector3(s * 5.8f, 5f, gateAhead), new Vector3(3.4f, 10f, 3f), Stone);
                    L6Art.ConeAt(root, new Vector3(s * 5.8f, 10f, gateAhead), 4f, 4f, Obsidian);
                }
                L5Art.Prim(PrimitiveType.Cube, root, "Arch", new Vector3(0f, 8.4f, gateAhead), new Vector3(8.4f, 1.8f, 2f), Stone);
                L5Art.Prim(PrimitiveType.Sphere, root, "Skull", new Vector3(0f, 9.8f, gateAhead - 0.6f), Vector3.one * 2f, Obsidian);
            }
        }

        public static void Shake(float k) => Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(k);
        public static void Pop(string text) => MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop(text);
    }

    public class L8Course : MonoBehaviour
    {
        public static L8Course Build(float worldStartZ)
        {
            var go = new GameObject("L8_Course");
            go.transform.position = new Vector3(0f, 0f, worldStartZ);
            Level8Citadel.RegisterCourse(go);
            return go.AddComponent<L8Course>();
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float v = Level2Arena.RoadSpeed;
            if (v > 0f) transform.position += Vector3.back * (v * Time.deltaTime);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  VOID METEOR — red circle, then a burning-violet rock slams the spot.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L8Meteor : MonoBehaviour
    {
        private static readonly List<L8Meteor> s_all = new List<L8Meteor>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float WARN = 1.1f, FALL = 0.5f;
        private float radius, t;
        private int lost;
        private Transform ring, rock;

        public static void Spawn(Vector3 at, float radius, int soldiersLost, float delay)
        {
            var go = new GameObject("L8_Meteor");
            go.transform.position = new Vector3(at.x, 0f, at.z);
            var m = go.AddComponent<L8Meteor>();
            m.radius = radius;
            m.lost = soldiersLost;
            m.t = -delay;
            var ring = L5Art.Prim(PrimitiveType.Cylinder, go.transform, "Ring", new Vector3(0f, 0.05f, 0f), new Vector3(radius * 2f, 0.01f, radius * 2f), Level8Citadel.Warn);
            L5Art.NoShadow(ring);
            m.ring = ring.transform;
            ring.SetActive(false);
            m.rock = new GameObject("Rock").transform;
            m.rock.SetParent(go.transform, false);
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Cube, m.rock, "Core", Vector3.zero, Vector3.one * radius * 0.85f, Level8Citadel.Obsidian, Quaternion.Euler(30f, 15f, 45f)));
            L5Art.NoShadow(L5Art.Prim(PrimitiveType.Quad, m.rock, "Halo", Vector3.zero, Vector3.one * radius * 2.6f, Level8Citadel.Glow, Quaternion.Euler(34f, 0f, 0f)));
            m.rock.gameObject.SetActive(false);
            s_all.Add(m);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            t += dt;
            if (t < 0f) return;
            if (!ring.gameObject.activeSelf) ring.gameObject.SetActive(true);
            float s = radius * 2f * (0.85f + 0.15f * Mathf.Abs(Mathf.Sin(t * 12f)));
            ring.localScale = new Vector3(s, 0.01f, s);
            if (t < WARN - FALL) return;
            if (!rock.gameObject.activeSelf) rock.gameObject.SetActive(true);
            float k = Mathf.Clamp01((t - (WARN - FALL)) / FALL);
            rock.localPosition = Vector3.Lerp(new Vector3(3f, 15f, 6f), new Vector3(0f, radius * 0.4f, 0f), k * k);
            rock.GetChild(0).Rotate(260f * dt, 180f * dt, 0f);
            L5Fx.Emit(rock.position, new Vector3(0.6f, 1.6f, 1f), radius * 0.8f, 0.4f, Level8Citadel.Void);
            if (k < 1f) return;

            Vector3 p = transform.position;
            var leader = PlayerRunnerController.Instance;
            if (leader != null && Mathf.Abs(leader.transform.position.z - p.z) < radius + 0.6f &&
                Level3Bridge.SquadOverlap(p.x - radius, p.x + radius) > 0.15f)
                Level3Bridge.HurtTeam(lost, p, 0.25f);
            L2Explosion.Spawn(p + Vector3.up * 0.4f, radius * 1.3f, true);
            L5Fx.Puff(p + Vector3.up * 0.2f, 12, radius, 1.6f, Level8Citadel.Smoke, 1.1f);
            L5Fx.Grains(p + Vector3.up * 0.4f, 22, 7f, Level8Citadel.Void, 0.16f);
            var crowd = HordeCrowd.Instance;
            if (crowd != null) crowd.KillInRadius(p, radius);
            Level8Citadel.Shake(0.24f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(p);
            Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  RIFT — a row of obsidian blades bursts out of the ground, racing down one strip toward the squad.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L8Rift : MonoBehaviour
    {
        private static readonly List<L8Rift> s_all = new List<L8Rift>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float SPEED = 15f, STEP = 0.95f;
        private float halfW, length, front, t;
        private int lost, count;
        private bool hit;
        private readonly List<Transform> rows = new List<Transform>(30);

        public static void Spawn(Vector3 from, float width, float length, int soldiersLost)
        {
            var go = new GameObject("L8_Rift");
            go.transform.position = new Vector3(from.x, 0f, from.z);
            var w = go.AddComponent<L8Rift>();
            w.halfW = width * 0.5f;
            w.length = Mathf.Max(2f, length);
            w.lost = soldiersLost;
            s_all.Add(w);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            front = Mathf.Min(length, front + SPEED * dt);
            while (count * STEP <= front && count < 30)
            {
                var row = new GameObject("Row").transform;
                row.SetParent(transform, false);
                row.localPosition = new Vector3(0f, 0f, -count * STEP);
                for (int i = -1; i <= 1; i++)
                    L6Art.ConeAt(row, new Vector3(i * halfW * 0.65f + Random.Range(-0.15f, 0.15f), 0f, Random.Range(-0.2f, 0.2f)),
                                 Random.Range(0.5f, 0.7f), Random.Range(0.9f, 1.5f) * (i == 0 ? 1.25f : 1f), Level8Citadel.Obsidian,
                                 Quaternion.Euler(Random.Range(-20f, 6f), 0f, i * -16f));
                row.localScale = new Vector3(1f, 0.05f, 1f);
                rows.Add(row);
                count++;
                L5Fx.Puff(row.position, 3, halfW * 0.6f, 1.2f, Level8Citadel.Void, 0.55f);
            }
            bool sinking = front >= length;
            if (sinking) t += dt;
            float target = sinking && t > 0.45f ? 0f : 1f;
            for (int i = 0; i < rows.Count; i++)
                rows[i].localScale = new Vector3(1f, Mathf.MoveTowards(rows[i].localScale.y, target, dt * (target > 0f ? 10f : 3f)), 1f);

            float lz = Level2Arena.LeaderZ;
            if (!hit && transform.position.z - front <= lz + 0.4f)
            {
                hit = true;
                float x = transform.position.x;
                float ov = Level3Bridge.SquadOverlap(x - halfW, x + halfW);
                if (ov > 0.12f)
                    Level3Bridge.HurtTeam(Mathf.Max(3, Mathf.RoundToInt(lost * Mathf.Clamp01(ov * 1.4f))), new Vector3(x, 0f, lz), 0.3f);
            }
            if (t > 1f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  JUDGEMENT — three lanes: two glow red, one stays green. Then the red ones erupt.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L8Judgement : MonoBehaviour
    {
        private static readonly List<L8Judgement> s_all = new List<L8Judgement>();
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private const float LANE_W = 2.1f, WARN = 1.35f;
        private static readonly float[] LANE_X = { -2.15f, 0f, 2.15f };
        private int safe, lost;
        private float t, delay, lz;
        private bool shown, fired;
        private readonly Transform[] strips = new Transform[3];
        private readonly List<Transform> blades = new List<Transform>(48);

        public static void Spawn(int safeLane, int soldiersLost, float delay)
        {
            var j = new GameObject("L8_Judgement").AddComponent<L8Judgement>();
            j.safe = Mathf.Clamp(safeLane, 0, 2);
            j.lost = soldiersLost;
            j.delay = delay;
            s_all.Add(j);
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Update()
        {
            if (!Level2Arena.Running) return;
            float dt = Time.deltaTime;
            if (delay > 0f) { delay -= dt; return; }
            if (!shown)
            {
                shown = true;
                lz = Level2Arena.LeaderZ;
                for (int i = 0; i < 3; i++)
                {
                    var q = L5Art.Prim(PrimitiveType.Quad, transform, "Lane", new Vector3(LANE_X[i], 0.04f + i * 0.001f, lz + 6f), new Vector3(LANE_W, 15f, 1f),
                                       i == safe ? Level8Citadel.Safe : Level8Citadel.Warn, Quaternion.Euler(90f, 0f, 0f));
                    L5Art.NoShadow(q);
                    strips[i] = q.transform;
                }
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieGroan();
            }
            t += dt;
            if (!fired)
            {
                float pulse = 0.88f + 0.12f * Mathf.Abs(Mathf.Sin(t * 11f));
                for (int i = 0; i < 3; i++) if (i != safe) strips[i].localScale = new Vector3(LANE_W * pulse, 15f, 1f);
                if (t < WARN) return;
                fired = true;
                for (int i = 0; i < 3; i++)
                {
                    if (i == safe) continue;
                    for (float z = -1f; z <= 12f; z += 1.3f)
                    {
                        var b = L6Art.ConeAt(transform, new Vector3(LANE_X[i] + Random.Range(-0.6f, 0.6f), 0f, lz + z), Random.Range(0.55f, 0.9f), Random.Range(1.4f, 2.6f), Level8Citadel.Obsidian,
                                             Quaternion.Euler(Random.Range(-14f, 14f), 0f, Random.Range(-14f, 14f))).transform;
                        blades.Add(b);
                        L5Fx.Puff(b.position, 2, 0.5f, 1.8f, Level8Citadel.Void, 0.7f);
                    }
                    float x = LANE_X[i], h = LANE_W * 0.5f;
                    float ov = Level3Bridge.SquadOverlap(x - h, x + h);
                    if (ov > 0.18f) Level3Bridge.HurtTeam(Mathf.Max(3, Mathf.RoundToInt(lost * ov)), new Vector3(x, 0f, lz), 0.25f);
                }
                for (int i = 0; i < 3; i++) strips[i].gameObject.SetActive(false);
                Level8Citadel.Shake(0.35f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(new Vector3(0f, 0f, lz + 5f));
                return;
            }
            if (t > WARN + 0.35f)
                for (int i = 0; i < blades.Count; i++)
                    blades[i].localScale = new Vector3(blades[i].localScale.x, Mathf.MoveTowards(blades[i].localScale.y, 0f, dt * 9f), blades[i].localScale.z);
            if (t > WARN + 0.75f) Destroy(gameObject);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  SOUL TOTEM — feeds the Overlord's shield. Break every totem to open him up.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L8Totem : MonoBehaviour
    {
        private static readonly List<L8Totem> s_all = new List<L8Totem>();
        public static int AliveCount => s_all.Count;
        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        private int hp, shownHp = -1;
        private float flash, t;
        private Transform body, beam, owner;
        private TextMeshPro hpText;

        public static void Spawn(Vector3 worldPos, int hp, Transform owner)
        {
            var go = new GameObject("L8_SoulTotem");
            go.transform.position = new Vector3(worldPos.x, 0f, worldPos.z);
            var s = go.AddComponent<L8Totem>();
            s.hp = Mathf.Max(5, hp);
            s.owner = owner;
            s.body = new GameObject("Body").transform;
            s.body.SetParent(go.transform, false);
            if (L6Art.Place("Level8/SoulTotem/SoulTotem", s.body, Vector3.zero, 2.1f, 180f, false, true) == null)
            {
                L5Art.Prim(PrimitiveType.Cylinder, s.body, "Base", new Vector3(0f, 0.2f, 0f), new Vector3(1f, 0.2f, 1f), Level8Citadel.Stone);
                L6Art.ConeAt(s.body, new Vector3(0f, 1.2f, 0f), 0.75f, 0.8f, Level8Citadel.Core);
                L6Art.ConeAt(s.body, new Vector3(0f, 1.2f, 0f), 0.75f, 0.8f, Level8Citadel.Core, Quaternion.Euler(180f, 0f, 0f));
                for (int i = -1; i <= 1; i += 2) L6Art.ConeAt(s.body, new Vector3(i * 0.45f, 0.3f, 0f), 0.35f, 1.4f, Level8Citadel.Obsidian, Quaternion.Euler(0f, 0f, i * 14f));
            }
            var halo = L5Art.Prim(PrimitiveType.Quad, go.transform, "Halo", new Vector3(0f, 0.06f, 0f), new Vector3(2.4f, 2.4f, 1f), Level8Citadel.Glow, Quaternion.Euler(90f, 0f, 0f));
            L5Art.NoShadow(halo);
            var link = L5Art.Prim(PrimitiveType.Cube, go.transform, "Beam", Vector3.zero, Vector3.one, Level8Citadel.Shield);
            L5Art.NoShadow(link);
            s.beam = link.transform;
            var title = Level2Arena.Label(go.transform, new Vector3(0f, 3.15f, 0f), new Vector2(2.2f, 0.5f), "BREAK IT!", new Color(1f, 0.6f, 1f), new Color32(55, 0, 80, 255));
            title.gameObject.AddComponent<L3FaceCamera>();
            s.hpText = Level2Arena.Label(go.transform, new Vector3(0f, 2.65f, 0f), new Vector2(1.2f, 0.45f), "", Color.white, new Color32(55, 0, 80, 255));
            s.hpText.gameObject.AddComponent<L3FaceCamera>();
            L5Fx.Puff(go.transform.position + Vector3.up, 14, 0.8f, 1.8f, Level8Citadel.Void, 0.8f);
            s_all.Add(s);
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var s = s_all[i];
                if (s == null) continue;
                Vector3 c = s.transform.position;
                if (Mathf.Abs(c.x - p.x) > 0.65f) continue;
                if (c.z + 0.5f < p.z || c.z - 0.5f > p.z + step) continue;
                BulletImpactFx.Emit(new Vector3(p.x, Mathf.Clamp(p.y, 0.5f, 1.8f), c.z - 0.5f));
                s.hp -= Mathf.Max(1, damage);
                s.flash = 1f;
                if (s.hp <= 0) s.Break();
                return true;
            }
            return false;
        }

        private void OnDestroy() => s_all.Remove(this);

        private void Break()
        {
            Vector3 c = transform.position + Vector3.up * 1.2f;
            s_all.Remove(this);
            L2Explosion.Spawn(c, 1.8f, true);
            L5Fx.Grains(c, 30, 7f, Level8Citadel.Void, 0.17f);
            for (int i = 0; i < 6; i++) L2Debris.Spawn(c, new Color(0.45f, 0.2f, 0.65f), 0.22f, 6f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
            Destroy(gameObject);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            if (hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            body.localPosition = new Vector3(0f, 0.12f + 0.12f * Mathf.Sin(t * 2.6f), 0f);
            body.localScale = Vector3.one * (1f + 0.12f * flash);
            if (owner == null) { beam.gameObject.SetActive(false); return; }
            // a pulsing tether from the totem to the boss
            Vector3 a = transform.position + Vector3.up * 1.4f, b = owner.position + Vector3.up * 3f, d = b - a;
            beam.position = (a + b) * 0.5f;
            beam.rotation = Quaternion.LookRotation(d.sqrMagnitude > 0.01f ? d : Vector3.forward);
            float w = 0.12f + 0.06f * Mathf.Sin(t * 14f);
            beam.localScale = new Vector3(w, w, d.magnitude);
        }
    }
}
