using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Combat;
using MobControl.Crowd;
using MobControl.UI;

namespace MobControl.Level
{
    /// <summary>
    /// LEVEL 3 (content level 4) — "BRIDGE COLLAPSE". Levels 1 and 2 never run any of this.
    ///
    ///  RUN: the bridge is falling apart behind the team, so the road never stops rolling. On the way:
    ///       HOLES  — slabs of the deck are gone (dark drop to the river). Soldiers standing over one fall in.
    ///       FALLING STEEL — a red zone appears on the road and a steel girder crashes down on it.
    ///       zombie blocks + red explosive drums standing on the deck, and maths gate pairs (Level 2's).
    ///  FINALE: the deck ends at a broken gap. The team stops; the Red Devil leaps the gap and zombies climb up
    ///       its edge while the bridge collapses toward the team from behind — kill the boss before the countdown
    ///       runs out or the whole squad falls.
    /// It rides on Level 2's shared arena setup (road look, squad maths, gates, drums, bullets: Level2Arena.IsActive
    /// is on for both). Driven by ZombieRoadWaveSpawner.Level3BridgeRoutine.
    /// </summary>
    public static class Level3Bridge
    {
        public static bool IsActive { get; private set; }

        /// <summary>User (23 Nov 2026): a STABLE road — no black holes in the deck, no deck crumbling behind the team,
        /// no black broken gap at the end. Set false to bring the broken-bridge pieces back.</summary>
        public static readonly bool STABLE_ROAD = true;

        public const float RUN_LATERAL_SPEED = 1.0f;    // quick side-steps: holes and girders must be dodgeable
        public const float HOLD_LATERAL_SPEED = 0.6f;

        public static void SetActive(bool on)
        {
            IsActive = on;
            ResetRun();
        }

        /// <summary>The leader lifted into the chopper at the end of Level 3 (shrunk + controller off): restored on the next start.</summary>
        public static MonoBehaviour LiftedLeader;
        public static Vector3 LiftedLeaderScale;

        public static void ResetRun()
        {
            if (LiftedLeader != null)
            {
                LiftedLeader.transform.localScale = LiftedLeaderScale;
                LiftedLeader.enabled = true;
                LiftedLeader = null;
            }
            L3Hole.ClearRegistry();
            L3Sandbags.ClearRegistry();
            L3ZombieBrute.ClearRegistry();
            L3HpGate.ClearRegistry();
        }

        /// <summary>Half the squad's width around the leader (same estimate the horde uses for contact).</summary>
        public static float SquadHalfWidth
        {
            get
            {
                var p = PlayerRunnerController.Instance;
                return p != null ? 0.55f + Mathf.Min(1.35f, p.SquadAllyCount * 0.15f) : 0.55f;
            }
        }

        /// <summary>Share (0..1) of the squad's width that stands inside [x0, x1].</summary>
        public static float SquadOverlap(float x0, float x1)
        {
            var p = PlayerRunnerController.Instance;
            if (p == null) return 0f;
            float hw = SquadHalfWidth, lx = p.transform.position.x;
            float a = Mathf.Max(lx - hw, x0), b = Mathf.Min(lx + hw, x1);
            return Mathf.Clamp01((b - a) / (2f * hw));
        }

        public static bool LeaderInside(float x0, float x1)
        {
            var p = PlayerRunnerController.Instance;
            if (p == null) return false;
            float lx = p.transform.position.x;
            return lx > x0 + 0.1f && lx < x1 - 0.1f;
        }

