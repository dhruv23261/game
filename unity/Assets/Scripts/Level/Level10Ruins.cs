using System.Collections.Generic;
using UnityEngine;
using TMPro;
using MobControl.Crowd;

namespace MobControl.Level
{
    /// <summary>
    /// World 2, Level 10 "RUINED HIGHWAY" (content level 11), laid out after the user's reference video (4 Dec 2026):
    /// a wide concrete highway through a dusty ruined city, three lanes split by low concrete barriers that end a few
    /// metres in front of the squad (open ground there, like the ad):
    ///   LEFT   an endless column of blue "+1" tiles rolling in; now and then a cracked CONCRETE PILLAR with an HP number
    ///          rolls in at its head and holds the column back until it is shot to rubble.
    ///   MIDDLE a huge red army carpet marching in out of the dust haze; big bosses walk down through it.
    ///   RIGHT  a giant fallen FUEL TANK with an HP number blocks golden "+99" tiles; blow it up and they roll to the squad.
    /// It rides on Level 9's setup (Level9Jungle stays active: hidden endless road, camera, roam width).
    /// Everything here is code-built. Routine: Crowd/ZombieRoadWaveSpawner.Level10Ruins.cs.
    /// </summary>
    public static class Level10Ruins
    {
        public const float DECK_HALF = 4.2f;                       // same width as the ocean bridge (camera fit, roam)
        public const float LANE_L_X = -3.2f, LANE_R_X = 3.2f;      // the two tile lanes
        public const float DIV_L = -2.45f, DIV_R = 2.45f;          // concrete barriers between the lanes
        public const float ARMY_MIN_X = -1.9f, ARMY_MAX_X = 1.9f;  // the red army runway
        public const int ARMY_COLS = 8;
        public const float LANE_HALF = 0.7f;                       // blockers' half width in their lane

        public static bool IsActive { get; private set; }

        public static void SetActive(bool on)
        {
            IsActive = on;
            if (!on) ResetRun();
        }

        public static void ResetRun()
        {
            J10Blocker.ClearAll();
            J10Drift.ClearAll();
        }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            if (!IsActive) return false;
            return J10Blocker.TryBulletHit(p, step, damage);
        }

        // ───────────────────────── materials ─────────────────────────

        private static Material s_sand, s_wall, s_barrier, s_barrierTop, s_bldA, s_bldB, s_bldC, s_window, s_rubble, s_wreck, s_rust, s_white;
        private static Material Sand => s_sand != null ? s_sand : (s_sand = Level2Arena.Lit("M_J10_Sand", new Color(0.76f, 0.66f, 0.52f), 0.04f));
        private static Material Wall => s_wall != null ? s_wall : (s_wall = Level2Arena.Lit("M_J10_Wall", new Color(0.62f, 0.6f, 0.57f), 0.08f));
        public static Material Barrier => s_barrier != null ? s_barrier : (s_barrier = Level2Arena.Lit("M_J10_Barrier", new Color(0.7f, 0.69f, 0.67f), 0.08f));
        private static Material BarrierTop => s_barrierTop != null ? s_barrierTop : (s_barrierTop = Level2Arena.Lit("M_J10_BarrierTop", new Color(0.48f, 0.47f, 0.46f), 0.1f));
        private static Material BldA => s_bldA != null ? s_bldA : (s_bldA = Level2Arena.Lit("M_J10_BldA", new Color(0.64f, 0.58f, 0.5f), 0.05f));
        private static Material BldB => s_bldB != null ? s_bldB : (s_bldB = Level2Arena.Lit("M_J10_BldB", new Color(0.52f, 0.5f, 0.48f), 0.05f));
        private static Material BldC => s_bldC != null ? s_bldC : (s_bldC = Level2Arena.Lit("M_J10_BldC", new Color(0.7f, 0.64f, 0.55f), 0.05f));
        private static Material Window => s_window != null ? s_window : (s_window = Level2Arena.Lit("M_J10_Window", new Color(0.14f, 0.13f, 0.13f), 0.2f));
        public static Material Rubble => s_rubble != null ? s_rubble : (s_rubble = Level2Arena.Lit("M_J10_Rubble", new Color(0.56f, 0.53f, 0.5f), 0.05f));
        private static Material Wreck => s_wreck != null ? s_wreck : (s_wreck = Level2Arena.Lit("M_J10_Wreck", new Color(0.24f, 0.22f, 0.21f), 0.3f, 0.3f));
        private static Material Rust => s_rust != null ? s_rust : (s_rust = Level2Arena.Lit("M_J10_Rust", new Color(0.5f, 0.28f, 0.16f), 0.2f, 0.2f));
        private static Material White => s_white != null ? s_white : (s_white = Level2Arena.Unlit("M_J10_Line", new Color(0.92f, 0.92f, 0.9f, 1f)));

