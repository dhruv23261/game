using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MobControl.Level
{
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  LEVEL 7 INTRO (user design): a calm night on the lake under an AURORA → the Ice Behemoth's two small
    //  dragons fly over the camera screeching → far away the BEHEMOTH's dark silhouette rises out of the mist,
    //  roars and sinks away. (A submarine ending was tried and removed by the user.)
    //  Pieces here; the timeline is ZombieRoadWaveSpawner.L7BossTeaser. Cleared by ClearAll (Level7Lake.ResetRun).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public static class L7Intro
    {
        private static readonly List<GameObject> s_all = new List<GameObject>();

        public static void ClearAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Object.Destroy(s_all[i]);
            s_all.Clear();
            L7Silhouette.KillAll();
        }

        public static GameObject Track(GameObject go) { s_all.Add(go); return go; }

        /// <summary>A dragon from the boss's flock, just for the fly-over (no HP, no attacks).</summary>
        public static Transform BuildFlyer()
        {
            var root = Track(new GameObject("L7_IntroDragon")).transform;
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            if (L6Art.Place("Level7/Whelp/Whelp", body, Vector3.zero, 2.4f, 0f, true, false) == null)
            {
                L5Art.Prim(PrimitiveType.Capsule, body, "Torso", Vector3.zero, new Vector3(0.5f, 0.5f, 0.5f), L6Art.Ice, Quaternion.Euler(75f, 0f, 0f));
                L5Art.Prim(PrimitiveType.Sphere, body, "Head", new Vector3(0f, 0.3f, 0.55f), Vector3.one * 0.42f, L6Art.Ice);
                for (int s = -1; s <= 1; s += 2)
                    L5Art.Prim(PrimitiveType.Cube, body, "Wing", new Vector3(s * 0.65f, 0.15f, 0f), new Vector3(1f, 0.05f, 0.55f), L6Art.Spike, Quaternion.Euler(0f, 0f, s * 18f));
            }
            return root;
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  BEHEMOTH SILHOUETTE — the boss model, huge and dark, far down the lake: rises out of the mist,
    //  roars, sinks back. Driven by the intro (Show / Tick).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Silhouette : MonoBehaviour
    {
        private static readonly List<L7Silhouette> s_all = new List<L7Silhouette>();
        private L8Rig rig;
        private Transform visual;
        private float height;

        public static void KillAll()
        {
            for (int i = s_all.Count - 1; i >= 0; i--) if (s_all[i] != null) Destroy(s_all[i].gameObject);
            s_all.Clear();
        }

        public static L7Silhouette Spawn(Vector3 worldPos, float height)
        {
            var go = new GameObject("L7_BehemothShadow");
            go.transform.position = worldPos;
            go.transform.rotation = Quaternion.LookRotation(Vector3.back);
            var s = go.AddComponent<L7Silhouette>();
            s.height = height;
            s.visual = new GameObject("Visual").transform;
            s.visual.SetParent(go.transform, false);
            s.rig = new L8Rig(s.visual, "Level7/Behemoth", height, new Color(0.65f, 0.75f, 1f));
            s.rig.Tint(new Color(0.13f, 0.17f, 0.27f));                      // a dark shape in the night haze
            s.rig.NoShadows();
            s_all.Add(s);
            return s;
        }

        public float RoarLength => rig != null ? rig.Length(L8Rig.ROAR) : 2f;

        /// <param name="rise">0 = sunk below the ice, 1 = standing</param>
        /// <param name="roarT">seconds into the roar (&lt; 0: idle walk pose)</param>
        public void Tick(float rise, float roarT, float dt)
        {
            visual.localPosition = new Vector3(0f, -height * 1.05f * (1f - rise), 0f);
            if (rig == null) return;
            if (roarT >= 0f) rig.Pose(L8Rig.ROAR, roarT, dt);
            else rig.Pose(L8Rig.WALK, 0.3f, dt);
        }

        private void OnDestroy()
        {
            rig?.Dispose();
            s_all.Remove(this);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  AURORA — soft green/violet curtains waving in the night sky over the far end of the lake.
    //  Stays for the whole level. Vertex-animated, no per-frame allocations.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class L7Aurora : MonoBehaviour
    {
        private static L7Aurora s_inst;
        private const int SEG = 36, ROWS = 3;
        private const float HALF_W = 75f;

        private readonly Mesh[] meshes = new Mesh[3];
        private readonly Vector3[][] baseV = new Vector3[3][];
        private readonly Vector3[][] curV = new Vector3[3][];
        private Material mat;
        private float t;

        public static void Ensure()
        {
            if (s_inst == null) s_inst = new GameObject("L7_Aurora").AddComponent<L7Aurora>();
        }

        public static void Kill()
        {
            if (s_inst != null) Destroy(s_inst.gameObject);
            s_inst = null;
        }

        private void Awake()
        {
            mat = new Material(Shader.Find("Sprites/Default")) { name = "M_L7_Aurora" };
            Color[] lo = { new Color(0.25f, 1f, 0.6f), new Color(0.3f, 0.9f, 1f), new Color(0.55f, 1f, 0.5f) };
            Color[] hi = { new Color(0.6f, 0.35f, 1f), new Color(0.35f, 0.55f, 1f), new Color(0.85f, 0.4f, 1f) };
            float[] zs = { 0f, 14f, 26f }, ys = { 16f, 22f, 13f }, hs = { 15f, 12f, 10f }, alpha = { 0.42f, 0.3f, 0.26f };
            for (int c = 0; c < 3; c++)
            {
                var v = new Vector3[(SEG + 1) * ROWS];
                var col = new Color[v.Length];
                var tri = new int[SEG * (ROWS - 1) * 6];
                int ti = 0;
                for (int i = 0; i <= SEG; i++)
                {
                    float x = -HALF_W + 2f * HALF_W * i / SEG;
                    float edge = Mathf.Clamp01(Mathf.Min(i, SEG - i) / 6f);           // fades out at both ends
                    for (int r = 0; r < ROWS; r++)
                    {
                        float k = r / (float)(ROWS - 1);
                        v[i * ROWS + r] = new Vector3(x, ys[c] + hs[c] * k, zs[c]);
                        Color cc = Color.Lerp(lo[c], hi[c], k);
                        cc.a = alpha[c] * edge * (r == 0 ? 0.15f : r == 1 ? 1f : 0f);
                        col[i * ROWS + r] = cc;
                    }
                    if (i < SEG)
                        for (int r = 0; r < ROWS - 1; r++)
                        {
                            int a = i * ROWS + r, b = a + ROWS;
                            tri[ti++] = a; tri[ti++] = a + 1; tri[ti++] = b;
                            tri[ti++] = b; tri[ti++] = a + 1; tri[ti++] = b + 1;
                        }
                }
                var m = new Mesh { name = "L7_AuroraCurtain" };
                m.vertices = v; m.colors = col; m.triangles = tri;
                m.bounds = new Bounds(Vector3.zero, new Vector3(HALF_W * 2.5f, 120f, 120f));
                meshes[c] = m;
                baseV[c] = v;
                curV[c] = (Vector3[])v.Clone();
                var go = new GameObject("Curtain");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
        }

        private void OnDestroy()
        {
            for (int c = 0; c < 3; c++) if (meshes[c] != null) Destroy(meshes[c]);
            if (mat != null) Destroy(mat);
            if (s_inst == this) s_inst = null;
        }

        private void LateUpdate()
        {
            t += Time.deltaTime;
            // hangs over the far end of the lake, wherever the squad is
            transform.position = new Vector3(0f, 0f, Level2Arena.LeaderZ + 92f);
            for (int c = 0; c < 3; c++)
            {
                var bv = baseV[c];
                var cv = curV[c];
                for (int i = 0; i < bv.Length; i++)
                {
                    Vector3 p = bv[i];
                    float w = p.x * 0.045f + t * (0.35f + 0.1f * c) + c * 1.7f;
                    p.z += Mathf.Sin(w) * 6f + Mathf.Sin(w * 2.3f + 1.1f) * 2f;
                    p.y += Mathf.Sin(w * 0.7f + c) * 1.6f * (i % ROWS);
                    cv[i] = p;
                }
                meshes[c].vertices = cv;
            }
        }
    }
}