        /// <summary>The team loses <paramref name="soldiers"/> (reserve first); with none left the leader takes the hit.</summary>
        public static void HurtTeam(int soldiers, Vector3 at, float leaderHpShare = 0.3f)
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null || leader.IsDead || soldiers <= 0) return;
            int left = soldiers;
            if (PowerStripManager.IsActive) left = PowerStripManager.Instance.AbsorbHits(soldiers);
            else while (left > 0 && leader.DeductSquadMember()) left--;
            if (left > 0) leader.TakeDamage(Mathf.Max(left, Mathf.CeilToInt(leader.MaxHealth * leaderHpShare)));
            SmashFx.Spawn(new Vector3(at.x, 0.05f, at.z), 1.2f, soldiers);
            BaseBreachFlash.Pulse(0.45f);
        }

        // ───────────────────────── shared art ─────────────────────────

        private static Material s_concrete, s_asphalt, s_rebar, s_steel, s_steelDark, s_crack, s_void, s_coneOrange, s_coneWhite;
        private static Mesh s_cone;

        public static Material Concrete => s_concrete != null ? s_concrete : (s_concrete = Level2Arena.Lit("M_L3_Concrete", new Color(0.62f, 0.61f, 0.58f), 0.08f));
        public static Material Asphalt => s_asphalt != null ? s_asphalt : (s_asphalt = Level2Arena.Lit("M_L3_Asphalt", new Color(0.2f, 0.2f, 0.22f), 0.15f));
        public static Material Rebar => s_rebar != null ? s_rebar : (s_rebar = Level2Arena.Lit("M_L3_Rebar", new Color(0.42f, 0.2f, 0.1f), 0.2f, 0.5f));
        public static Material Steel => s_steel != null ? s_steel : (s_steel = Level2Arena.Lit("M_L3_SteelRed", new Color(0.72f, 0.2f, 0.1f), 0.35f, 0.45f));
        public static Material SteelDark => s_steelDark != null ? s_steelDark : (s_steelDark = Level2Arena.Lit("M_L3_SteelDark", new Color(0.36f, 0.12f, 0.07f), 0.25f, 0.5f));
        public static Material Crack => s_crack != null ? s_crack : (s_crack = Level2Arena.Unlit("M_L3_Crack", new Color(0.03f, 0.03f, 0.04f, 0.9f)));
        public static Material ConeOrange => s_coneOrange != null ? s_coneOrange : (s_coneOrange = Level2Arena.Lit("M_L3_ConeOrange", new Color(1f, 0.42f, 0.05f), 0.45f));
        public static Material ConeWhite => s_coneWhite != null ? s_coneWhite : (s_coneWhite = Level2Arena.Lit("M_L3_ConeWhite", new Color(0.95f, 0.95f, 0.95f), 0.45f));

        /// <summary>The drop through a missing slab: near-black edges, deep river blue-green far below with glints.</summary>
        public static Material Void
        {
            get
            {
                if (s_void != null) return s_void;
                const int N = 64;
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "L3_Void" };
                var px = new Color32[N * N];
                var rnd = new System.Random(7);
                for (int y = 0; y < N; y++)
                    for (int x = 0; x < N; x++)
                    {
                        float u = (x + 0.5f) / N * 2f - 1f, v = (y + 0.5f) / N * 2f - 1f;
                        float edge = Mathf.Clamp01(Mathf.Max(Mathf.Abs(u), Mathf.Abs(v)));
                        float deep = 1f - edge * edge;                          // centre = the river, edges = shadow
                        Color c = Color.Lerp(new Color(0.01f, 0.01f, 0.015f), new Color(0.04f, 0.13f, 0.16f), deep * 0.9f);
                        if (deep > 0.35f && rnd.NextDouble() < 0.025) c = Color.Lerp(c, new Color(0.35f, 0.55f, 0.6f), 0.6f);   // glints on the water
                        px[y * N + x] = c;
                    }
                tex.SetPixels32(px);
                tex.Apply();
                s_void = new Material(Shader.Find("Sprites/Default")) { name = "M_L3_Void", mainTexture = tex, color = Color.white };
                return s_void;
            }
        }

        /// <summary>Traffic cone (lathe mesh, built once).</summary>
        public static GameObject Cone(Transform parent, Vector3 localPos, float h = 0.55f)
        {
            if (s_cone == null)
            {
                const int SEG = 14;
                var verts = new List<Vector3>(); var tris = new List<int>();
                // base ring (y 0) → tip (y 1); radius 0.5 → 0.08
                for (int i = 0; i <= SEG; i++)
                {
                    float a = i / (float)SEG * Mathf.PI * 2f;
                    Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(d * 0.5f);
                    verts.Add(d * 0.08f + Vector3.up);
                }
                for (int i = 0; i < SEG; i++)
                {
                    int a = i * 2, b = a + 1, c = a + 2, d = a + 3;
                    tris.Add(a); tris.Add(b); tris.Add(c);
                    tris.Add(c); tris.Add(b); tris.Add(d);
                }
                s_cone = new Mesh { name = "L3_Cone" };
                s_cone.SetVertices(verts);
                s_cone.SetTriangles(tris, 0);
                s_cone.RecalculateNormals();
                s_cone.RecalculateBounds();
            }
            var go = new GameObject("Cone");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var body = new GameObject("Body");
            body.transform.SetParent(go.transform, false);
            body.transform.localScale = new Vector3(h * 0.6f, h, h * 0.6f);
            body.AddComponent<MeshFilter>().sharedMesh = s_cone;
            body.AddComponent<MeshRenderer>().sharedMaterial = ConeOrange;
            var band = Level2Arena.Box(go.transform, "Band", new Vector3(0f, h * 0.55f, 0f), new Vector3(h * 0.26f, h * 0.12f, h * 0.26f), ConeWhite);
            band.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Level2Arena.Box(go.transform, "Foot", new Vector3(0f, 0.02f, 0f), new Vector3(h * 0.7f, 0.04f, h * 0.7f), ConeOrange);
            return go;
        }

        /// <summary>Jagged broken-concrete rim + rebar along one edge of a hole (local X from x0 to x1 at depth z).</summary>
        public static void BrokenEdge(Transform parent, float x0, float x1, float z, float inward, System.Random rnd)
        {
            for (float x = x0; x < x1; x += 0.32f)
            {
                float s = 0.18f + (float)rnd.NextDouble() * 0.28f;
                var chunk = Level2Arena.Box(parent, "Chunk", new Vector3(x + (float)rnd.NextDouble() * 0.2f, 0.02f + s * 0.12f, z + inward * s * 0.35f),
                                            new Vector3(s * 1.3f, s * 0.45f, s), rnd.NextDouble() < 0.6 ? Concrete : Asphalt,
                                            Quaternion.Euler((float)rnd.NextDouble() * 40f - 20f, (float)rnd.NextDouble() * 70f, (float)rnd.NextDouble() * 30f - 15f));
                chunk.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (rnd.NextDouble() < 0.28)
                {
                    float len = 0.35f + (float)rnd.NextDouble() * 0.45f;
                    var bar = Level2Arena.Box(parent, "Rebar", new Vector3(x, 0.08f, z + inward * len * 0.4f), new Vector3(0.035f, 0.035f, len), Rebar,
                                              Quaternion.Euler(-12f - (float)rnd.NextDouble() * 35f * Mathf.Sign(inward), (float)rnd.NextDouble() * 50f - 25f, 0f));
                    bar.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
            }
        }

        /// <summary>A few dark crack lines on the deck radiating from a point.</summary>
        public static void Cracks(Transform parent, Vector3 localCenter, int n, float len, System.Random rnd)
        {
            for (int i = 0; i < n; i++)
            {
                float ang = (float)rnd.NextDouble() * 360f;
                float l = len * (0.5f + (float)rnd.NextDouble() * 0.8f);
                Quaternion rot = Quaternion.Euler(90f, ang, 0f);
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Object.Destroy(q.GetComponent<Collider>());
                q.name = "Crack";
                q.transform.SetParent(parent, false);
                q.transform.localPosition = localCenter + dir * l * 0.5f + Vector3.up * 0.018f;
                q.transform.localRotation = rot * Quaternion.Euler(0f, 0f, 90f);
                q.transform.localScale = new Vector3(l, 0.05f + (float)rnd.NextDouble() * 0.04f, 1f);
                var r = q.GetComponent<MeshRenderer>();
                r.sharedMaterial = Crack;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  THE BRIDGE COURSE: holds the holes, girders, gantries and the broken end; slides at the road's speed.
    // ═════════════════════════════════════════════════════════════════════
    public class L3Course : MonoBehaviour
    {
        public float StopLocalZ { get; private set; }
        /// <summary>World Z of the broken edge where the deck ends.</summary>
        public float EdgeZ => transform.position.z + StopLocalZ;
        /// <summary>Metres the road has rolled since the course was laid.</summary>
        public float Travelled => startZ - transform.position.z;
        private float startZ;

        public static L3Course Build(float edgeLocalZ)
        {
            var go = new GameObject("L3_BridgeCourse");
            go.transform.SetParent(Level2Arena.Root, false);
            go.transform.position = new Vector3(0f, 0f, Level2Arena.LeaderZ);
            var c = go.AddComponent<L3Course>();
            c.startZ = go.transform.position.z;
            c.StopLocalZ = edgeLocalZ;
            // the real suspension bridge (user's Sketchfab model) replaces the old red steel portal frames;
            // without the model the frames are still built so the level never looks bare
            if (L3SuspensionBridge.Build(c.transform, edgeLocalZ) == null) c.BuildGantries();
            else c.BuildDeckCracks();
            c.BuildBrokenEnd();
            return c;
        }

        private void Update()
        {
            if (!Level2Arena.Running) return;
            transform.position += Vector3.back * Level2Arena.RoadSpeed * Time.deltaTime;
        }

        /// <summary>Cracks across the deck every 30 m (what the gantries used to leave behind).</summary>
        private void BuildDeckCracks()
        {
            var rnd = new System.Random(31);
            for (float z = 18f; z < StopLocalZ - 4f; z += 30f)
                Level3Bridge.Cracks(transform, new Vector3((float)rnd.NextDouble() * 4f - 2f, 0f, z + 3f), 3, 1.6f, rnd);
        }

        /// <summary>Steel portal frames over the deck (some bent by the collapse).</summary>
        private void BuildGantries()
        {
            var rnd = new System.Random(31);
            for (float z = 18f; z < StopLocalZ - 4f; z += 30f)
            {
                var g = new GameObject("Gantry").transform;
                g.SetParent(transform, false);
                g.localPosition = new Vector3(0f, 0f, z);
                const float X = 4.05f, H = 7.4f;
                foreach (float sx in new[] { -1f, 1f })
                {
                    Level2Arena.Box(g, "Column", new Vector3(sx * X, H * 0.5f, 0f), new Vector3(0.38f, H, 0.38f), Level3Bridge.Steel);
                    Level2Arena.Box(g, "ColumnFoot", new Vector3(sx * X, 0.15f, 0f), new Vector3(0.7f, 0.3f, 0.7f), Level3Bridge.SteelDark);
                    // diagonal brace column → beam
                    Level2Arena.Box(g, "Brace", new Vector3(sx * (X - 0.9f), H - 0.95f, 0f), new Vector3(0.16f, 2.4f, 0.16f), Level3Bridge.SteelDark,
                                    Quaternion.Euler(0f, 0f, sx * 42f));
                }
                bool bent = rnd.NextDouble() < 0.45;
                var beam = Level2Arena.Box(g, "TopBeam", new Vector3(0f, H, 0f), new Vector3(X * 2f + 0.5f, 0.42f, 0.38f), Level3Bridge.Steel,
                                           bent ? Quaternion.Euler(0f, 0f, rnd.NextDouble() < 0.5 ? 5f : -5f) : (Quaternion?)null);
                beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Level2Arena.Box(g, "TopBeamLip", new Vector3(0f, H + 0.25f, 0f), new Vector3(X * 2f + 0.5f, 0.08f, 0.55f), Level3Bridge.SteelDark)
                    .GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Level3Bridge.Cracks(transform, new Vector3((float)rnd.NextDouble() * 4f - 2f, 0f, z + 3f), 3, 1.6f, rnd);
            }
        }

        /// <summary>The deck simply ends: a broken gap all across the road, then a stub of the far side.</summary>
        private void BuildBrokenEnd()
        {
            var rnd = new System.Random(99);
            var end = new GameObject("BrokenEnd").transform;
            end.SetParent(transform, false);
            end.localPosition = new Vector3(0f, 0f, StopLocalZ);
            if (Level3Bridge.STABLE_ROAD) return;   // stable road: the deck does not end in a black gap
            const float GAP = 7.5f, W = 3.75f;
            var v = Level2Arena.Box(end, "Gap", new Vector3(0f, 0.01f, GAP * 0.5f), new Vector3(W * 2f, 0.03f, GAP), Level3Bridge.Void);
            v.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Level3Bridge.BrokenEdge(end, -W, W, 0.05f, 1f, rnd);
            Level3Bridge.BrokenEdge(end, -W, W, GAP - 0.05f, -1f, rnd);
            L3BrokenDeck.Build(end, GAP);   // Meshy broken-deck chunk in the gap
            Level3Bridge.Cracks(end, new Vector3(-1.5f, 0f, -1.5f), 4, 2.2f, rnd);
            Level3Bridge.Cracks(end, new Vector3(1.6f, 0f, -2.2f), 4, 2.2f, rnd);
            // warning cones along the near edge
            for (float x = -2.9f; x <= 2.95f; x += 1.45f)
                Level3Bridge.Cone(end, new Vector3(x + (float)rnd.NextDouble() * 0.2f, 0f, -0.55f), 0.6f).transform.localRotation =
                    Quaternion.Euler((float)rnd.NextDouble() * 8f, 0f, (float)rnd.NextDouble() * 8f);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  HOLE: a missing slab. Soldiers over it fall to the river (once per hole); zombies walking in fall too.
    // ═════════════════════════════════════════════════════════════════════
    public class L3Hole : MonoBehaviour
    {
        private static readonly List<L3Hole> s_all = new List<L3Hole>();
        public static void ClearRegistry() => s_all.Clear();

        private float x0, x1, depth;
        private bool sprung;
        private float nextSweep;

        public static L3Hole Build(Transform course, float localZ, float x0, float x1, float depth, int seed)
        {
            var go = new GameObject("L3_Hole");
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3(0f, 0f, localZ);
            var h = go.AddComponent<L3Hole>();
            h.x0 = x0; h.x1 = x1; h.depth = depth;
            h.BuildLook(seed);
            return h;
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        private void BuildLook(int seed)
        {
            var rnd = new System.Random(seed);
            float w = x1 - x0, cx = (x0 + x1) * 0.5f;
            var v = Level2Arena.Box(transform, "Void", new Vector3(cx, 0.012f, depth * 0.5f), new Vector3(w, 0.03f, depth), Level3Bridge.Void);
            v.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // jagged rim on the sides that are not the road edge
            Level3Bridge.BrokenEdge(transform, x0, x1, 0.04f, 1f, rnd);
            Level3Bridge.BrokenEdge(transform, x0, x1, depth - 0.04f, -1f, rnd);
            if (x0 > -3.2f) SideEdge(x0, 1f, rnd);
            if (x1 < 3.2f) SideEdge(x1, -1f, rnd);
            Level3Bridge.Cracks(transform, new Vector3(cx, 0f, -0.4f), 3, Mathf.Min(1.8f, w * 0.6f), rnd);
            // cones at the front corners that are on the deck
            if (x0 > -3.2f) Level3Bridge.Cone(transform, new Vector3(x0 - 0.25f, 0f, -0.45f), 0.5f);
            if (x1 < 3.2f) Level3Bridge.Cone(transform, new Vector3(x1 + 0.25f, 0f, -0.45f), 0.5f);
        }

        private void SideEdge(float x, float inward, System.Random rnd)
        {
            for (float z = 0f; z < depth; z += 0.32f)
            {
                float s = 0.18f + (float)rnd.NextDouble() * 0.26f;
                var chunk = Level2Arena.Box(transform, "Chunk", new Vector3(x + inward * s * 0.35f, 0.02f + s * 0.12f, z + (float)rnd.NextDouble() * 0.2f),
                                            new Vector3(s, s * 0.45f, s * 1.3f), rnd.NextDouble() < 0.6 ? Level3Bridge.Concrete : Level3Bridge.Asphalt,
                                            Quaternion.Euler((float)rnd.NextDouble() * 30f - 15f, (float)rnd.NextDouble() * 70f, (float)rnd.NextDouble() * 40f - 20f));
                chunk.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            float z0 = transform.position.z, z1 = z0 + depth;
            float lz = leader.transform.position.z;
            if (z1 < lz - 6f) { Destroy(gameObject); return; }

            // zombies that walk into it drop away
            var crowd = HordeCrowd.Instance;
            if (crowd != null && Time.time >= nextSweep && z0 - lz < 45f)
            {
                nextSweep = Time.time + 0.1f;
                float r = Mathf.Min(depth, x1 - x0) * 0.5f;
                for (float x = x0 + r; x <= x1 - r + 0.01f; x += r)
                    crowd.KillInRadius(new Vector3(x, 0f, z0 + depth * 0.5f), r * 0.9f);
            }

            // the squad steps over it: whoever stands above it falls (checked while the hole passes under the team)
            if (sprung || !Level2Arena.Running) return;
            if (z0 > lz + 0.45f || z1 < lz - 0.6f) return;
            float frac = Level3Bridge.SquadOverlap(x0, x1);
            if (frac <= 0.02f) return;
            sprung = true;
            int squad = Level2Arena.Squad;
            bool leaderIn = Level3Bridge.LeaderInside(x0, x1);
            int lost = Mathf.Max(2, Mathf.CeilToInt(squad * frac * 0.55f));
            if (leaderIn) lost = Mathf.Max(lost, Mathf.CeilToInt(squad * 0.6f) + 3);
            Vector3 lp = leader.transform.position;
            float fx = Mathf.Clamp(lp.x, x0 + 0.3f, x1 - 0.3f);
            for (int i = 0; i < Mathf.Min(6, lost); i++)
                leader.SpawnMemberLostEffect(new Vector3(fx + Random.Range(-0.6f, 0.6f), 0.3f, lp.z + Random.Range(-0.4f, 0.4f)));
            Level3Bridge.HurtTeam(lost, new Vector3(fx, 0f, lp.z + 0.4f), leaderIn ? 0.45f : 0.25f);
            L3FallChunk.Burst(new Vector3(fx, 0f, lp.z + 0.3f), 6, 0.9f);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(leaderIn ? 0.35f : 0.2f);
            ZombieRunnerUIManager.Instance?.ShowMultiplierPop(leaderIn ? "WATCH YOUR STEP!" : "FELL! -" + lost);
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  FALLING GIRDER: a red zone on the deck; when it nears the team a steel I-beam crashes down on it.
    // ═════════════════════════════════════════════════════════════════════
    public class L3FallingBeam : MonoBehaviour
    {
        private float x0, x1, t = -1f, pulse;
        private Transform beam, zone, shadow;
        private Renderer zoneR, shadowR;
        private MaterialPropertyBlock mpb;
        private bool landed;
        private const float FALL_TIME = 0.75f, DROP_H = 11f, ZONE_D = 1.5f;
        private static readonly int ID_COLOR = Shader.PropertyToID("_Color");
        private static Material s_zone, s_shadow;

        public static L3FallingBeam Build(Transform course, float localZ, float x0, float x1)
        {
            var go = new GameObject("L3_FallingBeam");
            go.transform.SetParent(course, false);
            go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, 0f, localZ);
            var b = go.AddComponent<L3FallingBeam>();
            b.x0 = x0; b.x1 = x1;
            b.BuildLook();
            return b;
        }

        private void BuildLook()
        {
            if (s_zone == null)
            {
                s_zone = Level2Arena.Unlit("M_L3_DangerZone", new Color(1f, 0.1f, 0.05f, 0.45f));
                s_shadow = Level2Arena.Unlit("M_L3_BeamShadow", new Color(0f, 0f, 0f, 0.5f), true);
            }
            mpb = new MaterialPropertyBlock();
            float w = x1 - x0;
            zone = Level2Arena.Box(transform, "Zone", new Vector3(0f, 0.02f, 0f), new Vector3(w, 0.01f, ZONE_D), s_zone).transform;
            zoneR = zone.GetComponent<Renderer>();
            zoneR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // hazard border stripes
            for (int s = -1; s <= 1; s += 2)
                Level2Arena.Box(zone, "Edge", new Vector3(0f, 0.6f, s * 0.47f), new Vector3(1f, 1f, 0.06f), Level3Bridge.ConeOrange)
                    .GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var warn = Level2Arena.Label(transform, new Vector3(0f, 0.9f, 0f), new Vector2(1.6f, 0.8f), "!", new Color(1f, 0.85f, 0.1f), new Color32(120, 0, 0, 255));
            warn.name = "Warn";

            shadow = Level2Arena.Box(transform, "Shadow", new Vector3(0f, 0.025f, 0f), new Vector3(w + 0.8f, 0.01f, 0.9f), s_shadow).transform;
            shadowR = shadow.GetComponent<Renderer>();
            shadowR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            shadow.gameObject.SetActive(false);

            // steel I-beam lying across the road (along X), hidden up in the sky until it drops
            beam = new GameObject("Girder").transform;
            beam.SetParent(transform, false);
            float L = w + 1.4f;
            Level2Arena.Box(beam, "Web", Vector3.zero, new Vector3(L, 0.46f, 0.09f), Level3Bridge.Steel);
            Level2Arena.Box(beam, "FlangeTop", new Vector3(0f, 0.25f, 0f), new Vector3(L, 0.07f, 0.4f), Level3Bridge.Steel);
            Level2Arena.Box(beam, "FlangeBot", new Vector3(0f, -0.25f, 0f), new Vector3(L, 0.07f, 0.4f), Level3Bridge.Steel);
            for (float x = -L * 0.5f + 0.5f; x < L * 0.5f; x += 1.1f)
                Level2Arena.Box(beam, "Stiffener", new Vector3(x, 0f, 0f), new Vector3(0.06f, 0.44f, 0.36f), Level3Bridge.SteelDark);
            beam.localRotation = Quaternion.Euler(0f, 8f, 14f);
            beam.gameObject.SetActive(false);
        }

        private void Update()
        {
            var leader = PlayerRunnerController.Instance;
            if (leader == null) return;
            float dt = Time.deltaTime;
            float dz = transform.position.z - leader.transform.position.z;
            if (dz < -8f) { Destroy(gameObject); return; }

            // zone pulses faster as it comes closer
            if (!landed && zone != null)
            {
                pulse += dt * Mathf.Lerp(3f, 14f, Mathf.Clamp01(1f - dz / 30f));
                float a = 0.25f + 0.35f * (0.5f + 0.5f * Mathf.Sin(pulse));
                mpb.Clear();
                mpb.SetColor(ID_COLOR, new Color(1f, 0.1f, 0.05f, a));
                zoneR.SetPropertyBlock(mpb);
            }

            if (!Level2Arena.Running) return;
            float lead = Mathf.Max(1f, Level2Arena.RoadSpeed) * FALL_TIME + 1.1f;   // drop so it lands just in front of the squad
            if (t < 0f && dz <= lead && !landed)
            {
                t = 0f;
                beam.gameObject.SetActive(true);
                shadow.gameObject.SetActive(true);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayZombieAttack(transform.position);
            }
            if (t < 0f || landed) return;

            t += dt;
            float k = Mathf.Clamp01(t / FALL_TIME);
            beam.localPosition = new Vector3(0f, 0.3f + DROP_H * (1f - k * k), 0f);
            beam.localRotation = Quaternion.Euler(0f, 8f * (1f - k), 14f * (1f - k));
            shadow.localScale = new Vector3((x1 - x0 + 0.8f) * (0.5f + 0.5f * k), 0.01f, 0.9f * (0.5f + 0.5f * k));
            if (k < 1f) return;

            // CRASH
            landed = true;
            Vector3 at = beam.position;
            HordeCrowd.Instance?.KillInRadius(new Vector3(at.x, 0f, at.z), (x1 - x0) * 0.5f + 0.4f);
            float frac = Level3Bridge.SquadOverlap(x0 - 0.2f, x1 + 0.2f);
            Vector3 lp = leader.transform.position;
            bool near = Mathf.Abs(transform.position.z - lp.z) < 2.2f;
            if (near && frac > 0.02f)
            {
                int squad = Level2Arena.Squad;
                int lost = Mathf.Clamp(Mathf.CeilToInt((4f + squad * 0.25f) * Mathf.Max(0.4f, frac)), 3, 40);
                Level3Bridge.HurtTeam(lost, new Vector3(Mathf.Clamp(lp.x, x0, x1), 0f, lp.z + 0.6f), 0.3f);
                ZombieRunnerUIManager.Instance?.ShowMultiplierPop("CRUSHED! -" + lost);
            }
            for (int i = 0; i < 9; i++)
                L2Debris.Spawn(at + new Vector3(Random.Range(x0 - transform.position.x, x1 - transform.position.x), 0.2f, 0f),
                               i % 2 == 0 ? new Color(0.7f, 0.22f, 0.1f) : new Color(0.6f, 0.6f, 0.58f), 0.16f, 5f);
            L3FallChunk.Burst(new Vector3(at.x, 0f, at.z), 5, (x1 - x0) * 0.5f);
            MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(at);
            Camera.main?.GetComponent<MobControl.Core.SmoothCameraFollow>()?.TriggerShake(near && frac > 0.02f ? 0.45f : 0.28f);
            if (zone != null) zone.gameObject.SetActive(false);
            var warn = transform.Find("Warn");
            if (warn != null) warn.gameObject.SetActive(false);
            Destroy(shadow.gameObject);
            beam.localPosition = new Vector3(0f, 0.28f, 0f);
            beam.localRotation = Quaternion.Euler(0f, 4f, 3f);
            Destroy(beam.gameObject, 0.25f);   // it breaks through the deck and drops away
        }
    }

    // ═════════════════════════════════════════════════════════════════════
    //  Concrete chunk that drops off the deck into the river (collapse behind the team, hole/girder bursts).
    // ═════════════════════════════════════════════════════════════════════
    public class L3FallChunk : MonoBehaviour
    {
        private Vector3 vel, spin;
        private float t;

        public static void Spawn(Vector3 at, float size, Vector3 velocity)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "L3_FallChunk";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(Level2Arena.Root, true);
            go.transform.position = at;
            go.transform.localScale = new Vector3(size * Random.Range(0.8f, 1.5f), size * 0.35f, size * Random.Range(0.7f, 1.2f));
            go.transform.rotation = Quaternion.Euler(Random.Range(-10f, 10f), Random.Range(0f, 360f), Random.Range(-10f, 10f));
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Random.value < 0.55f ? Level3Bridge.Asphalt : Level3Bridge.Concrete;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var c = go.AddComponent<L3FallChunk>();
            c.vel = velocity;
            c.spin = Random.insideUnitSphere * 220f;
        }

        public static void Burst(Vector3 at, int n, float spread)
        {
            for (int i = 0; i < n; i++)
                Spawn(at + new Vector3(Random.Range(-spread, spread), 0.05f, Random.Range(-0.4f, 0.4f)), Random.Range(0.18f, 0.38f),
                      new Vector3(Random.Range(-1f, 1f), Random.Range(1f, 3f), Random.Range(-0.5f, 0.5f)));
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            t += dt;
            vel.y -= 16f * dt;
            transform.position += (vel + Vector3.back * Level2Arena.RoadSpeed) * dt;
            transform.rotation = Quaternion.Euler(spin * dt) * transform.rotation;
            if (t > 2.2f || transform.position.y < -12f) Destroy(gameObject);
        }
    }
}