        // ───────────────────────── the highway ─────────────────────────

        /// <summary>The highway from course z <paramref name="z0"/> to <paramref name="z1"/>; the lane barriers start at
        /// <paramref name="barrierFromZ"/> (open ground in front of the squad), the ruined city on both sides.</summary>
        public static void BuildHighway(Transform course, float z0, float z1, float barrierFromZ)
        {
            var root = new GameObject("J10_Highway").transform;
            root.SetParent(course, false);
            float len = z1 - z0, mid = (z0 + z1) * 0.5f;

            // deck (the ocean bridge's concrete) on dusty ground
            var deck = J9Art.Box(root, "Deck", new Vector3(0f, -0.06f, mid), new Vector3(DECK_HALF * 2f, 0.12f, len), Level9Ocean.Deck, false);
            deck.GetComponent<Renderer>().receiveShadows = true;
            Level9Ocean.Deck.mainTextureScale = new Vector2(1f, len / 6f);
            J9Art.Box(root, "Ground", new Vector3(0f, -0.14f, mid + 40f), new Vector3(140f, 0.1f, len + 200f), Sand, false);

            // edge lines + dashed lines in the open ground where the squad stands
            for (int s = -1; s <= 1; s += 2)
                J9Art.Box(root, "EdgeLine", new Vector3(s * (DECK_HALF - 0.22f), 0.005f, mid), new Vector3(0.12f, 0.012f, len), White, false);
            for (float z = z0 + 1f; z < barrierFromZ - 0.5f; z += 3.6f)
                for (int s = -1; s <= 1; s += 2)
                    J9Art.Box(root, "Dash", new Vector3(s * 2.45f, 0.006f, z), new Vector3(0.13f, 0.012f, 1.6f), White, false);

            // the lane barriers: low concrete walls with a darker cap, broken into blocks
            for (int s = -1; s <= 1; s += 2)
            {
                float x = s < 0 ? DIV_L : DIV_R;
                for (float z = barrierFromZ; z < z1; z += 4f)
                {
                    float bl = Mathf.Min(3.9f, z1 - z);
                    J9Art.Box(root, "Barrier", new Vector3(x, 0.3f, z + bl * 0.5f), new Vector3(0.36f, 0.6f, bl), Barrier, true);
                    J9Art.Box(root, "BarrierCap", new Vector3(x, 0.62f, z + bl * 0.5f), new Vector3(0.42f, 0.06f, bl), BarrierTop, false);
                }
                // a chunky end block where each barrier starts
                J9Art.Box(root, "BarrierEnd", new Vector3(x, 0.4f, barrierFromZ + 0.3f), new Vector3(0.6f, 0.8f, 0.6f), Barrier, true);
            }

            // outer walls: thick concrete with a ragged (broken) top
            for (int s = -1; s <= 1; s += 2)
            {
                float wx = s * (DECK_HALF + 0.3f);
                for (float z = z0; z < z1; z += 3f)
                {
                    float h = 0.9f + Hash01(z * 0.37f + s) * 0.55f;
                    J9Art.Box(root, "Wall", new Vector3(wx, h * 0.5f, z + 1.5f), new Vector3(0.6f, h, 3.02f), Wall, true);
                }
            }

            // the ruined city: blocks of buildings with dark windows, some broken, rubble, burnt wrecks
            for (int s = -1; s <= 1; s += 2)
            {
                int k = 0;
                for (float z = z0 + 2f; z < z1 + 40f; k++)
                {
                    float w = 4f + Hash01(k * 1.7f + s * 3f) * 5f;
                    float d = 4f + Hash01(k * 2.3f + s) * 5f;
                    float h = 3f + Hash01(k * 3.1f + s * 7f) * 9f;
                    float x = s * (DECK_HALF + 2.6f + d * 0.5f + Hash01(k * 0.9f + s * 5f) * 3f);
                    Building(root, new Vector3(x, 0f, z + w * 0.5f), w, d, h, k, s);
                    // rubble heap + a wreck in the gaps
                    if (k % 2 == 0)
                    {
                        float rz = z + w + 0.8f;
                        for (int r = 0; r < 4; r++)
                            J9Art.Prim(PrimitiveType.Cube, root, "Rubble", new Vector3(s * (DECK_HALF + 1.4f + r * 0.6f), 0.15f + r * 0.05f, rz + (r % 2) * 0.7f),
                                       new Vector3(0.9f - r * 0.12f, 0.45f, 0.8f), Rubble, Quaternion.Euler(r * 13f, r * 37f + k * 11f, r * 9f), false);
                    }
                    if (k % 3 == 1)
                    {
                        Vector3 cp = new Vector3(s * (DECK_HALF + 2.2f), 0f, z + w + 1.6f);
                        Quaternion cr = Quaternion.Euler(0f, 20f + k * 17f, 0f);
                        J9Art.Prim(PrimitiveType.Cube, root, "WreckBody", cp + Vector3.up * 0.42f, new Vector3(1.7f, 0.6f, 3.6f), Wreck, cr, true);
                        J9Art.Prim(PrimitiveType.Cube, root, "WreckCab", cp + Vector3.up * 0.9f, new Vector3(1.5f, 0.45f, 1.8f), Rust, cr, false);
                    }
                    z += w + 2.4f + Hash01(k * 4.1f + s) * 2.5f;
                }
            }
        }

        private static void Building(Transform root, Vector3 basePos, float w, float d, float h, int k, int side)
        {
            Material m = (k % 3) == 0 ? BldA : (k % 3) == 1 ? BldB : BldC;
            var b = new GameObject("Building").transform;
            b.SetParent(root, false);
            b.localPosition = basePos;
            J9Art.Box(b, "Body", new Vector3(0f, h * 0.5f, 0f), new Vector3(d, h, w), m, true);
            // a broken top corner on every other one
            if (k % 2 == 1)
                J9Art.Prim(PrimitiveType.Cube, b, "Broken", new Vector3(0f, h + 0.3f, w * 0.25f), new Vector3(d * 0.8f, 1.2f, w * 0.45f), m,
                           Quaternion.Euler(18f, 0f, side * 12f), false);
            else
                J9Art.Box(b, "Roof", new Vector3(0f, h + 0.12f, 0f), new Vector3(d + 0.2f, 0.24f, w + 0.2f), Rubble, false);
            // dark windows on the face toward the road
            float face = -side * (d * 0.5f + 0.02f);
            int floors = Mathf.Clamp(Mathf.FloorToInt(h / 1.6f), 1, 7);
            int cols = Mathf.Clamp(Mathf.FloorToInt(w / 1.4f), 1, 5);
            for (int f = 0; f < floors; f++)
                for (int c = 0; c < cols; c++)
                {
                    if (Hash01(k * 5.3f + f * 1.9f + c * 0.7f) < 0.18f) continue;   // a few blown out / boarded
                    float wz = Mathf.Lerp(-w * 0.5f + 0.8f, w * 0.5f - 0.8f, cols == 1 ? 0.5f : c / (float)(cols - 1));
                    J9Art.Box(b, "Win", new Vector3(face, 1.0f + f * 1.6f, wz), new Vector3(0.04f, 0.8f, 0.6f), Window, false);
                }
        }

        private static float Hash01(float v)
        {
            float s = Mathf.Sin(v * 12.9898f + 78.233f) * 43758.5453f;
            return s - Mathf.Floor(s);
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  A stretch of lane tiles rolling toward the squad. It queues up behind a blocker in its own lane.
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J10Drift : MonoBehaviour
    {
        private static readonly List<J10Drift> s_all = new List<J10Drift>();
        public static void ClearAll() => s_all.Clear();

        public float laneX, speed, length;
        private const float GAP = 1.4f;

        public static J10Drift Create(Transform parent, float laneX, float worldZ, float speed, float length)
        {
            var go = new GameObject("J10_Stretch");
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(0f, 0f, worldZ);
            var d = go.AddComponent<J10Drift>();
            d.laneX = laneX; d.speed = speed; d.length = length;
            return d;
        }

        public float TailZ => transform.position.z + length;

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        private void Update()
        {
            if (!Level2Arena.Marching || !Level2Arena.Running || Level2Arena.RoadSpeed > 0.05f) return;
            float z = transform.position.z;
            float next = z - speed * Time.deltaTime;
            float block = J10Blocker.NearestAheadZ(laneX, z);   // never slides through a pillar / tank in front
            if (block > float.MinValue) next = Mathf.Max(next, Mathf.Min(z, block + GAP));
            transform.position = new Vector3(transform.position.x, transform.position.y, next);
            if (next + length < Level2Arena.LeaderZ - 4f) Destroy(gameObject);   // its last tile is long past
        }
    }

    // ═════════════════════════════════════════════════════════════════════════════════════════════
    //  BLOCKERS with a big HP number: rolls down its lane at the tiles' pace to the lane end, then holds there.
    //  The tiles behind it wait. Shot to 0: a concrete PILLAR crumbles, a fuel TANK blows up (kills the army near it).
    // ═════════════════════════════════════════════════════════════════════════════════════════════
    public class J10Blocker : MonoBehaviour
    {
        public enum Kind { Pillar, Tank, Barricade, Cannon }   // Barricade + Cannon: Level 11 "Castle Gate"
        /// <summary>Level 11: an enemy CANNON cart was shot down (the spawner turns the castle wall cannons on the army).</summary>
        public static System.Action<J10Blocker> OnCannonBroken;
        private static readonly List<J10Blocker> s_all = new List<J10Blocker>();
        public static void ClearAll() => s_all.Clear();

        public bool IsBroken => broken;
        public Kind kind;
        private float laneX, speed, stopAhead, halfDepth, height;
        private int hp, maxHp, shownHp = -1;
        private bool broken;
        private float flash, pop, grow = 1f, breakT;
        private bool flashOn;
        private Transform body;
        private TextMeshPro hpText;
        private static Material s_tankBody, s_tankBand, s_tankCap, s_concrete, s_rebar, s_hazard;

        /// <summary>Largest Z of an unbroken blocker in lane <paramref name="laneX"/> in front of <paramref name="z"/>; MinValue if none.</summary>
        public static float NearestAheadZ(float laneX, float z)
        {
            float best = float.MinValue;
            for (int i = 0; i < s_all.Count; i++)
            {
                var b = s_all[i];
                if (b == null || b.broken || Mathf.Abs(b.laneX - laneX) > 0.5f) continue;
                float bz = b.transform.position.z + b.halfDepth;
                if (bz < z + 0.01f && bz > best) best = bz;
            }
            return best;
        }

        /// <param name="stopAhead">it stops this far in front of the squad (the lane's open end)</param>
        public static J10Blocker Build(Transform parent, Kind kind, float laneX, float worldZ, int hp, float speed, float stopAhead, bool growIn)
        {
            var go = new GameObject("J10_" + kind);
            go.transform.SetParent(parent, true);
            go.transform.position = new Vector3(laneX, 0f, worldZ);
            var b = go.AddComponent<J10Blocker>();
            b.kind = kind;
            b.laneX = laneX;
            b.speed = speed;
            b.stopAhead = stopAhead;
            b.maxHp = b.hp = Mathf.Max(1, hp);
            b.body = new GameObject("Body").transform;
            b.body.SetParent(go.transform, false);
            switch (kind)
            {
                case Kind.Tank: b.BuildTank(); break;
                case Kind.Barricade: J11Pieces.BuildBarricade(b.body, out b.halfDepth, out b.height); break;
                case Kind.Cannon: J11Pieces.BuildCannonCart(b.body, out b.halfDepth, out b.height); break;
                default: b.BuildPillar(); break;
            }
            b.hpText = Level2Arena.Label(go.transform, new Vector3(0f, b.height + 0.75f, 0f), new Vector2(2.4f, 0.9f), b.maxHp.ToString(),
                                         Color.white, new Color32(20, 20, 24, 255));
            b.hpText.gameObject.AddComponent<L3FaceCamera>();
            if (growIn) { b.grow = 0f; go.transform.localScale = Vector3.one * 0.01f; }
            return b;
        }

        private void BuildTank()
        {
            if (s_tankBody == null)
            {
                s_tankBody = Level2Arena.Lit("M_J10_TankBody", new Color(0.92f, 0.92f, 0.9f), 0.55f, 0.25f);
                s_tankBand = Level2Arena.Lit("M_J10_TankBand", new Color(0.85f, 0.14f, 0.1f), 0.5f, 0.2f);
                s_tankCap = Level2Arena.Lit("M_J10_TankCap", new Color(0.2f, 0.22f, 0.26f), 0.5f, 0.6f);
            }
            // a giant fallen fuel tank lying along the lane: white body, red bands, dark domed ends, valve + ladder
            const float R = 0.72f, L = 3.4f;
            halfDepth = L * 0.5f + R * 0.4f;
            height = R * 2f;
            Quaternion along = Quaternion.Euler(90f, 0f, 0f);
            J9Art.Prim(PrimitiveType.Cylinder, body, "Shell", new Vector3(0f, R, 0f), new Vector3(R * 2f, L * 0.5f, R * 2f), s_tankBody, along, true);
            for (int i = -1; i <= 1; i += 2)
            {
                J9Art.Prim(PrimitiveType.Cylinder, body, "Band", new Vector3(0f, R, i * L * 0.28f), new Vector3(R * 2.04f, 0.16f, R * 2.04f), s_tankBand, along, false);
                J9Art.Prim(PrimitiveType.Sphere, body, "Dome", new Vector3(0f, R, i * L * 0.5f), new Vector3(R * 2f, R * 2f, R * 0.9f), s_tankCap, null, false);
                J9Art.Prim(PrimitiveType.Cube, body, "Cradle", new Vector3(0f, 0.16f, i * L * 0.32f), new Vector3(R * 1.9f, 0.32f, 0.3f), s_tankCap, null, false);
            }
            J9Art.Prim(PrimitiveType.Cylinder, body, "Valve", new Vector3(0f, R * 2f + 0.1f, 0f), new Vector3(0.34f, 0.12f, 0.34f), s_tankCap, null, false);
            J9Art.Prim(PrimitiveType.Cylinder, body, "Wheel", new Vector3(0f, R * 2f + 0.25f, 0f), new Vector3(0.5f, 0.03f, 0.5f), s_tankBand, null, false);
            J9Art.Prim(PrimitiveType.Cube, body, "Warn", new Vector3(0f, R * 1.65f, -L * 0.15f), new Vector3(0.6f, 0.02f, 0.6f), Level9Ocean.Hazard,
                       Quaternion.Euler(-30f, 0f, 0f), false);
        }

        private void BuildPillar()
        {
            if (s_concrete == null)
            {
                s_concrete = Level2Arena.Lit("M_J10_Pillar", new Color(0.74f, 0.73f, 0.7f), 0.08f);
                s_rebar = Level2Arena.Lit("M_J10_Rebar", new Color(0.42f, 0.26f, 0.18f), 0.3f, 0.4f);
            }
            // a cracked concrete pillar standing across the lane, rebar sticking out of its broken top, hazard band
            const float W = 1.45f, D = 1.0f, H = 2.1f;
            halfDepth = D * 0.5f;
            height = H;
            J9Art.Box(body, "Block", new Vector3(0f, H * 0.5f, 0f), new Vector3(W, H, D), s_concrete, true);
            J9Art.Prim(PrimitiveType.Cube, body, "BrokenTop", new Vector3(0.18f, H + 0.12f, 0f), new Vector3(W * 0.7f, 0.3f, D * 0.85f), s_concrete,
                       Quaternion.Euler(0f, 0f, -9f), false);
            for (int i = 0; i < 4; i++)
                J9Art.Prim(PrimitiveType.Cube, body, "Rebar", new Vector3(-0.45f + i * 0.3f, H + 0.35f, (i % 2 == 0 ? -0.2f : 0.2f)),
                           new Vector3(0.05f, 0.55f + (i % 3) * 0.15f, 0.05f), s_rebar, Quaternion.Euler(i * 7f - 10f, 0f, i * 9f - 12f), false);
            J9Art.Box(body, "Hazard", new Vector3(0f, 0.32f, -D * 0.5f - 0.01f), new Vector3(W * 0.98f, 0.26f, 0.02f), Level9Ocean.Hazard, false);
            J9Art.Box(body, "Crack", new Vector3(-0.2f, H * 0.6f, -D * 0.5f - 0.01f), new Vector3(0.05f, H * 0.5f, 0.02f), s_rebar, false);
        }

        private void OnEnable() { if (!s_all.Contains(this)) s_all.Add(this); }
        private void OnDisable() { s_all.Remove(this); }

        public static bool TryBulletHit(Vector3 p, float step, int damage)
        {
            for (int i = s_all.Count - 1; i >= 0; i--)
            {
                var b = s_all[i];
                if (b == null || b.broken || b.grow < 0.5f) continue;
                if (Mathf.Abs(p.x - b.laneX) > Level10Ruins.LANE_HALF + 0.1f) continue;
                float z = b.transform.position.z;
                if (z + b.halfDepth < p.z || z - b.halfDepth > p.z + step) continue;
                b.hp -= Mathf.Max(1, damage);
                b.flash = 1f;
                b.pop = Mathf.Min(1f, b.pop + 0.3f);
                if (b.hp <= 0) b.Break();
                return true;
            }
            return false;
        }

        private void Break()
        {
            hp = 0;
            broken = true;
            breakT = 0f;
            if (hpText != null) hpText.gameObject.SetActive(false);
            Vector3 c = transform.position + Vector3.up * height * 0.5f;
            var cam = Camera.main != null ? Camera.main.GetComponent<MobControl.Core.SmoothCameraFollow>() : null;
            if (kind == Kind.Tank)
            {
                L2Explosion.Spawn(c, 2.4f, false);
                HordeCrowd.Instance?.KillInRadius(c, 3.2f);   // the blast takes the army next to it
                for (int i = 0; i < 6; i++) L2Debris.Spawn(c, i % 2 == 0 ? new Color(0.92f, 0.92f, 0.9f) : new Color(0.85f, 0.14f, 0.1f), 0.35f, 7f);
                cam?.TriggerShake(0.4f);
                MobControl.UI.ZombieRunnerUIManager.Instance?.ShowMultiplierPop("BOOM! +99 FREE!");
            }
            else if (kind == Kind.Barricade)
            {
                // the wooden barricade bursts into splinters
                L3Art.Dust(c, new Vector3(1.4f, height, 1f), 18, new Color(0.62f, 0.5f, 0.34f, 0.8f), new Color(0.45f, 0.36f, 0.24f, 0.55f), 3f);
                for (int i = 0; i < 9; i++) L2Debris.Spawn(c, i % 3 == 0 ? new Color(0.45f, 0.3f, 0.16f) : new Color(0.74f, 0.55f, 0.3f), 0.28f, 6f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
                cam?.TriggerShake(0.2f);
            }
            else if (kind == Kind.Cannon)
            {
                L2Explosion.Spawn(c, 1.6f, true);
                for (int i = 0; i < 6; i++) L2Debris.Spawn(c, i % 2 == 0 ? new Color(0.8f, 0.16f, 0.12f) : new Color(0.35f, 0.25f, 0.16f), 0.25f, 6f);
                cam?.TriggerShake(0.25f);
                OnCannonBroken?.Invoke(this);
            }
            else
            {
                L3Art.Dust(c, new Vector3(1.4f, height, 1f), 26, new Color(0.75f, 0.73f, 0.7f, 0.85f), new Color(0.5f, 0.48f, 0.46f, 0.6f), 3f);
                for (int i = 0; i < 7; i++) L2Debris.Spawn(c, new Color(0.7f, 0.69f, 0.66f), 0.3f, 5f);
                MobControl.Audio.ZombieSoundManager.Instance?.PlayExplosion(c);
                cam?.TriggerShake(0.22f);
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (grow < 1f)
            {
                grow = Mathf.MoveTowards(grow, 1f, dt / 0.6f);
                float e = 1f - (1f - grow) * (1f - grow);
                transform.localScale = Vector3.one * Mathf.Max(0.01f, e);
            }
            if (broken)
            {
                // collapses / flies apart into the ground, then goes
                breakT += dt;
                float k = Mathf.Clamp01(breakT / 0.45f);
                body.localScale = new Vector3(1f + 0.25f * k, Mathf.Max(0.02f, 1f - k), 1f + 0.25f * k);
                if (breakT > 0.5f) Destroy(gameObject);
                return;
            }

            // rolls down its lane at the tiles' pace until the lane's open end, then holds there
            if (Level2Arena.Marching && Level2Arena.Running && Level2Arena.RoadSpeed <= 0.05f)
            {
                float stopZ = Level2Arena.LeaderZ + stopAhead;
                Vector3 p = transform.position;
                float ahead = NearestAheadZ(laneX, p.z - halfDepth - 0.01f);   // another blocker in front: queue up
                float floor = stopZ;
                if (ahead > float.MinValue) floor = Mathf.Max(floor, ahead + halfDepth + 0.6f);
                if (p.z > floor) { p.z = Mathf.Max(floor, p.z - speed * dt); transform.position = p; }
            }

            if (hpText != null && hp != shownHp) { shownHp = hp; hpText.text = hp.ToString(); }
            pop = Mathf.MoveTowards(pop, 0f, dt * 4f);
            if (hpText != null) hpText.transform.localScale = Vector3.one * (1f + 0.2f * pop);
            // hit feedback: a small squash-punch of the body. No colour tint, so the tank / pillar keep their own
            // colours (the old _Color override painted every part white).
            if (flash <= 0f && !flashOn) return;
            flash = Mathf.MoveTowards(flash, 0f, dt * 7f);
            flashOn = flash > 0f;
            float s = 0.06f * flash;
            body.localScale = new Vector3(1f + s, 1f - s, 1f + s);
        }
    }
}
